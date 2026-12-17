using UnityEngine;

// Enemy_Chaser as a Cinder Barb: a small fish of hot coal with a big jaw. Added at runtime by JuiceCoordinator (Enable Chaser Look),
// so the prefab stays as it is. Looks only, nothing about how it moves or bites changes.
// What it tells the crew:
//   dim, eye half shut = hasn't seen you · bright, fins up = hunting you · jaw opening, throat heating up = about to bite
//   jaw shut and dark = just bit, harmless until it opens again (exactly ContactDamage's cooldown)
public class ChaserVisual : CreatureVisual {
    const int Around = 28, JawPoints = 12, FinPoints = 5;
    const float BiteRange = 6f; // hull distance where the jaw starts to open
    static readonly Color Skin = new(0.2f, 0.06f, 0.05f);

    SoftShape body, jaw, finTop, finLow;
    SoftRope tailTop, tailLow;
    SpriteRenderer oldSprite, aura, throat, eye, pupil;
    ContactDamage teeth;
    readonly Vector2[] outline = new Vector2[Around], jawLine = new Vector2[JawPoints], fin = new Vector2[FinPoints];
    Vector2 forward = Vector2.right;
    float awake, open, flip = 1f, bittenAt = -10f;

    // Only on chasers, and only once
    public static void Wear(GameObject enemy) {
        if (enemy == null || !enemy.TryGetComponent(out ChaseAvoidBehavior _) || enemy.TryGetComponent(out CreatureVisual _)) return;
        enemy.AddComponent<ChaserVisual>();
    }

    protected override void Build() {
        glow = new Color(1f, 0.5f, 0.14f);
        // The circle stays, hidden: the juice layer reads the color and the size of its effects from it
        if (TryGetComponent(out oldSprite)) oldSprite.enabled = false;
        if (TryGetComponent(out teeth)) teeth.OnHit += HandleBite;
        forward = Random.value < 0.5f ? Vector2.left : Vector2.right;
        flip = forward.x;
        aura = ProtoGlow.Halo("Aura", transform, 3);
        tailTop = new SoftRope("TailTop", transform, 8, 1.5f, 0.2f, 1.5f, 4);
        tailLow = new SoftRope("TailLow", transform, 8, 1.5f, 0.2f, 1.5f, 4);
        finTop = new SoftShape("FinTop", transform, FinPoints, 4);
        finLow = new SoftShape("FinLow", transform, FinPoints, 4);
        throat = ProtoGlow.Halo("Throat", transform, 5);
        jaw = new SoftShape("Jaw", transform, JawPoints, 6); // in front of the glow, so the open mouth keeps its shape
        body = new SoftShape("Body", transform, Around, 7);
        eye = ProtoGlow.Halo("Eye", transform, 8);
        pupil = ProtoGlow.Halo("Pupil", transform, 9);
    }

    void HandleBite(IDamageable target, DamageInfo hit) => bittenAt = Time.time;

    protected override void Draw(float dt) {
        bool hunting = Brain != null && Brain.CurrentState == EnemyBrain.State.Engaged;
        Vector2 velocity = Body.linearVelocity, want = forward;
        if (hunting && Brain.HullDistance < 2.5f) want = (Brain.ClosestHullPoint - (Vector2)transform.position).normalized; // keeps its mouth on the hull
        else if (velocity.sqrMagnitude > 0.2f) want = velocity.normalized;
        if (dt > 0f && want != Vector2.zero) forward = ((Vector2)Vector3.RotateTowards(forward, want, 9f * dt, 0f)).normalized;
        awake = Mathf.MoveTowards(awake, hunting ? 1f : 0f, dt / (hunting ? 0.22f : 0.9f));

        // Jaw: opens on the way in, snaps shut on the bite, and takes the whole cooldown to open again
        float near = hunting ? Mathf.SmoothStep(0f, 1f, 1f - Mathf.Clamp01((Brain.HullDistance - 0.4f) / BiteRange)) : 0f;
        float reload = teeth != null ? Mathf.Clamp01((Time.time - bittenAt) / Mathf.Max(0.05f, teeth.Cooldown)) : 1f;
        float target = Mathf.Max(0.12f * awake, near) * reload * reload;
        open = reload < 0.15f ? 0f : Mathf.MoveTowards(open, target, dt * 5f);

        // Belly stays down: mirrored instead of upside down
        if (Mathf.Abs(forward.x) > 0.15f) flip = Mathf.MoveTowards(flip, Mathf.Sign(forward.x), dt * 8f);
        Vector2 f = forward, u = new Vector2(-f.y, f.x) * (flip >= 0f ? 1f : -1f);
        float thick = Mathf.Max(0.35f, Mathf.Abs(flip)); // thin for a moment while it turns around
        float speed = Mathf.Clamp01(velocity.magnitude / 5f), beat = Mathf.Sin(Clock * Mathf.Lerp(5f, 15f, speed)), size = transform.lossyScale.x;

        // Body: blunt forehead, the back end swings with the tail beat. The upper lip lifts a little
        for (int i = 0; i < Around; i++) {
            float a = i * Mathf.PI * 2f / Around, x = Mathf.Cos(a), y = Mathf.Sin(a);
            float back = Mathf.Clamp01(-x), tall = Mathf.Lerp(0.56f, 0.13f, Mathf.Pow(back, 1.25f)) * (y > 0f ? 1.08f : Mathf.Lerp(0.5f, 0.95f, Mathf.Clamp01(0.35f - x)));
            float lift = 0.2f * open * Mathf.Clamp01(x);
            outline[i] = f * (x * (x > 0f ? 0.82f : 1.15f)) + u * ((y * tall + lift) * thick + beat * 0.16f * back * back);
        }
        // Lower jaw: a hook that swings down from a hinge behind the eye
        Vector2 hinge = f * 0.02f - u * (0.2f * thick);
        float swing = Mathf.Lerp(4f, -54f, open) * Mathf.Deg2Rad;
        Vector2 jf = f * Mathf.Cos(swing) + u * Mathf.Sin(swing), ju = u * Mathf.Cos(swing) - f * Mathf.Sin(swing);
        for (int i = 0; i < JawPoints; i++) {
            float t = i < JawPoints / 2 ? i / (JawPoints / 2 - 1f) : (JawPoints - 1 - i) / (JawPoints / 2 - 1f);
            float y = i < JawPoints / 2 ? 0.02f + 0.22f * Mathf.Pow(t, 4f) : -0.24f * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.2f, 0.93f, t)); // tooth at the tip, round chin
            jawLine[i] = hinge + jf * (t * 0.9f) + ju * (y * thick);
        }

        Color hot = Color.Lerp(glow, JuiceVfx.Danger, 0.55f * near), dim = Color.Lerp(glow * 0.45f, hot, awake);
        Color core = Color.Lerp(Skin, glow, 0.12f + 0.3f * awake + 0.2f * Hurt);
        body.Draw(outline, f * 0.1f, Lit(ProtoGlow.Fade(core, 1f)), Lit(Skin), Lit(ProtoGlow.Fade(dim, 1f)), 0.12f);
        jaw.Draw(jawLine, hinge + jf * 0.45f - ju * 0.08f, Lit(Skin), Lit(Skin), Lit(ProtoGlow.Fade(dim, 1f)), 0.09f);

        // Fins: flat while it drifts, spread like a threat once it hunts
        float spread = Mathf.Lerp(0.25f, 1f, awake) + 0.08f * Mathf.Sin(Clock * 9f);
        Fin(finTop, f * -0.05f + u * (0.5f * thick), u, 0.62f * spread, f, dim);
        Fin(finLow, f * -0.35f - u * (0.3f * thick), -u, 0.42f * spread, f, dim);

        Vector2 at = transform.position, tail = at + (f * -1.1f + u * (beat * 0.16f)) * size;
        tailTop.Update(tail, (-f + u * 0.45f).normalized, 16f, 10f + 14f * speed, Clock * 2.5f, dt, size / 1.2f);
        tailLow.Update(tail, (-f - u * 0.45f).normalized, 16f, 10f + 14f * speed, Clock * 2.5f + 1f, dt, size / 1.2f);
        foreach (var rope in new[] { tailTop, tailLow }) {
            rope.Line.startColor = ProtoGlow.Fade(Lit(dim), 0.9f);
            rope.Line.endColor = ProtoGlow.Fade(dim, 0f);
        }

        // Lights: throat = the warning, eye = who it's looking at
        float pulse = 0.85f + 0.15f * Mathf.Sin(Clock * 22f);
        throat.transform.localPosition = f * 0.5f - u * ((0.1f + 0.12f * open) * thick);
        throat.transform.localScale = Vector3.one * (0.3f + 0.75f * open);
        throat.color = JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Danger, JuiceVfx.Amber, 0.45f), 1f + 2.2f * open * pulse) * new Color(1f, 1f, 1f, Mathf.Clamp01(open * 1.5f));
        Vector2 eyeAt = f * 0.34f + u * ((0.24f + 0.12f * open) * thick);
        eye.transform.localPosition = eyeAt;
        eye.transform.localScale = new Vector3(0.5f, Mathf.Lerp(0.2f, 0.5f, awake), 1f);
        eye.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(f.y, f.x) * Mathf.Rad2Deg);
        eye.color = JuiceVfx.Hdr(Color.Lerp(glow, JuiceVfx.Amber, 0.6f), 0.9f + 2.4f * awake + 2f * Flash);
        pupil.transform.localPosition = eyeAt + f * 0.05f;
        pupil.transform.localScale = Vector3.one * 0.2f;
        pupil.color = new Color(0.08f, 0.01f, 0.01f, 0.9f);
        aura.transform.localScale = Vector3.one * (3.6f + 1.6f * near);
        aura.color = JuiceVfx.Hdr(hot, 0.8f) * new Color(1f, 1f, 1f, 0.1f + 0.16f * awake + 0.14f * near * pulse);
    }

    // A swept-back blade
    void Fin(SoftShape shape, Vector2 root, Vector2 outward, float height, Vector2 f, Color rim) {
        fin[0] = root + f * 0.34f - outward * 0.12f;
        fin[1] = root + f * 0.02f + outward * (height * 0.7f);
        fin[2] = root - f * 0.42f + outward * height;
        fin[3] = root - f * 0.3f + outward * (height * 0.35f);
        fin[4] = root - f * 0.36f - outward * 0.12f;
        shape.Draw(fin, root - outward * 0.02f, Lit(ProtoGlow.Fade(rim * 0.55f, 0.9f)), Lit(ProtoGlow.Fade(rim * 0.3f, 0.85f)), Lit(ProtoGlow.Fade(rim, 0.95f)), 0.06f);
    }

    void OnDestroy() {
        if (teeth != null) teeth.OnHit -= HandleBite;
        foreach (var s in new[] { body, jaw, finTop, finLow }) s?.Release();
    }
}

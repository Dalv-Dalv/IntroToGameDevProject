using UnityEngine;

// Barnacle Leech (LatchBehavior + HullAttacher + ContactDamage, no code of its own): a fat sac with a crown of hooks. Swims mouth first,
// clamps onto the hull, and its gut fills with stolen light while it drinks: the fuller, the longer the crew has ignored it.
[RequireComponent(typeof(HullAttacher))]
public class LeechVisual : CreatureVisual {
    const int Hooks = 6, Around = 26;
    static readonly Color Skin = new(0.26f, 0.08f, 0.22f);

    HullAttacher attacher;
    SoftShape sac, gut;
    readonly LineRenderer[] hooks = new LineRenderer[Hooks];
    SpriteRenderer belly;
    readonly Vector2[] outline = new Vector2[Around], gutLine = new Vector2[18];
    Vector2 mouth = Vector2.down; // toward the hull
    float fill, clamp;

    protected override void Build() {
        attacher = GetComponent<HullAttacher>();
        for (int i = 0; i < Hooks; i++) {
            hooks[i] = ProtoGlow.Line("Hook", transform, 5, 0.24f, 1.4f, 6);
            hooks[i].widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f));
        }
        sac = new SoftShape("Sac", transform, Around, 7);
        gut = new SoftShape("Gut", transform, gutLine.Length, 8);
        belly = ProtoGlow.Halo("Belly", transform, 9);
    }

    protected override void Draw(float dt) {
        bool attached = attacher.IsAttached;
        Vector2 ship = attached ? attacher.AttachedShip.position : Brain != null && Brain.Ship != null ? Brain.Ship.position : (Vector2)transform.position + Vector2.down;
        Vector2 at = transform.position, want = (ship - at).normalized;
        if (!attached && (Brain == null || Brain.CurrentState != EnemyBrain.State.Engaged)) want = Body.linearVelocity.sqrMagnitude > 0.1f ? Body.linearVelocity.normalized : mouth;
        if (dt > 0f) mouth = attached ? want : Vector2.Lerp(mouth, want, 1f - Mathf.Exp(-8f * dt)).normalized;
        clamp = Mathf.MoveTowards(clamp, attached ? 1f : 0f, dt / 0.12f);
        fill = Mathf.MoveTowards(fill, attached ? 1f : 0.12f, dt / (attached ? 7f : 1.5f));

        // Drinks in gulps that travel up its body; swimming, it stretches and bunches like a leech
        float gulp = attached ? Mathf.Repeat(Clock * 1.4f, 1f) : 0f, swim = Mathf.Sin(Clock * 7f);
        float length = attached ? 1.05f + 0.06f * Mathf.Sin(Clock * 8.8f) : 1.25f + 0.22f * swim, width = attached ? 0.95f + 0.28f * fill : 0.8f - 0.12f * swim;
        Vector2 up = -mouth, side = new(up.y, -up.x);
        for (int i = 0; i < Around; i++) {
            float a = i * Mathf.PI * 2f / Around, y = Mathf.Sin(a);
            float bulge = attached ? 0.16f * Mathf.Exp(-Mathf.Pow((y * 0.5f + 0.5f - gulp) / 0.2f, 2f)) : 0f;
            float segments = 0.05f * Mathf.Sin((y + 1f) * 8f - Clock * 3f); // rings
            float taper = Mathf.Lerp(0.62f, 1f, Mathf.Clamp01(y * 0.5f + 0.75f));
            outline[i] = side * (Mathf.Cos(a) * width * (taper + bulge + segments)) + up * (y * length + (attached ? 0.1f : 0f));
        }
        for (int i = 0; i < gutLine.Length; i++) {
            float a = i * Mathf.PI * 2f / gutLine.Length;
            gutLine[i] = side * (Mathf.Cos(a) * width * (0.2f + 0.34f * fill)) + up * (0.12f + Mathf.Sin(a) * length * (0.28f + 0.26f * fill));
        }
        Color rim = Color.Lerp(glow, JuiceVfx.Danger, 0.35f * fill);
        sac.Draw(outline, up * 0.25f, Lit(Color.Lerp(Skin, glow, 0.3f)), Lit(Skin), Lit(rim), 0.13f);
        Color stolen = Color.Lerp(glow, JuiceVfx.Amber, fill);
        gut.Draw(gutLine, up * 0.15f, Lit(ProtoGlow.Fade(Color.Lerp(stolen, Color.white, 0.3f), 0.95f)), Lit(ProtoGlow.Fade(stolen * 0.8f, 0.7f)), ProtoGlow.Fade(stolen, 0.1f), 0.1f);
        belly.transform.localPosition = up * 0.15f;
        belly.transform.localScale = Vector3.one * (1.2f + 1.3f * fill + (attached ? 0.3f * Mathf.Sin(Clock * 8.8f) : 0f));
        belly.color = JuiceVfx.Hdr(stolen, 1f + 0.5f * fill + 2f * Flash) * new Color(1f, 1f, 1f, 0.35f + 0.2f * fill);

        // Hooks: streaming back while swimming, splayed and dug in when it holds on
        for (int i = 0; i < Hooks; i++) {
            float u = (i + 0.5f) / Hooks * 2f - 1f, wave = Mathf.Sin(Clock * 9f + i * 1.3f) * 0.16f * (1f - clamp);
            Vector2 root = at + side * (u * width * 0.62f) - up * (length * 0.7f);
            Vector2 tip = root + Vector2.Lerp(mouth * 0.75f + side * (u * 0.5f + wave), side * (u * 1.15f) + mouth * 0.42f, clamp);
            Vector2 knee = (root + tip) * 0.5f + side * (Mathf.Sign(u) * (0.22f + 0.3f * clamp)) + up * (0.28f * clamp);
            for (int k = 0; k < 5; k++) {
                float t = k / 4f;
                hooks[i].SetPosition(k, Vector2.Lerp(Vector2.Lerp(root, knee, t), Vector2.Lerp(knee, tip, t), t));
            }
            hooks[i].startColor = Lit(ProtoGlow.Fade(rim, 0.9f));
            hooks[i].endColor = Color.Lerp(rim, Color.white, 0.4f);
        }
    }

    void OnDestroy() {
        sac?.Release();
        gut?.Release();
    }
}

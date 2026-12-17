using UnityEngine;

// A see-through bell that squeezes with every stroke, a glowing heart, frills and trailing tentacles. Swells and turns hot while charging.
[RequireComponent(typeof(JellyfishBehavior))]
public class JellyfishVisual : CreatureVisual {
    const int Dome = 22, Hem = 12, Tentacles = 7;

    JellyfishBehavior brainwork;
    SoftShape bell, inner;
    SpriteRenderer heart, halo;
    readonly SoftRope[] ropes = new SoftRope[Tentacles];
    readonly Vector2[] outline = new Vector2[Dome + Hem], innerLine = new Vector2[16];
    readonly SpriteRenderer[] spots = new SpriteRenderer[5];
    Vector2 up = Vector2.up;

    protected override void Build() {
        brainwork = GetComponent<JellyfishBehavior>();
        halo = ProtoGlow.Halo("Halo", transform, 5);
        for (int i = 0; i < Tentacles; i++) {
            bool arm = i % 2 == 0;
            ropes[i] = new SoftRope("Tentacle", transform, 12, arm ? Random.Range(3.4f, 4.4f) : Random.Range(4.6f, 6.2f), arm ? 0.34f : 0.16f, 1.5f, 6);
        }
        bell = new SoftShape("Bell", transform, outline.Length, 8);
        inner = new SoftShape("Organs", transform, innerLine.Length, 9);
        heart = ProtoGlow.Halo("Heart", transform, 10);
        for (int i = 0; i < spots.Length; i++) spots[i] = ProtoGlow.Halo("Spot", transform, 11);
    }

    protected override void Draw(float dt) {
        float stroke = brainwork.Stroke01, charge = brainwork.Charge;
        float squeeze = Mathf.Exp(-5f * stroke) - 0.35f * Mathf.Exp(-Mathf.Pow((stroke - 0.8f) / 0.16f, 2f)); // snaps shut, opens slowly
        squeeze *= 1f - charge;
        float swell = 1f + 0.42f * charge * charge + (charge > 0.6f ? Mathf.Sin(Clock * 60f) * 0.03f * charge : 0f);
        float width = 1.75f * (1f - 0.24f * squeeze) * swell, height = 1.65f * (1f + 0.2f * squeeze) * swell;

        // Leans the way it swims
        Vector2 v = Body.linearVelocity;
        if (dt > 0f) up = Vector2.Lerp(up, (Vector2.up * 2.2f + v * 0.3f).normalized, 1f - Mathf.Exp(-3f * dt)).normalized;
        float turn = Vector2.SignedAngle(Vector2.up, up);
        bell.transform.localRotation = inner.transform.localRotation = Quaternion.Euler(0f, 0f, turn);

        for (int i = 0; i < Dome; i++) {
            float a = Mathf.PI * i / (Dome - 1f);
            float x = Mathf.Cos(a), y = Mathf.Max(0f, Mathf.Sin(a)); // sin(pi) is a hair below 0, and its power NaN
            outline[i] = new Vector2(Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), 0.85f) * width, Mathf.Pow(y, 0.9f) * height);
        }
        for (int i = 0; i < Hem; i++) { // scalloped lower edge, right to left was the dome, so come back left to right
            float u = (i + 0.5f) / Hem, x = Mathf.Lerp(-width, width, u);
            float frill = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 5f)) * 0.26f + Mathf.Sin(Clock * 3f + u * 9f) * 0.07f;
            float corner = 1f - Mathf.Pow(Mathf.Abs(u * 2f - 1f), 6f); // tucks in at both ends, where it meets the dome
            outline[Dome + i] = new Vector2(x * (0.93f - 0.16f * squeeze), -0.16f - frill * corner - 0.22f * squeeze);
        }
        Color hot = Color.Lerp(glow, JuiceVfx.Danger, charge);
        bell.Draw(outline, new Vector2(0f, height * 0.4f), Lit(ProtoGlow.Fade(Color.Lerp(hot * 0.75f, hot, charge * 0.6f), 0.5f)), Lit(ProtoGlow.Fade(hot * 0.5f, 0.62f)), Lit(ProtoGlow.Fade(Color.Lerp(hot, Color.white, 0.3f), 0.95f)), 0.2f);

        for (int i = 0; i < innerLine.Length; i++) {
            float a = i * Mathf.PI * 2f / innerLine.Length;
            float r = 0.62f + 0.13f * Mathf.Cos(a * 4f + Clock * 0.6f);
            innerLine[i] = new Vector2(Mathf.Cos(a) * r * width * 0.62f, height * 0.42f + Mathf.Sin(a) * r * height * 0.48f);
        }
        inner.Draw(innerLine, new Vector2(0f, height * 0.42f), Lit(ProtoGlow.Fade(Color.Lerp(hot, Color.white, 0.35f), 0.6f)), Lit(ProtoGlow.Fade(hot * 0.7f, 0.4f)), Lit(ProtoGlow.Fade(hot, 0.55f)), 0.12f);

        float beat = 0.75f + 0.25f * Mathf.Sin(Clock * 2.6f);
        Vector2 centre = up * (height * 0.42f);
        heart.transform.localPosition = centre;
        heart.transform.localScale = Vector3.one * (2.1f * beat + 2f * charge);
        heart.color = JuiceVfx.Hdr(Color.Lerp(hot, Color.white, 0.3f), 1.5f + 2.6f * charge + 2f * Flash);
        halo.transform.localPosition = centre;
        halo.transform.localScale = Vector3.one * (8f + 4f * charge) * beat;
        halo.color = JuiceVfx.Hdr(hot, 0.9f) * new Color(1f, 1f, 1f, 0.22f + 0.35f * charge);
        Vector2 across = new(up.y, -up.x);
        for (int i = 0; i < spots.Length; i++) {
            float a = Mathf.PI * (i + 1f) / (spots.Length + 1f);
            spots[i].transform.localPosition = across * (Mathf.Cos(a) * width * 0.78f) + up * (Mathf.Sin(a) * height * 0.8f);
            spots[i].transform.localScale = Vector3.one * 0.5f;
            spots[i].color = JuiceVfx.Hdr(Color.Lerp(hot, Color.white, 0.5f), 1.2f + 1.2f * Mathf.Max(0f, Mathf.Sin(Clock * 2f - i * 0.9f)));
        }

        Vector2 origin = transform.position;
        for (int i = 0; i < Tentacles; i++) {
            float u = (i + 0.5f) / Tentacles * 2f - 1f;
            Vector2 root = origin + across * (u * width * 0.72f) - up * 0.12f;
            ropes[i].Update(root, (-up + across * (u * 0.35f)).normalized, 11f, 24f, Clock + i * 1.7f, dt, 1f - 0.18f * charge);
            bool arm = i % 2 == 0;
            ropes[i].Line.startColor = Lit(ProtoGlow.Fade(Color.Lerp(hot, Color.white, 0.15f), arm ? 0.8f : 0.6f));
            ropes[i].Line.endColor = ProtoGlow.Fade(hot, arm ? 0.1f : 0.35f);
        }
    }

    void OnDestroy() {
        bell?.Release();
        inner?.Release();
    }
}

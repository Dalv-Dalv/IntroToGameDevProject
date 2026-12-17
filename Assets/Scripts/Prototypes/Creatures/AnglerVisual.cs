using UnityEngine;

// The angler: only its lure shows while it lurks. Revealed, it's all jaws. Drawn facing right, then turned and mirrored.
// The lure is a Light orb that isn't quite right: a little dimmer, it sways on a stalk, and it never pulses the way real ones do.
[RequireComponent(typeof(AnglerBehavior))]
public class AnglerVisual : CreatureVisual {
    static readonly Vector2 Hinge = new(-0.1f, -0.25f);
    static readonly Color Skin = new(0.07f, 0.11f, 0.17f), Gum = new(0.5f, 0.1f, 0.13f);

    // Upper body, tail to snout, then back along the teeth. y > 0 is the back
    static readonly Vector2[] Upper = {
        new(-4.3f, 1.25f), new(-3.5f, 0.35f), new(-2.6f, 0.75f), new(-1.9f, 1.5f), new(-1.2f, 2.3f), new(-0.7f, 1.75f), new(0f, 1.95f), new(0.8f, 1.8f), new(1.6f, 1.35f), new(2.3f, 0.7f), new(2.65f, 0.15f),
        new(2.45f, -0.55f), new(2.2f, 0f), new(1.95f, -0.75f), new(1.65f, -0.02f), new(1.35f, -0.65f), new(1.05f, -0.05f), new(0.75f, -0.5f), new(0.45f, -0.1f), new(-0.1f, -0.25f),
        new(-0.9f, -1.15f), new(-1.8f, -0.85f), new(-2.7f, -0.3f), new(-3.5f, -0.05f), new(-4.4f, -0.95f), new(-3.95f, 0.15f),
    };
    static readonly Vector2[] Jaw = {
        new(-0.5f, 0.15f), new(0.4f, 0.1f), new(0.7f, 0.65f), new(0.95f, 0.05f), new(1.3f, 0.8f), new(1.55f, 0.05f), new(1.95f, 0.95f), new(2.2f, 0.1f), new(2.55f, 1f), new(2.75f, 0.1f),
        new(2.5f, -0.5f), new(1.6f, -0.95f), new(0.5f, -1f), new(-0.5f, -0.6f),
    };

    AnglerBehavior fish;
    Transform pose;
    SoftShape upper, jaw, throat;
    SpriteRenderer lure, lureCore, eye, eyeGlow, maw;
    LineRenderer stalk;
    Vector2 bait;
    readonly Vector2[] upperLine = new Vector2[Upper.Length], throatLine = new Vector2[10];
    float shown, open = 0.2f, mirror = 1f;

    protected override void Build() {
        fish = GetComponent<AnglerBehavior>();
        pose = new GameObject("Pose") { layer = gameObject.layer }.transform;
        pose.SetParent(transform, false);
        throat = new SoftShape("Throat", pose, throatLine.Length, 6);
        maw = ProtoGlow.Halo("Maw", pose, 7);
        jaw = new SoftShape("Jaw", pose, Jaw.Length, 8, SoftShape.Cut(Jaw));
        jaw.transform.localPosition = Hinge;
        upper = new SoftShape("Upper", pose, Upper.Length, 9, SoftShape.Cut(Upper));
        eyeGlow = ProtoGlow.Halo("EyeGlow", pose, 10);
        eye = ProtoGlow.Halo("Eye", pose, 11);
        stalk = ProtoGlow.Line("Stalk", transform, 10, 0.15f, 1f, 9);
        lure = ProtoGlow.Halo("Lure", transform, 12);
        lureCore = ProtoGlow.Sprite("LureCore", transform, JuiceSprites.Get(JuiceSprites.Shape.Orb), 13);
    }

    protected override void Draw(float dt) {
        var state = fish.State;
        bool awake = state == AnglerBehavior.Phase.RearUp || state == AnglerBehavior.Phase.Lunge || state == AnglerBehavior.Phase.Spent;
        float target = awake ? 1f : state == AnglerBehavior.Phase.Slip ? 0.4f : 0f;
        if (Flash > 0.5f) target = 1f; // a hit gives it away
        shown = Mathf.MoveTowards(shown, target, dt / (target > shown ? 0.18f : 1.1f));
        float gape = state switch {
            AnglerBehavior.Phase.RearUp => Mathf.Lerp(0.2f, 1f, fish.Progress),
            AnglerBehavior.Phase.Lunge => Mathf.Lerp(1.15f, 0.5f, fish.Progress),
            AnglerBehavior.Phase.Spent => 0.35f + 0.12f * Mathf.Sin(Clock * 7f), // panting
            _ => 0.12f,
        };
        open = Mathf.Lerp(open, gape, 1f - Mathf.Exp(-20f * dt));

        Vector2 f = fish.Facing;
        mirror = Mathf.MoveTowards(mirror, f.x < 0f ? -1f : 1f, dt * 8f);
        float side = mirror >= 0f ? 1f : -1f;
        float shiver = state == AnglerBehavior.Phase.RearUp ? Mathf.Sin(Clock * 70f) * 0.07f * fish.Progress : 0f;
        pose.localPosition = new Vector3(shiver, 0f, 0f);
        pose.localRotation = Quaternion.Euler(0f, 0f, side > 0f ? Mathf.Atan2(f.y, f.x) * Mathf.Rad2Deg : Mathf.Atan2(-f.y, -f.x) * Mathf.Rad2Deg);
        pose.localScale = new Vector3(side * Mathf.Max(0.25f, Mathf.Abs(mirror)), 1f, 1f);

        // The tail sweeps harder the faster it swims
        float swim = Mathf.Clamp01(Body.linearVelocity.magnitude / 12f);
        for (int i = 0; i < Upper.Length; i++) {
            Vector2 p = Upper[i];
            float back = Mathf.Clamp01((-p.x - 0.6f) / 3.8f);
            p.y += Mathf.Sin(Clock * (3f + 14f * swim) + p.x * 0.9f) * back * back * (0.45f + 0.6f * swim);
            upperLine[i] = Rotate(p - Hinge, open * 17f) + Hinge;
        }
        bool visible = shown > 0.01f;
        upper.Visible = jaw.Visible = throat.Visible = visible;
        Color hot = Color.Lerp(glow, JuiceVfx.Danger, state == AnglerBehavior.Phase.RearUp ? fish.Progress : state == AnglerBehavior.Phase.Lunge ? 1f : 0.15f);
        if (visible) {
            Color skin = ProtoGlow.Fade(Skin, shown), rim = ProtoGlow.Fade(hot, shown), core = ProtoGlow.Fade(Color.Lerp(Skin, hot, 0.3f), shown);
            upper.Draw(upperLine, new Vector2(-0.4f, 0.7f), Lit(core), Lit(skin), Lit(rim), 0.15f);
            jaw.transform.localRotation = Quaternion.Euler(0f, 0f, -open * 38f);
            jaw.Draw(Jaw, new Vector2(0.9f, -0.4f), Lit(core), Lit(skin), Lit(rim), 0.13f);
            for (int i = 0; i < throatLine.Length; i++) {
                float u = i / (throatLine.Length - 1f), a = Mathf.Lerp(17f, -38f, u) * open;
                throatLine[i] = i == 0 || i == throatLine.Length - 1 ? Hinge : Hinge + Dir(a) * 1.9f;
            }
            throat.Draw(throatLine, Hinge + new Vector2(0.9f, 0f), ProtoGlow.Fade(Gum * 1.6f, shown * Mathf.Clamp01(open * 1.5f)), ProtoGlow.Fade(Gum, shown * Mathf.Clamp01(open * 1.5f)), ProtoGlow.Fade(Gum, 0f), 0.1f);
        }
        maw.transform.localPosition = Hinge + Dir(-10f * open) * 1f;
        maw.transform.localScale = new Vector3(3.2f, 2.4f, 1f) * open;
        maw.color = JuiceVfx.Hdr(JuiceVfx.Danger, 1.8f) * new Color(1f, 1f, 1f, 0.5f * shown * Mathf.Clamp01(open - 0.15f));
        Vector2 eyeAt = Rotate(new Vector2(1.05f, 1.05f) - Hinge, open * 17f) + Hinge;
        eye.transform.localPosition = eyeGlow.transform.localPosition = eyeAt;
        eye.transform.localScale = new Vector3(0.85f, state == AnglerBehavior.Phase.Spent ? 0.3f : 0.6f, 1f);
        eye.color = JuiceVfx.Hdr(Color.Lerp(hot, Color.white, 0.45f), 3.4f) * new Color(1f, 1f, 1f, shown);
        eyeGlow.transform.localScale = Vector3.one * 2.6f;
        eyeGlow.color = JuiceVfx.Hdr(hot, 1.4f) * new Color(1f, 1f, 1f, 0.6f * shown);

        // The lure hangs in front of the mouth, on a stalk from the forehead
        Vector2 at = transform.position, up = pose.TransformDirection(Vector3.up);
        float s = transform.lossyScale.x;
        Vector2 brow = pose.TransformPoint(new Vector3(0.6f, 1.75f, 0f)), want = at + (f * (3.4f + 0.4f * Mathf.Sin(Clock * 1.1f)) + up * (2.1f + 0.35f * Mathf.Sin(Clock * 1.7f))) * s;
        if (bait == Vector2.zero) bait = want;
        bait = Vector2.Lerp(bait, want, 1f - Mathf.Exp(-9f * dt)); // swings behind a little, never far
        bait = want + Vector2.ClampMagnitude(bait - want, 1.1f * s);
        Vector2 bend = brow + (Vector2)up * (1.7f * s) + (bait - brow) * 0.25f;
        for (int i = 0; i < stalk.positionCount; i++) {
            float u = i / (stalk.positionCount - 1f);
            stalk.SetPosition(i, Vector2.Lerp(Vector2.Lerp(brow, bend, u), Vector2.Lerp(bend, bait, u), u));
        }
        stalk.startColor = ProtoGlow.Fade(hot, 0.7f * shown);
        stalk.endColor = ProtoGlow.Fade(JuiceVfx.Amber, 0.06f + 0.6f * shown);
        Vector2 tip = bait;
        lure.transform.position = lureCore.transform.position = tip;
        float steady = 0.86f + 0.05f * Mathf.Sin(Clock * 5.3f) + 0.04f * Mathf.Sin(Clock * 8.9f);
        Color gold = Color.Lerp(JuiceVfx.Amber, JuiceVfx.Danger, state == AnglerBehavior.Phase.RearUp ? fish.Progress * 0.8f : 0f);
        lure.transform.localScale = Vector3.one * (3.1f + 1.4f * shown);
        lure.color = JuiceVfx.Hdr(gold, 1.35f * steady) * new Color(1f, 1f, 1f, 0.62f);
        lureCore.transform.localScale = Vector3.one * 0.95f;
        lureCore.color = JuiceVfx.Hdr(Color.Lerp(gold, Color.white, 0.25f), 1.5f * steady);
    }

    static Vector2 Rotate(Vector2 v, float degrees) {
        float c = Mathf.Cos(degrees * Mathf.Deg2Rad), s = Mathf.Sin(degrees * Mathf.Deg2Rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }

    void OnDestroy() {
        upper?.Release();
        jaw?.Release();
        throat?.Release();
    }
}

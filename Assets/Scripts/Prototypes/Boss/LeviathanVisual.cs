using System.Collections.Generic;
using UnityEngine;

// Draws the Leviathan: one long tapering body along the links, a rippling fin on its back, glowing nodes, and a horned head whose jaws
// open over the core. Also the charge lane. It swims behind the cave rocks, and comes to the front for a charge.
[RequireComponent(typeof(Leviathan))]
public class LeviathanVisual : MonoBehaviour {
    const int Spine = 56, BehindRocks = -19, InFront = 5; // it uses 8 orders from here up; plants are -11, rocks -10
    static readonly Color Skin = new(0.08f, 0.1f, 0.2f), Calm = new(0.25f, 0.75f, 1f);

    static readonly Vector2 Hinge = new(-1.1f, -0.35f);
    static readonly Vector2[] Skull = {
        new(-3.2f, 0.4f), new(-4.6f, 2.7f), new(-2.3f, 1.9f), new(-2.9f, 3.6f), new(-0.8f, 2.35f), new(0.6f, 2.3f), new(2f, 1.8f), new(3.4f, 1f), new(4.5f, 0.1f),
        new(4.2f, -0.75f), new(3.75f, 0f), new(3.3f, -0.9f), new(2.8f, -0.02f), new(2.3f, -0.8f), new(1.8f, -0.05f), new(1.3f, -0.7f), new(0.8f, -0.15f), new(-1.1f, -0.35f), new(-2.4f, -1.5f), new(-3.4f, -1.2f),
    };
    static readonly Vector2[] Jaw = {
        new(-0.9f, 0.1f), new(1f, 0f), new(1.45f, 0.75f), new(1.9f, 0f), new(2.4f, 0.9f), new(2.9f, 0.02f), new(3.4f, 1f), new(3.9f, 0.05f), new(4.6f, 1.1f), new(5f, 0.05f),
        new(4.3f, -0.8f), new(2.6f, -1.4f), new(0.6f, -1.5f), new(-0.9f, -0.9f),
    };

    class NodeLook { public LeviathanPart part; public SpriteRenderer halo, orb, core; public float index, dead; }

    Leviathan boss;
    SoftShape body, fin, skull, jaw;
    Transform headPose;
    SpriteRenderer eye, eyeGlow, coreGlow, coreOrb, maw;
    LineRenderer laneLeft, laneRight, laneCore;
    readonly List<NodeLook> nodes = new();
    readonly Vector2[] bodyLine = new Vector2[Spine * 2], finLine = new Vector2[Spine * 2], spine = new Vector2[Spine];
    float open = 0.1f, rage, mirror = 1f;
    Color rim = Calm;

    void Start() {
        boss = GetComponent<Leviathan>();
        fin = new SoftShape("Fin", null, Spine * 2, BehindRocks, Strip());
        body = new SoftShape("Body", null, Spine * 2, BehindRocks, Strip());
        headPose = new GameObject("HeadPose").transform;
        jaw = new SoftShape("Jaw", headPose, Jaw.Length, BehindRocks, SoftShape.Cut(Jaw));
        jaw.transform.localPosition = Hinge;
        skull = new SoftShape("Skull", headPose, Skull.Length, BehindRocks, SoftShape.Cut(Skull));
        maw = ProtoGlow.Halo("Maw", headPose, BehindRocks);
        coreGlow = ProtoGlow.Halo("CoreGlow", headPose, BehindRocks);
        coreOrb = ProtoGlow.Sprite("Core", headPose, JuiceSprites.Get(JuiceSprites.Shape.Orb), BehindRocks);
        eyeGlow = ProtoGlow.Halo("EyeGlow", headPose, BehindRocks);
        eye = ProtoGlow.Halo("Eye", headPose, BehindRocks);
        for (int i = 0; i < boss.Parts.Length; i++) {
            var p = boss.Parts[i];
            if (p.kind != LeviathanPart.Kind.Node) continue;
            nodes.Add(new NodeLook { part = p, index = i, halo = ProtoGlow.Halo("NodeHalo", null, BehindRocks), core = ProtoGlow.Halo("NodeCore", null, BehindRocks), orb = ProtoGlow.Sprite("Node", null, JuiceSprites.Get(JuiceSprites.Shape.Orb), BehindRocks) });
        }
        laneLeft = ProtoGlow.Line("Lane", transform, 2, 0.35f, 2.4f, 4);
        laneRight = ProtoGlow.Line("Lane", transform, 2, 0.35f, 2.4f, 4);
        laneCore = ProtoGlow.Line("LaneCore", transform, 2, 8f, 0.6f, 4);
    }

    // Quads across the strip: point i on one side, its partner on the other
    static List<int> Strip() {
        var t = new List<int>();
        int n = Spine * 2;
        for (int i = 0; i < Spine - 1; i++) {
            int a = i, b = i + 1, c = n - 2 - i, d = n - 1 - i;
            t.Add(a); t.Add(b); t.Add(c);
            t.Add(a); t.Add(c); t.Add(d);
        }
        return t;
    }

    void LateUpdate() {
        if (boss == null || boss.Parts == null) return;
        float dt = Time.deltaTime, t = Time.time;
        bool dying = boss.Stage == Leviathan.Phase.Dying;
        var act = boss.Action;
        bool front = act is Leviathan.Move.Aim or Leviathan.Move.Charge or Leviathan.Move.Recover or Leviathan.Move.Stunned || dying;
        SetOrder(front ? InFront : BehindRocks);

        rage = Mathf.MoveTowards(rage, boss.Stage == Leviathan.Phase.Hunt ? 0f : act is Leviathan.Move.Aim or Leviathan.Move.Charge ? 1f : 0.4f, dt * 3f);
        rim = Color.Lerp(boss.Stage == Leviathan.Phase.Exposed ? JuiceVfx.Violet : Calm, JuiceVfx.Danger, rage * 0.85f);
        if (dying) rim = Color.Lerp(Color.white, JuiceVfx.Violet, 0.5f + 0.5f * Mathf.Sin(t * 30f));

        DrawBody(t, dying);
        DrawHead(dt, t, act, dying);
        foreach (var n in nodes) DrawNode(n, dt, t, front);
        DrawLane(act, t);
    }

    void DrawBody(float t, bool dying) {
        float length = (boss.Parts.Length - 1) * boss.Spacing * (1f - boss.Dead01) + (dying && boss.Dead01 > 0f ? 0f : 3.5f * (1f - boss.Dead01));
        body.Visible = fin.Visible = length > 1f;
        if (length <= 1f) return;
        for (int i = 0; i < Spine; i++) spine[i] = SmoothPoint(0.3f + length * i / (Spine - 1f));
        float flash = boss.Head != null ? boss.Head.Flash : 0f;
        for (int i = 0; i < Spine; i++) {
            Vector2 d = (spine[Mathf.Max(0, i - 1)] - spine[Mathf.Min(Spine - 1, i + 1)]).normalized, side = new(-d.y, d.x);
            float u = i / (Spine - 1f);
            float neck = Mathf.Lerp(0.5f, 1f, Mathf.SmoothStep(0f, 1f, u * 8f)), w = 2.25f * neck * Mathf.Pow(1f - u, 0.62f) + 0.08f;
            w *= 1f + 0.045f * Mathf.Sin(u * 95f); // scales catch the rim
            bodyLine[i] = spine[i] + side * w;
            bodyLine[Spine * 2 - 1 - i] = spine[i] - side * w;
            float ripple = Mathf.Sin(u * 30f - t * 7f) * 0.5f + Mathf.Abs(Mathf.Sin(u * 52f)) * 0.8f;
            float f = w + (1.1f + ripple) * Mathf.Clamp01(u * 9f) * Mathf.Clamp01((1.02f - u) * 6f);
            finLine[i] = spine[i] + side * f;
            finLine[Spine * 2 - 1 - i] = spine[i] - side * (w + (0.5f + 0.4f * ripple) * Mathf.Clamp01(u * 9f) * Mathf.Clamp01((1.02f - u) * 6f));
        }
        Color finColor = ProtoGlow.Fade(rim * 0.55f, 0.4f);
        fin.Draw(finLine, spine[0], finColor, finColor, ProtoGlow.Fade(rim, 0.6f), 0.12f);
        Color skin = Color.Lerp(Skin, Color.white, flash * 0.5f);
        body.Draw(bodyLine, spine[0], Color.Lerp(skin, rim, 0.25f) + Color.black, skin, Color.Lerp(rim, Color.white, flash), 0.22f);
    }

    // The links follow a path of short straight steps; averaging hides them
    Vector2 SmoothPoint(float d) => (boss.DrawnPointAt(Mathf.Max(0f, d - 0.8f)) + boss.DrawnPointAt(d) * 2f + boss.DrawnPointAt(d + 0.8f)) * 0.25f;

    void DrawHead(float dt, float t, Leviathan.Move act, bool dying) {
        bool visible = boss.Head != null && boss.Dead01 < 1f;
        headPose.gameObject.SetActive(visible);
        if (!visible) return;
        float gape = boss.CoreOpen ? 1f + 0.06f * Mathf.Sin(t * 5f) : act == Leviathan.Move.Aim ? 0.25f + 0.55f * boss.ActionProgress : act == Leviathan.Move.Charge ? 0.8f : boss.Head.Launcher != null && boss.Head.Launcher.IsWindingUp ? 0.7f : 0.14f + 0.06f * Mathf.Sin(t * 1.7f);
        if (dying) gape = 1.2f;
        open = Mathf.Lerp(open, gape, 1f - Mathf.Exp(-12f * dt));

        float a = boss.Heading * Mathf.Deg2Rad;
        Vector2 f = new(Mathf.Cos(a), Mathf.Sin(a));
        mirror = Mathf.MoveTowards(mirror, f.x < 0f ? -1f : 1f, dt * 6f);
        float side = mirror >= 0f ? 1f : -1f, shiver = act == Leviathan.Move.Aim || dying ? Mathf.Sin(t * 64f) * 0.12f : 0f;
        headPose.position = (Vector3)boss.DrawnPointAt(0f) + new Vector3(shiver, 0f, 0f);
        headPose.rotation = Quaternion.Euler(0f, 0f, side > 0f ? boss.Heading : Mathf.Atan2(-f.y, -f.x) * Mathf.Rad2Deg);
        headPose.localScale = new Vector3(side * Mathf.Max(0.3f, Mathf.Abs(mirror)), 1f, 1f);

        float flash = boss.Head.Flash;
        Color skin = Color.Lerp(Skin, Color.white, flash * 0.6f), edge = Color.Lerp(rim, Color.white, flash);
        skull.transform.localRotation = Quaternion.Euler(0f, 0f, open * 14f);
        skull.Draw(Skull, new Vector2(0f, 0.8f), Color.Lerp(skin, rim, 0.3f) + Color.black, skin, edge, 0.2f);
        jaw.transform.localRotation = Quaternion.Euler(0f, 0f, -open * 34f);
        jaw.Draw(Jaw, new Vector2(1.6f, -0.6f), Color.Lerp(skin, rim, 0.25f) + Color.black, skin, edge, 0.18f);

        Vector2 eyeAt = new(1.3f, 1.35f + open * 0.4f);
        eye.transform.localPosition = eyeGlow.transform.localPosition = eyeAt;
        eye.transform.localScale = new Vector3(1.3f, act == Leviathan.Move.Stunned ? 0.35f : 0.8f, 1f);
        eye.color = JuiceVfx.Hdr(Color.Lerp(rim, Color.white, 0.5f), 4f);
        eyeGlow.transform.localScale = Vector3.one * 4.2f;
        eyeGlow.color = JuiceVfx.Hdr(rim, 1.5f) * new Color(1f, 1f, 1f, 0.6f);

        // The core sits in the throat: dark behind closed jaws, blinding when open
        float shine = boss.CoreOpen ? 1f : 0.12f;
        Vector2 at = new(0.9f, -0.5f - 0.25f * open);
        float beat = 0.85f + 0.15f * Mathf.Sin(t * 9f);
        coreGlow.transform.localPosition = coreOrb.transform.localPosition = at;
        coreGlow.transform.localScale = Vector3.one * (Mathf.Lerp(2f, 8.5f, shine) * beat);
        coreGlow.color = JuiceVfx.Hdr(JuiceVfx.Jelly, 0.8f + 1.6f * shine + 2f * flash) * new Color(1f, 1f, 1f, 0.2f + 0.6f * shine);
        coreOrb.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 2.5f, shine);
        coreOrb.color = JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Jelly, Color.white, 0.35f + 0.4f * flash), 0.8f + 1.8f * shine * beat);
        maw.transform.localPosition = new Vector3(2.4f, -0.6f, 0f);
        maw.transform.localScale = new Vector3(6f, 3.5f, 1f) * open;
        maw.color = JuiceVfx.Hdr(JuiceVfx.Danger, 1.6f) * new Color(1f, 1f, 1f, boss.CoreOpen ? 0f : 0.55f * Mathf.Clamp01(open - 0.2f));
    }

    void DrawNode(NodeLook n, float dt, float t, bool front) {
        bool exists = n.part != null && 1f - n.index / boss.Parts.Length > boss.Dead01;
        n.halo.enabled = n.orb.enabled = n.core.enabled = exists;
        if (!exists) return;
        bool alive = n.part.Alive;
        n.dead = Mathf.MoveTowards(n.dead, alive ? 0f : 1f, dt * 2f);
        Vector2 at = SmoothPoint(n.index * boss.Spacing);
        n.halo.transform.position = n.orb.transform.position = n.core.transform.position = at;
        float charge = n.part.Launcher.IsWindingUp ? 1f : 0f, hurt = 1f - n.part.Health.Health / n.part.Health.MaxHealth;
        Color c = Color.Lerp(JuiceVfx.Jelly, JuiceVfx.Danger, charge);
        // Swells before it fires; beats faster the more it has taken
        float beat = 1f + (0.07f + 0.1f * hurt) * Mathf.Sin(t * (3f + 9f * hurt) + n.index) + 0.4f * charge;
        n.orb.transform.localScale = Vector3.one * (2.5f * beat * (1f - 0.5f * n.dead));
        n.orb.color = alive ? JuiceVfx.Hdr(Color.Lerp(c, Color.white, 0.2f + 0.6f * n.part.Flash), 1.5f + charge) : new Color(0.12f, 0.1f, 0.16f);
        n.core.transform.localScale = Vector3.one * (1.5f * beat);
        n.core.color = JuiceVfx.Hdr(Color.Lerp(c, Color.white, 0.5f), 2.2f + 2f * n.part.Flash) * new Color(1f, 1f, 1f, 1f - n.dead);
        n.halo.transform.localScale = Vector3.one * (6.5f * beat);
        n.halo.color = JuiceVfx.Hdr(c, 1.2f) * new Color(1f, 1f, 1f, 0.45f * (1f - n.dead));
        if (!alive && dt > 0f && Random.value < dt * 5f) JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, at, Vector2.up, 60f, 1, 4f, new Color(0.75f, 0.95f, 1f), Random.Range(0.3f, 0.8f), 1.6f); // bleeds air
    }

    void DrawLane(Leviathan.Move act, float t) {
        bool show = act == Leviathan.Move.Aim;
        laneLeft.enabled = laneRight.enabled = laneCore.enabled = show;
        if (!show) return;
        float k = boss.ActionProgress, half = Mathf.Lerp(6f, 3.4f, k); // closes in to its real width
        Vector2 a = boss.LaneFrom + boss.LaneDirection * 4f, b = boss.LaneFrom + boss.LaneDirection * 70f, side = new(-boss.LaneDirection.y, boss.LaneDirection.x);
        bool locked = k > 0.72f;
        float blink = locked ? 0.65f + 0.35f * Mathf.Sin(t * 45f) : 0.7f;
        laneLeft.SetPosition(0, a + side * half); laneLeft.SetPosition(1, b + side * half);
        laneRight.SetPosition(0, a - side * half); laneRight.SetPosition(1, b - side * half);
        laneCore.SetPosition(0, a); laneCore.SetPosition(1, b);
        laneCore.widthMultiplier = half * 2f;
        Color c = JuiceVfx.Danger;
        laneLeft.startColor = laneRight.startColor = ProtoGlow.Fade(c, (0.25f + 0.7f * k) * blink);
        laneLeft.endColor = laneRight.endColor = ProtoGlow.Fade(c, 0.1f * k);
        laneCore.startColor = ProtoGlow.Fade(c, 0.28f * k * blink);
        laneCore.endColor = ProtoGlow.Fade(c, 0.02f);
    }

    int order = int.MinValue;

    void SetOrder(int lowest) {
        if (order == lowest) return;
        order = lowest;
        fin.SortingOrder = lowest;
        body.SortingOrder = lowest + 1;
        foreach (var n in nodes) {
            n.halo.sortingOrder = lowest + 2;
            n.orb.sortingOrder = lowest + 3;
            n.core.sortingOrder = lowest + 4;
        }
        jaw.SortingOrder = lowest + 2;
        coreGlow.sortingOrder = maw.sortingOrder = lowest + 3;
        coreOrb.sortingOrder = lowest + 4;
        skull.SortingOrder = lowest + 5;
        eyeGlow.sortingOrder = lowest + 6;
        eye.sortingOrder = lowest + 7;
    }

    void OnDestroy() {
        foreach (var s in new[] { body, fin, skull, jaw }) {
            if (s == null) continue;
            s.Release();
            if (s.gameObject != null) Destroy(s.gameObject);
        }
        if (headPose != null) Destroy(headPose.gameObject);
        foreach (var n in nodes) foreach (var s in new[] { n.halo, n.orb, n.core }) if (s != null) Destroy(s.gameObject);
    }
}

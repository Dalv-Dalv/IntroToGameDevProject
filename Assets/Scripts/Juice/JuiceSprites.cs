using System;
using UnityEngine;
using Object = UnityEngine.Object;

// Small sprites drawn in code (distance fields, so every edge is smooth): station terminals and hologram icons, diver
// parts, turret parts and the Light orb. They share one 1024x512 atlas, built when JuiceRoot starts and kept for the session.
// Parts that get tinted are light grey with dark outlines, so a player colour multiplies cleanly. Icons are plain white.
// One cell is 128 px and 1 unit wide at scale 1.
public static class JuiceSprites {
    public enum Shape {
        Terminal, TerminalScreen, TerminalGlow, TurretMount,
        TurretBarrel, Helm, Shield, Aim, Disc, Track,
        TurretHead, Helmet, Visor, Eye, Body, Arm, Boot, Tank, Orb, Sparkle, Beam, Nozzle,
    }

    const int Cell = 128, Columns = 8, Rows = 4;
    static Texture2D atlas;
    static Sprite[] sprites;

    static readonly Color Ink = new(0.03f, 0.05f, 0.09f, 1f); // outlines

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Release();

    public static Sprite Get(Shape shape) {
        if (atlas == null || sprites == null || sprites[(int)shape] == null) Build();
        return sprites[(int)shape];
    }

    // DontSave objects outlive Play Mode, so JuiceCoordinator calls this when it goes away
    public static void Release() {
        if (sprites != null) foreach (var s in sprites) Destroy(s);
        Destroy(atlas);
        sprites = null;
        atlas = null;
    }

    static void Destroy(Object o) {
        if (o == null) return;
        if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
    }

    // ------------------------------------------------------------------------------------------------
    // Atlas
    // ------------------------------------------------------------------------------------------------

    static Color32[] pixels;

    static void Build() {
        Release();
        pixels = new Color32[Columns * Cell * Rows * Cell];
        sprites = new Sprite[Enum.GetValues(typeof(Shape)).Length];
        // 4 mip levels: the empty border around every shape is wide enough for those
        atlas = new Texture2D(Columns * Cell, Rows * Cell, TextureFormat.RGBA32, 4, false) {
            name = "JuiceSprites", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, mipMapBias = -0.5f, hideFlags = HideFlags.DontSave,
        };

        Draw(Shape.Terminal, 0, 0, 2, 1, Terminal);
        Draw(Shape.TerminalScreen, 2, 0, 2, 1, TerminalScreen);
        Draw(Shape.TerminalGlow, 4, 0, 2, 1, TerminalGlow);
        Draw(Shape.TurretMount, 6, 0, 2, 1, TurretMount);
        Draw(Shape.TurretBarrel, 0, 1, 3, 1, TurretBarrel);
        Draw(Shape.Helm, 3, 1, 1, 1, Helm);
        Draw(Shape.Shield, 4, 1, 1, 1, Shield);
        Draw(Shape.Aim, 5, 1, 1, 1, Aim);
        Draw(Shape.Disc, 6, 1, 1, 1, (x, y) => White(Mathf.SmoothStep(1f, 0f, (Len(x, y) - 0.72f) / 0.2f)));
        Draw(Shape.Track, 7, 1, 1, 1, (x, y) => White(Cover(Mathf.Abs(Len(x, y) - 0.88f) - 0.035f)));
        Draw(Shape.TurretHead, 0, 2, 2, 2, TurretHead);
        Draw(Shape.Helmet, 2, 2, 1, 1, Helmet);
        Draw(Shape.Visor, 3, 2, 1, 1, Visor);
        Draw(Shape.Eye, 4, 2, 1, 1, (x, y) => White(Cover(RoundBox(x, y, 0.42f, 0.8f, 0.42f))));
        Draw(Shape.Body, 5, 2, 1, 1, Body);
        Draw(Shape.Arm, 6, 2, 1, 1, Arm, 0.5f, 0.86f); // hangs from the shoulder
        Draw(Shape.Boot, 7, 2, 1, 1, Boot);
        Draw(Shape.Tank, 2, 3, 1, 1, Tank);
        Draw(Shape.Orb, 3, 3, 1, 1, Orb);
        Draw(Shape.Sparkle, 4, 3, 1, 1, Sparkle);
        Draw(Shape.Beam, 5, 3, 1, 1, Beam, 0.5f, 0f); // grows up from the terminal
        Draw(Shape.Nozzle, 6, 3, 1, 1, Nozzle);

        atlas.SetPixels32(pixels);
        atlas.Apply(true, true);
        pixels = null;
    }

    // x runs over -w..w and y over -h..h, in half cells
    static void Draw(Shape shape, int cx, int cy, int w, int h, Func<float, float, Color> paint, float pivotX = 0.5f, float pivotY = 0.5f) {
        int pw = w * Cell, ph = h * Cell, x0 = cx * Cell, y0 = cy * Cell;
        var target = pixels;
        // The shapes are plain maths, so the rows can run on every core (about 0.7 s on one)
        System.Threading.Tasks.Parallel.For(0, ph, j => {
            float y = ((j + 0.5f) / ph * 2f - 1f) * h;
            int row = (y0 + j) * Columns * Cell + x0;
            for (int i = 0; i < pw; i++) target[row + i] = paint(((i + 0.5f) / pw * 2f - 1f) * w, y);
        });
        var s = Sprite.Create(atlas, new Rect(x0, y0, pw, ph), new Vector2(pivotX, pivotY), Cell, 0, SpriteMeshType.FullRect);
        s.name = "Juice" + shape;
        s.hideFlags = HideFlags.DontSave;
        sprites[(int)shape] = s;
    }

    // ------------------------------------------------------------------------------------------------
    // Distance fields (half-cell units, negative inside)
    // ------------------------------------------------------------------------------------------------

    static float Len(float x, float y) => Mathf.Sqrt(x * x + y * y);
    static float Cover(float d) => Mathf.Clamp01(0.5f - d * (Cell / 2f));
    static Color White(float a) => new(1f, 1f, 1f, Mathf.Clamp01(a));
    static Color Grey(float v) => new(v, v, v, 1f);

    static float RoundBox(float x, float y, float hx, float hy, float r) {
        float qx = Mathf.Abs(x) - hx + r, qy = Mathf.Abs(y) - hy + r;
        return Len(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
    }

    static float Segment(float x, float y, float ax, float ay, float bx, float by, float r) {
        float dx = bx - ax, dy = by - ay, px = x - ax, py = y - ay;
        float t = Mathf.Clamp01((px * dx + py * dy) / (dx * dx + dy * dy));
        return Len(px - dx * t, py - dy * t) - r;
    }

    // Sides lean: half width `bottom` at y = -hy, `top` at y = hy
    static float Trapezoid(float x, float y, float bottom, float top, float hy) {
        float half = Mathf.Lerp(bottom, top, (y + hy) / (2f * hy));
        return Mathf.Max(Mathf.Abs(x) - half, Mathf.Abs(y) - hy);
    }

    static float Polygon(float x, float y, Vector2[] v) {
        float best = float.MaxValue;
        bool inside = false;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i++) {
            best = Mathf.Min(best, Segment(x, y, v[j].x, v[j].y, v[i].x, v[i].y, 0f));
            if (v[i].y > y != v[j].y > y && x < (v[j].x - v[i].x) * (y - v[i].y) / (v[j].y - v[i].y) + v[i].x) inside = !inside;
        }
        return inside ? -best : best;
    }

    // Paints `c` over `dst` (straight alpha)
    static Color Over(Color dst, Color c, float a) {
        a = Mathf.Clamp01(a) * c.a;
        float alpha = a + dst.a * (1f - a);
        if (alpha < 1e-4f) return dst;
        Color o = Color.Lerp(dst, c, a / alpha);
        o.a = alpha;
        return o;
    }

    static Color Empty(Color rgb) => new(rgb.r, rgb.g, rgb.b, 0f);

    // Outlined solid part with light from the upper left
    static Color Solid(Color dst, float d, float outline, float shade) => Over(Over(dst, Ink, Cover(d)), Grey(shade), Cover(d + outline));

    // ------------------------------------------------------------------------------------------------
    // Stations
    // ------------------------------------------------------------------------------------------------

    const float Floor = -0.86f;

    static float TerminalShape(float x, float y) {
        float desk = RoundBox(x, y - 0.12f, 1.66f, 0.40f, 0.16f);
        float foot = Trapezoid(x, y - Floor - 0.34f, 1.18f, 0.86f, 0.34f);
        return Mathf.Min(desk, foot);
    }

    static Color Terminal(float x, float y) {
        Color c = Empty(Ink);
        float foot = Trapezoid(x, y - Floor - 0.34f, 1.18f, 0.86f, 0.34f), desk = RoundBox(x, y - 0.12f, 1.66f, 0.40f, 0.16f);
        var steel = new Color(0.60f, 0.70f, 0.80f);
        c = Over(c, Ink, Cover(foot));
        c = Over(c, steel * 0.55f + new Color(0f, 0f, 0f, 1f), Cover(foot + 0.07f));
        for (int i = -1; i <= 1; i++) c = Over(c, Ink, 0.6f * Cover(RoundBox(x - i * 0.34f, y + 0.52f, 0.1f, 0.13f, 0.04f))); // vents
        c = Over(c, Ink, Cover(desk));
        Color top = steel * Mathf.Lerp(0.72f, 1.1f, Mathf.InverseLerp(-0.28f, 0.52f, y));
        top.a = 1f;
        c = Over(c, top, Cover(desk + 0.07f));
        c = Over(c, new Color(0.95f, 0.99f, 1f), 0.75f * Cover(RoundBox(x, y - 0.41f, 1.48f, 0.028f, 0.028f))); // lit top edge
        foreach (float s in new[] { -1f, 1f }) c = Over(c, Ink, Cover(RoundBox(x - s * 1.06f, y - 0.08f, 0.44f, 0.25f, 0.09f))); // screen frames
        c = Over(c, Ink, 0.8f * Cover(RoundBox(x, y - 0.08f, 0.44f, 0.2f, 0.07f))); // key panel
        return c;
    }

    static Color TerminalScreen(float x, float y) {
        float a = 0f;
        foreach (float s in new[] { -1f, 1f }) {
            float sx = x - s * 1.06f, sy = y - 0.08f;
            float inside = Cover(RoundBox(sx, sy, 0.37f, 0.18f, 0.05f));
            float line = Mathf.Max(Cover(RoundBox(sx + 0.06f, sy - 0.07f, 0.22f, 0.032f, 0.03f)), Cover(RoundBox(sx - 0.04f, sy + 0.07f, 0.24f, 0.032f, 0.03f)));
            a = Mathf.Max(a, inside * Mathf.Lerp(0.5f, 1f, line));
        }
        for (int i = -1; i <= 1; i++) a = Mathf.Max(a, 0.9f * Cover(RoundBox(x - i * 0.25f, y - 0.08f, 0.08f, 0.08f, 0.03f)));
        return White(a);
    }

    // The terminal's silhouette with a soft glow around it
    static Color TerminalGlow(float x, float y) {
        float d = TerminalShape(x * 1.1f, y * 1.06f) / 1.06f;
        float border = Mathf.Clamp01((2f - Mathf.Abs(x)) / 0.1f) * Mathf.Clamp01((1f - Mathf.Abs(y)) / 0.1f);
        return White((d < 0.03f ? 1f : Mathf.Exp(-(d - 0.03f) * 14f) * 0.8f) * border);
    }

    // Ship's wheel
    static Color Helm(float x, float y) {
        float r = Len(x, y), d = Mathf.Abs(r - 0.47f) - 0.09f;
        for (int i = 0; i < 4; i++) {
            float a = i * Mathf.PI / 4f, cx = Mathf.Cos(a), cy = Mathf.Sin(a);
            d = Mathf.Min(d, Segment(x, y, -cx * 0.8f, -cy * 0.8f, cx * 0.8f, cy * 0.8f, 0.045f));
            d = Mathf.Min(d, Segment(x, y, cx * 0.70f, cy * 0.70f, cx * 0.82f, cy * 0.82f, 0.085f));
            d = Mathf.Min(d, Segment(x, y, -cx * 0.70f, -cy * 0.70f, -cx * 0.82f, -cy * 0.82f, 0.085f));
        }
        d = Mathf.Min(d, r - 0.17f);
        d = Mathf.Max(d, 0.065f - r); // hub hole
        return White(Cover(d));
    }

    static readonly Vector2[] Crest = {
        new(-0.52f, 0.36f), new(0f, 0.52f), new(0.52f, 0.36f), new(0.49f, -0.12f), new(0.32f, -0.52f), new(0f, -0.82f), new(-0.32f, -0.52f), new(-0.49f, -0.12f),
    };

    // A crest guarded by the same arc the ship's shield draws
    static Color Shield(float x, float y) {
        float crest = Polygon(x, y, Crest);
        float d = Mathf.Abs(crest + 0.06f) - 0.065f;
        d = Mathf.Min(d, Mathf.Max(crest, x)); // left half filled
        float r = Len(x, y + 0.15f), a = Mathf.Abs(Mathf.Atan2(x, y + 0.15f));
        d = Mathf.Min(d, Mathf.Max(Mathf.Abs(r - 0.98f) - 0.085f, (a - 0.82f) * r));
        return White(Cover(d));
    }

    static readonly Vector2[] ArrowHead = { new(0.93f, 0f), new(0.40f, 0.44f), new(0.40f, -0.44f) };

    // Crosshair + arrow, pointing right
    static Color Aim(float x, float y) {
        float cx = x + 0.28f, r = Len(cx, y);
        float d = Mathf.Abs(r - 0.43f) - 0.07f;
        d = Mathf.Max(d, 0.07f - Polygon(x, y, ArrowHead)); // a gap around the arrow
        d = Mathf.Min(d, r - 0.11f);
        d = Mathf.Min(d, Segment(cx, y, 0f, 0.32f, 0f, 0.60f, 0.06f));
        d = Mathf.Min(d, Segment(cx, y, 0f, -0.32f, 0f, -0.60f, 0.06f));
        d = Mathf.Min(d, Segment(cx, y, -0.32f, 0f, -0.60f, 0f, 0.06f));
        d = Mathf.Min(d, Polygon(x, y, ArrowHead));
        return White(Cover(d));
    }

    // Projector light under a hologram: narrow at the bottom, fading upward
    static Color Beam(float x, float y) {
        float v = (y + 1f) * 0.5f, half = Mathf.Lerp(0.16f, 0.82f, v);
        float a = Mathf.Clamp01((half - Mathf.Abs(x)) / 0.18f) * (1f - v) * (0.35f + 0.65f * (1f - v));
        return White(a * Mathf.Clamp01(v * 20f));
    }

    // ------------------------------------------------------------------------------------------------
    // Diver
    // ------------------------------------------------------------------------------------------------

    static Color Helmet(float x, float y) {
        Color c = Empty(Ink);
        foreach (float s in new[] { -1f, 1f }) c = Solid(c, Len(x - s * 0.80f, y + 0.04f) - 0.17f, 0.06f, 0.62f); // side bolts
        float d = Len(x, y) - 0.86f;
        float light = Mathf.Clamp01(0.92f + 0.14f * y - 0.08f * x);
        c = Solid(c, d, 0.09f, light);
        c = Over(c, Color.white, 0.9f * Cover(Segment(x, y, -0.46f, 0.50f, -0.20f, 0.64f, 0.055f)));
        return c;
    }

    static Color Visor(float x, float y) {
        float e = Len(x, y * 1.16f);
        Color c = Empty(Ink);
        c = Over(c, Ink, Cover(e - 0.94f));
        c = Over(c, Color.Lerp(new Color(0.62f, 0.40f, 0.18f), new Color(1f, 0.88f, 0.58f), Mathf.InverseLerp(-0.8f, 0.8f, y - x * 0.4f)), Cover(e - 0.86f)); // brass ring
        c = Over(c, Ink, Cover(e - 0.72f));
        c = Over(c, Color.Lerp(new Color(0.02f, 0.06f, 0.12f), new Color(0.10f, 0.26f, 0.36f), Mathf.InverseLerp(0.6f, -0.7f, y)), Cover(e - 0.67f));
        // Gloss: a crescent at the upper left
        float gloss = Mathf.Max(e - 0.60f, 0.62f - Len(x - 0.16f, (y + 0.14f) * 1.16f));
        return Over(c, new Color(0.75f, 0.95f, 1f), 0.55f * Cover(gloss));
    }

    static Color Body(float x, float y) {
        Color c = Empty(Ink);
        float d = RoundBox(x / Mathf.Lerp(1.08f, 0.9f, (y + 1f) * 0.5f), y, 0.78f, 0.84f, 0.34f);
        c = Solid(c, d, 0.12f, Mathf.Clamp01(0.90f + 0.14f * y - 0.08f * x));
        c = Over(c, Grey(0.30f), Cover(Mathf.Max(Mathf.Abs(y + 0.34f) - 0.10f, d + 0.12f)));          // belt
        c = Over(c, new Color(1f, 0.95f, 0.75f), Cover(RoundBox(x, y + 0.34f, 0.15f, 0.13f, 0.04f))); // buckle
        return Over(c, Grey(0.42f), Cover(Mathf.Max(Mathf.Abs(y - 0.62f) - 0.06f, d + 0.12f)));       // collar
    }

    static Color Arm(float x, float y) {
        Color c = Empty(Ink);
        c = Solid(c, Segment(x, y, 0f, 0.66f, 0f, -0.26f, 0.27f), 0.11f, 0.86f - 0.12f * x);
        return Solid(c, Len(x, y + 0.48f) - 0.35f, 0.11f, 0.36f); // glove
    }

    static Color Boot(float x, float y) {
        Color c = Empty(Ink);
        float d = Mathf.Min(RoundBox(x, y - 0.1f, 0.56f, 0.66f, 0.26f), RoundBox(x, y + 0.42f, 0.78f, 0.36f, 0.22f));
        c = Solid(c, d, 0.14f, 0.40f + 0.1f * y);
        return Over(c, Grey(0.72f), Cover(Mathf.Max(Mathf.Abs(y - 0.34f) - 0.10f, d + 0.14f)));
    }

    static Color Tank(float x, float y) {
        Color c = Empty(Ink);
        c = Solid(c, RoundBox(x, y - 0.80f, 0.17f, 0.14f, 0.06f), 0.06f, 0.5f);
        c = Solid(c, RoundBox(x, y + 0.08f, 0.52f, 0.80f, 0.44f), 0.11f, 0.66f - 0.2f * x);
        return Over(c, Grey(0.32f), Cover(RoundBox(x, y + 0.02f, 0.41f, 0.08f, 0.02f)));
    }

    // ------------------------------------------------------------------------------------------------
    // Turret
    // ------------------------------------------------------------------------------------------------

    static Color Steel(float v) => new(0.74f * v, 0.86f * v, 0.96f * v, 1f);

    // Muzzle on the left, like WeaponFire aims
    static Color TurretBarrel(float x, float y) {
        Color c = Empty(Ink);
        float tube = RoundBox(x - 0.1f, y, 2.5f, 0.30f, 0.06f), sleeve = RoundBox(x - 1.55f, y, 1.05f, 0.46f, 0.12f), brake = RoundBox(x + 2.28f, y, 0.42f, 0.54f, 0.10f);
        float round = Mathf.Sqrt(Mathf.Clamp01(1f - y * y * 3f)); // cylinder shading
        c = Over(Over(c, Ink, Cover(tube)), Steel(0.45f + 0.35f * round + 0.25f * y), Cover(tube + 0.07f));
        c = Over(Over(c, Ink, Cover(sleeve)), Steel(0.40f + 0.42f * round + 0.25f * y), Cover(sleeve + 0.07f));
        c = Over(Over(c, Ink, Cover(brake)), Steel(0.55f + 0.42f * round + 0.25f * y), Cover(brake + 0.07f));
        for (int i = 0; i < 2; i++) c = Over(c, Ink, Cover(RoundBox(x + 2.12f + i * 0.3f, y, 0.055f, 0.30f, 0.04f)));   // brake ports
        for (int i = 0; i < 4; i++) c = Over(c, Ink, 0.9f * Cover(RoundBox(x + 1.25f - i * 0.40f, y, 0.11f, 0.12f, 0.05f))); // vents
        return Over(c, new Color(1f, 0.74f, 0.26f), 0.9f * Cover(RoundBox(x - 0.72f, y, 0.07f, 0.385f, 0.02f)));          // band
    }

    // Armoured dome. Half width 2 (2x2 cells), front on the left
    static Color TurretHead(float x, float y) {
        Color c = Empty(Ink);
        float r = Len(x, y), d = r - 1.84f;
        float light = Mathf.Clamp01(0.66f + 0.14f * y - 0.05f * x - 0.10f * Mathf.Max(0f, r - 1.2f));
        c = Over(Over(c, Ink, Cover(d)), Steel(light), Cover(d + 0.13f));
        c = Over(c, Ink, 0.75f * Cover(Mathf.Max(Mathf.Abs(r - 1.22f) - 0.035f, -x - 1.0f)));
        for (int i = 0; i < 8; i++) {
            float a = (i + 0.5f) * Mathf.PI / 4f, bx = Mathf.Cos(a) * 1.47f, by = Mathf.Sin(a) * 1.47f;
            c = Over(c, Ink, 0.8f * Cover(Len(x - bx, y - by) - 0.115f));
            c = Over(c, Steel(1.04f), Cover(Len(x - bx + 0.015f, y - by - 0.015f) - 0.075f));
        }
        // Gun port
        float port = RoundBox(x + 1.35f, y, 0.62f, 0.62f, 0.16f);
        c = Over(c, Ink, Cover(Mathf.Max(port, d)));
        c = Over(c, Steel(0.98f), Cover(Mathf.Max(Mathf.Abs(port + 0.09f) - 0.045f, d + 0.13f)));
        // Raised cap
        c = Over(Over(c, Ink, Cover(Len(x - 0.12f, y) - 0.72f)), Steel(Mathf.Clamp01(0.84f + 0.22f * y)), Cover(Len(x - 0.12f, y) - 0.63f));
        return Over(c, Color.white, 0.5f * Cover(Segment(x, y, -0.28f, 0.34f, 0.26f, 0.45f, 0.05f)));
    }

    // Bracket bolted to the hull; outward is up
    static Color TurretMount(float x, float y) {
        Color c = Empty(Ink);
        float d = Trapezoid(x, y + 0.12f, 1.82f, 1.22f, 0.62f);
        c = Over(Over(c, Ink, Cover(d)), Steel(0.58f + 0.18f * y), Cover(d + 0.09f));
        c = Over(c, Steel(1f), 0.8f * Cover(Mathf.Max(Mathf.Abs(y - 0.36f) - 0.035f, d + 0.09f)));
        foreach (float s in new[] { -1f, 1f }) c = Over(Over(c, Ink, Cover(Len(x - s * 1.30f, y + 0.34f) - 0.15f)), Steel(1.04f), Cover(Len(x - s * 1.30f, y + 0.34f) - 0.09f));
        return c;
    }

    // Jet bell; the water leaves upward
    static Color Nozzle(float x, float y) {
        Color c = Empty(Ink);
        float bell = Trapezoid(x, y, 0.42f, 0.80f, 0.70f), lip = RoundBox(x, y - 0.66f, 0.88f, 0.16f, 0.08f);
        c = Over(Over(c, Ink, Cover(bell)), Steel(Mathf.Clamp01(0.62f - 0.28f * x)), Cover(bell + 0.11f));
        return Over(Over(c, Ink, Cover(lip)), Steel(0.95f), Cover(lip + 0.08f));
    }

    // ------------------------------------------------------------------------------------------------
    // Light orb
    // ------------------------------------------------------------------------------------------------

    // A pearl with a darker rim and an off-centre hot spot, so it isn't just a dot
    static Color Orb(float x, float y) {
        float r = Len(x, y), hot = Mathf.Exp(-(Len(x + 0.14f, y - 0.16f) * 2.4f) * (Len(x + 0.14f, y - 0.16f) * 2.4f));
        float v = Mathf.Clamp01(0.66f + 0.34f * hot + 0.22f * Mathf.Exp(-Mathf.Pow((r - 0.66f) / 0.07f, 2f)) - 0.16f * Mathf.SmoothStep(0.2f, 0.6f, r));
        Color c = Color.Lerp(new Color(v, v * 0.92f, v * 0.8f), Color.white, hot);
        c.a = Cover(r - 0.74f);
        return c;
    }

    // Four-pointed glint
    static Color Sparkle(float x, float y) {
        float ax = Mathf.Abs(x), ay = Mathf.Abs(y);
        float a = Mathf.Exp(-(ax * 1.6f + ay * 26f * (0.15f + ax))) + Mathf.Exp(-(ay * 1.6f + ax * 26f * (0.15f + ay)));
        return White(a * Mathf.Clamp01((0.95f - Mathf.Max(ax, ay)) / 0.3f));
    }
}

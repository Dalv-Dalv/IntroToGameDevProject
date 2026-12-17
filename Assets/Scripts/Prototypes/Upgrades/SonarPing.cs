using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Ship upgrade: a ring of sound races outward and, for a moment, the crew sees the outline of every rock and a blip for every living
// thing, far past the vision cone.
// Drawn on ShipHud's panel, because the vision mask covers everything in the world: only UI shows in the dark.
// Outlines come from the CaveRocks' own colliders, so any level works without setup.
public class SonarPing : MonoBehaviour {
    [SerializeField] float range = 95f;
    [SerializeField] float speed = 62f;       // of the ring, units per second
    [SerializeField] float rockFade = 2.6f;   // seconds an outline stays after the ring passed
    [SerializeField] float blipFade = 3.4f;
    [SerializeField] float cooldown = 6f;
    [Tooltip("The camera pulls back this much while the crew listens, so there is something to see")]
    [SerializeField] float zoomOut = 1.75f;
    [SerializeField] float zoomHold = 2.1f;
    [SerializeField] Color rockColor = new(0.25f, 1f, 0.88f);
    [SerializeField] Color blipColor = new(1f, 0.36f, 0.16f);

    struct Segment { public Vector2 a, b; public float distance; }
    class Blip { public Transform target; public Vector2 at; public float distance, size; public bool heard; }

    const int MaxQuads = 5200;

    readonly List<Segment> segments = new();
    readonly List<Blip> blips = new();
    VisualElement layer;
    Vector2 origin;
    float pingTime = -100f, nextPing;
    float restSize, zoom, zoomVelocity; // zoom 0 = normal, 1 = pulled back

    public bool Ready => Time.time >= nextPing;
    public int BlipCount => blips.Count;
    public int SegmentCount => segments.Count;

    public bool TryPing() {
        if (!Ready || !LevelGate.IsPlaying) return false;
        nextPing = Time.time + cooldown;
        pingTime = Time.time;
        origin = LevelGate.Ship.position;
        Listen();

        JuiceAudio.PlaySteady(Sfx.Sonar, null, 1f);
        JuiceVfx.Ring(origin, 9f, 30f, JuiceVfx.Hdr(rockColor, 2f), 0.5f, 0.35f);
        JuiceVfx.Motes(origin, 14, rockColor, 11f);
        JuiceRumble.All(0.1f, 0.25f, 0.15f);
        return true;
    }

    // What the ring will touch, worked out once
    void Listen() {
        segments.Clear();
        blips.Clear();
        foreach (var rock in FindObjectsByType<CaveDressing>()) {
            if (!rock.TryGetComponent(out PolygonCollider2D shape) || shape.pathCount == 0) continue;
            var path = shape.GetPath(0);
            for (int i = 0; i < path.Length; i++) {
                Vector2 a = rock.transform.TransformPoint(path[i] + shape.offset), b = rock.transform.TransformPoint(path[(i + 1) % path.Length] + shape.offset);
                int steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(a, b) / 2.5f), 1, 60);
                for (int k = 0; k < steps; k++) {
                    var s = new Segment { a = Vector2.Lerp(a, b, k / (float)steps), b = Vector2.Lerp(a, b, (k + 1f) / steps) };
                    s.distance = Vector2.Distance(origin, (s.a + s.b) * 0.5f);
                    if (s.distance < range && segments.Count < MaxQuads / 2 && !Buried((s.a + s.b) * 0.5f, shape)) segments.Add(s);
                }
            }
        }
        foreach (var d in FindObjectsByType<Damageable>()) {
            if (d.gameObject.layer != 13 || d.IsDead) continue;
            float distance = Vector2.Distance(origin, d.transform.position);
            if (distance > range) continue;
            var col = d.GetComponent<Collider2D>();
            blips.Add(new Blip { target = d.transform, at = d.transform.position, distance = distance, size = col != null ? Mathf.Clamp(col.bounds.extents.x, 0.8f, 1.5f) : 1f });
        }
    }

    static readonly Collider2D[] found = new Collider2D[8];

    // Rocks overlap to close the cave: an outline inside another rock isn't an outline
    static bool Buried(Vector2 p, Collider2D own) {
        int n = Physics2D.OverlapPoint(p, new ContactFilter2D { useLayerMask = true, layerMask = 1 << 0, useTriggers = false }, found);
        for (int i = 0; i < n; i++) if (found[i] != own && found[i].TryGetComponent(out CaveDressing _)) return true;
        return false;
    }

    void UpdateZoom() {
        var cam = JuiceCamera.Main;
        if (cam == null) return;
        float target = Time.time - pingTime < zoomHold && LevelGate.IsPlaying ? 1f : 0f;
        if (target == 0f && zoom < 0.001f) {
            if (zoom != 0f) cam.BaseSize = restSize;
            zoom = 0f;
            restSize = cam.BaseSize;
            return;
        }
        zoom = Mathf.SmoothDamp(zoom, target, ref zoomVelocity, target > zoom ? 0.28f : 0.4f);
        cam.BaseSize = restSize * Mathf.Lerp(1f, zoomOut, zoom);
    }

    void OnDisable() {
        if (zoom > 0f && JuiceCamera.Main != null) JuiceCamera.Main.BaseSize = restSize;
        zoom = 0f;
    }

    void LateUpdate() => UpdateZoom(); // before JuiceCamera applies it

    void Update() {
        if (layer == null) {
            if (ShipHud.Instance == null) return;
            var root = ShipHud.Instance.GetComponent<UIDocument>().rootVisualElement;
            if (root == null) return;
            layer = new VisualElement { pickingMode = PickingMode.Ignore, name = "sonar" };
            layer.style.position = Position.Absolute;
            layer.style.left = layer.style.top = layer.style.right = layer.style.bottom = 0f;
            layer.generateVisualContent += Draw;
            root.Insert(0, layer); // under the rest of the HUD
        }
        float age = Time.time - pingTime;
        bool on = age < range / speed + Mathf.Max(rockFade, blipFade);
        layer.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        if (!on) return;
        foreach (var b in blips) {
            if (b.heard || age * speed < b.distance) continue;
            b.heard = true;
            if (b.target != null) b.at = b.target.position; // where it was when the sound reached it
            JuiceAudio.PlaySteady(Sfx.BoostReady, b.at, 0.5f, 1.7f);
        }
        layer.MarkDirtyRepaint();
    }

    void OnDestroy() => layer?.RemoveFromHierarchy();

    // ---------- Drawing ----------

    readonly List<Vertex> verts = new();
    readonly List<ushort> indices = new();

    void Draw(MeshGenerationContext context) {
        var cam = Camera.main;
        if (cam == null || layer.panel == null) return;
        // World to panel is the same straight map for every point: work it out once
        Vector2 o = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, Vector3.zero, cam);
        Vector2 ex = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, Vector3.right, cam) - o;
        Vector2 ey = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, Vector3.up, cam) - o;
        Vector2 Map(Vector2 w) => o + ex * w.x + ey * w.y;
        float unit = ex.magnitude, age = Time.time - pingTime, reach = age * speed;

        verts.Clear();
        indices.Clear();
        foreach (var s in segments) {
            float since = age - s.distance / speed;
            if (since < 0f || since > rockFade) continue;
            float k = 1f - since / rockFade, fresh = Mathf.Exp(-since * 7f);
            Vector2 a = Map(s.a), b = Map(s.b);
            float far = 1f - 0.55f * s.distance / range;
            Line(a, b, (0.7f + 0.8f * fresh) * unit, ProtoGlow.Fade(rockColor, 0.13f * k * far));                                        // glow
            Line(a, b, (0.16f + 0.22f * fresh) * unit, ProtoGlow.Fade(Color.Lerp(rockColor, Color.white, fresh), 0.85f * k * k * far)); // line
        }

        // The ring itself, thin and bright, trailing a soft band
        if (reach < range) {
            float fade = 1f - reach / range;
            const int n = 120;
            for (int i = 0; i < n; i++) {
                Vector2 d0 = Dir(i / (float)n), d1 = Dir((i + 1f) / n);
                Line(Map(origin + d0 * reach), Map(origin + d1 * reach), 0.2f * unit, ProtoGlow.Fade(Color.Lerp(rockColor, Color.white, 0.5f), 0.8f * fade));
                Line(Map(origin + d0 * (reach - 1.6f)), Map(origin + d1 * (reach - 1.6f)), 3f * unit, ProtoGlow.Fade(rockColor, 0.045f * fade));
            }
        }

        foreach (var b in blips) {
            float since = age - b.distance / speed;
            if (!b.heard || since < 0f || since > blipFade) continue;
            float k = 1f - since / blipFade, r = b.size * unit;
            Vector2 c = Map(b.at);
            Disc(c, r * 0.6f, ProtoGlow.Fade(blipColor, 0.9f * k));
            Circle(c, r * (1.2f + 2.2f * Mathf.Repeat(since * 1.3f, 1f)), 0.12f * unit, ProtoGlow.Fade(blipColor, 0.8f * k * (1f - Mathf.Repeat(since * 1.3f, 1f))));
            Disc(c, r * 1.7f, ProtoGlow.Fade(blipColor, 0.12f * k));
        }

        if (verts.Count == 0) return;
        var mesh = context.Allocate(verts.Count, indices.Count);
        foreach (var v in verts) mesh.SetNextVertex(v);
        foreach (ushort i in indices) mesh.SetNextIndex(i);
    }

    static Vector2 Dir(float turn) => new(Mathf.Cos(turn * Mathf.PI * 2f), Mathf.Sin(turn * Mathf.PI * 2f));

    void Put(Vector2 p, Color c) => verts.Add(new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = c });

    void Line(Vector2 a, Vector2 b, float width, Color c) {
        if (verts.Count > MaxQuads * 4) return;
        // Skip what's off the panel
        Rect r = layer.contentRect;
        if (Mathf.Max(a.x, b.x) < -50f || Mathf.Min(a.x, b.x) > r.width + 50f || Mathf.Max(a.y, b.y) < -50f || Mathf.Min(a.y, b.y) > r.height + 50f) return;
        Vector2 d = b - a;
        if (d.sqrMagnitude < 1e-6f) return;
        Vector2 n = new Vector2(-d.y, d.x).normalized * (width * 0.5f);
        int k = verts.Count;
        Put(a + n, c); Put(b + n, c); Put(b - n, c); Put(a - n, c);
        Quad(k);
    }

    // UI Toolkit only draws clockwise triangles (y points down)
    void Quad(int k) {
        Vector2 a = verts[k].position, b = verts[k + 1].position, c = verts[k + 2].position;
        bool clockwise = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) > 0f;
        int x = clockwise ? 1 : 2, y = clockwise ? 2 : 1;
        indices.Add((ushort)k); indices.Add((ushort)(k + x)); indices.Add((ushort)(k + y));
        x = clockwise ? 2 : 3;
        y = clockwise ? 3 : 2;
        indices.Add((ushort)k); indices.Add((ushort)(k + x)); indices.Add((ushort)(k + y));
    }

    void Disc(Vector2 c, float r, Color color) {
        const int n = 20;
        int k = verts.Count;
        Put(c, color);
        for (int i = 0; i < n; i++) Put(c + Dir(i / (float)n) * r, color);
        for (int i = 0; i < n; i++) { indices.Add((ushort)k); indices.Add((ushort)(k + 1 + i)); indices.Add((ushort)(k + 1 + (i + 1) % n)); }
    }

    void Circle(Vector2 c, float r, float width, Color color) {
        for (int i = 0; i < 28; i++) Line(c + Dir(i / 28f) * r, c + Dir((i + 1) / 28f) * r, width, color);
    }
}

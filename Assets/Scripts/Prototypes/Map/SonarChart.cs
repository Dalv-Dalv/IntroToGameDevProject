using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

// MapMockupScene only: what the run map could look like as a glowing depth chart. A look, not a replacement: it reads the real
// RunConfig and MapGenerator, but keeps its own run and never loads a level or touches RunManager.State.
// The sea floor is a height field that dips along the routes, so its contour lines wrap around every path. Rows go DOWN, from the
// twilight to the rift, and each third has its biome's colors.
// Left / right (or A / D) picks a route, Enter or E dives, R makes a new map.
public class SonarChart : MonoBehaviour {
    [SerializeField] int seed = 12;
    [SerializeField] float columnSpacing = 9f, rowSpacing = 8.2f;
    [SerializeField] float cameraSize = 14.5f;
    [SerializeField] CaveBiome[] biomes;
    [SerializeField] PanelSettings panel;
    [SerializeField] StyleSheet style;
    [SerializeField] Sprite hull;

    static readonly string[] Modifiers = { "", "", "BLACKOUT", "SWARM", "RIPTIDE", "SILENT", "SALVAGE" };
    static readonly Dictionary<string, string> ModifierText = new() {
        { "", "Calm waters" }, { "BLACKOUT", "Shorter sight, double Light" }, { "SWARM", "Twice the enemies, one more reward" },
        { "RIPTIDE", "Currents everywhere" }, { "SILENT", "They only hear you shoot or boost" }, { "SALVAGE", "A relic off the main route" },
    };
    static readonly Color[] Bands = { new(0.2f, 1f, 0.85f), new(0.4f, 0.65f, 1f), new(1f, 0.45f, 0.2f) };
    static readonly Color Gold = new(1f, 0.78f, 0.3f), Violet = new(0.72f, 0.42f, 1f), Red = new(1f, 0.25f, 0.18f);

    class NodeLook {
        public MapNode node;
        public Vector2 at;
        public SoftShape shape, inner;
        public SpriteRenderer halo, core;
        public LineRenderer ring;
        public readonly List<SpriteRenderer> pips = new();
        public Color color;
        public int threat;
        public string modifier;
    }

    class EdgeLook { public int from, to; public LineRenderer line; public Vector2 a, b, bend; public readonly SpriteRenderer[] pulses = new SpriteRenderer[3]; }

    MapData map;
    readonly Dictionary<int, NodeLook> nodes = new();
    readonly List<EdgeLook> edges = new();
    readonly HashSet<int> visited = new();
    readonly List<Object> owned = new();
    int current = -1, choice;
    bool moving;
    Camera cam;
    Transform ship;
    SpriteRenderer shipGlow;
    LineRenderer sweep;
    Vector2 heading = Vector2.down;
    float camY, time;
    VisualElement card, pipsRow;
    Label title, kind, depth, mod, modHint, zone;

    void Start() {
        cam = Camera.main;
        cam.orthographicSize = cameraSize;
        cam.backgroundColor = new Color(0.004f, 0.014f, 0.03f);
        owned.Add(MenuStage.AddBloom(cam, gameObject));
        BuildUi();
        NewMap(seed);
    }

    void OnDestroy() {
        Clear();
        foreach (var o in owned) if (o != null) Destroy(o);
    }

    // ---------- Data ----------

    void NewMap(int newSeed) {
        Clear();
        seed = newSeed;
        map = MapGenerator.Generate(RunManager.Config, seed);
        current = -1;
        visited.Clear();
        choice = 0;
        moving = false;
        var rng = new System.Random(seed);
        int columns = RunManager.Config.columns;
        foreach (var n in map.nodes) {
            float x = (n.column - (columns - 1) * 0.5f) * columnSpacing + ((float)rng.NextDouble() - 0.5f) * 3.4f;
            if (n.type == NodeType.Boss) x = 0f;
            nodes[n.id] = new NodeLook {
                node = n, at = new Vector2(x, -n.row * rowSpacing + ((float)rng.NextDouble() - 0.5f) * 2.2f),
                threat = Mathf.Clamp(1 + n.row / 3 + (rng.NextDouble() < 0.35 ? 1 : 0), 1, 3),
                modifier = n.type == NodeType.Level && n.row > 0 ? Modifiers[rng.Next(Modifiers.Length)] : "",
            };
        }
        BuildFloor();
        foreach (var n in map.nodes) foreach (int next in n.next) BuildEdge(n.id, next);
        foreach (var n in nodes.Values) BuildNode(n);
        BuildShip();
        camY = ship.position.y - 4f;
        ShowCard();
    }

    void Clear() {
        foreach (var n in nodes.Values) { n.shape?.Release(); n.inner?.Release(); }
        nodes.Clear();
        edges.Clear();
        foreach (Transform t in transform) Destroy(t.gameObject);
        if (floorMesh != null) Destroy(floorMesh);
        if (lineMesh != null) Destroy(lineMesh);
    }

    List<int> Options() {
        var o = new List<int>();
        if (current < 0) foreach (var n in map.Row(0)) o.Add(n.id);
        else o.AddRange(map.Get(current).next);
        o.Sort((a, b) => nodes[a].at.x.CompareTo(nodes[b].at.x));
        return o;
    }

    float Deep(float y) => Mathf.Clamp01(-y / ((map.RowCount - 1) * rowSpacing)); // 0 top, 1 boss
    Color Band(float y) {
        float k = Deep(y) * 2f;
        return k < 1f ? Color.Lerp(Bands[0], Bands[1], Mathf.SmoothStep(0f, 1f, k * 1.4f - 0.2f)) : Color.Lerp(Bands[1], Bands[2], Mathf.SmoothStep(0f, 1f, (k - 1f) * 1.4f - 0.2f));
    }

    static int Meters(float deep) => Mathf.RoundToInt(Mathf.Lerp(200f, 6500f, Mathf.Pow(deep, 1.25f)) / 50f) * 50;

    // ---------- Sea floor ----------

    Mesh floorMesh, lineMesh;
    const float Cell = 0.5f, HalfWidth = 33f;

    void BuildFloor() {
        float top = 24f, bottom = -(map.RowCount - 1) * rowSpacing - 17f;
        int nx = Mathf.CeilToInt(HalfWidth * 2f / Cell) + 1, ny = Mathf.CeilToInt((top - bottom) / Cell) + 1;
        var height = new float[nx * ny];
        var routes = new List<(Vector2 a, Vector2 b)>();
        foreach (var n in map.nodes) foreach (int next in n.next) routes.Add((nodes[n.id].at, nodes[next].at));
        foreach (var n in map.Row(0)) routes.Add((new Vector2(0f, 7f), nodes[n.id].at));
        float ox = seed * 3.7f % 100f;
        for (int y = 0; y < ny; y++) {
            for (int x = 0; x < nx; x++) {
                var p = new Vector2(-HalfWidth + x * Cell, top - y * Cell);
                float d = 99f;
                foreach (var (a, b) in routes) {
                    Vector2 ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                    d = Mathf.Min(d, (a + ab * t - p).sqrMagnitude);
                }
                d = Mathf.Sqrt(d);
                float wild = Mathf.PerlinNoise(p.x * 0.085f + ox, p.y * 0.085f + 50f) * 0.75f + Mathf.PerlinNoise(p.x * 0.21f + 9f, p.y * 0.21f + ox) * 0.3f;
                height[y * nx + x] = wild * 0.55f + Mathf.SmoothStep(0f, 1f, d / 9f) * 0.62f; // valleys along the routes
            }
        }

        // Shaded floor: deeper is darker, ridges catch a little of the band's color
        floorMesh = new Mesh { name = "ChartFloor", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
        var v = new Vector3[nx * ny];
        var c = new Color[nx * ny];
        var tris = new int[(nx - 1) * (ny - 1) * 6];
        for (int i = 0, t = 0; i < v.Length; i++) {
            int x = i % nx, y = i / nx;
            v[i] = new Vector3(-HalfWidth + x * Cell, top - y * Cell, 0f);
            float side = 1f - 0.6f * Mathf.Abs(v[i].x) / HalfWidth;
            c[i] = (Band(v[i].y) * (0.012f + 0.085f * Mathf.Pow(height[i], 2.2f) * side)).linear * 2.2f;
            c[i].a = 1f;
            if (x == nx - 1 || y == ny - 1) continue;
            tris[t] = i; tris[t + 1] = i + 1; tris[t + 2] = i + nx; tris[t + 3] = i + 1; tris[t + 4] = i + nx + 1; tris[t + 5] = i + nx;
            t += 6;
        }
        floorMesh.vertices = v;
        floorMesh.colors = c;
        floorMesh.triangles = tris;
        Show("Floor", floorMesh, -20);

        // Contour lines by marching squares. Every fourth one is stronger, like on a real chart
        var lv = new List<Vector3>();
        var lc = new List<Color>();
        var lt = new List<int>();
        const int levels = 15;
        for (int l = 1; l <= levels; l++) {
            float iso = l / (float)(levels + 1) * 1.15f;
            bool major = l % 4 == 0;
            for (int y = 0; y < ny - 1; y++) {
                for (int x = 0; x < nx - 1; x++) {
                    int i = y * nx + x;
                    float h0 = height[i], h1 = height[i + 1], h2 = height[i + nx + 1], h3 = height[i + nx];
                    int mask = (h0 > iso ? 1 : 0) | (h1 > iso ? 2 : 0) | (h2 > iso ? 4 : 0) | (h3 > iso ? 8 : 0);
                    if (mask is 0 or 15) continue;
                    Vector2 p0 = v[i], p1 = v[i + 1], p2 = v[i + nx + 1], p3 = v[i + nx];
                    Vector2 e0 = Cut(p0, p1, h0, h1, iso), e1 = Cut(p1, p2, h1, h2, iso), e2 = Cut(p3, p2, h3, h2, iso), e3 = Cut(p0, p3, h0, h3, iso);
                    switch (mask) {
                        case 1: case 14: Segment(e3, e0); break;
                        case 2: case 13: Segment(e0, e1); break;
                        case 3: case 12: Segment(e3, e1); break;
                        case 4: case 11: Segment(e1, e2); break;
                        case 6: case 9: Segment(e0, e2); break;
                        case 7: case 8: Segment(e3, e2); break;
                        default: Segment(e3, e0); Segment(e1, e2); break;
                    }
                }
            }

            void Segment(Vector2 a, Vector2 b) {
                Vector2 d = b - a;
                if (d.sqrMagnitude < 1e-7f) return;
                Vector2 n = new Vector2(-d.y, d.x).normalized * (major ? 0.04f : 0.022f), ext = d.normalized * 0.012f;
                int k = lv.Count;
                lv.Add(a - ext + n); lv.Add(b + ext + n); lv.Add(b + ext - n); lv.Add(a - ext - n);
                Color col = Band(a.y);
                col.a = (major ? 0.5f : 0.2f) * (1f - 0.75f * Mathf.Pow(Mathf.Abs(a.x) / HalfWidth, 2f));
                col = col.linear;
                for (int q = 0; q < 4; q++) lc.Add(col);
                lt.Add(k); lt.Add(k + 1); lt.Add(k + 2); lt.Add(k); lt.Add(k + 2); lt.Add(k + 3);
            }
        }
        lineMesh = new Mesh { name = "ChartLines", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
        lineMesh.SetVertices(lv);
        lineMesh.SetColors(lc);
        lineMesh.SetTriangles(lt, 0);
        Show("Contours", lineMesh, -19);
    }

    static Vector2 Cut(Vector2 a, Vector2 b, float ha, float hb, float iso) => Vector2.Lerp(a, b, Mathf.Clamp01((iso - ha) / (hb - ha)));

    void Show(string label, Mesh mesh, int order) {
        mesh.RecalculateBounds();
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = JuiceVfx.SpriteMaterial;
        var block = new MaterialPropertyBlock();
        block.SetTexture("_MainTex", Texture2D.whiteTexture);
        r.SetPropertyBlock(block);
        r.sortingOrder = order;
    }

    // ---------- Nodes, routes, ship ----------

    static Vector2 Dir(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

    // One silhouette per type: porthole, chest, pressure lock, coiled leviathan
    static Vector2[] Outline(NodeType type) {
        switch (type) {
            case NodeType.Items: // treasure chest
                return new Vector2[] { new(-0.95f, -0.7f), new(0.95f, -0.7f), new(0.95f, 0.1f), new(1.05f, 0.1f), new(1.05f, 0.32f), new(0.9f, 0.32f), new(0.75f, 0.68f), new(0.4f, 0.86f), new(-0.4f, 0.86f), new(-0.75f, 0.68f), new(-0.9f, 0.32f), new(-1.05f, 0.32f), new(-1.05f, 0.1f), new(-0.95f, 0.1f) };
            case NodeType.Discard: { // hexagon
                var p = new Vector2[12];
                for (int i = 0; i < 12; i++) p[i] = i % 2 == 0 ? Dir(i * 30f) : (Dir(i * 30f - 30f) + Dir(i * 30f + 30f)) * 0.5f;
                return p;
            }
            case NodeType.Boss: { // spiked sun around an eye
                var p = new Vector2[36];
                for (int i = 0; i < 36; i++) p[i] = Dir(i * 10f) * (i % 3 == 0 ? 2.1f : 1.5f);
                return p;
            }
            default: {
                var p = new Vector2[28];
                for (int i = 0; i < 28; i++) p[i] = Dir(i * 360f / 28f) * 0.95f;
                return p;
            }
        }
    }

    void BuildNode(NodeLook n) {
        var root = new GameObject("Node " + n.node.id).transform;
        root.SetParent(transform, false);
        root.position = n.at;
        n.color = n.node.type switch { NodeType.Items => Gold, NodeType.Discard => Violet, NodeType.Boss => Red, _ => Color.Lerp(Band(n.at.y), Color.white, 0.25f) };
        n.halo = ProtoGlow.Halo("Halo", root, -8);
        var outline = Outline(n.node.type);
        n.shape = new SoftShape("Shape", root, outline.Length, -6, n.node.type == NodeType.Items ? SoftShape.Cut(outline) : null);
        n.core = ProtoGlow.Halo("Core", root, -5);
        n.ring = ProtoGlow.Line("Ring", root, 49, 0.14f, 2.2f, -7);
        n.ring.useWorldSpace = false;
        for (int i = 0; i < 49; i++) n.ring.SetPosition(i, Dir(i * 7.5f) * (n.node.type == NodeType.Boss ? 2.9f : 1.6f));
        if (n.node.type is NodeType.Level or NodeType.Boss) {
            int count = n.node.type == NodeType.Boss ? 3 : n.threat;
            for (int i = 0; i < count; i++) {
                var pip = ProtoGlow.Halo("Pip", root, -4);
                float a = -90f + (i - (count - 1) * 0.5f) * (n.node.type == NodeType.Boss ? 16f : 24f);
                pip.transform.localPosition = Dir(a) * (n.node.type == NodeType.Boss ? 2.9f : 1.6f);
                pip.transform.localScale = Vector3.one * 0.62f;
                n.pips.Add(pip);
            }
        }
    }

    void BuildEdge(int from, int to) {
        var e = new EdgeLook { from = from, to = to, a = nodes[from].at, b = nodes[to].at };
        Vector2 d = (e.b - e.a).normalized;
        e.a += d * 1.9f;
        e.b -= d * (map.Get(to).type == NodeType.Boss ? 3.2f : 1.9f);
        float sway = (Mathf.PerlinNoise(from * 3.1f, to * 1.7f) - 0.5f) * 4f;
        e.bend = (e.a + e.b) * 0.5f + new Vector2(-d.y, d.x) * sway;
        e.line = ProtoGlow.Line("Route", transform, 24, 0.16f, 1.4f, -10);
        for (int i = 0; i < 24; i++) e.line.SetPosition(i, Along(e, i / 23f));
        for (int i = 0; i < e.pulses.Length; i++) {
            e.pulses[i] = ProtoGlow.Halo("Pulse", transform, -9);
            e.pulses[i].transform.localScale = Vector3.one * 0.55f;
        }
        edges.Add(e);
    }

    static Vector2 Along(EdgeLook e, float t) => Vector2.Lerp(Vector2.Lerp(e.a, e.bend, t), Vector2.Lerp(e.bend, e.b, t), t);

    void BuildShip() {
        ship = new GameObject("Ship").transform;
        ship.SetParent(transform, false);
        ship.position = new Vector3(0f, 7f, 0f);
        shipGlow = ProtoGlow.Halo("Glow", ship, 0);
        shipGlow.transform.localScale = Vector3.one * 6f;
        if (hull != null) {
            var art = JuiceCoordinator.HullArt;
            int order = 1;
            // Unlit here, so the level's light is painted on: warm cabin, cold hull
            Color warm = new(0.95f, 0.55f, 0.3f), cold = new(0.36f, 0.56f, 0.82f);
            foreach (var (s, tint) in new[] { (art?.cabin, warm), (hull, cold), (art?.plating, cold), (art?.rim, Color.Lerp(cold, Color.white, 0.5f)), (art?.lights, Color.white) }) {
                if (s == null) continue;
                var sr = ProtoGlow.Sprite("Hull", ship, s, order++);
                sr.color = tint;
                sr.transform.localScale = Vector3.one * (2.5f / Mathf.Max(0.01f, s.bounds.size.x));
            }
        }
        sweep = ProtoGlow.Line("Sweep", transform, 2, 1f, 1.2f, -11);
    }

    // ---------- Input ----------

    void Update() {
        float dt = Time.deltaTime;
        time += dt;
        var kb = Keyboard.current;
        var pad = Gamepad.current;
        if (!moving && kb != null) {
            int move = (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame || pad != null && pad.dpad.right.wasPressedThisFrame ? 1 : 0)
                     - (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame || pad != null && pad.dpad.left.wasPressedThisFrame ? 1 : 0);
            if (move != 0) Pick(move);
            if (kb.enterKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || pad != null && pad.buttonSouth.wasPressedThisFrame) Dive();
            if (kb.rKey.wasPressedThisFrame) NewMap(seed + 1);
        }
        DrawNodes();
        DrawEdges();
        DrawSweep();
        ship.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(time * 1.1f) * 3f);
        shipGlow.color = JuiceVfx.Hdr(Bands[0], 0.9f) * new Color(1f, 1f, 1f, 0.35f + 0.08f * Mathf.Sin(time * 2f));
        // Looks ahead, at the routes the crew is choosing between
        float want = Mathf.Max(ship.position.y - 5.5f, -(map.RowCount - 1) * rowSpacing + 5f);
        camY = Mathf.Lerp(camY, want, 1f - Mathf.Exp(-2.6f * dt));
        cam.transform.position = new Vector3(Mathf.Lerp(-4.5f, -4.5f + ship.position.x * 0.15f, 0.5f) + 8.5f, camY, -10f); // room for the card on the right
        zone.text = $"{ZoneName(ship.position.y)}  -  {Meters(Deep(Mathf.Min(0f, ship.position.y)))} M";
        zone.style.color = Color.Lerp(Band(ship.position.y), Color.white, 0.35f);
    }

    string ZoneName(float y) {
        int i = Mathf.Min(2, (int)(Deep(y) * 2.999f));
        return biomes != null && i < biomes.Length && biomes[i] != null ? biomes[i].displayName.ToUpperInvariant() : "";
    }

    public void Pick(int move) {
        var o = Options();
        if (o.Count == 0) return;
        choice = (choice + move + o.Count) % o.Count;
        JuiceAudio.PlaySteady(Sfx.Jump, null, 0.5f, 1.4f);
        ShowCard();
    }

    public void Dive() {
        var o = Options();
        if (moving || o.Count == 0) {
            if (o.Count == 0) NewMap(seed + 1);
            return;
        }
        StartCoroutine(Travel(o[choice]));
    }

    public bool IsMoving => moving;

    IEnumerator Travel(int to) {
        moving = true;
        card.AddToClassList("chart-card--away");
        JuiceAudio.PlaySteady(Sfx.Boost, null, 0.7f, 0.8f);
        var edge = edges.Find(e => e.from == current && e.to == to);
        Vector2 start = ship.position, end = nodes[to].at;
        float length = Vector2.Distance(start, end), t = 0f;
        while (t < 1f) {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.9f, length / 9f));
            float k = Mathf.SmoothStep(0f, 1f, t);
            Vector2 p = edge != null ? Vector2.Lerp(Vector2.Lerp(start, edge.bend, k), Vector2.Lerp(edge.bend, end, k), k) : Vector2.Lerp(start, end, k);
            Vector2 d = p - (Vector2)ship.position;
            if (d.sqrMagnitude > 1e-6f) heading = d.normalized;
            ship.position = p;
            if (Random.value < 0.6f) JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p - heading * 1.2f, -heading, 30f, 1, 3f, new Color(0.7f, 1f, 0.95f), Random.Range(0.12f, 0.3f), 1.2f);
            JuiceVfx.Emit(JuiceVfx.Layer.Motes, p - heading * 1.1f, -heading, 20f, 1, 3f, Band(p.y), 0.4f, 0.9f);
            yield return null;
        }
        current = to;
        visited.Add(to);
        choice = 0;
        var n = nodes[to];
        JuiceVfx.Ring(n.at, 1f, 5f, JuiceVfx.Hdr(n.color, 2.4f), 0.5f, 0.16f);
        JuiceVfx.Motes(n.at, 16, n.color, 2.5f);
        JuiceAudio.PlaySteady(n.node.type == NodeType.Boss ? Sfx.Lose : Sfx.Sonar, null, 0.8f, n.node.type == NodeType.Boss ? 0.6f : 1f);
        moving = false;
        ShowCard();
    }

    // ---------- Per frame looks ----------

    void DrawNodes() {
        var options = moving ? new List<int>() : Options();
        foreach (var n in nodes.Values) {
            int id = n.node.id;
            bool open = options.Contains(id), picked = open && options[choice] == id, done = visited.Contains(id), reach = open || Reachable(id);
            float level = picked ? 1f : open ? 0.72f : done ? 0.3f : reach ? 0.42f : 0.14f;
            float beat = picked ? 1.22f + 0.06f * Mathf.Sin(time * 5f) : open ? 1f + 0.04f * Mathf.Sin(time * 2.4f + id) : 0.92f;
            if (n.node.type == NodeType.Boss) beat *= 1f + 0.04f * Mathf.Sin(time * 1.3f);
            Color c = n.color, dark = new Color(0.02f, 0.05f, 0.09f);
            n.shape.transform.localScale = Vector3.one * beat;
            n.shape.Draw(Outlines(n.node.type), Vector2.zero, ProtoGlow.Fade(Color.Lerp(dark, c, 0.5f * level), 0.96f), ProtoGlow.Fade(Color.Lerp(dark, c, 0.16f * level), 0.96f), ProtoGlow.Fade(Color.Lerp(dark, c, 0.25f + 0.75f * level), 1f), 0.15f);
            n.core.transform.localScale = Vector3.one * (n.node.type == NodeType.Boss ? 2.2f : 1.1f) * beat;
            n.core.color = JuiceVfx.Hdr(Color.Lerp(c, Color.white, 0.3f), 0.5f + 2.2f * level) * new Color(1f, 1f, 1f, done ? 0.25f : level);
            n.halo.transform.localScale = Vector3.one * (picked ? 8.5f : 5.5f) * (n.node.type == NodeType.Boss ? 1.7f : 1f);
            n.halo.color = JuiceVfx.Hdr(c, 1f) * new Color(1f, 1f, 1f, 0.42f * level * level);
            n.ring.enabled = picked || open || n.node.type == NodeType.Boss;
            n.ring.startColor = n.ring.endColor = ProtoGlow.Fade(c, picked ? 1f : 0.35f * level + 0.1f);
            n.ring.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
            foreach (var pip in n.pips) pip.color = JuiceVfx.Hdr(Color.Lerp(Red, JuiceVfx.Amber, 0.35f), 0.7f + 2f * level) * new Color(1f, 1f, 1f, 0.3f + 0.7f * level);
        }
    }

    readonly Dictionary<NodeType, Vector2[]> outlines = new();
    Vector2[] Outlines(NodeType t) => outlines.TryGetValue(t, out var o) ? o : outlines[t] = Outline(t);

    bool Reachable(int id) {
        if (current < 0) return true;
        if (map.Get(id).row <= map.Get(current).row) return false;
        var open = new Queue<int>(map.Get(current).next);
        while (open.Count > 0) {
            int n = open.Dequeue();
            if (n == id) return true;
            foreach (int next in map.Get(n).next) if (map.Get(next).row <= map.Get(id).row) open.Enqueue(next);
        }
        return false;
    }

    void DrawEdges() {
        var options = moving ? new List<int>() : Options();
        foreach (var e in edges) {
            bool live = e.from == current && options.Contains(e.to), picked = live && options[choice] == e.to, walked = visited.Contains(e.from) && visited.Contains(e.to);
            bool reach = live || Reachable(e.from) || e.from == current;
            Color c = Band((e.a.y + e.b.y) * 0.5f);
            float a = picked ? 0.95f : live ? 0.55f : walked ? 0.4f : reach ? 0.22f : 0.06f;
            e.line.widthMultiplier = picked ? 0.26f : 0.15f;
            e.line.startColor = ProtoGlow.Fade(c, a);
            e.line.endColor = ProtoGlow.Fade(Color.Lerp(c, nodes[e.to].color, 0.5f), a);
            for (int i = 0; i < e.pulses.Length; i++) {
                e.pulses[i].enabled = live || walked;
                float t = Mathf.Repeat(time * (picked ? 0.55f : 0.3f) + i / (float)e.pulses.Length, 1f);
                e.pulses[i].transform.position = Along(e, t);
                e.pulses[i].color = JuiceVfx.Hdr(Color.Lerp(c, Color.white, 0.4f), picked ? 2.6f : 1.4f) * new Color(1f, 1f, 1f, Mathf.Sin(t * Mathf.PI) * (picked ? 1f : 0.5f));
            }
        }
    }

    // The sonar arm, turning around the ship
    void DrawSweep() {
        Vector2 at = ship.position;
        float a = -time * 42f;
        sweep.SetPosition(0, at);
        sweep.SetPosition(1, at + Dir(a) * 26f);
        sweep.widthCurve = new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(1f, 2.6f));
        sweep.startColor = ProtoGlow.Fade(Band(at.y), 0.3f);
        sweep.endColor = ProtoGlow.Fade(Band(at.y), 0f);
    }

    // ---------- Card ----------

    void BuildUi() {
        var go = new GameObject("ChartUI");
        var document = go.AddComponent<UIDocument>();
        owned.Add(go);
        document.panelSettings = panel;
        var root = document.rootVisualElement;
        root.styleSheets.Add(style);
        root.style.position = Position.Absolute;
        root.style.left = root.style.top = root.style.right = root.style.bottom = 0f;
        zone = Text("chart-zone");
        root.Add(zone);
        card = new VisualElement();
        card.AddToClassList("chart-card");
        kind = Text("chart-kind");
        title = Text("chart-title");
        depth = Text("chart-depth");
        pipsRow = new VisualElement();
        pipsRow.AddToClassList("chart-pips");
        mod = Text("chart-mod");
        modHint = Text("chart-hint");
        foreach (var e in new VisualElement[] { kind, title, depth, pipsRow, mod, modHint }) card.Add(e);
        root.Add(card);
        var help = Text("chart-help");
        help.text = "LEFT, RIGHT: CHOOSE   -   ENTER: DIVE   -   R: NEW MAP";
        root.Add(help);
    }

    static Label Text(string style) {
        var l = new Label { pickingMode = PickingMode.Ignore };
        l.AddToClassList(style);
        return l;
    }

    void ShowCard() {
        var o = Options();
        card.RemoveFromClassList("chart-card--away");
        if (o.Count == 0) {
            kind.text = "THE BOTTOM";
            title.text = "RUN COMPLETE";
            depth.text = "Dive again for a new map";
            pipsRow.Clear();
            mod.text = modHint.text = "";
            return;
        }
        choice = Mathf.Clamp(choice, 0, o.Count - 1);
        var n = nodes[o[choice]];
        kind.text = n.node.type switch { NodeType.Items => "WRECK", NodeType.Discard => "PRESSURE LOCK", NodeType.Boss => "BOSS", _ => "CAVERN" };
        title.text = (n.node.type switch { NodeType.Items => "Pick one relic", NodeType.Discard => "Trade an upgrade", _ => n.node.level.displayName }).ToUpperInvariant();
        depth.text = $"{Meters(Deep(n.at.y))} M  -  {ZoneName(n.at.y)}";
        kind.style.color = n.color;
        card.style.borderTopColor = n.color;
        pipsRow.Clear();
        int threat = n.node.type == NodeType.Boss ? 3 : n.node.type == NodeType.Level ? n.threat : 0;
        for (int i = 0; i < 3 && threat > 0; i++) {
            var pip = new VisualElement();
            pip.AddToClassList("chart-pip");
            if (i < threat) pip.AddToClassList("chart-pip--on");
            pipsRow.Add(pip);
        }
        mod.text = n.modifier;
        modHint.text = n.node.type switch { NodeType.Items => "The whole crew must agree", NodeType.Discard => "Full repair, a reroll, or a look ahead", NodeType.Boss => "Something very long is moving down there", _ => ModifierText[n.modifier] };
    }
}

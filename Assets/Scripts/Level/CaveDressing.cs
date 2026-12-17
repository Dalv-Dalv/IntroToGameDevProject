using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// On CaveRock.prefab. Dresses the rock when Play Mode starts, so every layout gets it without any prefab or scene change:
// - an edge strip along the outline (CaveEdge.mat): broken silhouette, dark band, thin rim, moss on top faces
// - plants (CaveFlora.mat): kelp, grass and tube worms on floors, vines under ceilings, glowing polyps on walls, plus a
//   polyp colony next to every loose cave Light2D, so coloured light always has a visible source
// Looks only: colliders, shadows and gameplay never change. Parts of the outline inside another rock get no rim, moss or
// plants, and everything fades out near the joint. Plants sort behind the rock face, so their roots never show and they can't cross a wall.
[RequireComponent(typeof(PolygonCollider2D))]
public class CaveDressing : MonoBehaviour {
    [Header("Materials (direct references, so builds keep the shaders)")]
    [SerializeField] Material edgeMaterial;
    [SerializeField] Material floraMaterial;

    [Header("Look")]
    [SerializeField, Range(0f, 2f)] float floraDensity = 1f;
    [Tooltip("No plants this close to a goal, so its beacon stays clear")]
    [SerializeField] float goalClearance = 15f;

    const int EdgeOrder = -9, FloraOrder = -11; // CaveRock is -10, the ship 0 to 2
    const float Step = 0.5f;          // outline sample spacing
    const float InnerDepth = 2.2f;    // CaveEdge's dark band fits inside
    const float OuterDepth = 1.1f;    // CaveEdge's break-out fits inside
    const float JointFade = 1f;       // the dressing fades over this distance to another rock
    const float OuterSide = 40f;      // straight edges longer than this are the far side of a cave wall, never seen

    struct Sample {
        public Vector2 p, n;
        public float inner, outer, exposed, up;
        public bool gap; // not connected to the sample before it
    }

    static readonly List<CaveDressing> all = new();
    static bool visible = true;

    readonly List<Sample> outline = new();
    readonly List<Vector2> floors = new();
    readonly List<Object> owned = new();
    readonly List<Renderer> renderers = new();
    PolygonCollider2D shape;
    Vector2[] corners;
    bool started;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        all.Clear();
        visible = true;
        System.Array.Clear(blasts, 0, blasts.Length); // Time.time starts over, so old start times would come back to life
        Shader.SetGlobalVectorArray(BlastsId, blasts);
    }

    // Shoves every plant around `at` outward; they swing back by themselves. The shader works out the motion from the start time.
    static readonly int BlastsId = Shader.PropertyToID("_FloraBlasts");
    static readonly Vector4[] blasts = new Vector4[4]; // xy = center, z = start time, w = strength. Same size in CaveFlora.shader
    static int nextBlast;

    public static void Blast(Vector2 at, float strength) {
        blasts[nextBlast] = new Vector4(at.x, at.y, Time.time, strength);
        nextBlast = (nextBlast + 1) % blasts.Length;
        Shader.SetGlobalVectorArray(BlastsId, blasts);
    }

    // JuiceRoot > JuiceCoordinator > Enable Cave Dressing
    public static bool Visible {
        get => visible;
        set {
            if (visible == value) return;
            visible = value;
            foreach (var rock in all) foreach (var r in rock.renderers) if (r != null) r.enabled = value;
        }
    }

    // Open floor points of every rock in the level (bubble vents pick from these)
    public static void CollectFloors(List<Vector2> into) {
        foreach (var rock in all) into.AddRange(rock.floors);
    }

    void OnEnable() {
        all.Add(this);
        CaveBiome.Changed += Rebuild;
        if (started) Build();
    }

    // Start, not OnEnable: every rock of the layout exists by now, so overlaps can be found
    void Start() {
        started = true;
        Build();
    }

    void OnDisable() {
        all.Remove(this);
        CaveBiome.Changed -= Rebuild;
        Clear();
    }

    // The biome changed while the level runs
    void Rebuild() {
        if (!started) return;
        Clear();
        Build();
    }

    void Clear() {
        foreach (var o in owned) if (o != null) Destroy(o);
        owned.Clear();
        renderers.Clear();
        outline.Clear();
        floors.Clear();
    }

    void Build() {
        shape = GetComponent<PolygonCollider2D>();
        if (shape.pathCount == 0 || edgeMaterial == null || floraMaterial == null) return;
        Physics2D.SyncTransforms();

        var path = shape.GetPath(0);
        float area = 0f;
        corners = new Vector2[path.Length];
        for (int i = 0; i < path.Length; i++) {
            corners[i] = transform.TransformPoint(path[i] + shape.offset);
        }
        for (int i = 0; i < corners.Length; i++) {
            Vector2 a = corners[i], b = corners[(i + 1) % corners.Length];
            area += a.x * b.y - b.x * a.y;
        }
        if (area < 0f) System.Array.Reverse(corners); // counter-clockwise, so outward is always to the right

        look = CaveBiome.Look;
        Kelp = look.kelp; Grass = look.grass; Vine = look.vine; Stem = look.stem; Aqua = look.glowA; Violet = look.glowB;
        TintRock();
        SampleOutline();
        BuildEdge();
        BuildFlora();
    }

    // =================================================================================================
    // Outline
    // =================================================================================================

    void SampleOutline() {
        int count = corners.Length;
        var near = new List<int>();
        bool gap = true;
        for (int i = 0; i < count; i++) {
            Vector2 a = corners[i], b = corners[(i + 1) % count], c = corners[(i + 2) % count];
            float length = Vector2.Distance(a, b);
            if (length < 0.001f) continue;
            if (length > OuterSide) { gap = true; continue; }

            // Only these edges can be closest to a point of this one
            near.Clear();
            for (int j = 0; j < count; j++) {
                if (SegmentsNear(a, b, corners[j], corners[(j + 1) % count], InnerDepth * 2f)) near.Add(j);
            }

            Vector2 n = Outward(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / Step));
            for (int s = 0; s <= steps; s++) {
                Add(Vector2.Lerp(a, b, s / (float)steps), n, near, gap);
                gap = false;
            }

            // Corner: fan the normals, so the strip wraps around it without a wedge missing
            if (Vector2.Distance(b, c) > OuterSide || Vector2.Distance(b, c) < 0.001f) continue;
            Vector2 next = Outward(b, c);
            float turn = Vector2.SignedAngle(n, next);
            int fan = Mathf.FloorToInt(Mathf.Abs(turn) / 18f);
            for (int f = 1; f <= fan; f++) {
                Add(b, Quaternion.Euler(0f, 0f, turn * f / (fan + 1f)) * n, near, false);
            }
        }
        // Close the loop, unless the first or the last edge was skipped (the first sample is then somewhere else on the rock)
        if (outline.Count > 0 && outline[0].p == corners[0] && Vector2.Distance(corners[0], corners[count - 1]) <= OuterSide) {
            var first = outline[0];
            first.gap = false;
            outline.Add(first);
        }

        // Moss follows the slope: average it over the corners, or it would be cut off at every one
        for (int i = 0; i < outline.Count; i++) {
            float sum = 0f, weight = 0f;
            for (int j = Mathf.Max(0, i - 16); j < Mathf.Min(outline.Count, i + 17); j++) {
                float w = 1.6f - Vector2.Distance(outline[i].p, outline[j].p);
                if (w <= 0f) continue;
                sum += outline[j].n.y * w;
                weight += w;
            }
            var s = outline[i];
            s.up = sum / Mathf.Max(0.001f, weight);
            outline[i] = s;
        }
    }

    void Add(Vector2 p, Vector2 n, List<int> near, bool gap) {
        outline.Add(new Sample {
            p = p, n = n, gap = gap,
            exposed = Exposed(p),
            inner = Reach(p, -n, InnerDepth, near),
            outer = Reach(p, n, OuterDepth, near),
        });
    }

    static Vector2 Outward(Vector2 a, Vector2 b) {
        Vector2 d = (b - a).normalized;
        return new Vector2(d.y, -d.x);
    }

    // How far the strip can go along `dir` while p stays the closest outline point. Neighbouring slices then meet
    // but never cross, so the band is never drawn twice in a corner
    float Reach(Vector2 p, Vector2 dir, float max, List<int> near) {
        if (Clear(max)) return max;
        float lo = 0f, hi = max;
        for (int i = 0; i < 6; i++) {
            float mid = (lo + hi) * 0.5f;
            if (Clear(mid)) lo = mid; else hi = mid;
        }
        return lo;

        bool Clear(float s) {
            Vector2 q = p + dir * s;
            float limit = Mathf.Max(0f, s - 0.02f);
            foreach (int j in near) {
                if (SqrDistance(q, corners[j], corners[(j + 1) % corners.Length]) < limit * limit) return false;
            }
            return true;
        }
    }

    static float SqrDistance(Vector2 q, Vector2 a, Vector2 b) {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
        return (a + ab * t - q).sqrMagnitude;
    }

    static bool SegmentsNear(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float range) {
        return Mathf.Min(a.x, b.x) - range <= Mathf.Max(c.x, d.x) && Mathf.Max(a.x, b.x) + range >= Mathf.Min(c.x, d.x)
            && Mathf.Min(a.y, b.y) - range <= Mathf.Max(c.y, d.y) && Mathf.Max(a.y, b.y) + range >= Mathf.Min(c.y, d.y);
    }

    // =================================================================================================
    // Other rocks
    // =================================================================================================

    static readonly Collider2D[] hits = new Collider2D[16];

    // Solid level geometry only: the ship, enemies and consoles all have a Rigidbody2D
    static ContactFilter2D SolidFilter => new() { useLayerMask = true, layerMask = 1 << 0, useTriggers = false };

    static bool IsLevel(Collider2D c) => c.attachedRigidbody == null;

    // 0 inside (or touching) another rock, 1 once it is JointFade away
    float Exposed(Vector2 p) {
        int n = Physics2D.OverlapCircle(p, JointFade, SolidFilter, hits);
        float d = JointFade;
        for (int i = 0; i < n; i++) {
            if (hits[i] == shape || !IsLevel(hits[i])) continue;
            d = Mathf.Min(d, hits[i].OverlapPoint(p) ? 0f : Vector2.Distance(p, hits[i].ClosestPoint(p)));
        }
        return Mathf.SmoothStep(0f, 1f, d / JointFade);
    }

    static bool InRock(Vector2 p) {
        int n = Physics2D.OverlapPoint(p, SolidFilter, hits);
        for (int i = 0; i < n; i++) if (IsLevel(hits[i])) return true;
        return false;
    }

    // =================================================================================================
    // Edge strip
    // =================================================================================================

    void BuildEdge() {
        var verts = new List<Vector3>();
        var data = new List<Vector4>();
        var ups = new List<Vector2>();
        var before = new List<Vector4>();
        var after = new List<Vector4>();
        var tris = new List<int>();
        Vector2 origin = transform.position;
        for (int i = 0; i < outline.Count; i++) {
            var s = outline[i];
            Vector4 back = Neighbours(i, -1, origin), ahead = Neighbours(i, 1, origin);
            verts.Add(s.p - s.n * s.inner - origin);
            verts.Add(s.p - origin);
            verts.Add(s.p + s.n * s.outer - origin);
            data.Add(new Vector4(-s.inner, s.exposed, s.n.x, s.n.y));
            data.Add(new Vector4(0f, s.exposed, s.n.x, s.n.y));
            data.Add(new Vector4(s.outer, s.exposed, s.n.x, s.n.y));
            for (int k = 0; k < 3; k++) { ups.Add(new Vector2(s.up, 0f)); before.Add(back); after.Add(ahead); }
            if (s.gap || i == 0) continue;
            int v = i * 3;
            for (int row = 0; row < 2; row++) {
                tris.Add(v - 3 + row); tris.Add(v - 2 + row); tris.Add(v + row);
                tris.Add(v + row); tris.Add(v - 2 + row); tris.Add(v + 1 + row);
            }
        }
        var mesh = NewMesh("CaveEdge", verts.Count);
        mesh.SetVertices(verts);
        mesh.SetUVs(0, data);
        mesh.SetUVs(1, ups);
        mesh.SetUVs(2, before);
        mesh.SetUVs(3, after);
        mesh.SetTriangles(tris, 0);
        Show(mesh, edgeMaterial, EdgeOrder, 0f);
    }

    // Two points just outside the outline, about 0.6 and 1.6 units along it. CaveEdge checks if the crew can see them, so the
    // break-out shrinks to nothing at a corner where a shadow starts (a shadow starts at the collider and would cut into it)
    Vector4 Neighbours(int i, int step, Vector2 origin) {
        Vector2 near = Walk(0.6f), far = Walk(1.6f);
        return new Vector4(near.x, near.y, far.x, far.y);

        Vector2 Walk(float distance) {
            int at = i, last = outline.Count - 1;
            bool closed = outline[0].p == outline[last].p;
            for (float walked = 0f; walked < distance;) {
                if (closed && at == (step > 0 ? last : 0)) at = last - at; // the same point, at the other end of the list
                int next = at + step;
                if (next < 0 || next > last || outline[Mathf.Max(at, next)].gap) break;
                walked += Vector2.Distance(outline[at].p, outline[next].p);
                at = next;
            }
            return outline[at].p + outline[at].n * 0.1f - origin; // close, or a grazing shadow passes under it
        }
    }

    static readonly int ColorId = Shader.PropertyToID("_Color"), RimId = Shader.PropertyToID("_RimColor"), MossId = Shader.PropertyToID("_MossColor");

    // Only with a biome, so without one the shared materials stay in charge
    MaterialPropertyBlock RockBlock() {
        if (CaveBiome.Current == null) return null;
        var block = new MaterialPropertyBlock();
        block.SetColor(ColorId, look.rockTint);
        block.SetColor(RimId, look.rim);
        block.SetColor(MossId, look.moss);
        return block;
    }

    void TintRock() {
        if (TryGetComponent(out MeshRenderer face)) face.SetPropertyBlock(RockBlock());
    }

    Mesh NewMesh(string meshName, int vertexCount) {
        var mesh = new Mesh { name = meshName, hideFlags = HideFlags.DontSave };
        if (vertexCount > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        owned.Add(mesh);
        return mesh;
    }

    void Show(Mesh mesh, Material material, int order, float margin) {
        mesh.RecalculateBounds();
        var bounds = mesh.bounds;
        bounds.Expand(margin); // the shader moves the plants
        mesh.bounds = bounds;

        var go = new GameObject(mesh.name) { hideFlags = HideFlags.DontSave, layer = gameObject.layer };
        owned.Add(go);
        go.transform.SetParent(transform, false);
        go.transform.SetPositionAndRotation(transform.position, Quaternion.identity); // meshes are unrotated, in world units
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        if (order == EdgeOrder) r.SetPropertyBlock(RockBlock());
        r.sortingOrder = order;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.enabled = visible;
        renderers.Add(r);
    }

    // =================================================================================================
    // Plants
    // =================================================================================================

    // Read from the biome in Build
    Color Kelp, Grass, Vine, Stem, Aqua, Violet;
    CaveBiome look;

    readonly List<Vector3> fVerts = new();
    readonly List<Color> fColors = new();
    readonly List<Vector4> fShape = new();
    readonly List<Vector2> fKind = new();
    readonly List<int> fTris = new();
    System.Random rng;

    float Rand(float a, float b) => a + (b - a) * (float)rng.NextDouble();

    void BuildFlora() {
        fVerts.Clear(); fColors.Clear(); fShape.Clear(); fKind.Clear(); fTris.Clear();
        // Same rock, same plants, every time
        rng = new System.Random(Mathf.RoundToInt(corners[0].x * 10f) * 73856093 ^ Mathf.RoundToInt(corners[0].y * 10f) * 19349663 ^ corners.Length);
        var goals = FindObjectsByType<GoalZone>();

        float next = 0f, walked = 0f;
        for (int i = 1; i < outline.Count; i++) {
            var s = outline[i];
            if (s.gap) continue;
            walked += Vector2.Distance(outline[i - 1].p, s.p);
            if (s.exposed < 0.98f || NearGoal(goals, s.p)) continue;
            if (s.n.y > 0.75f) floors.Add(s.p);
            if (walked < next) continue;
            next = walked + Rand(0.5f, 1.3f) / Mathf.Max(0.05f, floraDensity);
            if (floraDensity > 0f) Plant(s);
        }
        PolypColonies(goals);
        if (fTris.Count == 0) return;

        var mesh = NewMesh("CaveFlora", fVerts.Count);
        mesh.SetVertices(fVerts);
        mesh.SetColors(fColors);
        mesh.SetUVs(0, fShape);
        mesh.SetUVs(1, fKind);
        mesh.SetTriangles(fTris, 0);
        Show(mesh, floraMaterial, FloraOrder, 6f);
    }

    bool NearGoal(GoalZone[] goals, Vector2 p) {
        foreach (var g in goals) if (Vector2.Distance(g.transform.position, p) < goalClearance) return true;
        return false;
    }

    // What grows here depends on the slope, in patches with bare rock between them
    void Plant(in Sample s) {
        float patch = Mathf.PerlinNoise(s.p.x * 0.09f + 31.7f, s.p.y * 0.09f + 12.3f);
        float other = Mathf.PerlinNoise(s.p.x * 0.07f + 5.1f, s.p.y * 0.07f + 77.9f);
        if (look.growth == CaveBiome.Growth.Crystal) { PlantCrystals(s, patch, other); return; }
        if (look.growth == CaveBiome.Growth.Ember) { PlantEmbers(s, patch, other); return; }
        if (s.n.y > 0.5f) {
            if (patch > 0.52f) KelpPlant(s.p, s.n, Rand(2.8f, 5f) + 5f * (patch - 0.5f));
            else if (other > 0.56f) TubeWorms(s.p, s.n);
            if (patch > 0.36f) GrassTuft(s.p, s.n, Rand(0.7f, 1.6f));
        } else if (s.n.y < -0.45f) {
            if (patch > 0.42f) HangingVine(s.p, Rand(1.8f, 4.2f) + 5f * Mathf.Max(0f, patch - 0.5f));
            else if (other > 0.6f && rng.NextDouble() < 0.5) Polyp(s.p, s.n, Rand(0.3f, 0.8f), Rand(0.5f, 0.85f), Aqua, 0.8f);
        } else {
            if (other > 0.58f && rng.NextDouble() < 0.6) Polyp(s.p, s.n, Rand(0.4f, 1.1f), Rand(0.5f, 1f), patch > 0.5f ? Violet : Aqua, 0.9f);
            else if (patch > 0.45f) GrassTuft(s.p, (s.n + Vector2.up * 0.8f).normalized, Rand(0.4f, 1f));
        }
    }

    // Crystal reef: shard clusters on every side, a little luminous grass between them, drops of light under the ceilings
    void PlantCrystals(in Sample s, float patch, float other) {
        bool floor = s.n.y > 0.5f, ceiling = s.n.y < -0.45f;
        if (patch > 0.47f && rng.NextDouble() < 0.62) CrystalCluster(s.p, s.n, (floor ? 1.5f : ceiling ? 1.25f : 1.05f) + 3.4f * (patch - 0.47f), other > 0.55f ? Violet : Aqua);
        else if (floor && patch > 0.34f) GrassTuft(s.p, s.n, Rand(0.6f, 1.3f));
        else if (ceiling && other > 0.45f) HangingVine(s.p, Rand(1.4f, 3.4f));
        else if (other > 0.6f && rng.NextDouble() < 0.5) Polyp(s.p, s.n, Rand(0.3f, 0.9f), Rand(0.45f, 0.8f), Aqua, 0.9f);
    }

    // Volcanic rift: black spires with glowing tips, red-plumed worms, molten drops
    void PlantEmbers(in Sample s, float patch, float other) {
        bool floor = s.n.y > 0.5f, ceiling = s.n.y < -0.45f;
        if (floor) {
            if (patch > 0.5f && rng.NextDouble() < 0.5) Spire(s.p, s.n, Rand(1.6f, 3.2f) + 4f * (patch - 0.5f), 1f);
            else if (other > 0.5f) TubeWorms(s.p, s.n);
        } else if (ceiling) {
            if (patch > 0.45f && rng.NextDouble() < 0.5) Spire(s.p, s.n, Rand(1f, 2.6f), 0.7f);
        } else if (other > 0.6f && rng.NextDouble() < 0.4) Polyp(s.p, s.n, Rand(0.2f, 0.6f), Rand(0.4f, 0.8f), Aqua, 0.9f);
    }

    void CrystalCluster(Vector2 p, Vector2 n, float size, Color color) {
        bool hero = rng.NextDouble() < 0.16; // now and then a really big one
        if (hero) size *= 1.9f;
        int shards = rng.Next(3, 7);
        for (int i = 0; i < shards; i++) {
            float lean = (i - (shards - 1) * 0.5f) / shards * 95f + Rand(-9f, 9f);
            Vector2 dir = Quaternion.Euler(0f, 0f, lean) * n;
            float length = Fit(p, dir, size * Rand(0.65f, 1.25f) * Mathf.Lerp(1.15f, 0.6f, Mathf.Abs(lean) / 55f));
            if (length <= 0f) continue;
            Shard(p - n * 0.45f, dir, length + 0.45f, length * Rand(0.1f, 0.16f) + 0.05f, Color.Lerp(color, Violet == color ? Aqua : Violet, Rand(0f, 0.18f)), Rand(0.45f, 0.85f));
        }
        if (rng.NextDouble() < 0.5) Orb(p + n * 0.35f, size * 0.9f, color, 0f, p.x, 0.5f); // light at its foot
    }

    void Spire(Vector2 p, Vector2 n, float length, float glow) {
        Vector2 dir = (n * 1.4f + (n.y >= 0f ? Vector2.up : Vector2.down) + Vector2.right * Rand(-0.3f, 0.3f)).normalized;
        length = Fit(p, dir, length);
        if (length <= 0f) return;
        Color rock = new Color(0.16f, 0.12f, 0.13f) * Rand(0.8f, 1.3f);
        rock.a = 1f;
        float width = length * Rand(0.13f, 0.2f) + 0.12f;
        Shard(p - n * 0.5f, dir, length + 0.5f, width, rock, 0f);
        if (rng.NextDouble() < 0.6) Shard(p - n * 0.5f + new Vector2(width * Rand(-1.6f, 1.6f), 0f), Quaternion.Euler(0f, 0f, Rand(-18f, 18f)) * dir, length * Rand(0.4f, 0.7f) + 0.5f, width * 0.7f, rock * 0.85f + Color.black * 0.15f, 0f);
        Orb(p - n * 0.5f + dir * (length + 0.42f), Rand(0.45f, 0.85f), rng.NextDouble() < 0.7 ? Aqua : Violet, 0f, p.x * 2f, glow);
    }

    // A faceted crystal: a lit half, a shaded half and a pointed tip. Rigid, so it doesn't sway
    void Shard(Vector2 root, Vector2 dir, float length, float halfWidth, Color color, float glow) {
        Vector2 across = new(dir.y, -dir.x), origin = transform.position;
        Vector2 shoulder = root + dir * (length * 0.72f), tip = root + dir * length + across * (halfWidth * Rand(-0.5f, 0.5f));
        float ridge = Rand(-0.35f, 0.35f) * halfWidth;
        Color dark = Color.Lerp(color, new Color(color.r * 0.25f, color.g * 0.25f, color.b * 0.4f), 0.75f), light = Color.Lerp(color, Color.white, glow > 0f ? 0.1f : 0.3f);
        Half(-1f, light, 1f);
        Half(1f, dark, 0.45f);

        void Half(float side, Color c, float shine) {
            int k = fVerts.Count;
            Vert(root + across * (halfWidth * 0.75f * side), c * 0.35f, 0f);
            Vert(root + across * ridge, c * 0.35f, 0f);
            Vert(shoulder + across * (halfWidth * side), c, 0.75f * shine);
            Vert(shoulder + across * ridge, c, 0.75f * shine);
            Vert(tip, Color.Lerp(c, Color.white, 0.3f), shine * 1.3f);
            fTris.Add(k); fTris.Add(k + 1); fTris.Add(k + 2);
            fTris.Add(k + 2); fTris.Add(k + 1); fTris.Add(k + 3);
            fTris.Add(k + 2); fTris.Add(k + 3); fTris.Add(k + 4);
        }

        void Vert(Vector2 at, Color c, float shine) {
            c.a = 1f;
            fVerts.Add(at - origin);
            fColors.Add(c);
            fShape.Add(new Vector4(0f, 0f, 0f, root.x)); // x = 0: no soft edge, no bending
            fKind.Add(new Vector2(0f, glow * shine));
        }
    }

    // Every loose cave light (not the ship's, the goal's or a beacon's) gets a glowing colony on the closest rock
    void PolypColonies(GoalZone[] goals) {
        foreach (var light in FindObjectsByType<Light2D>()) {
            if (light.lightType != Light2D.LightType.Point || light.blendStyleIndex != 0 || light.GetComponentInParent<Rigidbody2D>() != null
                || light.GetComponentInParent<GoalZone>() != null || light.GetComponentInParent<Beacon>() != null) continue;
            Vector2 at = light.transform.position;
            float mine = Vector2.Distance(at, shape.ClosestPoint(at));
            bool closest = mine < 15f;
            foreach (var rock in all) {
                if (rock != this && rock.shape != null && Vector2.Distance(at, rock.shape.ClosestPoint(at)) < mine) closest = false;
                if (rock != this && rock.shape == null && rock.TryGetComponent(out PolygonCollider2D c) && Vector2.Distance(at, c.ClosestPoint(at)) < mine) closest = false;
            }
            if (!closest) continue;

            Color c0 = light.color;
            c0 /= Mathf.Max(0.01f, c0.maxColorComponent);
            foreach (var s in outline) {
                float d = Vector2.Distance(s.p, at);
                if (s.exposed < 0.98f || d > mine + 6f || NearGoal(goals, s.p)) continue;
                float close = 1f - Mathf.Clamp01((d - mine) / 6f);
                if (rng.NextDouble() > 0.14f + 0.3f * close) continue;
                Polyp(s.p, s.n, Rand(0.3f, 0.9f) + 1.5f * close * Rand(0.2f, 1f), Rand(0.5f, 0.9f) + 0.8f * close * Rand(0.3f, 1f), c0, 0.9f);
            }
        }
    }

    // Shortens a plant that would reach into a rock. 0 = no room
    static float Fit(Vector2 root, Vector2 dir, float length) {
        for (float l = length; l > 0.8f; l *= 0.7f) {
            if (!InRock(root + dir * l) && !InRock(root + dir * (l * 0.55f))) return l;
        }
        return 0f;
    }

    void KelpPlant(Vector2 p, Vector2 n, float length) {
        Vector2 dir = (Vector2.up * 1.6f + n * 0.5f + Vector2.right * Rand(-0.25f, 0.25f)).normalized;
        length = Fit(p + n * 0.3f, dir, length);
        if (length <= 0f) return;
        float phase = p.x * 0.35f + Rand(0f, 1.5f), curve = Rand(-0.5f, 0.5f), flex = length / 4f;
        Color c = Shade(Kelp);
        Ribbon(p - n * 0.4f, dir, length, 0.2f, 7, curve, c * 0.8f, c * 1.25f, 0f, flex, phase, 0f);
        int leaves = Mathf.RoundToInt(length * 2.4f);
        for (int i = 1; i <= leaves; i++) {
            float v = i / (leaves + 0.5f);
            float side = i % 2 == 0 ? 1f : -1f;
            Vector2 across = new(dir.y, -dir.x);
            Vector2 at = p - n * 0.4f + dir * (length * v) + across * (curve * v * v);
            Vector2 leaf = (dir * 0.75f + across * side).normalized;
            float size = Rand(0.95f, 1.5f) * Mathf.Lerp(1.1f, 0.6f, v);
            Ribbon(at, leaf, size, 0.21f, 4, 0.25f * side, c, c * 1.5f, flex * v * v, flex * v * v + 0.12f, phase, 0f, true);
        }
    }

    void GrassTuft(Vector2 p, Vector2 dir, float length) {
        int blades = rng.Next(3, 6);
        for (int i = 0; i < blades; i++) {
            Vector2 d = Quaternion.Euler(0f, 0f, Rand(-32f, 32f)) * dir;
            float l = length * Rand(0.6f, 1.1f);
            Color c = Shade(Grass);
            Ribbon(p - dir * 0.3f + new Vector2(Rand(-0.35f, 0.35f), 0f), d, l + 0.3f, 0.11f, 3, Rand(-0.2f, 0.2f), c * 0.7f, c * 1.3f, 0f, l * 0.22f, p.x + Rand(0f, 1f), 0f);
        }
    }

    void TubeWorms(Vector2 p, Vector2 n) {
        int tubes = rng.Next(2, 5);
        Color tip = rng.NextDouble() < 0.7 ? Aqua : Violet;
        for (int i = 0; i < tubes; i++) {
            Vector2 dir = (Vector2.up + n + Vector2.right * Rand(-0.45f, 0.45f)).normalized;
            float length = Fit(p, dir, Rand(0.9f, 2.1f));
            if (length <= 0f) continue;
            Vector2 root = p - n * 0.3f + new Vector2(Rand(-0.45f, 0.45f), 0f);
            float phase = p.x + i, flex = 0.12f * length;
            Color c = Shade(Stem);
            Ribbon(root, dir, length + 0.3f, 0.16f, 3, 0f, c * 0.6f, c, 0f, flex, phase, 0f, false, 0.85f);
            Vector2 top = root + dir * (length + 0.3f);
            for (int k = -1; k <= 1; k++) { // plume
                Vector2 d = Quaternion.Euler(0f, 0f, k * 34f) * dir;
                Ribbon(top, d, 0.42f, 0.11f, 2, 0f, tip * 0.6f, tip, flex, flex + 0.06f, phase, 0.45f);
            }
        }
    }

    void HangingVine(Vector2 p, float length) {
        Vector2 dir = (Vector2.down + Vector2.right * Rand(-0.08f, 0.08f)).normalized;
        length = Fit(p + Vector2.down * 0.3f, dir, length);
        if (length <= 0f) return;
        float phase = p.x * 0.4f + Rand(0f, 1f), flex = length / 4.5f, curve = Rand(-0.35f, 0.35f);
        Color c = Shade(Vine);
        Vector2 root = p - dir * 0.6f, across = new(dir.y, -dir.x);
        Ribbon(root, dir, length + 0.6f, 0.11f, 6, curve, c * 0.8f, c * 1.1f, 0f, flex, phase, 0f);
        int leaves = Mathf.RoundToInt(length * 1.8f);
        for (int i = 1; i <= leaves; i++) {
            float v = i / (leaves + 0.3f), side = i % 2 == 0 ? 1f : -1f;
            Vector2 at = root + dir * ((length + 0.6f) * v) + across * (curve * v * v);
            Ribbon(at, (dir * 0.6f + across * side).normalized, Rand(0.5f, 0.85f), 0.15f, 3, 0f, c, c * 1.4f, flex * v * v, flex * v * v + 0.05f, phase, 0f, true);
        }
        if (rng.NextDouble() < 0.22) Orb(root + dir * (length + 0.7f) + across * curve, Rand(0.45f, 0.65f), Aqua, flex, phase, 0.8f);
    }

    void Polyp(Vector2 p, Vector2 n, float length, float size, Color color, float glow) {
        Vector2 dir = (Quaternion.Euler(0f, 0f, Rand(-28f, 28f)) * n);
        if (InRock(p + dir * (length + 0.4f))) return;
        float phase = p.y + Rand(0f, 3f), flex = 0.1f * length;
        Color c = Color.Lerp(Shade(Stem), color, 0.4f);
        Ribbon(p - n * 0.4f, dir, length + 0.4f, 0.09f, 3, Rand(-0.15f, 0.15f), c * 0.6f, c, 0f, flex, phase, 0.1f, false, 0.6f);
        Orb(p - n * 0.4f + dir * (length + 0.4f), size, color, flex, phase, glow);
    }

    Color Shade(Color c) {
        float k = Rand(0.75f, 1.2f);
        return new Color(c.r * k * Rand(0.85f, 1.15f), c.g * k, c.b * k * Rand(0.85f, 1.15f), 1f);
    }

    // A tapered strip. w0/w1 = how much the base and the tip give in to the current
    void Ribbon(Vector2 root, Vector2 dir, float length, float halfWidth, int segments, float curve, Color c0, Color c1,
                float w0, float w1, float phase, float glow, bool leaf = false, float endWidth = 0.1f) {
        Vector2 across = new(dir.y, -dir.x), origin = transform.position;
        int first = fVerts.Count;
        for (int i = 0; i <= segments; i++) {
            float v = i / (float)segments;
            float width = halfWidth * (leaf ? 0.25f + Mathf.Sin(Mathf.Min(1f, v * 1.15f + 0.1f) * Mathf.PI) : Mathf.Lerp(1f, endWidth, v * v));
            Vector2 mid = root + dir * (length * v) + across * (curve * v * v) - origin;
            Color c = Color.Lerp(c0, c1, v);
            c.a = 1f;
            for (int side = -1; side <= 1; side += 2) {
                fVerts.Add(mid + across * (width * side));
                fColors.Add(c);
                fShape.Add(new Vector4(side, v, Mathf.Lerp(w0, w1, v * v), phase));
                fKind.Add(new Vector2(0f, glow * v));
            }
            if (i == 0) continue;
            int k = first + i * 2;
            fTris.Add(k - 2); fTris.Add(k - 1); fTris.Add(k);
            fTris.Add(k); fTris.Add(k - 1); fTris.Add(k + 1);
        }
    }

    // A glowing bulb with a halo. The bulb is 40 % of `radius`
    void Orb(Vector2 center, float radius, Color color, float flex, float phase, float glow) {
        Vector2 origin = transform.position;
        int k = fVerts.Count;
        for (int i = 0; i < 4; i++) {
            var corner = new Vector2(i % 2 * 2 - 1, i / 2 * 2 - 1);
            fVerts.Add(center + corner * radius - origin);
            fColors.Add(new Color(color.r, color.g, color.b, 1f));
            fShape.Add(new Vector4(corner.x, corner.y, flex, phase));
            fKind.Add(new Vector2(1f, glow));
        }
        fTris.Add(k); fTris.Add(k + 2); fTris.Add(k + 1);
        fTris.Add(k + 1); fTris.Add(k + 2); fTris.Add(k + 3);
    }
}

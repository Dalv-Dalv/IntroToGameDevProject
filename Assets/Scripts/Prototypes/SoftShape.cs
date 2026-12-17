using UnityEngine;

// A filled, animated silhouette for the prototype creatures and hazards: dark body, glowing rim, soft outer edge. Give it a new
// outline every frame and it redraws. Colors are in the vertices, so all shapes share JuiceVfx's unlit sprite material.
// HDR glow isn't possible here (vertex colors stop at 1): use ProtoGlow sprites for anything that should bloom.
public class SoftShape {
    const int Rings = 4; // inner fill, rim start, rim end, feather
    static readonly int MainTexId = Shader.PropertyToID("_MainTex");

    public readonly GameObject gameObject;
    public readonly Transform transform;
    readonly Mesh mesh;
    readonly MeshRenderer renderer;
    readonly int count;
    readonly Vector3[] verts;
    readonly Color[] colors;

    public bool Visible { get => renderer.enabled; set => renderer.enabled = value; }
    public int SortingOrder { set => renderer.sortingOrder = value; }

    public SoftShape(string name, Transform parent, int points, int sortingOrder) {
        count = points;
        gameObject = new GameObject(name) { layer = parent != null ? parent.gameObject.layer : 0 };
        transform = gameObject.transform;
        transform.SetParent(parent, false);
        mesh = new Mesh { name = "SoftShape " + name, hideFlags = HideFlags.DontSave };
        mesh.MarkDynamic();
        verts = new Vector3[1 + points * Rings];
        colors = new Color[verts.Length];
        var tris = new int[points * 3 + points * 6 * (Rings - 1)];
        int t = 0;
        for (int i = 0; i < points; i++) {
            int j = (i + 1) % points;
            tris[t++] = 0; tris[t++] = 1 + i; tris[t++] = 1 + j;
            for (int r = 0; r < Rings - 1; r++) {
                int a = 1 + r * points + i, b = 1 + r * points + j, c = a + points, d = b + points;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }
        }
        mesh.vertices = verts;
        mesh.triangles = tris;
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = JuiceVfx.SpriteMaterial;
        // The sprite material gets its texture from a SpriteRenderer. A plain mesh has to bring one, or it samples the previous sprite's
        var block = new MaterialPropertyBlock();
        block.SetTexture(MainTexId, Texture2D.whiteTexture);
        renderer.SetPropertyBlock(block);
        renderer.sortingOrder = sortingOrder;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // outline: either winding, local units. The rim grows inward from it, so the silhouette keeps its size
    public void Draw(Vector2[] outline, Vector2 center, Color core, Color body, Color rim, float rimWidth, float feather = 0.07f) {
        float turn = 0f;
        for (int i = 0; i < count; i++) {
            Vector2 a = outline[i], b = outline[(i + 1) % count];
            turn += a.x * b.y - b.x * a.y;
        }
        float sign = turn >= 0f ? 1f : -1f;
        verts[0] = center;
        colors[0] = core;
        Color clear = rim;
        clear.a = 0f;
        for (int i = 0; i < count; i++) {
            Vector2 d = outline[(i + 1) % count] - outline[(i + count - 1) % count];
            Vector2 n = d.sqrMagnitude > 1e-8f ? new Vector2(d.y, -d.x).normalized * sign : Vector2.zero; // outward
            Vector2 p = outline[i];
            verts[1 + i] = p - n * rimWidth;
            verts[1 + count + i] = p - n * (rimWidth * 0.55f);
            verts[1 + count * 2 + i] = p;
            verts[1 + count * 3 + i] = p + n * feather;
            colors[1 + i] = body;
            colors[1 + count + i] = rim;
            colors[1 + count * 2 + i] = rim;
            colors[1 + count * 3 + i] = clear;
        }
        mesh.vertices = verts;
        mesh.colors = colors;
        mesh.RecalculateBounds();
    }

    // Meshes aren't collected with their object
    public void Release() {
        if (mesh != null) Object.Destroy(mesh);
    }
}

// Small factories shared by the prototypes
public static class ProtoGlow {
    // HDR sprite that blooms; null sprite without JuiceRoot
    public static SpriteRenderer Sprite(string name, Transform parent, Sprite sprite, int order) {
        var go = new GameObject(name) { layer = parent != null ? parent.gameObject.layer : 0 };
        go.transform.SetParent(parent, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingOrder = order;
        return sr;
    }

    // JuiceCoordinator reads an enemy's color and size from its first SpriteRenderer (hit and death effects scale with it).
    // Call this before adding any glow sprites: a hidden one with the right values
    public static void Identity(GameObject root, Color color, float radius) {
        var sr = Sprite("Identity", root.transform, JuiceVfx.HaloSprite, 0);
        sr.transform.SetAsFirstSibling();
        if (sr.sprite != null) sr.transform.localScale = Vector3.one * (2f * radius / Mathf.Max(0.01f, sr.sprite.bounds.size.x));
        sr.color = color;
        sr.enabled = false;
    }

    public static SpriteRenderer Halo(string name, Transform parent, int order) => Sprite(name, parent, JuiceVfx.HaloSprite, order);

    // Soft glowing line in world space (tentacles, chains, water ribbons)
    public static LineRenderer Line(string name, Transform parent, int points, float width, float glow, int order) {
        var go = new GameObject(name) { layer = parent != null ? parent.gameObject.layer : 0 };
        go.transform.SetParent(parent, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = JuiceVfx.LineMaterial(glow);
        line.positionCount = points;
        line.useWorldSpace = true;
        line.widthMultiplier = width;
        line.numCapVertices = 2;
        line.textureMode = LineTextureMode.Stretch;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.sortingOrder = order;
        return line;
    }

    public static Color Fade(Color c, float alpha) => new(c.r, c.g, c.b, alpha);

    // Near enough to the camera to be worth drawing effects for
    public static bool OnScreen(Vector2 p, float margin = 8f) {
        var cam = Camera.main;
        if (cam == null) return false;
        Vector2 d = p - (Vector2)cam.transform.position;
        float h = cam.orthographicSize + margin;
        return Mathf.Abs(d.y) < h && Mathf.Abs(d.x) < cam.orthographicSize * cam.aspect + margin;
    }
}

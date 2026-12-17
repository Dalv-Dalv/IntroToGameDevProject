using System.Collections.Generic;
using UnityEngine;

// Deep-sea backdrop, added as a child of the gameplay camera by JuiceCoordinator (only in scenes with a LevelManager).
// Purely visual: no colliders, no physics, no Light2D. It always stays behind gameplay: the sandbox uses
// sorting orders -100 to -96, real levels -90 to -76 (above the cave Background at -95, behind the rocks and plants at -11).
// Two independent parts (see Attach):
// - BACKDROP. Sandbox (JuiceTestScene): an opaque abyssal gradient (deep teal at the top -> near-black) and a few soft
//   swaying light shafts. Real levels (JuiceRoot > JuiceCoordinator > enableLevelBackdrop): a brighter, see-through
//   gradient that slides with the ship's height in the level, so going up means going toward the light, plus two parallax
//   layers of misty cavern silhouettes and a slow mist layer. Unlit: the vision mask alone decides what is visible.
// - AMBIENT PARTICLES (JuiceRoot > JuiceCoordinator > enableAmbientParticles): transparent.
//   Parallax layers, each a ParticleSystem driven with SetParticles: a fixed set of particles whose positions are
//   wrapped around the camera view, so nothing is ever spawned or destroyed:
//     far marine snow (parallax 0.12, tiny, dim) · plankton clouds (0.3, varied shapes, carried by the current)
//     · near rising bubbles (0.5, always round) · near grit (0.6, streaks along the ship's velocity; grows with speed).
//   Plus 2-4 bubble vents on the cave floors of real levels.
// Parallax p = how much of the camera's motion the layer shows on screen (0 = glued to the screen, 1 = world-fixed).
[DefaultExecutionOrder(1100)] // after JuiceCamera, so the wrap uses this frame's camera pose
public class JuiceAbyss : MonoBehaviour {
    public const int SortingOrder = -100;
    const int LevelBackdropOrder = -90, LevelAmbientOrder = -78;

    [Header("Gradient")]
    [SerializeField] Color top = new(0.02f, 0.16f, 0.2f);
    [SerializeField] Color middle = new(0.012f, 0.06f, 0.1f);
    [SerializeField] Color bottom = new(0.004f, 0.012f, 0.03f);

    [Header("Real levels: water at the top and bottom of the level (linear colors)")]
    [SerializeField] Color levelTop = new(0.016f, 0.115f, 0.135f);
    [SerializeField] Color levelMiddle = new(0.007f, 0.05f, 0.078f);
    [SerializeField] Color levelBottom = new(0.0015f, 0.009f, 0.024f);
    [Tooltip("How much of the cave Background the water hides")]
    [SerializeField, Range(0f, 1f)] float waterOpacity = 0.8f;
    [SerializeField] float farParallax = 0.1f;
    [SerializeField] float midParallax = 0.28f;
    [SerializeField, Range(0f, 1f)] float farSilhouette = 0.4f;
    [SerializeField, Range(0f, 1f)] float midSilhouette = 0.6f;
    [SerializeField, Range(0f, 1f)] float mist = 0.16f;

    [Header("Particles (parallax, count)")]
    [SerializeField] float snowParallax = 0.12f;
    [SerializeField] int snowCount = 130;
    [SerializeField] float planktonParallax = 0.3f;
    [SerializeField] int planktonCount = 90;
    [SerializeField] int planktonClouds = 7;
    [SerializeField] float nearParallax = 0.5f;
    [SerializeField] int nearCount = 22;
    [SerializeField] float gritParallax = 0.6f;
    [SerializeField] int gritCount = 34;
    [SerializeField] int shaftCount = 4;
    [SerializeField] float speedForFullStretch = 22f;

    class Layer {
        public ParticleSystem ps;
        public ParticleSystem.Particle[] particles;
        public Vector2[] home;     // position inside the wrap tile
        public Vector2[] drift;    // own velocity (units/s)
        public Vector2[] push;     // extra velocity from a blast, fades out
        public float[] size, phase, twinkle, spin;
        public Color[] color;
        public float parallax;
        public Vector2 offset;     // accumulated drift of the whole layer
    }

    Camera cam;
    Sprite gradientSprite, shaftSprite;
    SpriteRenderer gradient;
    SpriteRenderer[] shafts;
    float[] shaftSeed;
    Layer snow, plankton, near, grit;
    Vector2 smoothedVelocity;
    Vector2 tile; // wrap tile size (view + margin)

    bool sandbox, ambient;
    GameObject backdropRoot;
    SpriteRenderer farRock, midRock, mistLayer;
    readonly List<Object> owned = new();
    float depthBottom, depthTop = 1f;

    // Noise is slow to make, so these are kept for the whole Play session. No DontSave flag: it would also keep Unity from
    // unloading them after Play Mode (always null-check, they can be gone in the next session)
    static Texture2D farTex, midTex, mistTex, planktonTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        farTex = midTex = mistTex = planktonTex = null;
        current = null;
    }

    static JuiceAbyss current;

    void OnEnable() => current = this;
    void OnDisable() { if (current == this) current = null; }

    // A pressure wave: everything drifting within `radius` is thrown outward at up to `speed`
    public static void Push(Vector2 at, float radius, float speed) {
        if (current == null || !current.ambient || current.cam == null) return;
        foreach (var l in new[] { current.snow, current.plankton, current.near, current.grit }) {
            if (l == null) continue;
            for (int i = 0; i < l.home.Length; i++) {
                Vector2 d = (Vector2)l.particles[i].position - at;
                float near = 1f - d.magnitude / radius;
                if (near > 0f) l.push[i] += d.normalized * (speed * near);
            }
        }
    }

    public static JuiceAbyss Attach(Camera cam, bool sandbox, bool ambient) {
        if (cam == null) return null;
        var existing = cam.GetComponentInChildren<JuiceAbyss>(true);
        if (existing != null) return existing;
        var go = new GameObject("JuiceAbyss");
        go.SetActive(false); // configure before Awake runs
        go.transform.SetParent(cam.transform, false);
        var abyss = go.AddComponent<JuiceAbyss>();
        abyss.sandbox = sandbox;
        abyss.ambient = ambient;
        go.SetActive(true);
        return abyss;
    }

    void Awake() {
        cam = GetComponentInParent<Camera>();
        if (cam == null || JuiceVfx.HaloTexture == null) { enabled = false; return; }
        // In front of the camera, inside its clip range (2D sorting decides the draw order, not z)
        transform.localPosition = new Vector3(0f, 0f, Mathf.Min(cam.farClipPlane * 0.5f, 500f));
        transform.localRotation = Quaternion.identity;

        backdropRoot = new GameObject("Backdrop");
        backdropRoot.transform.SetParent(transform, false);
        if (sandbox) {
            cam.backgroundColor = bottom; // shown only if the gradient were ever missing
            BuildGradient(bottom, middle, top, 1f, SortingOrder);
            BuildShafts(SortingOrder + 1);
        } else {
            if (CaveBiome.Current != null) UseBiome(CaveBiome.Current);
            BuildGradient(levelBottom, levelMiddle, levelTop, waterOpacity, LevelBackdropOrder);
            BuildShafts(LevelBackdropOrder + 2);
            BuildSilhouettes();
            BuildUnderGlow();
            FindDepthRange();
            CaveBiome.Changed += Rebuild;
        }
        if (!ambient) return;

        // Note: tile must exist before Seed places particles inside it
        tile = ViewSize() * 1.25f;
        int order = sandbox ? SortingOrder + 2 : LevelAmbientOrder;
        snow = BuildLayer("MarineSnow", JuiceVfx.GlowMaterial(JuiceVfx.HaloTexture, sandbox ? 1f : Look.snowGlow), snowCount, snowParallax, order, false);
        plankton = BuildLayer("Plankton", JuiceVfx.GlowMaterial(PlanktonTexture(), 1f), planktonCount, planktonParallax, order + 1, false);
        near = BuildLayer("NearBubbles", JuiceVfx.GlowMaterial(JuiceVfx.BubbleTexture, 1f), nearCount, nearParallax, order + 2, false);
        grit = BuildLayer("NearGrit", JuiceVfx.GlowMaterial(JuiceVfx.HaloTexture, 1f), gritCount, gritParallax, order + 2, true);
        UseShapes(plankton.ps);
        Seed(snow, i => {
            snow.size[i] = Random.Range(0.12f, 0.3f) * (sandbox ? 1f : Look.snowSize);
            float rise = sandbox ? -0.3f : Look.snowRise;
            snow.drift[i] = new Vector2(Random.Range(-0.15f, 0.15f) * Mathf.Max(1f, Mathf.Abs(rise)), rise * Random.Range(0.5f, 1.6f)); // sinks slowly
            float g = Random.Range(0.35f, 0.7f);
            Color flake = sandbox ? new Color(0.7f, 0.85f, 0.95f) : Look.snow;
            snow.color[i] = new Color(flake.r * g, flake.g * g, flake.b * g, Mathf.Clamp01(Random.Range(0.2f, 0.4f) * (sandbox ? 1f : Look.snowStrength)));
        });

        // Loose clouds carried by one shared current, so they stay together; each cloud is one kind of creature
        var centers = new Vector2[Mathf.Max(1, planktonClouds)];
        for (int i = 0; i < centers.Length; i++) centers[i] = new Vector2(Random.Range(-0.5f, 0.5f) * tile.x, Random.Range(-0.5f, 0.5f) * tile.y);
        Seed(plankton, i => {
            int cloud = i % centers.Length;
            Vector2 spread = new Vector2(Gauss(), Gauss() * 0.45f) * 6.5f;
            plankton.home[i] = centers[cloud] + (Vector2)(Quaternion.Euler(0f, 0f, cloud * 47f % 50f - 25f) * spread);
            plankton.drift[i] = new Vector2(0.55f, 0.12f);
            plankton.size[i] = Random.Range(0.3f, 0.95f);
            plankton.spin[i] = Random.Range(-18f, 18f);
            Color c = cloud % 4 == 3 ? Look.planktonC : cloud % 2 == 0 ? Look.planktonA : Look.planktonB;
            c = Color.Lerp(new Color(0.45f, 0.75f, 0.75f), c, Look.planktonVivid); // muted: the neon is for gameplay
            plankton.color[i] = new Color(c.r, c.g, c.b, Random.Range(0.18f, 0.5f));
            plankton.twinkle[i] = Random.Range(0.3f, 0.8f);
        });
        Seed(near, i => {
            near.size[i] = Random.Range(0.3f, 0.85f);
            near.drift[i] = new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(1.2f, 3f));
            near.color[i] = new Color(Look.bubbles.r, Look.bubbles.g, Look.bubbles.b, Random.Range(0.2f, 0.45f));
        });
        Seed(grit, i => {
            grit.size[i] = Random.Range(0.14f, 0.32f);
            grit.drift[i] = Random.insideUnitCircle * 0.4f;
            grit.color[i] = new Color(0.5f, 0.7f, 0.75f, Random.Range(0.15f, 0.4f));
        });
    }

    // ---------- Biomes ----------

    static CaveBiome Look => CaveBiome.Look;
    SpriteRenderer underGlow;

    void UseBiome(CaveBiome b) {
        levelTop = b.waterTop;
        levelMiddle = b.waterMiddle;
        levelBottom = b.waterBottom;
        waterOpacity = b.waterOpacity;
    }

    // A wide glow just below the view, as if something molten lay under the level
    void BuildUnderGlow() {
        if (Look.underGlow.a <= 0f) return;
        underGlow = MakeSprite("UnderGlow", JuiceVfx.HaloSprite, LevelBackdropOrder + 5);
    }

    // The biome changed while the level runs: start over
    void Rebuild() {
        if (cam == null) return;
        var camera = cam;
        bool particles = ambient;
        gameObject.SetActive(false);
        transform.SetParent(null); // so Attach doesn't find this one
        Destroy(gameObject);
        Attach(camera, false, particles);
    }

    void OnDestroy() {
        CaveBiome.Changed -= Rebuild;
        foreach (var o in owned) if (o != null) Destroy(o);
    }

    static float Gauss() => (Random.value + Random.value + Random.value) * 2f - 3f; // about -3 to 3, mostly near 0

    // The level runs from the ship's start to the goal; the water is darkest at the lower end
    void FindDepthRange() {
        var level = LevelManager.Instance;
        float start = level != null && level.Ship != null ? level.Ship.position.y : 0f;
        var goal = FindAnyObjectByType<GoalZone>();
        float end = goal != null ? goal.transform.position.y : start + 150f;
        depthBottom = Mathf.Min(start, end);
        depthTop = Mathf.Max(Mathf.Max(start, end), depthBottom + 40f);
    }

    Vector2 ViewSize() {
        float h = cam.orthographic ? cam.orthographicSize * 2f : 60f;
        return new Vector2(h * cam.aspect, h);
    }

    // ---------- Build ----------

    void BuildGradient(Color low, Color mid, Color high, float opacity, int order) {
        const int n = 256;
        var gradientTex = new Texture2D(4, n, TextureFormat.RGBAHalf, false) { name = "JuiceAbyssGradient", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[4 * n];
        for (int y = 0; y < n; y++) {
            float v = y / (n - 1f); // 0 bottom, 1 top
            Color c = v > 0.55f ? Color.Lerp(mid, high, Mathf.SmoothStep(0f, 1f, (v - 0.55f) / 0.45f))
                                : Color.Lerp(low, mid, Mathf.SmoothStep(0f, 1f, v / 0.55f));
            c.a = opacity;
            for (int x = 0; x < 4; x++) px[y * 4 + x] = c;
        }
        gradientTex.SetPixels(px);
        gradientTex.Apply(false, true);
        gradientSprite = Sprite.Create(gradientTex, new Rect(0, 0, 4, n), new Vector2(0.5f, 0.5f), 4f);
        owned.Add(gradientTex);
        owned.Add(gradientSprite);
        gradient = MakeSprite("Gradient", gradientSprite, order);
    }

    // A soft vertical beam: brightest at the top, fading out with depth, soft horizontal edges
    void BuildShafts(int order) {
        const int w = 64, h = 128;
        var shaftTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "JuiceLightShaft", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++) {
            float v = y / (h - 1f);
            float depthFade = Mathf.Pow(v, 1.6f) * Mathf.SmoothStep(1f, 0.85f, v);
            for (int x = 0; x < w; x++) {
                float u = (x + 0.5f) / w * 2f - 1f;
                float edge = Mathf.Exp(-u * u * 4.5f) * Mathf.Clamp01((1f - Mathf.Abs(u)) * 6f);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(edge * depthFade) * 255f));
            }
        }
        shaftTex.SetPixels32(px);
        shaftTex.Apply(false, true);
        shaftSprite = Sprite.Create(shaftTex, new Rect(0, 0, w, h), new Vector2(0.5f, 1f), h); // pivot at the top
        owned.Add(shaftTex);
        owned.Add(shaftSprite);
        shafts = new SpriteRenderer[shaftCount];
        shaftSeed = new float[shaftCount];
        for (int i = 0; i < shaftCount; i++) {
            shafts[i] = MakeSprite("LightShaft" + i, shaftSprite, order);
            shaftSeed[i] = Random.Range(0f, 100f);
        }
    }

    // Two tiling layers of distant cavern walls and a mist layer between them
    void BuildSilhouettes() {
        if (farTex == null) farTex = NoiseTexture("JuiceCavernFar", 160, 6, 4, 3, 5.3f, 0.5f, 0.12f);
        if (midTex == null) midTex = NoiseTexture("JuiceCavernMid", 320, 5, 3, 4, 41.9f, 0.56f, 0.045f);
        if (mistTex == null) mistTex = NoiseTexture("JuiceMist", 80, 2, 4, 3, 87.1f, 0.3f, 0.6f);
        farRock = MakeTiled("CavernFar", farTex, 120f, LevelBackdropOrder + 1);
        mistLayer = MakeTiled("Mist", mistTex, 130f, LevelBackdropOrder + 3);
        midRock = MakeTiled("CavernMid", midTex, 104f, LevelBackdropOrder + 4);
    }

    // White, shape in alpha: tiling noise cut at `threshold` over a `softness` wide edge
    static Texture2D NoiseTexture(string name, int size, int cellsX, int cellsY, int octaves, float seed, float threshold, float softness) {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Repeat };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++) {
            for (int x = 0; x < size; x++) {
                float u = x / (float)size, v = y / (float)size;
                float bend = TilingNoise(u, v, cellsX, cellsY, seed + 13f) - 0.5f; // bends the walls, so they don't look like blobs
                float n = 0f, weight = 0.5f, sum = 0f;
                for (int o = 0; o < octaves; o++) {
                    int f = 1 << o;
                    n += weight * TilingNoise(u + bend * 0.16f, v + bend * 0.1f, cellsX * f, cellsY * f, seed + o * 7f);
                    sum += weight;
                    weight *= 0.5f;
                }
                px[y * size + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.SmoothStep(0f, 1f, (n / sum - threshold) / softness + 0.5f)));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return tex;
    }

    // Smooth value noise on a wrapping lattice of cellsX x cellsY
    static float TilingNoise(float u, float v, int cellsX, int cellsY, float seed) {
        float x = Mathf.Repeat(u, 1f) * cellsX, y = Mathf.Repeat(v, 1f) * cellsY;
        int x0 = (int)x, y0 = (int)y;
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        int x1 = (x0 + 1) % cellsX, y1 = (y0 + 1) % cellsY;
        x0 %= cellsX;
        y0 %= cellsY;
        return Mathf.Lerp(Mathf.Lerp(Lattice(x0, y0), Lattice(x1, y0), fx), Mathf.Lerp(Lattice(x0, y1), Lattice(x1, y1), fx), fy);

        float Lattice(int ix, int iy) {
            uint h = (uint)(ix * 374761393 + iy * 668265263 + (int)(seed * 1000f) * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }

    // A repeating sprite, `units` wide per repeat. UpdateTiled keeps it covering the view
    SpriteRenderer MakeTiled(string name, Texture2D tex, float units, int order) {
        var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width / units, 0, SpriteMeshType.FullRect);
        owned.Add(sprite);
        var sr = MakeSprite(name, sprite, order);
        sr.drawMode = SpriteDrawMode.Tiled;
        return sr;
    }

    // 2x2 shapes, so plankton doesn't read as stars: speck, bent filament, cluster, tiny jelly
    static Texture2D PlanktonTexture() {
        if (planktonTex != null) return planktonTex;
        const int cell = 64;
        planktonTex = new Texture2D(cell * 2, cell * 2, TextureFormat.RGBA32, false) { name = "JuicePlankton", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[cell * cell * 4];
        for (int y = 0; y < cell * 2; y++) {
            for (int x = 0; x < cell * 2; x++) {
                float u = (x % cell + 0.5f) / cell * 2f - 1f, v = (y % cell + 0.5f) / cell * 2f - 1f;
                float a = (x / cell + y / cell * 2) switch {
                    0 => Blob(u, v, 0f, 0f, 0.3f),
                    1 => Mathf.Exp(-Mathf.Pow((v - 0.35f * Mathf.Sin(u * 3.4f)) / 0.1f, 2f)) * Mathf.Clamp01((0.8f - Mathf.Abs(u)) * 3f),
                    2 => Mathf.Max(Blob(u, v, -0.35f, 0.1f, 0.2f), Mathf.Max(0.8f * Blob(u, v, 0.15f, -0.28f, 0.15f), 0.6f * Blob(u, v, 0.38f, 0.3f, 0.12f))),
                    _ => Jelly(u, v),
                };
                a *= Mathf.Clamp01((1f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) * 6f);
                px[y * cell * 2 + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(a)));
            }
        }
        planktonTex.SetPixels32(px);
        planktonTex.Apply(false, true);
        return planktonTex;

        static float Blob(float u, float v, float cx, float cy, float r) => Mathf.Exp(-((u - cx) * (u - cx) + (v - cy) * (v - cy)) / (r * r));

        static float Jelly(float u, float v) {
            float r = Mathf.Sqrt(u * u + (v - 0.15f) * (v - 0.15f));
            float bell = v > 0.1f ? Mathf.Exp(-Mathf.Pow((r - 0.42f) / 0.09f, 2f)) + 0.35f * Mathf.Clamp01((0.42f - r) * 6f) : 0f;
            float tails = v <= 0.12f && v > -0.75f ? Mathf.Exp(-Mathf.Pow((Mathf.Abs(u + 0.06f * Mathf.Sin(v * 9f)) - 0.2f) / 0.05f, 2f)) * (v + 0.75f) : 0f;
            return bell + 0.8f * tails;
        }
    }

    static void UseShapes(ParticleSystem ps) {
        var sheet = ps.textureSheetAnimation;
        sheet.enabled = true;
        sheet.numTilesX = sheet.numTilesY = 2;
        sheet.frameOverTime = 0f;
        sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f); // picked by each particle's seed
    }

    SpriteRenderer MakeSprite(string name, Sprite sprite, int order) {
        var go = new GameObject(name);
        go.transform.SetParent(backdropRoot.transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingOrder = order;
        return sr;
    }

    Layer BuildLayer(string name, Material mat, int count, float parallax, int order, bool stretch) {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.maxParticles = count;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startSize3D = true;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.sortingOrder = order;
        // The grit layer streaks along the ship's velocity: Stretch mode reads each particle's velocity, and the
        // system is paused, so that velocity only shapes the sprite and never moves it (we place every particle)
        r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        if (stretch) {
            r.lengthScale = 1f;
            r.velocityScale = 0.12f;
        }
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        ps.Pause();

        return new Layer {
            ps = ps, parallax = parallax,
            particles = new ParticleSystem.Particle[count],
            home = new Vector2[count], drift = new Vector2[count], push = new Vector2[count], size = new float[count],
            phase = new float[count], twinkle = new float[count], spin = new float[count], color = new Color[count],
        };
    }

    void Seed(Layer l, System.Action<int> init) {
        for (int i = 0; i < l.home.Length; i++) {
            l.home[i] = new Vector2(Random.Range(-0.5f, 0.5f) * tile.x, Random.Range(-0.5f, 0.5f) * tile.y);
            l.phase[i] = Random.Range(0f, 100f);
            l.twinkle[i] = 1f;
            init(i);
            var p = new ParticleSystem.Particle {
                startLifetime = 1e6f, remainingLifetime = 1e6f,
                startColor = l.color[i], startSize3D = Vector3.one * l.size[i],
                randomSeed = (uint)Random.Range(1, int.MaxValue),
            };
            l.particles[i] = p;
        }
    }

    // ---------- Update ----------

    void LateUpdate() {
        if (cam == null) return;
        float dt = Time.deltaTime; // scaled: the backdrop holds still during hitstop too
        float t = Time.time;
        Vector2 view = ViewSize();
        tile = new Vector2(Mathf.Max(tile.x, view.x * 1.25f), Mathf.Max(tile.y, view.y * 1.25f));
        Vector2 camPos = cam.transform.position;

        bool show = sandbox || JuiceCoordinator.LevelBackdropOn;
        if (backdropRoot.activeSelf != show) backdropRoot.SetActive(show);
        if (show) UpdateBackdrop(view, t, camPos);
        if (!ambient) return;

        Vector2 shipVel = Vector2.zero;
        if (LevelManager.Instance != null && LevelManager.Instance.Ship != null) shipVel = LevelManager.Instance.Ship.linearVelocity;
        if (dt > 0f) smoothedVelocity = Vector2.Lerp(smoothedVelocity, shipVel, 1f - Mathf.Exp(-4f * dt));
        float speed01 = Mathf.Clamp01(smoothedVelocity.magnitude / speedForFullStretch);

        UpdateLayer(snow, camPos, dt, t, 0f);
        UpdateLayer(plankton, camPos, dt, t, 0f);
        UpdateLayer(near, camPos, dt, t, 0f);
        UpdateLayer(grit, camPos, dt, t, speed01);
        if (!sandbox) UpdateVents(view, camPos, dt);
    }

    void UpdateBackdrop(Vector2 view, float t, Vector2 camPos) {
        // Cover the view (also during camera roll + zoom punch)
        const float cover = 1.15f;
        // Levels see only part of the gradient: the lower part at the start, the upper part near the surface end
        float height01 = sandbox ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(depthBottom, depthTop, camPos.y));
        float stretch = sandbox ? 1f : 1.6f;
        gradient.transform.localScale = new Vector3(view.x * cover / (gradientSprite.rect.width / gradientSprite.pixelsPerUnit),
                                                    view.y * cover * stretch / (gradientSprite.rect.height / gradientSprite.pixelsPerUnit), 1f);
        gradient.transform.localPosition = new Vector3(0f, (0.5f - height01) * (stretch - 1f) * view.y * cover, 0f);
        UpdateShafts(view, t, sandbox ? 1f : Mathf.Lerp(0.45f, 1.1f, height01));
        if (sandbox) return;

        // Far walls fade into the water, near ones stand out darker
        Color water = Color.Lerp(levelMiddle, levelTop, height01);
        UpdateTiled(farRock, view, camPos * farParallax, Tint(water * 0.3f, farSilhouette));
        UpdateTiled(midRock, view, camPos * midParallax, Tint(water * 0.16f + levelBottom * 0.5f, midSilhouette));
        UpdateTiled(mistLayer, view, camPos * ((farParallax + midParallax) * 0.5f) + new Vector2(-0.9f, 0.15f) * t, Tint(water * 2.2f + new Color(0.01f, 0.03f, 0.03f), mist));

        if (underGlow != null) {
            Vector2 size = underGlow.sprite.bounds.size;
            float breathe = 1f + 0.12f * Mathf.Sin(t * 0.55f) + 0.05f * Mathf.Sin(t * 1.7f);
            underGlow.transform.localScale = new Vector3(view.x * 1.7f / size.x, view.y * 1.05f * breathe / size.y, 1f);
            underGlow.transform.localPosition = new Vector3(Mathf.Sin(t * 0.07f) * view.x * 0.12f, -view.y * 0.56f, 0f);
            Color glow = Look.underGlow;
            glow.a *= breathe * Mathf.Lerp(1f, 0.55f, height01);
            underGlow.color = glow;
        }

        static Color Tint(Color linear, float alpha) { // sprite tints are gamma, the water colors linear
            Color c = linear.gamma;
            c.a = alpha;
            return c;
        }
    }

    void UpdateTiled(SpriteRenderer layer, Vector2 view, Vector2 scroll, Color color) {
        Vector2 unit = layer.sprite.bounds.size;
        layer.size = new Vector2(Repeats(view.x, unit.x), Repeats(view.y, unit.y)) * unit;
        layer.transform.localPosition = new Vector3(Wrap(-scroll.x, unit.x), Wrap(-scroll.y, unit.y), 0f);
        layer.color = color;

        // Always odd. The pattern starts at the layer's corner, so going from 2 to 3 repeats (the speed zoom did) would jump it by half a
        // repeat. Covers the view + 15 % at any scroll position
        static float Repeats(float view, float size) => 2f * Mathf.Ceil(view * 1.15f / (2f * size)) + 1f;
        static float Wrap(float v, float size) => Mathf.Repeat(v + size * 0.5f, size) - size * 0.5f;
    }

    // ---------- Bubble vents (real levels) ----------

    const int MaxVents = 4;
    const float VentSpacing = 32f;
    List<Vector2> vents;
    float ventWait = 0.3f;
    readonly float[] ventTimer = new float[MaxVents];

    void UpdateVents(Vector2 view, Vector2 camPos, float dt) {
        if (vents == null) {
            ventWait -= dt;
            if (ventWait > 0f) return; // the rocks dress themselves in their first frame
            PickVents();
        }
        var ship = LevelManager.Instance != null ? LevelManager.Instance.Ship : null;
        for (int i = 0; i < vents.Count; i++) {
            Vector2 off = vents[i] - camPos;
            if (Mathf.Abs(off.x) > view.x * 0.55f || Mathf.Abs(off.y) > view.y * 0.75f) continue;
            // Bubbles draw over the ship, so a vent right under the hull pauses
            if (ship != null && Mathf.Abs(ship.position.x - vents[i].x) < 11f && ship.position.y > vents[i].y && ship.position.y - vents[i].y < 24f) continue;
            ventTimer[i] -= dt;
            if (ventTimer[i] > 0f) continue;
            // Puffs: a stream for a while, then a pause
            bool puffing = Mathf.Sin(Time.time * 0.8f + i * 2.1f) > -0.35f;
            ventTimer[i] = puffing ? Random.Range(0.05f, 0.14f) : 0.4f;
            if (puffing) JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, vents[i] + new Vector2(Random.Range(-0.35f, 0.35f), 0.2f), Vector2.up, 24f, 1, Random.Range(3f, 7f),
                                       new Color(0.6f, 0.85f, 0.9f, 0.7f), Random.Range(0.25f, 0.75f), Random.Range(1.6f, 2.8f));
        }
    }

    void PickVents() {
        vents = new List<Vector2>();
        var spots = new List<Vector2>();
        CaveDressing.CollectFloors(spots);
        for (int tries = 0; tries < 60 && vents.Count < MaxVents && spots.Count > 0; tries++) {
            Vector2 p = spots[Random.Range(0, spots.Count)];
            if (vents.TrueForAll(v => Vector2.Distance(v, p) > VentSpacing)) vents.Add(p);
        }
    }

    void UpdateShafts(Vector2 view, float t, float strength) {
        for (int i = 0; i < shafts.Length; i++) {
            float s = shaftSeed[i];
            // Spread across the top edge, drifting slowly with a hint of parallax
            float baseX = ((i + 0.5f) / shafts.Length - 0.5f) * view.x * 1.1f;
            float x = baseX + Mathf.Sin(t * 0.05f + s) * view.x * 0.08f;
            var tr = shafts[i].transform;
            tr.localPosition = new Vector3(x, view.y * 0.62f, 0f);
            tr.localRotation = Quaternion.Euler(0f, 0f, -14f + Mathf.Sin(t * 0.18f + s) * 6f);
            float width = view.x * (0.12f + 0.06f * Mathf.Sin(s * 3.7f));
            tr.localScale = new Vector3(width / (shaftSprite.rect.width / shaftSprite.pixelsPerUnit) * (1f + 0.1f * Mathf.Sin(t * 0.3f + s)),
                                        view.y * 1.35f / (shaftSprite.rect.height / shaftSprite.pixelsPerUnit), 1f);
            float a = 0.05f + 0.035f * (0.5f + 0.5f * Mathf.Sin(t * 0.25f + s * 1.3f));
            Color beam = sandbox ? new Color(0.45f, 0.95f, 0.9f) : Look.lightShafts;
            shafts[i].color = new Color(beam.r, beam.g, beam.b, a * strength * (sandbox ? 1f : Look.shaftStrength));
        }
    }

    // speed01 > 0 only for the grit layer: its alpha and streak length grow with the ship's speed
    void UpdateLayer(Layer l, Vector2 camPos, float dt, float t, float speed01) {
        float speedAlpha = Mathf.Lerp(1f, 1.7f, speed01), pushDrag = Mathf.Exp(-2.5f * dt);
        Vector3 streak = speed01 > 0f ? (Vector3)(smoothedVelocity * Mathf.Lerp(0.3f, 1f, speed01)) : Vector3.zero;

        for (int i = 0; i < l.home.Length; i++) {
            if (dt > 0f) {
                // Gentle current: own drift + a slow wobble
                l.home[i] += (l.drift[i] + l.push[i] + new Vector2(Mathf.Sin(t * 0.7f + l.phase[i]) * 0.25f, 0f)) * dt;
                l.push[i] *= pushDrag;
            }
            // On-screen offset follows only `parallax` of the camera's motion
            Vector2 rel = l.home[i] - camPos * l.parallax;
            rel.x = Mathf.Repeat(rel.x + tile.x * 0.5f, tile.x) - tile.x * 0.5f;
            rel.y = Mathf.Repeat(rel.y + tile.y * 0.5f, tile.y) - tile.y * 0.5f;

            ref var p = ref l.particles[i];
            p.position = new Vector3(camPos.x + rel.x, camPos.y + rel.y, 0f);

            Color c = l.color[i];
            float tw = 1f;
            if (l == plankton) tw = 0.65f + 0.35f * Mathf.Sin(t * l.twinkle[i] + l.phase[i]); // breathes, doesn't blink
            c.a = Mathf.Clamp01(c.a * tw * speedAlpha);
            p.startColor = c;

            p.startSize3D = new Vector3(l.size[i], l.size[i], 1f);
            p.velocity = streak;
            p.rotation = l.spin[i] * t + l.phase[i] * 3.6f;
            p.remainingLifetime = 1e6f;
        }
        l.ps.SetParticles(l.particles, l.particles.Length);
    }
}

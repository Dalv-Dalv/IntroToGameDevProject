using UnityEngine;

// Deep-sea backdrop, added as a child of the gameplay camera by JuiceCoordinator (only in scenes with a LevelManager).
// Purely visual: no colliders, no physics, no Light2D. It always stays behind gameplay: the sandbox uses
// sorting orders -100 to -96, real levels -78 to -76 (above the cave Background at -81, behind CaveRock at -10).
// Two independent parts (see Attach):
// - BACKDROP, sandbox only (JuiceTestScene): an opaque abyssal gradient (deep teal at the top -> near-black) and a few
//   soft swaying light shafts. Real levels never get it, so it can't cover or clash with the team's map art/lighting.
// - AMBIENT PARTICLES (JuiceRoot > JuiceCoordinator > enableAmbientParticles): transparent, no opaque quad.
//   3 parallax layers, each a ParticleSystem driven with SetParticles: a fixed set of particles whose positions are
//   wrapped around the camera view, so nothing is ever spawned or destroyed:
//     far marine snow (parallax 0.05, tiny, dim) · mid bioluminescent plankton (0.15, turquoise/violet twinkle, drift)
//     · near rising bubbles and particulate (0.5, streak along the ship's velocity; alpha and stretch grow with speed).
// Parallax p = how much of the camera's motion the layer shows on screen (0 = glued to the screen, 1 = world-fixed).
[DefaultExecutionOrder(1100)] // after JuiceCamera, so the wrap uses this frame's camera pose
public class JuiceAbyss : MonoBehaviour {
    public const int SortingOrder = -100;
    const int LevelAmbientOrder = -78;

    [Header("Gradient")]
    [SerializeField] Color top = new(0.02f, 0.16f, 0.2f);
    [SerializeField] Color middle = new(0.012f, 0.06f, 0.1f);
    [SerializeField] Color bottom = new(0.004f, 0.012f, 0.03f);

    [Header("Layers (parallax, count)")]
    [SerializeField] float snowParallax = 0.05f;
    [SerializeField] int snowCount = 250;
    [SerializeField] float planktonParallax = 0.15f;
    [SerializeField] int planktonCount = 120;
    [SerializeField] float nearParallax = 0.5f;
    [SerializeField] int nearCount = 60;
    [SerializeField] int shaftCount = 4;
    [SerializeField] float speedForFullStretch = 22f;

    class Layer {
        public ParticleSystem ps;
        public ParticleSystem.Particle[] particles;
        public Vector2[] home;     // position inside the wrap tile
        public Vector2[] drift;    // own velocity (units/s)
        public float[] size, phase, twinkle;
        public Color[] color;
        public float parallax;
        public Vector2 offset;     // accumulated drift of the whole layer
    }

    Camera cam;
    Texture2D gradientTex, shaftTex;
    Sprite gradientSprite, shaftSprite;
    SpriteRenderer gradient;
    SpriteRenderer[] shafts;
    float[] shaftSeed;
    Layer snow, plankton, near;
    Vector2 smoothedVelocity;
    Vector2 tile; // wrap tile size (view + margin)

    bool backdrop, ambient;

    public static JuiceAbyss Attach(Camera cam, bool backdrop, bool ambient) {
        if (cam == null || !backdrop && !ambient) return null;
        var existing = cam.GetComponentInChildren<JuiceAbyss>(true);
        if (existing != null) return existing;
        var go = new GameObject("JuiceAbyss");
        go.SetActive(false); // configure before Awake runs
        go.transform.SetParent(cam.transform, false);
        var abyss = go.AddComponent<JuiceAbyss>();
        abyss.backdrop = backdrop;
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
        if (backdrop) {
            cam.backgroundColor = bottom; // shown only if the gradient were ever missing
            BuildGradient();
            BuildShafts();
        }
        if (!ambient) return;

        var snowMat = JuiceVfx.GlowMaterial(JuiceVfx.HaloTexture, 1f);
        var planktonMat = JuiceVfx.GlowMaterial(JuiceVfx.HaloTexture, 1f);
        var nearMat = JuiceVfx.GlowMaterial(JuiceVfx.BubbleTexture, 1f);
        // Note: tile must exist before Seed places particles inside it
        tile = ViewSize() * 1.25f;
        int order = backdrop ? SortingOrder + 2 : LevelAmbientOrder;
        snow = BuildLayer("MarineSnow", snowMat, snowCount, snowParallax, order, false);
        plankton = BuildLayer("Plankton", planktonMat, planktonCount, planktonParallax, order + 1, false);
        near = BuildLayer("NearBubbles", nearMat, nearCount, nearParallax, order + 2, true);
        Seed(snow, i => {
            snow.size[i] = Random.Range(0.12f, 0.32f);
            snow.drift[i] = new Vector2(Random.Range(-0.15f, 0.15f), Random.Range(-0.5f, -0.15f)); // sinks slowly
            float g = Random.Range(0.35f, 0.7f);
            snow.color[i] = new Color(0.7f * g, 0.85f * g, 0.95f * g, Random.Range(0.25f, 0.55f));
        });
        Seed(plankton, i => {
            plankton.size[i] = Random.Range(0.35f, 0.9f);
            plankton.drift[i] = Random.insideUnitCircle * 0.6f;
            Color c = Random.value < 0.7f ? JuiceVfx.Turquoise : (Random.value < 0.6f ? JuiceVfx.Violet : JuiceVfx.Aqua);
            plankton.color[i] = new Color(c.r, c.g, c.b, Random.Range(0.35f, 0.85f));
            plankton.twinkle[i] = Random.Range(0.6f, 2.2f);
        });
        Seed(near, i => {
            bool bubble = Random.value < 0.55f;
            near.size[i] = bubble ? Random.Range(0.35f, 1.0f) : Random.Range(0.15f, 0.35f);
            near.drift[i] = bubble ? new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(1.2f, 3f)) : Random.insideUnitCircle * 0.4f;
            near.color[i] = bubble ? new Color(0.65f, 0.9f, 1f, Random.Range(0.35f, 0.7f)) : new Color(0.5f, 0.7f, 0.75f, Random.Range(0.2f, 0.45f));
        });
    }

    void OnDestroy() {
        foreach (Object o in new Object[] { gradientTex, shaftTex, gradientSprite, shaftSprite }) if (o != null) Destroy(o);
    }

    Vector2 ViewSize() {
        float h = cam.orthographic ? cam.orthographicSize * 2f : 60f;
        return new Vector2(h * cam.aspect, h);
    }

    // ---------- Build ----------

    void BuildGradient() {
        const int n = 256;
        gradientTex = new Texture2D(4, n, TextureFormat.RGBAHalf, false) { name = "JuiceAbyssGradient", wrapMode = TextureWrapMode.Clamp };
        var px = new Color[4 * n];
        for (int y = 0; y < n; y++) {
            float v = y / (n - 1f); // 0 bottom, 1 top
            Color c = v > 0.55f ? Color.Lerp(middle, top, Mathf.SmoothStep(0f, 1f, (v - 0.55f) / 0.45f))
                                : Color.Lerp(bottom, middle, Mathf.SmoothStep(0f, 1f, v / 0.55f));
            c.a = 1f;
            for (int x = 0; x < 4; x++) px[y * 4 + x] = c;
        }
        gradientTex.SetPixels(px);
        gradientTex.Apply(false, true);
        gradientSprite = Sprite.Create(gradientTex, new Rect(0, 0, 4, n), new Vector2(0.5f, 0.5f), 4f);
        gradient = MakeSprite("Gradient", gradientSprite, SortingOrder);
    }

    // A soft vertical beam: brightest at the top, fading out with depth, soft horizontal edges
    void BuildShafts() {
        const int w = 64, h = 128;
        shaftTex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "JuiceLightShaft", wrapMode = TextureWrapMode.Clamp };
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
        shafts = new SpriteRenderer[shaftCount];
        shaftSeed = new float[shaftCount];
        for (int i = 0; i < shaftCount; i++) {
            shafts[i] = MakeSprite("LightShaft" + i, shaftSprite, SortingOrder + 1);
            shaftSeed[i] = Random.Range(0f, 100f);
        }
    }

    SpriteRenderer MakeSprite(string name, Sprite sprite, int order) {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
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
        // The near layer streaks along the ship's velocity: Stretch mode reads each particle's velocity, and the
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
            home = new Vector2[count], drift = new Vector2[count], size = new float[count],
            phase = new float[count], twinkle = new float[count], color = new Color[count],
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

        if (backdrop) {
            // Cover the view (also during camera roll + zoom punch)
            float cover = 1.15f;
            gradient.transform.localScale = new Vector3(view.x * cover / (gradientSprite.rect.width / gradientSprite.pixelsPerUnit),
                                                        view.y * cover / (gradientSprite.rect.height / gradientSprite.pixelsPerUnit), 1f);
            UpdateShafts(view, t, camPos);
        }
        if (!ambient) return;

        Vector2 shipVel = Vector2.zero;
        if (LevelManager.Instance != null && LevelManager.Instance.Ship != null) shipVel = LevelManager.Instance.Ship.linearVelocity;
        if (dt > 0f) smoothedVelocity = Vector2.Lerp(smoothedVelocity, shipVel, 1f - Mathf.Exp(-4f * dt));
        float speed01 = Mathf.Clamp01(smoothedVelocity.magnitude / speedForFullStretch);

        UpdateLayer(snow, camPos, dt, t, 0f);
        UpdateLayer(plankton, camPos, dt, t, 0f);
        UpdateLayer(near, camPos, dt, t, speed01);
    }

    void UpdateShafts(Vector2 view, float t, Vector2 camPos) {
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
            shafts[i].color = new Color(0.45f, 0.95f, 0.9f, a);
        }
    }

    // speed01 > 0 only for the near layer: its alpha and streak length grow with the ship's speed
    void UpdateLayer(Layer l, Vector2 camPos, float dt, float t, float speed01) {
        float speedAlpha = Mathf.Lerp(1f, 1.7f, speed01);
        Vector3 streak = speed01 > 0f ? (Vector3)(smoothedVelocity * Mathf.Lerp(0.3f, 1f, speed01)) : Vector3.zero;

        for (int i = 0; i < l.home.Length; i++) {
            if (dt > 0f) {
                // Gentle current: own drift + a slow wobble
                l.home[i] += (l.drift[i] + new Vector2(Mathf.Sin(t * 0.7f + l.phase[i]) * 0.25f, 0f)) * dt;
            }
            // On-screen offset follows only `parallax` of the camera's motion
            Vector2 rel = l.home[i] - camPos * l.parallax;
            rel.x = Mathf.Repeat(rel.x + tile.x * 0.5f, tile.x) - tile.x * 0.5f;
            rel.y = Mathf.Repeat(rel.y + tile.y * 0.5f, tile.y) - tile.y * 0.5f;

            ref var p = ref l.particles[i];
            p.position = new Vector3(camPos.x + rel.x, camPos.y + rel.y, 0f);

            Color c = l.color[i];
            float tw = 1f;
            if (l == plankton) tw = 0.45f + 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * l.twinkle[i] + l.phase[i]), 2f);
            c.a = Mathf.Clamp01(c.a * tw * speedAlpha);
            p.startColor = c;

            p.startSize3D = new Vector3(l.size[i], l.size[i], 1f);
            p.velocity = streak;
            p.remainingLifetime = 1e6f;
        }
        l.ps.SetParticles(l.particles, l.particles.Length);
    }
}

using UnityEngine;

// Added at runtime to Camera.main by JuiceCoordinator. Runs after SecondOrderFollower and layers
// trauma shake, directional kick, zoom punch and look-ahead on top of wherever the camera already is.
// Shake blends a slow, heavy sway with a lighter fast rattle (watery weight rather than jitter).
// Each LateUpdate it first removes last frame's offset (unless a follower already rewrote the transform),
// so it works with or without a follower and always returns exactly to rest. Unscaled time: works during hitstop.
// The "vignette" is a code-built screen-edge glow sprite on the camera: a post-processing Vignette only darkens
// toward its color, which is invisible on the black space background.
[DefaultExecutionOrder(1000)]
[RequireComponent(typeof(Camera))]
public class JuiceCamera : MonoBehaviour {
    [Header("Trauma shake (amounts scale with orthographic size)")]
    [SerializeField] float maxShakeOffset = 0.035f; // x ortho size
    [SerializeField] float maxShakeRoll = 2f;       // degrees
    [SerializeField] float traumaDecay = 1.4f;      // per second
    [Tooltip("Heavy, watery sway: the low-frequency layer carries most of the motion.")]
    [SerializeField] float swayFrequency = 3.5f;
    [Tooltip("Fine rattle layered on top for impact detail.")]
    [SerializeField] float rattleFrequency = 15f;
    [SerializeField, Range(0f, 1f)] float rattleAmount = 0.3f;

    [Header("Kick + zoom punch (springs)")]
    [SerializeField] float springFrequency = 3.2f;
    [SerializeField, Range(0f, 1f)] float springDamping = 0.45f;
    [SerializeField] float kickDistance = 0.03f;    // x ortho size, for strength 1

    [Header("Look-ahead toward ship velocity")]
    [SerializeField] bool lookAhead = true;
    [SerializeField] float lookAheadFactor = 0.25f; // seconds of velocity
    [SerializeField] float lookAheadMax = 0.08f;    // x ortho size
    [SerializeField] float lookAheadSharpness = 3f;

    [Header("Vignette pulse (screen-edge glow)")]
    [SerializeField] float vignetteFadePerSecond = 2.5f;
    [SerializeField] float vignetteGlow = 1.4f; // HDR multiplier on the edge color, so it blooms slightly

    public static JuiceCamera Main { get; private set; }

    Camera cam;
    float baseSize;
    float trauma, seed;
    Vector2 kick, kickVelocity;
    float zoom, zoomVelocity;
    Vector2 look;

    bool hasApplied;
    Vector3 appliedOffset, lastPosition;
    float appliedRoll;
    Quaternion lastRotation;

    SpriteRenderer edge;
    Texture2D edgeTexture;
    Sprite edgeSprite;
    Color vignetteColor = Color.red;
    float vignetteAmount, vignettePeak;

    public float BaseSize { get => baseSize; set => baseSize = Mathf.Max(0.01f, value); }
    float Size => cam.orthographic ? baseSize : 10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Main = null;

    // --- Static facades (no-op without a JuiceCamera) ---

    // Add trauma (0-1). Shake strength is trauma squared, so small hits stay subtle.
    public static void Shake(float trauma) {
        if (Main == null || !JuiceCoordinator.Enabled) return;
        Main.trauma = Mathf.Clamp01(Main.trauma + trauma);
    }

    // Shove the camera along `direction` and spring back. strength 1 = kickDistance x ortho size.
    public static void Kick(Vector2 direction, float strength = 1f) {
        if (Main == null || !JuiceCoordinator.Enabled || direction.sqrMagnitude < 1e-6f) return;
        Main.kickVelocity += direction.normalized * (strength * Main.kickDistance * Main.Omega);
    }

    // Briefly change the zoom and spring back. Negative = zoom in (e.g. -0.06 = 6 % closer).
    public static void ZoomPunch(float amount) {
        if (Main == null || !JuiceCoordinator.Enabled) return;
        Main.zoomVelocity += amount * Main.Omega;
    }

    // Pulse a vignette in `color` that fades out. Stronger pulses override weaker ones.
    public static void Vignette(float intensity, Color color) {
        if (Main == null || !JuiceCoordinator.Enabled) return;
        if (intensity < Main.vignettePeak * Main.vignetteAmount) return;
        Main.vignettePeak = Mathf.Clamp01(intensity);
        Main.vignetteAmount = 1f;
        Main.vignetteColor = color;
    }

    float Omega => 2f * Mathf.PI * springFrequency;

    void Awake() {
        cam = GetComponent<Camera>();
        baseSize = cam.orthographicSize;
        seed = Random.value * 100f;
        Main = this;
        BuildEdgeGlow();
    }

    void OnEnable() => Main = this;

    void OnDisable() {
        RemoveAppliedOffset(force: true);
        if (cam != null && cam.orthographic) cam.orthographicSize = baseSize;
        if (edge != null) edge.enabled = false;
    }

    void OnDestroy() {
        if (Main == this) Main = null;
        if (edge != null) Destroy(edge.gameObject);
        if (edgeSprite != null) Destroy(edgeSprite);
        if (edgeTexture != null) Destroy(edgeTexture);
    }

    // Transparent center, soft colored edges; stretched over the view every frame
    void BuildEdgeGlow() {
        const int n = 128;
        edgeTexture = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "JuiceEdgeGlow", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) {
            for (int x = 0; x < n; x++) {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                // Rounded-box distance: hugs the screen edges instead of making an oval
                float d = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 4f) + Mathf.Pow(Mathf.Abs(v), 4f), 0.25f);
                float a = Mathf.Clamp01((d - 0.7f) / 0.3f);
                a *= a; // ease-in: a thin rim that is strongest at the very edge
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        edgeTexture.SetPixels32(px);
        edgeTexture.Apply(false, true);
        edgeSprite = Sprite.Create(edgeTexture, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);

        var go = new GameObject("JuiceEdgeGlow");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, cam.nearClipPlane + 1f);
        edge = go.AddComponent<SpriteRenderer>();
        edge.sprite = edgeSprite;
        if (JuiceVfx.SpriteMaterial != null) edge.sharedMaterial = JuiceVfx.SpriteMaterial;
        edge.sortingOrder = 32000;
        edge.enabled = false;
    }

    void LateUpdate() {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (dt <= 0f) return;

        RemoveAppliedOffset(force: false);
        Vector3 basePosition = transform.position;
        Quaternion baseRotation = transform.rotation;
        float size = Size;

        // Trauma shake (Perlin, so it reads as a rumble rather than white noise)
        // Trauma decays linearly at first and eases into zero, so the tail settles instead of stopping dead
        trauma = Mathf.Max(0f, trauma - traumaDecay * dt * Mathf.Lerp(0.5f, 1f, trauma));
        float s = trauma * trauma;
        float time = Time.unscaledTime;
        Vector2 sway = new Vector2(Noise(seed, time * swayFrequency), Noise(seed + 17.3f, time * swayFrequency));
        Vector2 rattle = new Vector2(Noise(seed + 5.1f, time * rattleFrequency), Noise(seed + 29.9f, time * rattleFrequency));
        Vector2 shake = Vector2.Lerp(sway, rattle, rattleAmount) * (s * maxShakeOffset * size * 1.6f);
        float roll = Noise(seed + 41.7f, time * swayFrequency * 0.7f) * s * maxShakeRoll; // roll only sways

        // Springs, sub-stepped so a slow frame can't blow them up
        int steps = Mathf.CeilToInt(dt / (1f / 120f));
        float h = dt / steps;
        for (int i = 0; i < steps; i++) {
            SpringStep(ref kick.x, ref kickVelocity.x, h);
            SpringStep(ref kick.y, ref kickVelocity.y, h);
            SpringStep(ref zoom, ref zoomVelocity, h);
        }
        SnapToRest(ref kick, ref kickVelocity);
        if (Mathf.Abs(zoom) < 1e-5f && Mathf.Abs(zoomVelocity) < 1e-4f) zoom = zoomVelocity = 0f;

        // Look-ahead toward the ship's velocity
        Vector2 lookTarget = Vector2.zero;
        if (lookAhead && LevelManager.Instance != null && LevelManager.Instance.Ship != null) {
            lookTarget = Vector2.ClampMagnitude(LevelManager.Instance.Ship.linearVelocity * lookAheadFactor, lookAheadMax * size);
        }
        look = Vector2.Lerp(look, lookTarget, 1f - Mathf.Exp(-lookAheadSharpness * dt));

        Vector3 offset = (Vector3)(shake + kick * size + look);
        transform.SetPositionAndRotation(basePosition + offset, baseRotation * Quaternion.Euler(0f, 0f, roll));
        if (cam.orthographic) cam.orthographicSize = Mathf.Max(0.01f, baseSize * (1f + zoom));

        appliedOffset = offset;
        appliedRoll = roll;
        lastPosition = transform.position;
        lastRotation = transform.rotation;
        hasApplied = true;

        UpdateVignette(dt);
    }

    // If nobody moved the camera since our last write, take our offset back out; otherwise a follower already
    // wrote a clean position and there is nothing to remove.
    void RemoveAppliedOffset(bool force) {
        if (!hasApplied) return;
        if (force || transform.position == lastPosition) transform.position -= appliedOffset;
        if (force || transform.rotation == lastRotation) transform.rotation *= Quaternion.Euler(0f, 0f, -appliedRoll);
        hasApplied = false;
    }

    // Smooth Perlin mapped to about [-1, 1]
    static float Noise(float seed, float t) => (Mathf.PerlinNoise(seed, t) - 0.5f) * 2f;

    void SpringStep(ref float x, ref float v, float h) {
        float w = Omega;
        v += (-w * w * x - 2f * springDamping * w * v) * h;
        x += v * h;
    }

    static void SnapToRest(ref Vector2 x, ref Vector2 v) {
        if (x.sqrMagnitude < 1e-10f && v.sqrMagnitude < 1e-8f) {
            x = Vector2.zero;
            v = Vector2.zero;
        }
    }

    void UpdateVignette(float dt) {
        if (edge == null) return;
        vignetteAmount = Mathf.Max(0f, vignetteAmount - vignetteFadePerSecond * dt);
        float w = vignetteAmount * vignetteAmount * (3f - 2f * vignetteAmount) * vignettePeak; // smooth tail
        edge.enabled = w > 0.001f;
        if (!edge.enabled) return;
        float h = cam.orthographic ? cam.orthographicSize * 2f : 20f;
        edge.transform.localScale = new Vector3(h * cam.aspect * 1.08f, h * 1.08f, 1f); // a bit oversized for shake/roll
        Color c = vignetteColor * vignetteGlow;
        c.a = w;
        edge.color = c;
    }
}

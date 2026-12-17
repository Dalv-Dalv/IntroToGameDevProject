using UnityEngine;

// Added at runtime to Camera.main by JuiceCoordinator. Runs after SecondOrderFollower and layers
// trauma shake, directional kick, zoom punch and the speed camera on top of wherever the camera already is.
// Speed camera: looks ahead of the ship, zooms out a little at speed, leans while the ship changes direction, and lets the ship
// surge away on a Hydro-Boost before catching up. Only the camera ever rolls, never the ship.
// Shake is a heavy swing along one axis (the last kick, so it agrees with the hit) with a lighter fast rattle on top. The swing
// restarts with every new jolt, so the same event always moves the picture by the same amount.
// Each LateUpdate it first removes last frame's offset (unless a follower already rewrote the transform),
// so it works with or without a follower and always returns exactly to rest. Unscaled time: works during hitstop.
// Vignette() only forwards to ShipHud, which draws the pulse above the vision mask.
[DefaultExecutionOrder(1000)]
[RequireComponent(typeof(Camera))]
public class JuiceCamera : MonoBehaviour {
    [Header("Trauma shake (amounts scale with orthographic size)")]
    [SerializeField] float maxShakeOffset = 0.09f;  // x ortho size
    [SerializeField] float maxShakeRoll = 1.6f;     // degrees
    [SerializeField] float traumaDecay = 1.4f;      // per second
    [Tooltip("Heavy, watery sway: the low-frequency layer carries most of the motion.")]
    [SerializeField] float swayFrequency = 4.5f;
    [Tooltip("Fine rattle layered on top for impact detail.")]
    [SerializeField] float rattleFrequency = 15f;
    [SerializeField, Range(0f, 1f)] float rattleAmount = 0.35f;

    [Header("Kick + zoom punch (springs)")]
    [SerializeField] float springFrequency = 3.2f;
    [SerializeField, Range(0f, 1f)] float springDamping = 0.45f;
    [SerializeField] float kickDistance = 0.03f;    // x ortho size, for strength 1

    [Header("Speed camera (JuiceRoot > JuiceCoordinator > Enable Speed Camera)")]
    [SerializeField] float cruiseSpeed = 12f;       // the ship's top speed without a boost
    [SerializeField] float lookAheadMax = 0.23f;    // x ortho size, reached at cruise speed
    [SerializeField, Range(0f, 1f)] float lookAheadSteer = 0.3f; // share that follows the steering input instead of the velocity
    [SerializeField] float lookAheadTime = 0.5f;    // seconds to get there
    [SerializeField] float speedZoom = 0.07f;       // zoom-out at cruise speed
    [SerializeField] float speedZoomTime = 0.5f;
    [SerializeField] float steerRoll = 1.6f;        // degrees, while the ship is far from the velocity it steers for
    [SerializeField] float steerRollTime = 0.22f;
    [SerializeField] float maxRoll = 2f;            // steering + shake together
    [SerializeField] float surgeDistance = 0.2f;    // x ortho size the ship gains on the camera in a boost
    [SerializeField] float surgeRise = 0.2f, surgeReturn = 0.8f;

    public static JuiceCamera Main { get; private set; }

    Camera cam;
    float baseSize;
    float trauma, seed, swingTime;
    Vector2 swingAxis = Vector2.up;
    Vector2 kick, kickVelocity;
    float zoom, zoomVelocity;
    Vector2 look, lookVelocity, surgeDir;
    float speedOut, speedOutVelocity, lean, leanVelocity, surgeT = 10f;
    MovementModule movement;
    Vector2 frameToward, frameLook, frameLookVelocity;
    float frameWider, frameOut, frameOutVelocity;
    int frameAsked = -10;

    bool hasApplied;
    Vector3 appliedOffset, lastPosition;
    float appliedRoll;
    Quaternion lastRotation;

    public float BaseSize { get => baseSize; set => baseSize = Mathf.Max(0.01f, value); }
    float Size => cam.orthographic ? baseSize : 10f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Main = null;

    // --- Static facades (no-op without a JuiceCamera) ---

    // Shake by `trauma` (0-1). The picture moves by about trauma squared x maxShakeOffset: 0.3 = 4 px at 1080p, 0.5 = 11 px,
    // 1 = 45 px. Overlapping shakes add up in pixels, not in trauma, so a swarm of small ones can't snowball.
    public static void Shake(float trauma) {
        if (Main == null || !JuiceCoordinator.Enabled || trauma <= 0f) return;
        if (trauma > Main.trauma * 0.7f) {
            Main.swingTime = 0f;
            Main.swingAxis = Random.insideUnitCircle.normalized; // a Kick for the same event overrides it
        }
        Main.trauma = Mathf.Min(1f, Mathf.Sqrt(Main.trauma * Main.trauma + trauma * trauma));
    }

    // Shove the camera along `direction` and spring back. strength 1 = kickDistance x ortho size.
    public static void Kick(Vector2 direction, float strength = 1f) {
        if (Main == null || !JuiceCoordinator.Enabled || direction.sqrMagnitude < 1e-6f) return;
        if (strength > 0.15f && Main.swingTime <= 0f) Main.swingAxis = direction.normalized;
        Main.kickVelocity += direction.normalized * (strength * Main.kickDistance * Main.Omega);
    }

    // Briefly change the zoom and spring back. Negative = zoom in (e.g. -0.06 = 6 % closer).
    public static void ZoomPunch(float amount) {
        if (Main == null || !JuiceCoordinator.Enabled) return;
        Main.zoomVelocity += amount * Main.Omega;
    }

    // Hydro-Boost: the camera hangs back for a moment, so the ship visibly shoots across the screen, then it catches up
    public static void Surge(Vector2 direction) {
        if (Main == null || !JuiceCoordinator.SpeedCameraOn || direction.sqrMagnitude < 1e-6f) return;
        Main.surgeDir = direction.normalized;
        Main.surgeT = 0f;
    }

    // Where a fight is: the camera drifts `toward` it (x ortho size) and shows `wider` more (0.1 = 10 %). Call it every frame while it
    // matters; without calls the camera eases back. Slow on purpose, so it stays on when shake is turned down.
    public static void Frame(Vector2 toward, float wider) {
        if (Main == null || !JuiceCoordinator.Enabled) return;
        Main.frameToward = toward;
        Main.frameWider = wider;
        Main.frameAsked = Time.frameCount;
    }

    // Pulse the screen edges in `color`; fades out. Drawn by ShipHud, so it does nothing in scenes without one.
    public static void Vignette(float intensity, Color color) {
        if (ShipHud.Instance == null || !JuiceCoordinator.Enabled) return;
        ShipHud.Instance.PulseVignette(intensity, color);
    }

    float Omega => 2f * Mathf.PI * springFrequency;

    void Awake() {
        cam = GetComponent<Camera>();
        baseSize = cam.orthographicSize;
        seed = Random.value * 100f;
        Main = this;
    }

    void OnEnable() => Main = this;

    void OnDisable() {
        RemoveAppliedOffset(force: true);
        if (cam != null && cam.orthographic) cam.orthographicSize = baseSize;
    }

    void OnDestroy() {
        if (Main == this) Main = null;
    }

    void LateUpdate() {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (dt <= 0f) return;

        RemoveAppliedOffset(force: false);
        Vector3 basePosition = transform.position;
        Quaternion baseRotation = transform.rotation;
        float size = Size;

        // Trauma decays linearly at first and eases into zero, so the tail settles instead of stopping dead
        trauma = Mathf.Max(0f, trauma - traumaDecay * dt * Mathf.Lerp(0.5f, 1f, trauma));
        float s = trauma * trauma;
        float time = Time.unscaledTime;
        swingTime += dt;
        Vector2 side = new Vector2(-swingAxis.y, swingAxis.x);
        Vector2 sway = swingAxis * Mathf.Sin(swingTime * swayFrequency * 2f * Mathf.PI) + side * (0.5f * Noise(seed, time * swayFrequency));
        Vector2 rattle = new Vector2(Noise(seed + 5.1f, time * rattleFrequency), Noise(seed + 29.9f, time * rattleFrequency));
        Vector2 shake = (sway + rattle * rattleAmount) * (s * maxShakeOffset * size);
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

        Vector2 surge = UpdateSpeedCamera(Mathf.Min(Time.deltaTime, 0.1f));
        bool asked = Time.frameCount - frameAsked < 2;
        if (Time.deltaTime > 0f) {
            float fdt = Mathf.Min(Time.deltaTime, 0.1f), ease = asked ? 0.7f : 1.2f;
            frameLook = Vector2.SmoothDamp(frameLook, asked ? frameToward : Vector2.zero, ref frameLookVelocity, ease, Mathf.Infinity, fdt);
            frameOut = Mathf.SmoothDamp(frameOut, asked ? frameWider : 0f, ref frameOutVelocity, ease, Mathf.Infinity, fdt);
        }
        float comfort = JuiceSettings.Shake; // the slow look-ahead and zoom-out stay, they don't jolt
        roll = Mathf.Clamp(roll + lean, -maxRoll, maxRoll) * comfort;

        Vector3 offset = (Vector3)((shake + (kick + surge) * size) * comfort + (look + frameLook) * size);
        transform.SetPositionAndRotation(basePosition + offset, baseRotation * Quaternion.Euler(0f, 0f, roll));
        if (cam.orthographic) cam.orthographicSize = Mathf.Max(0.01f, baseSize * (1f + zoom * comfort + speedOut + frameOut));

        appliedOffset = offset;
        appliedRoll = roll;
        lastPosition = transform.position;
        lastRotation = transform.rotation;
        hasApplied = true;
    }

    // Follows the ship's motion, so it runs on game time and holds still during hitstop. Returns the boost offset (x ortho size).
    Vector2 UpdateSpeedCamera(float dt) {
        Vector2 velocity = Vector2.zero, steer = Vector2.zero;
        var ship = JuiceCoordinator.SpeedCameraOn && LevelManager.Instance != null ? LevelManager.Instance.Ship : null;
        if (ship != null) {
            if (movement == null || movement.gameObject != ship.gameObject) ship.TryGetComponent(out movement);
            velocity = ship.linearVelocity / cruiseSpeed; // 1 = cruising
            if (movement != null && LevelGate.IsPlaying) steer = Vector2.ClampMagnitude(movement.Thrust, 1f);
        }
        if (dt > 0f) {
            surgeT += dt;
            Vector2 ahead = Vector2.ClampMagnitude(Vector2.Lerp(velocity, steer, lookAheadSteer), 1f) * lookAheadMax;
            if (surgeT > surgeRise) look = Vector2.SmoothDamp(look, ahead, ref lookVelocity, lookAheadTime, Mathf.Infinity, dt); // waits while the ship surges
            speedOut = Mathf.SmoothDamp(speedOut, speedZoom * Mathf.SmoothStep(0f, 1f, velocity.magnitude), ref speedOutVelocity, speedZoomTime, Mathf.Infinity, dt);
            // Leans into a change of direction and levels out once the ship flies where it steers
            float turn = steer.sqrMagnitude > 0.01f ? Mathf.Clamp(steer.x - velocity.x, -1.5f, 1.5f) / 1.5f : 0f;
            lean = Mathf.SmoothDamp(lean, -steerRoll * turn, ref leanVelocity, steerRollTime, Mathf.Infinity, dt);
        }
        if (surgeT >= surgeRise + surgeReturn) return Vector2.zero;
        float k = surgeT < surgeRise ? 1f - Mathf.Pow(1f - surgeT / surgeRise, 2f) : 1f - Mathf.SmoothStep(0f, 1f, (surgeT - surgeRise) / surgeReturn);
        return surgeDir * (-surgeDistance * k);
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
}

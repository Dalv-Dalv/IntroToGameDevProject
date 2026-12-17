using UnityEngine;
using UnityEngine.SceneManagement;

// The only writer of Time.timeScale: hitstop (freeze frames), slow motion and the pause menu.
// Runs on unscaled time. Never touches fixedDeltaTime. Writes timeScale only while it is driving it,
// then hands it back at exactly 1.
[DefaultExecutionOrder(-400)]
public class JuiceTime : MonoBehaviour {
    [SerializeField] float hitstopMinGap = 0.1f; // seconds between the end of one hitstop and the start of the next

    static JuiceTime instance;

    float hitstopEnd = -10f;
    float slowScale = 1f, slowEnd = -10f, slowEase;
    bool driving;
    bool paused;
    float pausedAt;

    // Unscaled time that stands still while paused, so a hitstop or slow-mo picks up exactly where it was
    float Now => paused ? pausedAt : Time.unscaledTime;

    // Current slow-motion factor (1 = normal), ignoring hitstop. Audio pitch follows this.
    public static float SlowMoFactor => instance != null ? instance.CurrentSlow() : 1f;
    public static bool InHitstop => instance != null && instance.Now < instance.hitstopEnd;
    public static bool Paused => instance != null && instance.paused;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    // Freeze the game for `duration` realtime seconds. Overlapping calls: the longest wins.
    // A new hitstop is ignored if the last one ended less than hitstopMinGap ago (no stutter in swarms).
    public static void Hitstop(float duration) {
        if (instance == null || !JuiceCoordinator.Enabled || duration <= 0f) return;
        float now = instance.Now;
        if (now < instance.hitstopEnd) {
            instance.hitstopEnd = Mathf.Max(instance.hitstopEnd, now + duration);
        } else if (now >= instance.hitstopEnd + instance.hitstopMinGap) {
            instance.hitstopEnd = now + duration;
        } else {
            return;
        }
        instance.Apply();
    }

    // Slow the game to `scale` for `duration` realtime seconds; the last `easeOut` seconds blend back to 1.
    // Overlapping calls: the lowest scale wins.
    public static void SlowMo(float scale, float duration, float easeOut = 0.3f) {
        if (instance == null || !JuiceCoordinator.Enabled || duration <= 0f) return;
        scale = Mathf.Clamp(scale, 0.01f, 1f);
        float now = instance.Now;
        if (now < instance.slowEnd && instance.slowScale < scale) return;
        instance.slowScale = scale;
        instance.slowEnd = now + duration;
        instance.slowEase = Mathf.Clamp(easeOut, 0f, duration);
        instance.Apply();
    }

    // Stops the world (PauseMenu). Un-pausing returns to whatever was running: normal speed, a hitstop or a slow-mo
    public static void SetPaused(bool on) {
        if (instance == null || instance.paused == on) return;
        if (on) {
            instance.pausedAt = Time.unscaledTime;
            instance.paused = true;
        } else {
            float away = Time.unscaledTime - instance.pausedAt;
            instance.hitstopEnd += away;
            instance.slowEnd += away;
            instance.paused = false;
        }
        instance.Apply();
    }

    public static void ResetTime() {
        if (instance != null) instance.ResetState();
        else Time.timeScale = 1f;
    }

    void Awake() {
        instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.quitting += ResetState;
    }

    void OnDestroy() {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Application.quitting -= ResetState;
        if (instance == this) instance = null;
    }

    void OnDisable() => ResetState();

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ResetState();

    void ResetState() {
        hitstopEnd = -10f;
        slowEnd = -10f;
        slowScale = 1f;
        driving = false;
        paused = false;
        Time.timeScale = 1f;
    }

    void Update() => Apply();

    float CurrentSlow() {
        float now = Now;
        if (now >= slowEnd) return 1f;
        float easeStart = slowEnd - slowEase;
        if (now < easeStart || slowEase <= 0f) return slowScale;
        float t = (now - easeStart) / slowEase;
        return Mathf.Lerp(slowScale, 1f, t * t * (3f - 2f * t));
    }

    void Apply() {
        float target = paused || Now < hitstopEnd ? 0f : CurrentSlow();
        if (target < 1f) {
            Time.timeScale = target;
            driving = true;
        } else if (driving) {
            Time.timeScale = 1f;
            driving = false;
        }
    }
}

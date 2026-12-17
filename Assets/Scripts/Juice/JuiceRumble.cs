using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Gamepad rumble with linear-decay envelopes on unscaled time. Each pad takes the max of its active envelopes.
// Keyboard players have no gamepad, so they are skipped. Haptics are reset on scene load, focus loss, disable and quit.
public class JuiceRumble : MonoBehaviour {
    struct Envelope {
        public Gamepad pad;
        public float low, high, start, duration;
    }

    static JuiceRumble instance;

    readonly List<Envelope> envelopes = new();
    readonly Dictionary<Gamepad, Vector2> frame = new();
    readonly List<Gamepad> running = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    // Rumble one player's gamepad(s). low = low-frequency motor, high = high-frequency motor (0-1).
    public static void Player(PlayerInput player, float low, float high, float duration) {
        float strength = JuiceSettings.Rumble;
        if (instance == null || !JuiceCoordinator.Enabled || player == null || duration <= 0f || strength <= 0f) return;
        foreach (var device in player.devices) {
            if (device is Gamepad pad) {
                instance.envelopes.Add(new Envelope {
                    pad = pad, low = Mathf.Clamp01(low) * strength, high = Mathf.Clamp01(high) * strength,
                    start = Time.unscaledTime, duration = duration
                });
            }
        }
    }

    // Rumble whoever is operating this console (no-op when unmanned)
    public static void Operator(SpaceshipController console, float low, float high, float duration) {
        if (console == null || console.CurrentOperator == null) return;
        Player(console.CurrentOperator.Input, low, high, duration);
    }

    public static void All(float low, float high, float duration) {
        if (instance == null) return;
        foreach (var player in PlayerInput.all) Player(player, low, high, duration);
    }

    public static void StopAll() {
        if (instance != null) instance.ResetHaptics();
    }

    void Awake() {
        instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.quitting += ResetHaptics;
    }

    void OnDestroy() {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Application.quitting -= ResetHaptics;
        if (instance == this) instance = null;
    }

    void OnDisable() => ResetHaptics();

    void OnApplicationFocus(bool focus) {
        if (!focus) ResetHaptics();
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ResetHaptics();

    void ResetHaptics() {
        envelopes.Clear();
        running.Clear();
        InputSystem.ResetHaptics();
    }

    void Update() {
        if (envelopes.Count == 0 && running.Count == 0) return;
        float now = Time.unscaledTime;
        frame.Clear();

        for (int i = envelopes.Count - 1; i >= 0; i--) {
            var e = envelopes[i];
            float k = 1f - (now - e.start) / e.duration;
            if (k <= 0f || e.pad == null || !e.pad.added) {
                envelopes.RemoveAt(i);
                continue;
            }
            frame.TryGetValue(e.pad, out Vector2 m);
            frame[e.pad] = new Vector2(Mathf.Max(m.x, e.low * k), Mathf.Max(m.y, e.high * k));
        }

        // Silence pads whose envelopes all ended this frame
        foreach (var pad in running) {
            if (!frame.ContainsKey(pad) && pad != null && pad.added) pad.SetMotorSpeeds(0f, 0f);
        }
        running.Clear();

        foreach (var kv in frame) {
            kv.Key.SetMotorSpeeds(kv.Value.x, kv.Value.y);
            running.Add(kv.Key);
        }
    }
}

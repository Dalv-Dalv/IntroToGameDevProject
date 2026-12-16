using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// A weaker pulse cannot interrupt a stronger pulse on the same pad.
// The runner uses unscaled time and resets haptics when focus is lost.
public static class GamepadRumble {
    // Keyboard players have no gamepad to rumble.
    public static void Pulse(PlayerInput player, float low, float high, float duration) {
        if (player == null) return;
        foreach (var device in player.devices)
            if (device is Gamepad pad) Pulse(pad, low, high, duration);
    }

    // Use for ship-wide events such as crashes and hull damage.
    public static void PulseAll(float low, float high, float duration) {
        foreach (var player in PlayerInput.all) Pulse(player, low, high, duration);
    }

    public static void Pulse(Gamepad pad, float low, float high, float duration) {
        if (pad == null || !pad.added || duration <= 0f) return;
        Runner.Get().Play(pad, low, high, duration);
    }

    private sealed class Runner : MonoBehaviour {
        private static Runner instance;
        private readonly Dictionary<Gamepad, (float strength, float end)> active = new();
        private readonly List<Gamepad> expired = new();

        public static Runner Get() {
            if (instance != null) return instance;
            var go = new GameObject(nameof(GamepadRumble)) { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Runner>();
            return instance;
        }

        public void Play(Gamepad pad, float low, float high, float duration) {
            low = Mathf.Clamp01(low);
            high = Mathf.Clamp01(high);
            float strength = Mathf.Max(low, high);
            if (active.TryGetValue(pad, out var current) && Time.unscaledTime < current.end && strength < current.strength)
                return;
            pad.SetMotorSpeeds(low, high);
            active[pad] = (strength, Time.unscaledTime + duration);
        }

        private void Update() {
            if (active.Count == 0) return;
            expired.Clear();
            foreach (var (pad, pulse) in active)
                if (Time.unscaledTime >= pulse.end || !pad.added) expired.Add(pad);
            foreach (var pad in expired) {
                if (pad.added) pad.ResetHaptics();
                active.Remove(pad);
            }
        }

        private void OnApplicationFocus(bool focused) {
            if (!focused) StopAll();
        }

        private void OnDestroy() => StopAll();

        private void StopAll() {
            active.Clear();
            InputSystem.ResetHaptics();
        }
    }
}

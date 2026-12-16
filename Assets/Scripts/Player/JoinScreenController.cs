using UnityEngine;
using UnityEngine.InputSystem;

// Join screen: shows who joined and starts the run when any joined player presses Interact
public class JoinScreenController : MonoBehaviour {
    void Update() {
        if (PlayerRoster.Count == 0) return;

        foreach (var player in PlayerInput.all) {
            if (player.actions["Interact"].WasPressedThisFrame()) {
                RunManager.StartNewRun();
                return;
            }
        }
    }

    void OnGUI() {
        string text = "";
        for (int i = 0; i < PlayerRoster.MaxSlots; i++) {
            if (PlayerRoster.TryGetSlot(i, out var entry))
                text += $"Player {i + 1}: {(entry.device is Gamepad pad ? pad.displayName : "Keyboard")}\n";
            else
                text += $"Player {i + 1}: press {PlayerJoinManager.JoinKeyNames[i]} or Start\n";
        }
        if (PlayerRoster.Count > 0) text += $"\nInteract ({InteractKeys()}) to start";

        DebugText.Draw(text, 24, Color.white, TextAnchor.MiddleCenter);
    }

    // The Interact binding of every joined player, e.g. "RT / E / /", so each one knows their own button
    static string InteractKeys() {
        var keys = new System.Collections.Generic.List<string>();
        foreach (var player in PlayerInput.all) {
            string key = player.actions["Interact"].GetBindingDisplayString(group: player.currentControlScheme);
            if (!string.IsNullOrEmpty(key) && !keys.Contains(key)) keys.Add(key);
        }
        return string.Join(" / ", keys);
    }
}

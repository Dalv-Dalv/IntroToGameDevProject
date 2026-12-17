using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Saves the rebinding overrides from the Controls menu in PlayerPrefs, one snapshot per player.
// Slot N holds key set KeyboardP<N> and the buttons of the Nth gamepad (see RosterEntry.slot).
public static class InputBindingPreferences {
    private static string Key(int slot) => $"BindingOverrides.P{slot + 1}.v2";

    // Before v2, all four keyboard key sets shared one entry
    private const string LegacyKeyboardKey = "KeyboardBindingOverrides.v1";

    // Resets the asset to player <slot + 1>'s saved layout.
    // Always starts from defaults: PlayerInput copies its asset including overrides, so stale ones must not leak.
    public static void Apply(InputActionAsset actions, int slot) {
        actions.RemoveAllBindingOverrides();
        if (!PlayerPrefs.HasKey(Key(slot))) {
            MigrateLegacy(actions, slot);
            return;
        }
        Load(actions, PlayerPrefs.GetString(Key(slot)), Key(slot));
    }

    public static void Save(InputActionAsset actions, int slot) {
        PlayerPrefs.SetString(Key(slot), actions.SaveBindingOverridesAsJson());
        PlayerPrefs.Save();
    }

    // Which other keyboard key set (0-3) already uses this key, or -1. One keyboard can be shared by four players,
    // so a key can only belong to one of them. Gamepads don't need this: every player holds their own
    public static int KeyOwner(InputActionAsset actions, int slot, string path) {
        var saved = UnityEngine.Object.Instantiate(actions);
        int owner = -1;
        for (int other = 0; other < PlayerJoinManager.JoinKeyNames.Length && owner < 0; other++) {
            if (other == slot) continue;
            Apply(saved, other);
            var keys = InputBinding.MaskByGroup($"KeyboardP{other + 1}");
            foreach (var binding in saved.bindings)
                if (keys.Matches(binding) && binding.effectivePath == path) owner = other;
        }
        UnityEngine.Object.Destroy(saved);
        return owner;
    }

    // First load of a slot: take this player's keyboard keys from the old shared save
    private static void MigrateLegacy(InputActionAsset actions, int slot) {
        string json = PlayerPrefs.GetString(LegacyKeyboardKey);
        if (string.IsNullOrEmpty(json) || !Load(actions, json, LegacyKeyboardKey)) return;
        var ownKeys = InputBinding.MaskByGroup($"KeyboardP{slot + 1}");
        foreach (var action in actions) {
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
                if (bindings[i].hasOverrides && !ownKeys.Matches(bindings[i])) action.RemoveBindingOverride(i);
        }
        Save(actions, slot);
    }

    private static bool Load(InputActionAsset actions, string json, string key) {
        try {
            actions.LoadBindingOverridesFromJson(json);
            return true;
        } catch (ArgumentException) {
            actions.RemoveAllBindingOverrides();
            Debug.LogWarning($"Saved bindings in '{key}' could not be read; using defaults.");
            return false;
        }
    }
}

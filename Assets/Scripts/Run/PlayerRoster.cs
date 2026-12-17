using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public struct RosterEntry {
    public string controlScheme;
    public InputDevice device;
    public int slot; // which saved layout from the Controls menu they play with (0 = Player 1)
}

// Remembers which device and control scheme pairs have joined, it is static so it survives scene loads
// Player objects are not kept, they are respawned from these entries in each scene
public static class PlayerRoster {
    private static readonly List<RosterEntry> entries = new();

    public static IReadOnlyList<RosterEntry> Entries => entries;
    public static int Count => entries.Count;

    public static RosterEntry Add(string scheme, InputDevice device) {
        var entry = new RosterEntry { controlScheme = scheme, device = device, slot = SlotFor(scheme) };
        entries.Add(entry);
        return entry;
    }

    // Keyboard key set N always plays with layout N. Gamepads count on their own (first pad = layout 1),
    // so a pad never takes a keyboard player's place
    private static int SlotFor(string scheme) {
        if (scheme.StartsWith("KeyboardP")) return scheme[^1] - '1';
        int slot = 0;
        while (entries.Exists(e => e.controlScheme == scheme && e.slot == slot)) slot++;
        return slot;
    }

    public static bool UsesDevice(InputDevice device) {
        foreach (var e in entries) {
            if (e.device == device) return true;
        }
        return false;
    }

    public static bool UsesScheme(string scheme) {
        foreach (var e in entries) {
            if (e.controlScheme == scheme) return true;
        }
        return false;
    }

    public static PlayerInput Spawn(GameObject prefab, RosterEntry entry) {
        var player = PlayerInput.Instantiate(prefab, controlScheme: entry.controlScheme, pairWithDevice: entry.device);
        InputBindingPreferences.Apply(player.actions, entry.slot);
        return player;
    }

    // Creates a player for every roster entry
    public static void SpawnAll(GameObject prefab, Action<PlayerInput> onSpawned = null) {
        foreach (var e in entries) {
            // A gamepad that was unplugged during the run: spawning with it throws. Its player is back in the next scene after plugging it in
            if (e.device == null || !e.device.added) continue;
            var player = Spawn(prefab, e);
            onSpawned?.Invoke(player);
        }
    }

    // Statics are not reset when domain reload is disabled for play mode, so clear them on start
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Clear() {
        entries.Clear();
    }
}

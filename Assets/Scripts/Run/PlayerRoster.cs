using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public struct RosterEntry {
    public string controlScheme;
    public InputDevice device;
    // Player number - 1. Picks the player's saved layout (keyboard keys and gamepad buttons) in the Controls menu.
    // Keyboard key set N is always player N; a gamepad takes the lowest free player number.
    public int slot;
}

// Remembers which device and control scheme pairs have joined, it is static so it survives scene loads
// Player objects are not kept, they are respawned from these entries in each scene
public static class PlayerRoster {
    private static readonly List<RosterEntry> entries = new();

    public static IReadOnlyList<RosterEntry> Entries => entries;
    public static int Count => entries.Count;

    public const int MaxSlots = 4;

    public static RosterEntry Add(string scheme, InputDevice device, int slot) {
        var entry = new RosterEntry { controlScheme = scheme, device = device, slot = slot };
        entries.Add(entry);
        return entry;
    }

    public static int FirstFreeSlot() {
        for (int i = 0; i < MaxSlots; i++)
            if (!UsesSlot(i)) return i;
        return -1;
    }

    public static bool UsesSlot(int slot) => TryGetSlot(slot, out _);

    public static bool UsesDevice(InputDevice device) {
        foreach (var e in entries) {
            if (e.device == device) return true;
        }
        return false;
    }

    public static PlayerInput Spawn(GameObject prefab, RosterEntry entry) {
        var player = PlayerInput.Instantiate(prefab, controlScheme: entry.controlScheme, pairWithDevice: entry.device);
        InputBindingPreferences.Apply(player.actions, entry.slot);
        return player;
    }

    // The entry holding a player number, if that player has joined
    public static bool TryGetSlot(int slot, out RosterEntry entry) {
        foreach (var e in entries) {
            if (e.slot != slot) continue;
            entry = e;
            return true;
        }
        entry = default;
        return false;
    }

    // Creates a player for every roster entry
    public static void SpawnAll(GameObject prefab, Action<PlayerInput> onSpawned = null) {
        foreach (var e in entries) {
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

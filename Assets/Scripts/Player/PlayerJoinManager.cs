using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerJoinManager : MonoBehaviour {
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private int maxPlayers;

    public Action<GameObject> OnPlayerJoined;

    // Players from earlier scenes come back from the roster
    private void Start() {
        PlayerRoster.SpawnAll(playerPrefab, HandleSpawned);
    }

    private void Update() {
        if (PlayerRoster.Count >= maxPlayers) return;

        // A gamepad becomes the lowest free player number
        foreach (var gamepad in Gamepad.all) {
            if (!gamepad.startButton.wasPressedThisFrame || PlayerRoster.UsesDevice(gamepad)) continue;
            int slot = PlayerRoster.FirstFreeSlot();
            if (slot >= 0) JoinPlayer("Gamepad", gamepad, slot);
        }

        Keyboard kb = Keyboard.current;

        if (kb == null) return;

        // Keyboard key set N is player N, so it can only join while that player number is free
        for (int i = 0; i < JoinKeys.Length; i++)
            if (kb[JoinKeys[i]].wasPressedThisFrame && !PlayerRoster.UsesSlot(i))
                JoinPlayer($"KeyboardP{i + 1}", kb, i);
    }

    // Keyboard join key per player number (shown in the Controls menu and on the join screen)
    public static readonly Key[] JoinKeys = { Key.Space, Key.Enter, Key.RightShift, Key.NumpadEnter };
    public static readonly string[] JoinKeyNames = { "Space", "Enter", "Right Shift", "Numpad Enter" };

    private void JoinPlayer(string schemeName, InputDevice device, int slot) {
        var entry = PlayerRoster.Add(schemeName, device, slot);
        HandleSpawned(PlayerRoster.Spawn(playerPrefab, entry));
    }

    private void HandleSpawned(PlayerInput player) {
        player.actions.Enable();
        Debug.Log($"Player joined using {player.currentControlScheme}!");
        OnPlayerJoined?.Invoke(player.gameObject);
    }
}

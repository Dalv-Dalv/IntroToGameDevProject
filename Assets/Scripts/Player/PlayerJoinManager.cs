using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerJoinManager : MonoBehaviour {
    [SerializeField] private GameObject playerPrefab;
    [SerializeField] private int maxPlayers;

    public Action<GameObject> OnPlayerJoined;

    // The join key of keyboard key set N (KeyboardP1 to KeyboardP4)
    private static readonly Key[] JoinKeys = { Key.Space, Key.Enter, Key.RightShift, Key.NumpadEnter };
    public static readonly string[] JoinKeyNames = { "Space", "Enter", "Right Shift", "Numpad Enter" };

    // Players from earlier scenes come back from the roster
    private void Start() {
        PlayerRoster.SpawnAll(playerPrefab, HandleSpawned);
    }

    private void Update() {
        if (PlayerRoster.Count >= maxPlayers) return;

        foreach (var gamepad in Gamepad.all)
            if (gamepad.startButton.wasPressedThisFrame && !PlayerRoster.UsesDevice(gamepad))
                JoinPlayer("Gamepad", gamepad);

        Keyboard kb = Keyboard.current;

        if (kb == null) return;

        for (int i = 0; i < JoinKeys.Length; i++)
            if (kb[JoinKeys[i]].wasPressedThisFrame && !PlayerRoster.UsesScheme($"KeyboardP{i + 1}"))
                JoinPlayer($"KeyboardP{i + 1}", kb);
    }

    private void JoinPlayer(string schemeName, InputDevice device) {
        HandleSpawned(PlayerRoster.Spawn(playerPrefab, PlayerRoster.Add(schemeName, device)));
    }

    private void HandleSpawned(PlayerInput player) {
        player.actions.Enable();
        Debug.Log($"Player joined using {player.currentControlScheme}!");
        OnPlayerJoined?.Invoke(player.gameObject);
    }
}

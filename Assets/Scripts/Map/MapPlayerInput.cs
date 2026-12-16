using UnityEngine;
using UnityEngine.InputSystem;

// On the map player prefab, any player can move the cursor and confirm
[RequireComponent(typeof(PlayerInput))]
public class MapPlayerInput : MonoBehaviour {
    // Hysteresis so a stick resting near the threshold doesn't step the cursor twice
    private const float PressThreshold = 0.6f;
    private const float ReleaseThreshold = 0.3f;

    private PlayerInput playerInput;
    private InputAction moveAction;
    private InputAction interactAction;
    private MapCursor cursor;
    private bool moveHeld;

    void Start() {
        playerInput = GetComponent<PlayerInput>();
        moveAction = playerInput.actions["Move"];
        interactAction = playerInput.actions["Interact"];
        cursor = FindAnyObjectByType<MapCursor>();
    }

    void Update() {
        // Only move once per push of the stick or key
        float x = moveAction.ReadValue<Vector2>().x;
        if (!moveHeld && Mathf.Abs(x) > PressThreshold) {
            moveHeld = true;
            cursor.Move(x > 0f ? 1 : -1);
        } else if (moveHeld && Mathf.Abs(x) < ReleaseThreshold) {
            moveHeld = false;
        }

        if (interactAction.WasPressedThisFrame() || GamepadConfirmPressed()) cursor.Confirm();
    }

    // Gamepad players expect the south face button (A / Cross) to confirm in menus, not only Interact (RT)
    private bool GamepadConfirmPressed() {
        foreach (var device in playerInput.devices)
            if (device is Gamepad pad && pad.buttonSouth.wasPressedThisFrame) return true;
        return false;
    }
}

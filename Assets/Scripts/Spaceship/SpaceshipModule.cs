using UnityEngine;
using UnityEngine.InputSystem;

public abstract class SpaceshipModule : MonoBehaviour {
    protected bool currentInteractInput;
    protected Vector2 currentMoveInput;
    // The player at the console driving this module (null when empty); used for per-player feedback like rumble.
    protected PlayerInput currentOperator;

    public void SetOperator(PlayerInput player) {
        currentOperator = player;
    }

    public void SetMoveInput(Vector2 input) {
        currentMoveInput = Vector2.ClampMagnitude(input, 1f);
    }
    public void SetInteractInput(bool input) {
        currentInteractInput = input;
    }
}

using UnityEngine;
using UnityEngine.InputSystem;

public class SpaceshipController : MonoBehaviour {
    [Header("Module References")] [SerializeField]
    protected SpaceshipModule spaceshipController;

    [Tooltip("Optional: Transform where the player is aligned horizontally when operating this module.")] [SerializeField]
    Transform standPoint;

    public PlayerInteract CurrentOperator { get; private set; }

    public bool IsOccupied {
        get {
            return CurrentOperator;
        }
    }


    public Transform VisualTransform { get; private set; }

    protected virtual void Awake() {
        if (spaceshipController == null) {
            spaceshipController = GetComponentInParent<SpaceshipModule>();
        }
        if (VisualTransform == null) {
            VisualTransform = transform;
        }
    }

#if UNITY_EDITOR
    protected virtual void OnValidate() {
        if (spaceshipController == null) {
            spaceshipController = GetComponentInParent<SpaceshipModule>();
        }
    }
#endif

    public virtual void Initialize(SpaceshipModule controller, Transform visualTransform) {
        spaceshipController = controller;
        VisualTransform = visualTransform;
    }

    public bool TryOccupy(PlayerInteract player) {
        if (IsOccupied) return false;

        CurrentOperator = player;

        if (standPoint != null) {
            player.transform.position = new Vector3(
                standPoint.position.x,
                player.transform.position.y,
                player.transform.position.z
            );
        }

        spaceshipController?.SetOperator(player.GetComponent<PlayerInput>());
        OnOperatorEntered(player);
        return true;
    }

    public void Release() {
        if (!IsOccupied) return;

        PlayerInteract previousOperator = CurrentOperator;
        CurrentOperator = null;
        spaceshipController?.SetOperator(null);
        OnOperatorExited(previousOperator);
    }

    public virtual void SetMoveInput(Vector2 directionalInput) {
        spaceshipController?.SetMoveInput(directionalInput);
    }
    public virtual void SetInteractInput(bool interactInput) {
        spaceshipController?.SetInteractInput(interactInput);
    }
    protected virtual void OnOperatorEntered(PlayerInteract player) { }
    protected virtual void OnOperatorExited(PlayerInteract player) {
        spaceshipController?.SetMoveInput(Vector2.zero);
        spaceshipController?.SetInteractInput(false);
    }
}

using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class MovementModule : SpaceshipModule {
    [Header("Movement Settings")] [SerializeField]
    float maxSpeed = 8f;

    Rigidbody2D rb;

    void Awake() {
        if (rb == null) rb = GetComponent<Rigidbody2D>();
    }

    void FixedUpdate() {
        Vector2 forceNeeded = currentMoveInput * (maxSpeed * rb.mass * Time.fixedDeltaTime);
        rb.AddForce(forceNeeded, ForceMode2D.Force);
    }

    // Juice hook: the current steering input (0..1 per axis), polled by thruster effects
    public Vector2 Thrust => currentMoveInput;

    // --- Hydro-Boost: press Interact at the steering console for a short burst of speed ---
    [Header("Hydro-Boost (Interact at the steering console)")]
    [SerializeField] float boostCooldown = 2.5f;
    [Tooltip("Speed added in the boost direction (u/s). Motion the other way is cancelled first, so every boost surges.")]
    [SerializeField] float boostImpulse = 18f;

    public static bool BoostEnabled = true; // JuiceRoot > JuiceCoordinator > Enable Boost
    public static event System.Action<MovementModule, Vector2> AnyBoosted; // module, direction
    public static event System.Action<MovementModule> AnyBoostReady;       // the cooldown just finished

    public float BoostCooldown01 => Mathf.Clamp01((boostReadyTime - Time.time) / Mathf.Max(0.01f, boostCooldown)); // 1 = just boosted, 0 = ready

    float boostReadyTime = -1f;
    bool boostRecharging, interactWasDown;
    int grabbedFrame = -1;
    Vector2 lastThrustDirection;

    void OnEnable() => SpaceshipController.AnyOccupied += HandleOccupied;
    void OnDisable() => SpaceshipController.AnyOccupied -= HandleOccupied;

    // The press that grabs the console is still held when the module first sees it: don't count it as a boost
    void HandleOccupied(SpaceshipController console, PlayerInteract player) {
        if (console.Module == this) grabbedFrame = Time.frameCount;
    }

    void Update() {
        if (currentMoveInput.sqrMagnitude > 0.01f) lastThrustDirection = currentMoveInput.normalized;

        bool pressed = currentInteractInput && !interactWasDown;
        interactWasDown = currentInteractInput;
        if (Time.frameCount <= grabbedFrame + 1) {
            interactWasDown = true;
            pressed = false;
        }
        if (pressed) TryBoost();

        if (boostRecharging && Time.time >= boostReadyTime) {
            boostRecharging = false;
            if (BoostEnabled && LevelGate.IsPlaying) AnyBoostReady?.Invoke(this);
        }
    }

    // False while recharging, switched off, or the ship is frozen (level over)
    public bool TryBoost() {
        if (!BoostEnabled || rb == null || !rb.simulated || Time.time < boostReadyTime) return false;

        Vector2 dir = currentMoveInput.sqrMagnitude > 0.01f ? currentMoveInput.normalized
            : lastThrustDirection != Vector2.zero ? lastThrustDirection
            : rb.linearVelocity.sqrMagnitude > 0.25f ? rb.linearVelocity.normalized
            : Vector2.up;
        float along = Vector2.Dot(rb.linearVelocity, dir);
        rb.linearVelocity += dir * (boostImpulse - Mathf.Min(along, 0f));

        boostReadyTime = Time.time + boostCooldown;
        boostRecharging = true;
        AnyBoosted?.Invoke(this, dir);
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetBoostHooks() {
        BoostEnabled = true;
        AnyBoosted = null;
        AnyBoostReady = null;
    }
}

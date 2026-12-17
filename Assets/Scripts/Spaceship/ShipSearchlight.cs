using UnityEngine;
using UnityEngine.Rendering.Universal;

// Soft beam on the hull that swings toward the steering direction. Looks only: it uses the normal light style (0), so it
// doesn't change what the crew can see (that is the VisibilityCone, style 1). Lives on the ship root, never under Interior.
[RequireComponent(typeof(Light2D))]
public class ShipSearchlight : MonoBehaviour {
    [Tooltip("0 = off, 1 = full beam. For the Light storage: drain it and the beam dims")]
    [SerializeField, Range(0f, 1f)] float power = 1f;
    [Tooltip("Where the lamp sits: distance from the ship's center, just outside the hull")]
    [SerializeField] float mountRadius = 9.4f;
    [SerializeField] float turnTime = 0.35f;
    [SerializeField] float fadeSpeed = 3f;

    public static bool BeamEnabled = true; // JuiceRoot > JuiceCoordinator > Enable Searchlight

    public float Power {
        get => power;
        set => power = Mathf.Clamp01(value);
    }

    Light2D beam;
    MovementModule movement;
    float fullIntensity, fullVolume, shown;
    float angle, targetAngle, turnVelocity; // degrees, 0 = up

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => BeamEnabled = true;

    void Awake() {
        beam = GetComponent<Light2D>();
        movement = GetComponentInParent<MovementModule>();
        fullIntensity = beam.intensity;
        fullVolume = beam.volumeIntensity;
        Apply();
    }

    void LateUpdate() {
        float dt = Time.deltaTime;
        if (dt <= 0f) return; // hitstop

        // Keeps pointing where the crew last steered
        Vector2 steer = movement != null ? movement.Thrust : Vector2.zero;
        if (steer.sqrMagnitude > 0.04f) targetAngle = Vector2.SignedAngle(Vector2.up, steer);
        angle = Mathf.SmoothDampAngle(angle, targetAngle, ref turnVelocity, turnTime, Mathf.Infinity, dt);
        shown = Mathf.MoveTowards(shown, BeamEnabled ? power : 0f, fadeSpeed * dt);
        Apply();
    }

    void Apply() {
        var turn = Quaternion.Euler(0f, 0f, angle);
        transform.localPosition = turn * Vector3.up * mountRadius;
        transform.localRotation = turn; // a Light2D spot points along its local up
        beam.enabled = shown > 0.001f;
        beam.intensity = fullIntensity * shown;
        beam.volumeIntensity = fullVolume * shown;
    }
}

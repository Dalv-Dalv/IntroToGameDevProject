using System;
using System.Collections.Generic;
using UnityEngine;

// A dark relay buoy. It lights up for good once the hull has stayed close to it for litTime seconds; the charge drains while the
// ship is away. At cruising speed (12 u/s) a straight pass is in range for about 2.4 s, so the crew has to brake and hold.
// Logic only, the look is BeaconJuice. It measures the distance to the hull, so it needs no collider.
public class Beacon : MonoBehaviour {
    [SerializeField] private float litTime = 3.5f;
    [SerializeField] private float decayRate = 1f;         // seconds of charge lost per second without light
    [SerializeField] private bool lightByProximity = true; // off = only Illuminate (e.g. a searchlight module) charges it
    [SerializeField] private float reach = 3f;             // gap between the hull and the buoy that still charges it
    [SerializeField] private float radius = 1.6f;          // the buoy itself

    private static readonly List<Beacon> all = new List<Beacon>();
    public static IReadOnlyList<Beacon> All => all;

    public bool IsLit { get; private set; }
    public float Charge01 => IsLit || litTime <= 0f ? 1f : charge / litTime;
    public float Range => radius + reach; // the hull has to touch this circle
    public event Action<Beacon> OnLit;

    private float charge;
    private float lastIlluminated = float.NegativeInfinity;

    void OnValidate() {
        litTime = Mathf.Max(0.01f, litTime);
        decayRate = Mathf.Max(0f, decayRate);
        reach = Mathf.Max(0f, reach);
        radius = Mathf.Max(0.1f, radius);
    }

    void Awake() {
        // A solid collider on the Default layer would count as a wall (ShipCrashDetector)
        foreach (var c in GetComponentsInChildren<Collider2D>(true)) c.isTrigger = true;
    }

    void OnEnable() {
        all.Add(this);
    }

    void OnDisable() {
        all.Remove(this);
    }

    // Call every frame (or physics step) while light reaches the beacon
    public void Illuminate(float dt) {
        if (IsLit || !LevelGate.IsPlaying) return;

        lastIlluminated = Time.time;
        charge += dt;
        if (charge >= litTime) ForceLight();
        else AnyCharging?.Invoke(this);
    }

    // Lights the beacon without charging
    public void ForceLight() {
        if (IsLit) return;
        charge = litTime;
        IsLit = true;
        AnyLit?.Invoke(this);
        OnLit?.Invoke(this);
    }

    void Update() {
        if (IsLit || !LevelGate.IsPlaying) return;

        if (lightByProximity) {
            var ship = LevelGate.Ship;
            Vector2 pos = transform.position;
            if (ship != null && Vector2.Distance(pos, ship.ClosestPoint(pos)) <= Range) Illuminate(Time.deltaTime);
        }

        // Allow one physics step for calls from FixedUpdate
        if (!IsLit && Time.time > lastIlluminated + Time.fixedDeltaTime + 0.01f) {
            charge = Mathf.Max(0f, charge - decayRate * Time.deltaTime);
        }
    }

    void OnDrawGizmos() {
        Gizmos.color = new Color(1f, 0.75f, 0.25f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.color = new Color(1f, 0.75f, 0.25f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, Range);
    }

    // --- Juice hooks ---
    public static event Action<Beacon> AnyCharging; // every frame while it charges, see Charge01
    public static event Action<Beacon> AnyLit;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() {
        all.Clear();
        AnyCharging = null;
        AnyLit = null;
    }
}

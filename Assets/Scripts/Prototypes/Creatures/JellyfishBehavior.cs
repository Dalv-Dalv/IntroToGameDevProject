using UnityEngine;

// Lantern Jellyfish, engaged: keeps its distance and swims in pulses, then swells and lets go of a fan of slow, hot bio-orbs.
// Every ProjectileLauncher on the object fires at once, spread evenly; their Windup is the telegraph.
// Counterplay: turn the shield toward it and pulse the orbs back. It can't take its own medicine.
public class JellyfishBehavior : EnemyBehavior {
    [SerializeField] float distance = 11f;         // from the hull
    [SerializeField] float pulseSpeed = 8f;
    [SerializeField] float pulseTime = 1.5f;       // one stroke of the bell
    [SerializeField] float fanDegrees = 22f;       // between two orbs
    [SerializeField] float fireEvery = 3.2f;

    ProjectileLauncher[] launchers;
    float stroke, fireTimer, orbit;

    public float Stroke01 => stroke / pulseTime; // 0 = the push
    public bool IsCharging { get; private set; }
    public float Charge { get; private set; }

    protected override void Awake() {
        base.Awake();
        launchers = GetComponentsInChildren<ProjectileLauncher>();
        stroke = Random.value * pulseTime;
        orbit = Random.value < 0.5f ? -1f : 1f;
    }

    public override void OnEngage() => fireTimer = Random.Range(0.8f, 1.8f);

    public override void OnDisengage() => IsCharging = false;

    void Update() { // also while it wanders, so the bell never stops
        stroke = Mathf.Repeat(stroke + Time.deltaTime, pulseTime);
        IsCharging = launchers.Length > 0 && launchers[0].IsWindingUp;
        Charge = Mathf.MoveTowards(Charge, IsCharging ? 1f : 0f, Time.deltaTime / (IsCharging ? Mathf.Max(0.1f, launchers[0].Windup) : 0.25f));
    }

    public override void TickEngaged() {
        Vector2 toShip = Brain.Ship.position - Body.position, dir = toShip.normalized, side = new(-dir.y, dir.x);
        float gap = Brain.HullDistance;

        // Glides between strokes; hangs still while it charges
        float power = IsCharging ? 0f : Mathf.Exp(-3.2f * Stroke01) * 1.35f;
        Vector2 want = dir * Mathf.Clamp((gap - distance) / 4f, -1f, 1f) + side * (orbit * 0.45f) + Vector2.up * 0.15f;
        Mover.SetDesiredVelocity(Vector2.ClampMagnitude(want, 1f) * (pulseSpeed * power), 14f);

        fireTimer -= Time.fixedDeltaTime;
        if (fireTimer > 0f || gap > distance + 9f || !Brain.HasLineOfSight()) return;
        for (int i = 0; i < launchers.Length; i++) {
            float angle = (i - (launchers.Length - 1) * 0.5f) * fanDegrees;
            launchers[i].TryFire(Quaternion.Euler(0f, 0f, angle) * dir);
        }
        fireTimer = fireEvery * Random.Range(0.85f, 1.2f);
        if (Random.value < 0.3f) orbit = -orbit;
    }
}

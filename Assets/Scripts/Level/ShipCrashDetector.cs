using UnityEngine;

// Ship vs. walls (solid colliders on crashLayers): the ship bounces off and takes collision damage through its
// Damageable (HP 0 -> FailLevelOnDeath ends the level). If the ship's shield covers the contact, the shield takes it: 0 damage.
// A ship without a Damageable keeps the old rule: touching a wall fails the level.
[RequireComponent(typeof(Rigidbody2D))]
public class ShipCrashDetector : MonoBehaviour {
    [SerializeField] private LayerMask crashLayers = ~0;

    void OnCollisionEnter2D(Collision2D c) {
        HandleWall(c, true);
    }

    // Still pressed against the wall (e.g. the start grace period just ended): push off again
    void OnCollisionStay2D(Collision2D c) {
        HandleWall(c, false);
    }

    [Header("Wall bounce (the ship's top speed is about 12)")]
    [SerializeField] private float bounceFactor = 1f;        // share of the impact speed returned
    [SerializeField] private float minBounceSpeed = 8.5f;      // always leaves the wall at least this fast
    [SerializeField] private float maxBounceSpeed = 17f;

    [Header("Wall damage")]
    [SerializeField] private float minDamageSpeed = 3.5f;    // slower touches don't hurt: at full speed, anything flatter than ~17 degrees
    [SerializeField] private float fullDamageSpeed = 12f;
    [SerializeField] private float minDamage = 15f;
    [SerializeField] private float maxDamage = 25f;
    [SerializeField] private float damageCooldown = 0.5f;
    [Tooltip("A ship without a Damageable fails the level on touch (the original behavior). Off = it only bounces.")]
    [SerializeField] private bool instantFailIfNoDamageable = true;

    private Rigidbody2D body;
    private Damageable health;
    private float nextDamageTime = -1f;

    void Awake() {
        body = GetComponent<Rigidbody2D>();
        health = GetComponent<Damageable>();
    }

    private void HandleWall(Collision2D c, bool entered) {
        var level = LevelManager.Instance;
        if (level == null || level.IsInGracePeriod || level.State != LevelManager.LevelState.Playing) return;
        if ((crashLayers.value & (1 << c.collider.gameObject.layer)) == 0) return;

        if (health == null && instantFailIfNoDamageable) {
            if (!entered) return;
            AnyCrash?.Invoke(c);
            level.Fail();
            return;
        }
        if (c.contactCount == 0) return;

        // Normal: out of the wall, toward the ship
        Vector2 point = Vector2.zero, normal = Vector2.zero;
        for (int i = 0; i < c.contactCount; i++) {
            var contact = c.GetContact(i);
            point += contact.point;
            normal += contact.normal;
        }
        point /= c.contactCount;
        if (normal.sqrMagnitude < 0.0001f) normal = body.worldCenterOfMass - point;
        normal.Normalize();

        // The solver already stopped the ship, so the impact speed comes from the collision
        float impact = Mathf.Abs(Vector2.Dot(c.relativeVelocity, normal));
        float leaving = Vector2.Dot(body.linearVelocity, normal);
        if (!entered && leaving > 1f) return; // already bouncing away

        var shield = ShieldModule.Covering(body, point);
        if (shield != null) {
            shield.BounceOffWall(point, normal, impact);
            return;
        }

        float speed = Mathf.Clamp(impact * bounceFactor, minBounceSpeed, Mathf.Max(minBounceSpeed, maxBounceSpeed));
        if (leaving < speed) body.linearVelocity += normal * (speed - leaving); // keeps the sideways motion

        float dealt = 0f;
        if (health != null && impact >= minDamageSpeed && Time.time >= nextDamageTime) {
            nextDamageTime = Time.time + damageCooldown;
            float amount = Mathf.Lerp(minDamage, maxDamage, Mathf.InverseLerp(minDamageSpeed, fullDamageSpeed, impact));
            float before = health.Health;
            // source = the ship itself: marks "flew into a wall" (juice gives it its own effect)
            health.DealDamage(new DamageInfo(amount, DamageType.Contact, point, gameObject));
            dealt = before - health.Health;
        }
        AnyWallBounce?.Invoke(new WallBounce { ship = body, point = point, normal = normal, speed = impact, damage = dealt });
    }

    // --- Juice hooks ---
    public static event System.Action<Collision2D> AnyCrash;       // instant fail (no Damageable)
    public static event System.Action<WallBounce> AnyWallBounce;   // bare hull bounced off a wall

    public struct WallBounce {
        public Rigidbody2D ship;
        public Vector2 point;
        public Vector2 normal; // out of the wall
        public float speed;    // impact speed into the wall
        public float damage;   // HP actually lost (0 = a gentle touch, or blocked)
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetJuiceHooks() {
        AnyCrash = null;
        AnyWallBounce = null;
    }
}

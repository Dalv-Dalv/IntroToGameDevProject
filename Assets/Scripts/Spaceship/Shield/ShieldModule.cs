using System;
using System.Collections.Generic;
using UnityEngine;

// Rotating hull shield (Lovers in a Dangerous Spacetime style), operated from a console like any SpaceshipModule.
// A curved band just outside the hull: eats enemy projectiles, bounces free enemies, and scrapes latched enemies off
// the hull when it sweeps over them. Lives on its own Kinematic body (unparented in Awake) so it never changes the
// ship's collider, mass, or ClosestPoint. Follows the ship's predicted pose each FixedUpdate (same trick as HullAttacher).
// It also cushions walls: when the band touches a solid wall, the ship bounces off it with no damage.
// Layer: ShipShield (17), which collides only with Enemy (13), EnemyProjectile (14), and walls (Default 0, Ground 6).
[RequireComponent(typeof(Rigidbody2D), typeof(PolygonCollider2D), typeof(LineRenderer))]
public class ShieldModule : SpaceshipModule {
    public enum ControlMode { Rotate, Point }

    [Header("Ship (auto: the parent's Rigidbody2D)")]
    [SerializeField] Rigidbody2D ship;

    [Header("Shape (radius is taken from the ship's hull CircleCollider2D)")]
    [SerializeField] float gap = 1.35f;        // hull surface -> inner edge of the band
    [SerializeField] float thickness = 0.7f;
    [SerializeField] float arcDegrees = 100f;
    [SerializeField] int segments = 24;
    [SerializeField] float startAngle = 90f;   // ship-local degrees (0 = right, 90 = up)

    [Header("Control")]
    [SerializeField] ControlMode controlMode = ControlMode.Rotate;
    [SerializeField] float maxAngularSpeed = 220f; // deg/s
    [SerializeField] DynamicsParams dynamics = new DynamicsParams(2.5f, 0.6f, 0f);

    [Header("Bounce free enemies")]
    [SerializeField] float bumpSpeed = 8f;
    [SerializeField] float bumpSteeringPause = 0.4f;
    [SerializeField] float bumpCooldown = 0.25f;
    [SerializeField] float batFactor = 0.15f;  // share of the band's swing speed passed on to hit enemies
    [SerializeField] float maxBatSpeed = 6f;   // cap, so a fast (overshooting) swing doesn't launch enemies across the map

    [Header("Scrape latched enemies")]
    [SerializeField] float scrapeSpeed = 9f;
    [SerializeField] float scrapeSteeringPause = 0.6f;

    [Header("Bounce off walls (no damage)")]
    [SerializeField] LayerMask wallLayers = (1 << 0) | (1 << 6); // Default (obstacles) + Ground; solid colliders only
    [SerializeField] float wallBounceFactor = 1f;                // share of the impact speed returned
    [SerializeField] float wallMinBounceSpeed = 6f;
    [SerializeField] float wallMaxBounceSpeed = 14f;
    [SerializeField] float wallBounceCooldown = 0.25f;

    [Header("Placeholder visual (Phase 3 replaces it)")]
    [SerializeField] Color color = new Color(0.35f, 0.85f, 1f, 0.9f);

    public static event Action<ShieldModule, Vector2> AnyBlocked;                  // shield, point
    public static event Action<ShieldModule, Rigidbody2D, Vector2> AnyBumped;      // shield, enemy, point
    public static event Action<ShieldModule, HullAttacher, Vector2> AnyScraped;    // shield, attacher, point
    public static event Action<ShieldModule, Vector2, Vector2, float> AnyWallBounced; // shield, point, wall normal, impact speed

    public Rigidbody2D Ship => ship;
    public float Angle => angle;                 // ship-local degrees, unwrapped
    public float AngularSpeed => angularSpeed;   // deg/s, signed
    public float MaxAngularSpeed => maxAngularSpeed;
    public float ArcDegrees => arcDegrees;
    public float InnerRadius { get; private set; }
    public float OuterRadius => InnerRadius + thickness;
    public float MidRadius => InnerRadius + thickness * 0.5f;
    public bool IsManned { get; private set; }
    public Vector2 CenterDirection => Dir(ShipRotation + angle);  // world space

    Rigidbody2D rb;
    PolygonCollider2D band;
    LineRenderer line;
    V2SecondOrderDynamics spring;
    float targetAngle;
    float angle;
    float prevAngle;
    float angularSpeed;
    readonly Dictionary<Rigidbody2D, float> bumpTimes = new Dictionary<Rigidbody2D, float>();
    static readonly List<ShieldModule> active = new List<ShieldModule>();
    readonly RaycastHit2D[] wallHits = new RaycastHit2D[8];
    float nextWallBounce = -1f;

    float ShipRotation => ship != null ? ship.rotation : 0f;

    void Awake() {
        rb = GetComponent<Rigidbody2D>();
        band = GetComponent<PolygonCollider2D>();
        line = GetComponent<LineRenderer>();

        if (ship == null && transform.parent != null) ship = transform.parent.GetComponentInParent<Rigidbody2D>();
        if (ship == null) {
            Debug.LogError("ShieldModule needs a ship Rigidbody2D (put it under the ship or assign it).", this);
            enabled = false;
            return;
        }

        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.useFullKinematicContacts = true;
        rb.gravityScale = 0f;
        band.isTrigger = true;

        angle = targetAngle = prevAngle = startAngle;
        spring = new V2SecondOrderDynamics(dynamics.f, dynamics.z, dynamics.r, new Vector2(angle, 0f));

        BuildShape();
        transform.SetParent(null, true); // own body; must not ride the ship's hierarchy
        SnapToShip();
    }

    void OnEnable() {
        active.Add(this);
        SpaceshipController.AnyOccupied += HandleOccupied;
        SpaceshipController.AnyReleased += HandleReleased;
    }

    void OnDisable() {
        active.Remove(this);
        SpaceshipController.AnyOccupied -= HandleOccupied;
        SpaceshipController.AnyReleased -= HandleReleased;
    }

    void HandleOccupied(SpaceshipController console, PlayerInteract player) {
        if (console.Module == this) IsManned = true;
    }

    void HandleReleased(SpaceshipController console, PlayerInteract player) {
        if (console.Module == this) IsManned = false;
    }

    void OnValidate() {
        gap = Mathf.Max(0f, gap);
        thickness = Mathf.Max(0.05f, thickness);
        arcDegrees = Mathf.Clamp(arcDegrees, 5f, 355f);
        segments = Mathf.Clamp(segments, 4, 128);
        maxAngularSpeed = Mathf.Max(0f, maxAngularSpeed);
        if (Application.isPlaying && spring != null) {
            spring.ChangeParameters(Mathf.Max(0.01f, dynamics.f), dynamics.z, dynamics.r);
            BuildShape();
        }
    }

    void FixedUpdate() {
        if (ship == null) {
            Destroy(gameObject);
            return;
        }

        float dt = Time.fixedDeltaTime;
        bool playing = LevelGate.IsPlaying;

        if (playing) UpdateTargetAngle(dt);

        prevAngle = angle;
        angle = spring.Update(dt, new Vector2(targetAngle, 0f), Vector2.zero).x;
        angularSpeed = (angle - prevAngle) / dt;

        FollowShip(dt);
        if (playing) ScrapeAttached();
    }

    void UpdateTargetAngle(float dt) {
        float step = maxAngularSpeed * dt;
        if (controlMode == ControlMode.Rotate) {
            targetAngle -= currentMoveInput.x * step; // right = clockwise
        } else if (currentMoveInput.sqrMagnitude > 0.04f) {
            float desired = Mathf.Atan2(currentMoveInput.y, currentMoveInput.x) * Mathf.Rad2Deg - ShipRotation;
            targetAngle += Mathf.Clamp(Mathf.DeltaAngle(targetAngle, desired), -step, step);
        }
    }

    // Aim for where the ship will be after this physics step (no lag), like HullAttacher
    void FollowShip(float dt) {
        Vector2 shipPos = ship.position + (ship.simulated ? ship.linearVelocity * dt : Vector2.zero);
        float shipRot = ship.rotation + (ship.simulated ? ship.angularVelocity * dt : 0f);
        rb.MovePosition(shipPos);
        rb.MoveRotation(shipRot + angle);
    }

    void SnapToShip() {
        rb.position = ship.position;
        rb.rotation = ship.rotation + angle;
        transform.SetPositionAndRotation(ship.position, Quaternion.Euler(0f, 0f, ship.rotation + angle));
    }

    // ---------- Scraping (math, not colliders: fast swings can't tunnel past an enemy) ----------
    void ScrapeAttached() {
        var attached = HullAttacher.Attached;
        if (attached.Count == 0) return;

        float half = arcDegrees * 0.5f;
        float lo = Mathf.Min(prevAngle, angle) - half;
        float hi = Mathf.Max(prevAngle, angle) + half;
        bool fullCircle = hi - lo >= 360f;

        for (int i = attached.Count - 1; i >= 0; i--) { // ForceDetach removes from the list
            if (i >= attached.Count) continue;
            HullAttacher a = attached[i];
            if (a == null || a.AttachedShip != ship) continue;

            Vector2 local = a.LocalAnchor;
            if (local.sqrMagnitude < 0.0001f) continue;
            float anchorAngle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
            float margin = Mathf.Asin(Mathf.Clamp01(a.BodyRadius / Mathf.Max(0.01f, local.magnitude))) * Mathf.Rad2Deg;

            bool covered = fullCircle || lo - margin + Mathf.Repeat(anchorAngle - (lo - margin), 360f) <= hi + margin;
            if (!covered) continue;

            Vector2 outward = Dir(ShipRotation + anchorAngle);
            Vector2 tangent = new Vector2(-outward.y, outward.x) * Mathf.Sign(angularSpeed);
            float swing = BatSpeed();
            Vector2 point = ship.position + outward * InnerRadius;

            a.ForceDetach(outward * scrapeSpeed + tangent * swing, scrapeSteeringPause);
            AnyScraped?.Invoke(this, a, point);
        }
    }

    // ---------- Blocking + bouncing (trigger contacts) ----------
    void OnTriggerEnter2D(Collider2D other) {
        HandleContact(other);
    }

    void OnTriggerStay2D(Collider2D other) {
        HandleContact(other);
    }

    void HandleContact(Collider2D other) {
        if (!enabled || ship == null || !LevelGate.IsPlaying) return;
        if (IsWall(other)) {
            TouchWall(other);
            return;
        }
        Rigidbody2D body = other.attachedRigidbody;
        if (body == null) return;

        if (body.TryGetComponent(out Projectile shot)) {
            if (shot.IsSpent || shot.Owner == ship.gameObject) return;
            Vector2 point = other.ClosestPoint(rb.position);
            AnyBlocked?.Invoke(this, point);
            shot.Block(band);
            return;
        }

        if (body.bodyType != RigidbodyType2D.Dynamic) return; // latched enemies are Kinematic (handled by scraping)
        if (body.TryGetComponent(out HullAttacher attacher) && attacher.IsAttached) return;
        if (bumpTimes.TryGetValue(body, out float last) && Time.time < last + bumpCooldown) return;
        bumpTimes[body] = Time.time;
        if (bumpTimes.Count > 64) PruneBumpTimes();

        Vector2 outward = body.position - ship.position;
        if (outward.sqrMagnitude < 0.0001f) outward = CenterDirection;
        outward.Normalize();

        Vector2 v = body.linearVelocity;
        float inward = Vector2.Dot(v, -outward);
        if (inward > 0f) v += outward * inward;                       // cancel motion into the ship
        Vector2 tangent = new Vector2(-outward.y, outward.x) * Mathf.Sign(angularSpeed);
        float swing = BatSpeed();
        body.linearVelocity = v + outward * bumpSpeed + tangent * swing;

        if (body.TryGetComponent(out EnemyMover mover)) mover.PauseSteering(bumpSteeringPause);
        AnyBumped?.Invoke(this, body, ship.position + outward * InnerRadius);
    }

    float BatSpeed() {
        return Mathf.Min(Mathf.Abs(angularSpeed) * Mathf.Deg2Rad * MidRadius * batFactor, maxBatSpeed);
    }

    void PruneBumpTimes() {
        var stale = new List<Rigidbody2D>();
        foreach (var kv in bumpTimes) if (kv.Key == null || Time.time > kv.Value + bumpCooldown) stale.Add(kv.Key);
        foreach (var key in stale) bumpTimes.Remove(key);
    }

    // ---------- Walls (safe cushion bounce) ----------
    bool IsWall(Collider2D other) {
        if (other.isTrigger || (wallLayers.value & (1 << other.gameObject.layer)) == 0) return false; // Goal, consoles: triggers
        if (other.attachedRigidbody == ship || other.transform.IsChildOf(ship.transform)) return false;
        return other.GetComponentInParent<PlayerMovement>() == null;
    }

    void TouchWall(Collider2D other) {
        if ((rb.position - ship.position).sqrMagnitude > 9f) return; // the ship was just teleported and the band is catching up
        if (!FindWallContact(out Vector2 point, out Vector2 normal)) {
            // Thinner than the gap between rays
            point = other.ClosestPoint(ship.position + CenterDirection * MidRadius);
            normal = (ship.position - point).normalized;
        }
        BounceOffWall(point, normal, Mathf.Max(0f, -Vector2.Dot(ship.linearVelocity, normal)));
    }

    // Nearest wall surface under the arc. Triggers have no contact points, and ClosestPoint on a big concave cave wall
    // can land on the far side of the ship, so look outward from the ship's center instead.
    bool FindWallContact(out Vector2 point, out Vector2 normal) {
        point = normal = Vector2.zero;
        float nearest = float.MaxValue;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(wallLayers);

        Vector2 center = rb.position;
        int rays = Mathf.Max(2, Mathf.CeilToInt(arcDegrees / 2.5f));
        for (int i = 0; i <= rays; i++) {
            Vector2 dir = Dir(rb.rotation + Mathf.Lerp(-0.5f, 0.5f, i / (float)rays) * arcDegrees);
            int count = Physics2D.Raycast(center, dir, filter, wallHits, OuterRadius + 0.1f);
            for (int h = 0; h < count; h++) {
                if (wallHits[h].distance >= nearest || !IsWall(wallHits[h].collider)) continue;
                nearest = wallHits[h].distance;
                point = wallHits[h].point;
                normal = (wallHits[h].normal - dir).normalized; // half surface, half straight back to the ship: corners bounce cleanly
            }
        }
        return nearest < float.MaxValue;
    }

    // Throw the ship off the wall (normal points out of it). Within the cooldown it only stops moving into the wall.
    public void BounceOffWall(Vector2 point, Vector2 normal, float impactSpeed) {
        float leaving = Vector2.Dot(ship.linearVelocity, normal);
        bool ready = Time.time >= nextWallBounce;
        float speed = ready ? Mathf.Clamp(impactSpeed * wallBounceFactor, wallMinBounceSpeed, Mathf.Max(wallMinBounceSpeed, wallMaxBounceSpeed)) : 0f;
        if (leaving >= speed) return; // already on its way out
        ship.linearVelocity += normal * (speed - leaving); // keeps the sideways motion
        if (!ready) return;

        nextWallBounce = Time.time + wallBounceCooldown;
        AnyWallBounced?.Invoke(this, point, normal, impactSpeed);
    }

    // Is this world point in the arc's direction?
    public bool Covers(Vector2 worldPoint) {
        Vector2 d = worldPoint - ship.position;
        return Mathf.Abs(Mathf.DeltaAngle(ShipRotation + angle, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg)) <= arcDegrees * 0.5f;
    }

    // The ship's shield if its arc covers this point, else null (shields unparent themselves, so they aren't in the ship's hierarchy)
    public static ShieldModule Covering(Rigidbody2D ship, Vector2 worldPoint) {
        foreach (var s in active) if (s != null && s.ship != null && s.ship == ship && s.Covers(worldPoint)) return s;
        return null;
    }

    // ---------- Shape (collider + placeholder line share the same arc) ----------
    void BuildShape() {
        InnerRadius = HullRadius() + gap;
        float outer = InnerRadius + thickness;
        float half = arcDegrees * 0.5f;

        var path = new Vector2[(segments + 1) * 2];
        for (int i = 0; i <= segments; i++) {
            float a = Mathf.Lerp(-half, half, i / (float)segments);
            path[i] = Dir(a) * outer;                       // outer edge, one way
            path[path.Length - 1 - i] = Dir(a) * InnerRadius; // inner edge, back
        }
        band.pathCount = 1;
        band.SetPath(0, path);

        line.useWorldSpace = false;
        line.positionCount = segments + 1;
        line.widthMultiplier = thickness;
        line.numCapVertices = 4;
        line.startColor = line.endColor = color;
        if (line.sharedMaterial == null) line.sharedMaterial = new Material(Shader.Find("Sprites/Default"));
        float mid = InnerRadius + thickness * 0.5f;
        for (int i = 0; i <= segments; i++) {
            float a = Mathf.Lerp(-half, half, i / (float)segments);
            line.SetPosition(i, Dir(a) * mid);
        }
    }

    float HullRadius() {
        if (ship.TryGetComponent(out CircleCollider2D hull)) {
            Vector3 s = ship.transform.lossyScale;
            return hull.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
        }
        var col = ship.GetComponent<Collider2D>();
        return col != null ? Mathf.Max(col.bounds.extents.x, col.bounds.extents.y) : 9.65f;
    }

    static Vector2 Dir(float degrees) {
        float r = degrees * Mathf.Deg2Rad;
        return new Vector2(Mathf.Cos(r), Mathf.Sin(r));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        AnyBlocked = null;
        AnyBumped = null;
        AnyScraped = null;
        AnyWallBounced = null;
        active.Clear();
    }

    void OnDrawGizmosSelected() {
        if (!Application.isPlaying || ship == null) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(ship.position, ship.position + CenterDirection * OuterRadius);
    }
}

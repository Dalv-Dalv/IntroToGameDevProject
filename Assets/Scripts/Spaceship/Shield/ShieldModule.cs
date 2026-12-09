using System;
using System.Collections.Generic;
using UnityEngine;

// Rotating hull shield (Lovers in a Dangerous Spacetime style), operated from a console like any SpaceshipModule.
// A curved band just outside the hull: eats enemy projectiles, bounces free enemies, and scrapes latched enemies off
// the hull when it sweeps over them. Lives on its own Kinematic body (unparented in Awake) so it never changes the
// ship's collider, mass, or ClosestPoint. Follows the ship's predicted pose each FixedUpdate (same trick as HullAttacher).
// Layer: ShipShield (17), which collides only with Enemy (13) and EnemyProjectile (14).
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

    [Header("Placeholder visual (Phase 3 replaces it)")]
    [SerializeField] Color color = new Color(0.35f, 0.85f, 1f, 0.9f);

    public static event Action<ShieldModule, Vector2> AnyBlocked;                  // shield, point
    public static event Action<ShieldModule, Rigidbody2D, Vector2> AnyBumped;      // shield, enemy, point
    public static event Action<ShieldModule, HullAttacher, Vector2> AnyScraped;    // shield, attacher, point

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
        SpaceshipController.AnyOccupied += HandleOccupied;
        SpaceshipController.AnyReleased += HandleReleased;
    }

    void OnDisable() {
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
    }

    void OnDrawGizmosSelected() {
        if (!Application.isPlaying || ship == null) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(ship.position, ship.position + CenterDirection * OuterRadius);
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Abyssal Leviathan, a boss for The Gauntlet. A long eel: the head steers, every link follows the head's path.
//   Hunt    (more than half of the nodes left): circles the ship and lets its nodes spit orbs. Reflect them, shoot the nodes.
//   Fury    (half or fewer): also charges straight through, after showing the lane. Leave it, or catch the head on the shield.
//   Exposed (no nodes): volleys from the mouth, and after every charge the core lies open. Only then the head can be hurt.
// A charge that meets the shield stuns it and opens the core, in every phase.
// No enemy code in shared scripts: nodes and head are Damageables on layer 13, orbs come from ProjectileLaunchers.
[DefaultExecutionOrder(-10)] // before its visual and bar
public class Leviathan : MonoBehaviour {
    public enum Phase { Hunt, Fury, Exposed, Dying }
    public enum Move { Circle, Aim, Charge, Recover, Stunned }

    [Header("Body (index 0 = head)")]
    [SerializeField] LeviathanPart[] parts;
    [SerializeField] float spacing = 3.1f;

    [Header("Circling")]
    [SerializeField] Vector2 orbit = new(29f, 20f); // half width and half height around the ship
    [SerializeField] float speed = 17f;
    [SerializeField] float furySpeed = 21f;
    [SerializeField] float turnSpeed = 130f;        // degrees per second

    [Header("Volleys")]
    [SerializeField] float volleyEvery = 4.6f;
    [SerializeField] int volleyNodes = 3;
    [SerializeField] int mouthOrbs = 5;
    [SerializeField] float mouthFan = 17f;

    [Header("Charge")]
    [SerializeField] float chargeEvery = 9f;
    [SerializeField] float aimTime = 1.25f;
    [SerializeField] float chargeSpeed = 52f;
    [SerializeField] float chargeTime = 1.15f;
    [SerializeField] float recoverTime = 1.6f;
    [SerializeField] float openTime = 4.2f;
    [SerializeField] float stunTime = 4.5f;

    [Header("Touch damage")]
    [SerializeField] float chargeDamage = 24f;
    [SerializeField] float bodyDamage = 7f;
    [SerializeField] float touchCooldown = 1.1f;

    readonly List<Vector2> trail = new(); // where the head has been, newest first
    const float TrailStep = 0.5f;
    int nodesAtStart;
    float heading = 90f, theta, volleyTimer, chargeTimer, timer, nextTouch, currentSpeed;
    int orbitSide = 1;
    Vector2 laneFrom, laneDir;

    public Phase Stage { get; private set; } = Phase.Hunt;
    public Move Action { get; private set; } = Move.Circle;
    public LeviathanPart[] Parts => parts;
    public LeviathanPart Head => parts[0];
    public float Heading => heading;
    public float ActionProgress { get; private set; } // of Aim, 0 to 1
    public bool CoreOpen => Head != null && Head.Open; // the head goes before this object does
    public Vector2 LaneFrom => laneFrom;
    public Vector2 LaneDirection => laneDir;
    public float Spacing => spacing;
    public int NodesLeft { get; private set; }
    public int NodesAtStart => nodesAtStart;
    public float Dead01 { get; private set; } // share of the body that has blown up, from the tail

    public static Leviathan Current { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Current = null;

    void Awake() {
        Current = this;
        foreach (var p in parts) if (p.kind == LeviathanPart.Kind.Node) {
            nodesAtStart++;
            p.Health.OnDied += HandleNodeDied;
        }
        NodesLeft = nodesAtStart;
        Head.Health.OnDied += HandleHeadDied;
        volleyTimer = 3.5f;
        chargeTimer = chargeEvery * 0.6f;
        LayTrail(); // it can be drawn before Start
    }

    // A straight body behind the head
    void LayTrail() {
        trail.Clear();
        Vector2 at = transform.position, back = -Dir(heading);
        for (int i = 0; i <= parts.Length * spacing / TrailStep + 24; i++) trail.Add(at + back * (i * TrailStep));
    }

    void OnDestroy() {
        foreach (var p in parts) if (p != null) Destroy(p.gameObject);
        if (Current == this) Current = null;
    }

    void Start() {
        Vector2 at = transform.position;
        var ship = LevelGate.Ship;
        if (ship != null) {
            Vector2 d = ship.position - at;
            heading = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg + 35f;
            theta = Mathf.Atan2(-d.y, -d.x);
        }
        LayTrail();
        foreach (var p in parts) p.transform.SetParent(null, true); // the links are free bodies; this object only thinks
        PlaceBody(true);
        JuiceAudio.Play(Sfx.Lose, at, 0.8f, 0.55f); // a long, low call
        JuiceCamera.Shake(0.5f);
    }

    static Vector2 Dir(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

    // Along the body, as of the last physics step: 0 = head
    public Vector2 PointAt(float distance) {
        float newest = (trail[0] - trail[1]).magnitude; // this one step varies, all others are TrailStep
        float k = distance < newest ? distance / Mathf.Max(0.01f, newest) : 1f + (distance - newest) / TrailStep;
        int i = Mathf.Clamp((int)k, 0, trail.Count - 2);
        return Vector2.Lerp(trail[i], trail[i + 1], k - i);
    }

    // The same between two physics steps: the body slides along its own path, so it's smooth at any frame rate
    public Vector2 DrawnPointAt(float distance) {
        float late = 1f - Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
        return PointAt(distance + late * Mathf.Max(0f, currentSpeed) * Time.fixedDeltaTime);
    }

    // ---------- Thinking ----------

    void FixedUpdate() {
        if (Stage == Phase.Dying) return;
        var ship = LevelGate.Ship;
        if (ship == null) return;
        float dt = Time.fixedDeltaTime;
        timer += dt;
        JuiceMusic.KeepFighting();
        Vector2 at = Head.Body.position, toShip = ship.position - at;

        switch (Action) {
            case Move.Circle: Circle(ship, at, dt); break;
            case Move.Aim: Aim(ship, at, toShip, dt); break;
            case Move.Charge:
                currentSpeed = chargeSpeed;
                // Ends a little past the ship, so what follows happens on screen
                if (timer >= chargeTime || Vector2.Dot(at - ship.position, laneDir) > 13f) Go(Move.Recover);
                break;
            case Move.Recover:
                currentSpeed = Mathf.MoveTowards(currentSpeed, 4f, 190f * dt);
                heading += Mathf.Sin(Time.time * 2f) * 30f * dt;
                Head.Open = Stage == Phase.Exposed;
                if (timer >= (Stage == Phase.Exposed ? openTime : recoverTime)) Go(Move.Circle);
                break;
            case Move.Stunned:
                currentSpeed = Mathf.MoveTowards(currentSpeed, 1.5f, 120f * dt);
                heading += 60f * dt * orbitSide;
                Head.Open = true;
                if (timer >= stunTime) Go(Move.Circle);
                break;
        }

        Vector2 next = at + Dir(heading) * (currentSpeed * dt);
        Extend(next);
        PlaceBody(false);
        KeepAiming(ship);
        Touch(ship);
    }

    void Go(Move next) {
        Action = next;
        timer = 0f;
        ActionProgress = 0f;
        if (next is Move.Circle or Move.Aim or Move.Charge) Head.Open = false;
        if (next == Move.Circle) {
            chargeTimer = chargeEvery * (Stage == Phase.Exposed ? 0.5f : 1f) * Random.Range(0.85f, 1.15f);
            volleyTimer = Mathf.Max(volleyTimer, 1.6f);
            var ship = LevelGate.Ship;
            if (ship != null) {
                Vector2 d = Head.Body.position - ship.position;
                theta = Mathf.Atan2(d.y / orbit.y, d.x / orbit.x);
                orbitSide = Vector2.SignedAngle(d, Dir(heading)) >= 0f ? 1 : -1;
            }
        }
    }

    void Circle(Rigidbody2D ship, Vector2 at, float dt) {
        float pace = Stage == Phase.Hunt ? speed : furySpeed;
        currentSpeed = Mathf.MoveTowards(currentSpeed, pace, 40f * dt);
        // The point it chases runs ahead on an ellipse that breathes in and out, so it keeps sweeping closer and away
        Vector2 d = at - ship.position;
        float here = Mathf.Atan2(d.y / orbit.y, d.x / orbit.x);
        theta = here + orbitSide * 0.55f;
        float breathe = 1f + 0.16f * Mathf.Sin(Time.time * 0.55f);
        Vector2 target = ship.position + new Vector2(Mathf.Cos(theta) * orbit.x, Mathf.Sin(theta) * orbit.y) * breathe;
        Steer(target - at, turnSpeed, dt);
        heading += Mathf.Sin(Time.time * 3.1f) * 22f * dt; // swims, doesn't fly

        volleyTimer -= dt;
        if (volleyTimer <= 0f) {
            volleyTimer = volleyEvery * Random.Range(0.85f, 1.2f);
            if (Stage == Phase.Exposed) MouthVolley(ship); else NodeVolley(ship);
        }
        if (Stage == Phase.Hunt) return;
        chargeTimer -= dt;
        if (chargeTimer <= 0f && d.magnitude > 21f) Go(Move.Aim);
    }

    void Aim(Rigidbody2D ship, Vector2 at, Vector2 toShip, float dt) {
        if (timer <= dt * 1.5f) JuiceAudio.Play(Sfx.Charge, at, 1f, 0.3f);
        currentSpeed = Mathf.MoveTowards(currentSpeed, 2.5f, 60f * dt);
        ActionProgress = Mathf.Clamp01(timer / aimTime);
        // Follows the ship, then holds: the last 0.35 s are the crew's
        if (timer < aimTime - 0.35f) Steer(toShip, 320f, dt);
        laneFrom = at;
        laneDir = Dir(heading);
        if (timer < aimTime) return;
        Go(Move.Charge);
        JuiceAudio.Play(Sfx.Boost, at, 1f, 0.55f);
        JuiceCamera.Shake(0.45f);
        JuiceVfx.Ring(at, 1f, 7f, JuiceVfx.Hdr(JuiceVfx.Danger, 3f), 0.35f, 0.3f);
    }

    void Steer(Vector2 toward, float rate, float dt) {
        heading = Mathf.MoveTowardsAngle(heading, Mathf.Atan2(toward.y, toward.x) * Mathf.Rad2Deg, rate * dt);
    }

    // ---------- Body ----------

    void Extend(Vector2 head) {
        // trail[0] is always the head itself; a new fixed point is left behind every TrailStep
        trail[0] = head;
        while ((trail[0] - trail[1]).magnitude > TrailStep * 2f) {
            Vector2 p = trail[1] + (trail[0] - trail[1]).normalized * TrailStep;
            trail.Insert(1, p);
            trail.RemoveAt(trail.Count - 1);
        }
    }

    void PlaceBody(bool jump) {
        for (int i = 0; i < parts.Length; i++) {
            if (parts[i] == null) continue;
            Vector2 p = PointAt(i * spacing);
            if (jump) {
                parts[i].transform.position = p;
                parts[i].Body.position = p;
            } else parts[i].Body.MovePosition(p);
        }
    }

    // Once per cooldown for the whole body. The shield takes it for the side it covers, and a blocked charge stuns the boss
    void Touch(Rigidbody2D ship) {
        if (Time.time < nextTouch) return;
        foreach (var p in parts) {
            if (p == null || p.kind == LeviathanPart.Kind.Node && !p.Alive) continue;
            Vector2 at = p.Body.position, hull = ship.ClosestPoint(at);
            bool shielded = ShieldModule.Covering(ship, at) is { } shield && Vector2.Distance(at, ship.position) < shield.OuterRadius + p.Radius;
            if (!shielded && Vector2.Distance(at, hull) > p.Radius && !ship.OverlapPoint(at)) continue;

            bool ram = p == Head && Action == Move.Charge;
            nextTouch = Time.time + (ram ? 2.5f : touchCooldown); // the body sliding past after a ram is free
            Vector2 away = (ship.position - at).normalized;
            ship.AddForce(away * ((ram ? 16f : 7f) * ship.mass), ForceMode2D.Impulse);
            if (shielded) {
                JuiceVfx.Impact(at - -away * p.Radius, -away, JuiceVfx.Turquoise, ram ? 2.4f : 1.3f);
                JuiceAudio.Play(Sfx.ShieldBump, at, 1f, ram ? 0.6f : 0.85f);
                JuiceCamera.Shake(ram ? 0.8f : 0.35f);
                if (!ram) return;
                JuiceTime.Hitstop(0.1f);
                JuiceTime.SlowMo(0.35f, 0.5f, 0.3f);
                currentSpeed = 0f;
                Go(Move.Stunned);
                return;
            }
            if (ship.TryGetComponent(out Damageable hp)) hp.DealDamage(new DamageInfo(ram ? chargeDamage : bodyDamage, DamageType.Contact, at, gameObject));
            return;
        }
    }

    // ---------- Attacks ----------

    ProjectileLauncher[] mouths;

    // The body swims on while a shot winds up, so keep aiming: the shot leaves in the latest direction passed
    void KeepAiming(Rigidbody2D ship) {
        foreach (var p in parts) {
            if (p != null && p.kind == LeviathanPart.Kind.Node && p.Alive && p.Launcher.IsWindingUp) p.Launcher.TryFire(ship.position - p.Body.position);
        }
        if (mouths != null && mouths.Length > 0 && mouths[0].IsWindingUp) FireMouths(ship);
    }

    void NodeVolley(Rigidbody2D ship) {
        var ready = new List<LeviathanPart>();
        foreach (var p in parts) if (p != null && p.kind == LeviathanPart.Kind.Node && p.Alive) ready.Add(p);
        ready.Sort((a, b) => (a.Body.position - ship.position).sqrMagnitude.CompareTo((b.Body.position - ship.position).sqrMagnitude));
        for (int i = 0; i < Mathf.Min(volleyNodes, ready.Count); i++) StartCoroutine(FireLater(ready[i], ship, i * 0.28f));
    }

    IEnumerator FireLater(LeviathanPart node, Rigidbody2D ship, float delay) {
        yield return new WaitForSeconds(delay);
        if (node != null && node.Alive && ship != null && Stage != Phase.Dying) node.Launcher.TryFire(ship.position - node.Body.position);
    }

    void MouthVolley(Rigidbody2D ship) {
        mouths ??= Head.GetComponents<ProjectileLauncher>();
        FireMouths(ship);
    }

    void FireMouths(Rigidbody2D ship) {
        Vector2 d = ship.position - Head.Body.position;
        int n = Mathf.Min(mouthOrbs, mouths.Length);
        for (int i = 0; i < n; i++) mouths[i].TryFire(Quaternion.Euler(0f, 0f, (i - (n - 1) * 0.5f) * mouthFan) * d);
    }

    // ---------- Phases ----------

    void HandleNodeDied() {
        NodesLeft--;
        JuiceCamera.Shake(0.6f);
        if (Stage == Phase.Hunt && NodesLeft <= nodesAtStart / 2) Advance(Phase.Fury);
        if (NodesLeft <= 0) Advance(Phase.Exposed);
    }

    void Advance(Phase next) {
        if (Stage == next || Stage == Phase.Dying) return;
        Stage = next;
        JuiceTime.SlowMo(0.3f, 0.9f, 0.4f);
        JuiceCamera.Shake(0.85f);
        JuiceCamera.Vignette(0.35f, next == Phase.Fury ? new Color(1f, 0.25f, 0.1f) : JuiceVfx.Violet);
        JuiceAudio.PlaySteady(Sfx.Lose, Head.Body.position, 0.9f, next == Phase.Fury ? 0.7f : 0.85f);
        JuiceRumble.All(0.7f, 0.5f, 0.5f);
        foreach (var p in parts) if (p != null) JuiceVfx.Burst(p.Body.position, Vector2.zero, 360f, 6, 24f, JuiceVfx.Danger, 0.45f, 0.6f);
        chargeTimer = 2.2f;
        if (Action != Move.Circle) Go(Move.Circle);
        chargeTimer = 2.2f;
    }

    void HandleHeadDied() {
        if (Stage == Phase.Dying) return;
        Stage = Phase.Dying;
        StopAllCoroutines();
        StartCoroutine(Die());
    }

    // Link by link from the tail, faster and faster, then nothing for a breath, then the head
    IEnumerator Die() {
        foreach (var p in parts) if (p != null) p.Shape.enabled = false;
        foreach (var shot in FindObjectsByType<Projectile>()) if (shot.gameObject.layer == 14) shot.Block(null);
        JuiceTime.Hitstop(0.12f);
        JuiceTime.SlowMo(0.25f, 1.1f, 0.5f);
        JuiceAudio.PlaySteady(Sfx.ShipExplode, Head.Body.position, 1f, 0.8f);
        yield return new WaitForSecondsRealtime(0.9f);
        for (int i = parts.Length - 1; i > 0; i--) {
            float k = 1f - (float)i / parts.Length;
            Vector2 at = parts[i].Body.position;
            Dead01 = k;
            JuiceVfx.Death(at, Random.insideUnitCircle, Vector2.one * 1.3f, i % 2 == 0 ? JuiceVfx.Violet : JuiceVfx.Turquoise, new Color(0.1f, 0.14f, 0.25f));
            JuiceAudio.Play(Sfx.EnemyDie, at, 0.8f, 0.7f + 0.5f * k);
            JuiceCamera.Shake(0.3f + 0.2f * k);
            Destroy(parts[i].gameObject);
            yield return new WaitForSeconds(Mathf.Lerp(0.17f, 0.05f, k));
        }
        yield return new WaitForSeconds(0.75f);
        Vector2 head = Head.Body.position;
        for (int i = 0; i < 26; i++) {
            JuiceVfx.Implode(head, 4, i % 2 == 0 ? JuiceVfx.Jelly : JuiceVfx.Turquoise, Mathf.Lerp(9f, 3f, i / 26f), 0.8f);
            yield return new WaitForSeconds(0.025f);
        }
        Dead01 = 1f;
        JuiceTime.Hitstop(0.14f);
        JuiceVfx.Explosion(head, JuiceVfx.Jelly, 1.7f, new Color(0.1f, 0.14f, 0.25f));
        JuiceVfx.Motes(head, 60, JuiceVfx.Turquoise, 9f);
        JuiceVfx.Bubbles(head, 50, 7f, 1.4f);
        JuiceAudio.PlaySteady(Sfx.ShipExplode, head, 1f, 0.6f);
        JuiceCamera.Shake(1f);
        JuiceRumble.All(1f, 1f, 0.8f);
        Destroy(Head.gameObject);
        yield return new WaitForSecondsRealtime(1.3f);
        if (LevelGate.IsPlaying) LevelManager.Instance.Complete();
        Destroy(gameObject);
    }
}

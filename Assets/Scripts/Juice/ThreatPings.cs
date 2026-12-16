using System.Collections.Generic;
using UnityEngine;

// Added at runtime to the ship by JuiceCoordinator. Glowing sonar chevrons just outside the hull that point at trouble:
// - every enemy latched onto this ship: urgent, fast-pulsing magenta, right above the latch
// - the closest engaged enemies (EnemyBrain.Engaged, layer 13): softer amber -> red pips on their bearing
// Reads only HullAttacher / EnemyBrain, so any enemy type built on them gets pings with no setup.
// Nearest (the crew looks at it) and InCombat (the music follows it) keep working with the pings switched off.
[DefaultExecutionOrder(200)] // after everything moved this frame
public class ThreatPings : MonoBehaviour {
    [SerializeField] float radius = 10.8f;       // from the ship's center (the hull is 9.65, the shield starts at 11)
    [SerializeField] float range = 35f;
    [SerializeField] int maxEngaged = 4;
    [SerializeField] float hideWithin = 1.5f;    // an engaged enemy this close to the ring needs no pointer
    [SerializeField] float scanInterval = 0.2f;

    const int EnemyLayer = 13;
    static readonly Color Urgent = new(1f, 0.12f, 0.42f);
    static readonly Color Near = new(1f, 0.28f, 0.2f);

    class Ping {
        public Transform root;
        public SpriteRenderer armA, armB, halo;
        public Component target;
        public bool latched, wanted;
        public float alpha, phase;
    }

    Rigidbody2D ship;
    readonly List<Ping> pings = new();
    readonly List<(EnemyBrain brain, float distance)> engaged = new();
    float scanTimer;

    public static Vector2? Nearest { get; private set; }  // closest latched or engaged enemy
    public static bool InCombat => Nearest.HasValue;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Nearest = null;

    void Awake() => ship = GetComponent<Rigidbody2D>();

    void OnDisable() {
        Nearest = null;
        foreach (var p in pings) if (p.root != null) p.root.gameObject.SetActive(false);
    }

    void OnDestroy() {
        foreach (var p in pings) if (p.root != null) Destroy(p.root.gameObject);
    }

    void LateUpdate() {
        float dt = Time.deltaTime;
        foreach (var p in pings) p.wanted = false;

        bool playing = LevelGate.IsPlaying;
        if (playing) Scan(dt);
        FindNearest(playing);
        if (JuiceCoordinator.ThreatPingsOn && playing && JuiceVfx.CapsuleSprite != null) {
            foreach (var a in HullAttacher.Attached) {
                if (a != null && a.AttachedShip == ship) Want(a, true);
            }
            foreach (var (brain, _) in engaged) {
                if (brain != null && brain.CurrentState == EnemyBrain.State.Engaged && !IsLatched(brain)) Want(brain, false);
            }
        }

        foreach (var p in pings) Animate(p, dt);
    }

    static bool IsLatched(Component enemy) => enemy.TryGetComponent(out HullAttacher a) && a.IsAttached;

    void FindNearest(bool playing) {
        Nearest = null;
        if (!playing) return;
        foreach (var a in HullAttacher.Attached) if (a != null && a.AttachedShip == ship) { Nearest = a.transform.position; return; }
        foreach (var (brain, _) in engaged) if (brain != null && brain.CurrentState == EnemyBrain.State.Engaged) { Nearest = brain.transform.position; return; } // sorted by distance
    }

    void Scan(float dt) {
        scanTimer -= dt;
        if (scanTimer > 0f) return;
        scanTimer = scanInterval;
        engaged.Clear();
        Vector2 center = transform.position;
        foreach (var brain in FindObjectsByType<EnemyBrain>()) {
            if (brain.gameObject.layer != EnemyLayer || brain.CurrentState != EnemyBrain.State.Engaged || IsLatched(brain)) continue;
            float d = Vector2.Distance(brain.transform.position, center);
            if (d > range) continue;
            foreach (var p in pings) if (p.target == brain) { d -= 2f; break; } // sticky: near-ties don't swap pings back and forth
            engaged.Add((brain, d));
        }
        engaged.Sort((x, y) => x.distance.CompareTo(y.distance));
        if (engaged.Count > maxEngaged) engaged.RemoveRange(maxEngaged, engaged.Count - maxEngaged);
    }

    // Keep (or start) the ping for this target
    void Want(Component target, bool latched) {
        Ping free = null;
        foreach (var p in pings) {
            if (p.target == target && p.latched == latched) { p.wanted = true; return; }
            if (p.target == null && !p.wanted) free ??= p;
        }
        if (free == null) pings.Add(free = Build());
        free.target = target;
        free.latched = latched;
        free.wanted = true;
        free.alpha = 0f;
        free.phase = 0f;
    }

    void Animate(Ping p, float dt) {
        p.alpha = Mathf.MoveTowards(p.alpha, p.wanted ? 1f : 0f, dt * 6.5f);
        if (p.target == null || !p.wanted && p.alpha <= 0f) { // gone or fully faded: back to the pool
            p.target = null;
            p.alpha = 0f;
            if (p.root.gameObject.activeSelf) p.root.gameObject.SetActive(false);
            return;
        }
        if (!p.root.gameObject.activeSelf) p.root.gameObject.SetActive(true);

        Vector2 center = transform.position;
        Vector2 d = (Vector2)p.target.transform.position - center;
        Vector2 dir = d.sqrMagnitude > 1e-4f ? d.normalized : Vector2.up;

        p.phase += dt * (p.latched ? 3.4f : 1.5f);
        float beat = 0.5f + 0.5f * Mathf.Cos(p.phase * Mathf.PI * 2f);
        beat *= beat; // short bright blip, longer rest: a sonar ping rather than a blink

        float r = radius, alpha = p.alpha, size, glow;
        Color color;
        if (p.latched) {
            // Clear of the creature's body, pointing back in at it
            r = Mathf.Max(radius, d.magnitude + 1.3f) + 0.35f * beat;
            size = 1.15f + 0.25f * beat;
            color = Urgent;
            glow = 1.6f + 2.6f * beat;
            alpha *= 0.65f + 0.35f * beat;
        } else {
            float gap = d.magnitude - radius;
            float closeness = 1f - Mathf.Clamp01(gap / (range - radius));
            alpha *= Mathf.Clamp01((gap - hideWithin) / 1.5f) * (0.4f + 0.45f * beat);
            size = 0.9f + 0.25f * closeness;
            color = Color.Lerp(JuiceVfx.Amber, Near, closeness);
            glow = 1.2f + 0.9f * beat;
            r += 0.15f * beat;
        }

        p.root.position = center + dir * r;
        p.root.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + (p.latched ? 180f : 0f));
        p.root.localScale = Vector3.one * size;
        Color c = JuiceVfx.Hdr(color, glow);
        c.a = alpha;
        p.armA.color = p.armB.color = c;
        p.halo.color = new Color(color.r * 0.9f, color.g * 0.9f, color.b * 0.9f, alpha * (p.latched ? 0.55f : 0.3f));
    }

    // ">" built from two soft capsules, pointing along local +x, plus a faint halo
    Ping Build() {
        var root = new GameObject("JuiceThreatPing").transform;
        var p = new Ping { root = root };
        p.halo = Part(root, "Halo", JuiceVfx.HaloSprite, Vector3.zero, 0f, new Vector3(2.6f, 2.6f, 1f), 0);
        p.armA = Part(root, "ArmA", JuiceVfx.CapsuleSprite, new Vector3(0f, 0.27f, 0f), 45f, new Vector3(0.42f, 0.85f, 1f), 1);
        p.armB = Part(root, "ArmB", JuiceVfx.CapsuleSprite, new Vector3(0f, -0.27f, 0f), -45f, new Vector3(0.42f, 0.85f, 1f), 1);
        root.gameObject.SetActive(false);
        return p;
    }

    static SpriteRenderer Part(Transform root, string name, Sprite sprite, Vector3 pos, float angle, Vector3 scale, int order) {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        go.transform.localScale = scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingOrder = 20 + order; // over the shield arc, under bursts
        return sr;
    }
}

using System.Collections.Generic;
using UnityEngine;

// A river inside the sea, along a line of child points (two or more, in flow order). Carries the ship, enemies and shots.
// The ship can fight it, but riding it is much faster than its own engine.
[DefaultExecutionOrder(-50)] // before Projectile moves, so a drifting shot also flies on this step
public class AbyssalCurrent : MonoBehaviour {
    [SerializeField] float width = 15f;
    [SerializeField] float flowSpeed = 21f;
    [Tooltip("How hard the ship is pulled to that speed. Its own water drag (2.75) pulls back, so 8 reaches about 3/4 of flowSpeed")]
    [SerializeField] float shipPull = 8f;
    [SerializeField] float enemyPull = 5f;
    [Tooltip("Share of the flow that shots are carried by")]
    [SerializeField, Range(0f, 1f)] float shotDrift = 0.55f;
    [SerializeField] Color color = new(0.25f, 0.85f, 1f);

    const int Ribbons = 7, Points = 96;

    Vector2[] path;
    float[] distance;
    Rect bounds;
    readonly List<Collider2D> hits = new();
    readonly HashSet<Rigidbody2D> done = new();
    readonly LineRenderer[] ribbons = new LineRenderer[Ribbons];
    readonly float[] seed = new float[Ribbons];
    readonly Gradient gradient = new();
    readonly GradientColorKey[] colorKeys = new GradientColorKey[2];
    readonly GradientAlphaKey[] alphaKeys = new GradientAlphaKey[6];
    float due;
    bool shipInside;

    float Length => distance[^1];

    void Start() {
        var points = new List<Vector2>();
        foreach (Transform t in transform) points.Add(t.position);
        if (points.Count < 2) { enabled = false; return; }
        // Catmull-Rom through the points, so the river has no corners
        var smooth = new List<Vector2>();
        for (int i = 0; i + 1 < points.Count; i++) {
            Vector2 a = points[Mathf.Max(0, i - 1)], b = points[i], c = points[i + 1], d = points[Mathf.Min(points.Count - 1, i + 2)];
            for (int k = 0; k < 10; k++) {
                float t = k / 10f;
                smooth.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t)));
            }
        }
        smooth.Add(points[^1]);
        path = smooth.ToArray();
        distance = new float[path.Length];
        Vector2 min = path[0], max = path[0];
        for (int i = 1; i < path.Length; i++) {
            distance[i] = distance[i - 1] + Vector2.Distance(path[i - 1], path[i]);
            min = Vector2.Min(min, path[i]);
            max = Vector2.Max(max, path[i]);
        }
        bounds = Rect.MinMaxRect(min.x - width, min.y - width, max.x + width, max.y + width);
        for (int i = 0; i < Ribbons; i++) {
            ribbons[i] = ProtoGlow.Line("Ribbon", transform, Points, i % 3 == 0 ? 0.85f : 0.4f, 1.5f, -5);
            seed[i] = Random.value * 10f;
        }
    }

    // The flow at p: its direction, and how deep inside the river p is (1 = middle, 0 = edge)
    public bool Sample(Vector2 p, out Vector2 direction, out float depth) {
        direction = Vector2.zero;
        depth = 0f;
        if (path == null || !bounds.Contains(p)) return false;
        float best = float.MaxValue;
        for (int i = 0; i + 1 < path.Length; i++) {
            Vector2 ab = path[i + 1] - path[i];
            float t = Mathf.Clamp01(Vector2.Dot(p - path[i], ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
            float d = (path[i] + ab * t - p).sqrMagnitude;
            if (d >= best) continue;
            best = d;
            direction = ab.normalized;
        }
        depth = 1f - Mathf.Sqrt(best) / (width * 0.5f);
        return depth > 0f;
    }

    void FixedUpdate() {
        if (path == null || !LevelGate.IsPlaying) return;
        var filter = new ContactFilter2D { useTriggers = true, useLayerMask = true, layerMask = (1 << 8) | (1 << 13) | (1 << 14) | (1 << 15) };
        Physics2D.OverlapArea(bounds.min, bounds.max, filter, hits);
        done.Clear();
        bool inside = false;
        float dt = Time.fixedDeltaTime;
        foreach (var col in hits) {
            var rb = col.attachedRigidbody;
            if (rb == null || !done.Add(rb) || !Sample(rb.position, out Vector2 dir, out float depth)) continue;
            float grip = Mathf.Clamp01(depth * 2.5f), speed = Vector2.Dot(rb.linearVelocity, dir);
            switch (rb.gameObject.layer) {
                case 8:
                    inside = true;
                    float lack = flowSpeed * grip - speed;
                    if (lack > 0f) rb.AddForce(dir * (lack * shipPull * rb.mass));
                    break;
                case 13:
                    if (rb.bodyType == RigidbodyType2D.Dynamic) rb.linearVelocity += dir * (Mathf.Max(0f, flowSpeed * 0.8f * grip - speed) * enemyPull * dt);
                    break;
                default: // shots are kinematic and fly on from wherever they are
                    rb.position += dir * (flowSpeed * shotDrift * grip * dt);
                    break;
            }
        }
        if (inside && !shipInside) JuiceAudio.Play(Sfx.Boost, LevelGate.Ship.position, 0.5f, 0.75f);
        shipInside = inside;
    }

    // ---------- Looks ----------

    Vector2 At(float along, out Vector2 side) {
        along = Mathf.Clamp(along, 0f, Length);
        int i = System.Array.BinarySearch(distance, along);
        if (i < 0) i = ~i - 1;
        i = Mathf.Clamp(i, 0, path.Length - 2);
        Vector2 d = path[i + 1] - path[i];
        side = new Vector2(-d.y, d.x).normalized;
        return Vector2.Lerp(path[i], path[i + 1], (along - distance[i]) / Mathf.Max(1e-5f, distance[i + 1] - distance[i]));
    }

    void Update() {
        var cam = Camera.main;
        if (path == null || cam == null) return;
        Vector2 view = new(cam.orthographicSize * cam.aspect + 6f, cam.orthographicSize + 6f), at = cam.transform.position;
        bool seen = bounds.Overlaps(new Rect(at - view, view * 2f));
        foreach (var r in ribbons) r.enabled = seen;
        if (!seen || Time.deltaTime <= 0f) return;

        // Pulses of light run down wavy ribbons: that motion is what says "this way"
        float t = Time.time;
        for (int i = 0; i < Ribbons; i++) {
            float lane = ((i + 0.5f) / Ribbons - 0.5f) * width * 0.86f;
            for (int k = 0; k < Points; k++) {
                float along = k / (Points - 1f) * Length;
                Vector2 p = At(along, out Vector2 side);
                float wave = Mathf.Sin(along * 0.16f - t * 2.6f + seed[i]) * 0.9f + Mathf.Sin(along * 0.07f - t * 1.3f + seed[i] * 2f) * 0.8f;
                ribbons[i].SetPosition(k, p + side * (lane + wave));
            }
            float head = Mathf.Repeat(t * flowSpeed / Length * 0.9f + seed[i], 1.4f) - 0.2f;
            float dim = 0.2f, bright = i % 3 == 0 ? 1f : 0.7f;
            alphaKeys[0] = new GradientAlphaKey(0f, 0f);
            alphaKeys[1] = new GradientAlphaKey(dim, 0.06f);
            alphaKeys[2] = new GradientAlphaKey(dim, Mathf.Clamp(head - 0.16f, 0.07f, 0.9f));
            alphaKeys[3] = new GradientAlphaKey(head > 0.07f && head < 0.92f ? bright : dim, Mathf.Clamp(head, 0.08f, 0.91f));
            alphaKeys[4] = new GradientAlphaKey(dim, Mathf.Clamp(head + 0.04f, 0.09f, 0.94f));
            alphaKeys[5] = new GradientAlphaKey(0f, 1f);
            colorKeys[0] = new GradientColorKey(color, 0f);
            colorKeys[1] = new GradientColorKey(Color.Lerp(color, Color.white, 0.25f), 1f);
            gradient.SetKeys(colorKeys, alphaKeys);
            ribbons[i].colorGradient = gradient;
        }
        due += Time.deltaTime * Length * 0.55f;
        while (due >= 1f) {
            due -= 1f;
            Vector2 p = At(Random.value * Length, out Vector2 side) + side * (Random.Range(-0.46f, 0.46f) * width), dir = new(side.y, -side.x);
            if (!ProtoGlow.OnScreen(p, 2f)) continue;
            Color c = Color.Lerp(color, Color.white, Random.value * 0.3f);
            c.a = 0.5f;
            if (Random.value < 0.75f) JuiceVfx.Emit(JuiceVfx.Layer.Motes, p, dir, 5f, 1, flowSpeed * 2.2f, c, Random.Range(0.25f, 0.55f), Random.Range(0.6f, 1.1f));
            else JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, dir, 8f, 1, flowSpeed * 1.4f, new Color(0.75f, 0.95f, 1f, 0.8f), Random.Range(0.2f, 0.5f), 1f);
        }
    }

    void OnDrawGizmos() {
        Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.8f);
        for (int i = 0; i + 1 < transform.childCount; i++) Gizmos.DrawLine(transform.GetChild(i).position, transform.GetChild(i + 1).position);
        foreach (Transform t in transform) Gizmos.DrawWireSphere(t.position, width * 0.5f);
    }
}

using System.Collections.Generic;
using UnityEngine;

// The middle line of a cave, for building long levels fast. Child objects are the points, in order; a point's scale X is how wide the
// water is there (half the width). Then Lumens > Build Cave From Route makes the two rock walls around it.
// The ship needs about 11, a comfortable passage is 16-18, a fighting chamber 25-35.
public class CaveRoute : MonoBehaviour {
    [Tooltip("How ragged the rock is, in units. 0 = smooth pipe")]
    [Range(0f, 8f)] public float roughness = 5f;
    [Tooltip("Another number, another shape of the same route")]
    public int seed = 1;
    [Tooltip("Solid rock around the cave, in units. At least a screen, or the crew sees the end of the world")]
    public float border = 60f;

    public const float MinHalfWidth = 13f; // below this the route warns: the ship is 9.65 wide, and rough walls take some of it

    public List<Vector3> Points() {
        var p = new List<Vector3>();
        foreach (Transform t in transform) p.Add(new Vector3(t.position.x, t.position.y, Mathf.Abs(t.localScale.x)));
        return p;
    }

    // In the game it also shows the goal arrow the way: a bit ahead along the route, not through the rock
    const float Ahead = 32f;
    List<Vector3> way;

    void OnEnable() {
        way = Points();
        if (way.Count > 1) ShipHud.GoalGuide = Guide;
    }

    void OnDisable() {
        if (ShipHud.GoalGuide == Guide) ShipHud.GoalGuide = null;
    }

    Vector2 Guide(Vector2 from) {
        int at = 0;
        float best = float.MaxValue, on = 0f;
        for (int i = 0; i + 1 < way.Count; i++) {
            Vector2 a = way[i], ab = (Vector2)way[i + 1] - a;
            float t = Mathf.Clamp01(Vector2.Dot(from - a, ab) / Mathf.Max(0.001f, ab.sqrMagnitude)), d = (a + ab * t - from).sqrMagnitude;
            if (d < best) (best, at, on) = (d, i, t);
        }
        float left = Ahead;
        Vector2 p = Vector2.Lerp(way[at], way[at + 1], on);
        for (int i = at + 1; i < way.Count; i++) {
            float step = Vector2.Distance(p, way[i]);
            if (step >= left) return Vector2.MoveTowards(p, way[i], left) - from;
            left -= step;
            p = way[i];
        }
        return p - from;
    }

    public float Length() {
        var p = Points();
        float d = 0f;
        for (int i = 0; i + 1 < p.Count; i++) d += Vector2.Distance(p[i], p[i + 1]);
        return d;
    }

    // Above 0 = water, below = rock; about the distance to the wall
    public static float Field(List<Vector3> route, Vector2 p, float roughness, int seed) {
        float best = -999f;
        for (int i = 0; i + 1 < route.Count; i++) {
            Vector2 a = route[i], ab = (Vector2)route[i + 1] - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.001f, ab.sqrMagnitude));
            best = Mathf.Max(best, Mathf.Lerp(route[i].z, route[i + 1].z, Mathf.SmoothStep(0f, 1f, t)) - Vector2.Distance(p, a + ab * t));
        }
        float o = seed * 17.3f % 500f;
        return best + (Mathf.PerlinNoise(p.x * 0.07f + 40f + o, p.y * 0.07f + 90f) - 0.42f) * roughness
                    + (Mathf.PerlinNoise(p.x * 0.25f + 7f, p.y * 0.25f + o) - 0.5f) * (roughness * 0.36f);
    }

    void OnDrawGizmos() {
        var p = Points();
        for (int i = 0; i < p.Count; i++) {
            Gizmos.color = p[i].z < MinHalfWidth ? Color.red : new Color(0.2f, 1f, 0.85f, 0.8f);
            Gizmos.DrawWireSphere((Vector2)p[i], p[i].z);
            if (i + 1 < p.Count) Gizmos.DrawLine((Vector2)p[i], (Vector2)p[i + 1]);
        }
    }
}

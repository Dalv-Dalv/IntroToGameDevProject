using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Lumens > New Cave Route: a small example route in the open scene or prefab. Move, add and scale its points.
// Lumens > Build Cave From Route: (re)builds the rock around it, as two normal CaveRocks next to the route. Building again replaces them.
public static class CaveRouteBuilder {
    const float Cell = 1.5f, Step = 2.6f; // grid size, distance between wall points
    const string RockPath = "Assets/Prefabs/Levels/CaveRock.prefab", WallsName = "Route Walls";

    [MenuItem("Lumens/New Cave Route")]
    static void New() {
        var go = new GameObject("CaveRoute", typeof(CaveRoute));
        if (Selection.activeTransform != null) go.transform.SetParent(Selection.activeTransform, false);
        foreach (var (x, y, r) in new[] { (0f, 0f, 25f), (12f, -45f, 17f), (60f, -70f, 17f), (95f, -105f, 30f), (60f, -145f, 17f) }) AddPoint(go.transform, new Vector2(x, y), r);
        Undo.RegisterCreatedObjectUndo(go, "New cave route");
        Selection.activeGameObject = go;
    }

    public static void AddPoint(Transform route, Vector2 at, float halfWidth) {
        var p = new GameObject("Point " + (route.childCount + 1)).transform;
        p.SetParent(route, false);
        p.localPosition = at;
        p.localScale = new Vector3(halfWidth, halfWidth, 1f);
    }

    [MenuItem("Lumens/Build Cave From Route", true)]
    static bool CanBuild() => Selection.activeGameObject != null && Selection.activeGameObject.GetComponentInParent<CaveRoute>() != null;

    [MenuItem("Lumens/Build Cave From Route")]
    static void BuildSelected() {
        var route = Selection.activeGameObject.GetComponentInParent<CaveRoute>();
        string problem = Build(route);
        if (problem != null) EditorUtility.DisplayDialog("Build Cave From Route", problem, "OK");
        else Debug.Log($"Cave built: {route.Length():0} units of route, about {route.Length() / 10f:0} s of flying without stops.", route);
    }

    // null = done, else what's wrong with the route
    public static string Build(CaveRoute route) {
        var points = route.Points();
        if (points.Count < 2) return "The route needs at least two points (child objects).";
        for (int i = 0; i < points.Count; i++) if (points[i].z < CaveRoute.MinHalfWidth) return $"Point {i + 1} is too narrow for the ship: {points[i].z:0.#}, needs {CaveRoute.MinHalfWidth}.";

        var loops = Outline(points, route.roughness, route.seed);
        if (loops.Count == 0) return "No cave came out. Are the points on top of each other?";
        var loop = Thin(loops[0]);
        // A route that crosses itself leaves rock islands inside. They get a rock each
        var islands = loops.Skip(1).Where(l => l.Count > 12).Select(Thin).Where(l => l.Count > 5).ToList();

        // Split the outline at its highest and lowest point into a left and a right wall, and close each around the outside
        int top = 0, bottom = 0;
        for (int i = 0; i < loop.Count; i++) {
            if (loop[i].y > loop[top].y) top = i;
            if (loop[i].y < loop[bottom].y) bottom = i;
        }
        var one = Chain(loop, top, bottom);
        var two = Chain(loop, bottom, top);
        two.Reverse();
        // The outline runs with water on its left: going down from the top that's the cave's left wall
        var (left, right) = Area(loop) > 0f ? (one, two) : (two, one);
        float xl = loop.Min(p => p.x) - route.border, xr = loop.Max(p => p.x) + route.border, yt = loop[top].y + route.border, yb = loop[bottom].y - route.border;
        left.AddRange(new Vector2[] { new(left[^1].x, yb), new(xl, yb), new(xl, yt), new(left[0].x, yt) });
        right.AddRange(new Vector2[] { new(right[^1].x, yb), new(xr, yb), new(xr, yt), new(right[0].x, yt) });

        var parent = route.transform.parent;
        var siblings = parent != null ? parent.Cast<Transform>() : route.gameObject.scene.GetRootGameObjects().Select(g => g.transform);
        var old = siblings.FirstOrDefault(t => t.name == WallsName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var walls = new GameObject(WallsName).transform;
        walls.SetParent(parent, false);
        Rock(walls, "Wall Left", left);
        Rock(walls, "Wall Right", right);
        for (int i = 0; i < islands.Count; i++) Rock(walls, "Island " + (i + 1), islands[i]);
        Undo.RegisterCreatedObjectUndo(walls.gameObject, "Build cave");
        return null;
    }

    static void Rock(Transform parent, string name, List<Vector2> points) {
        var rock = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RockPath), parent);
        rock.name = name;
        Vector2 middle = points.Aggregate((a, b) => a + b) / points.Count;
        rock.transform.position = middle;
        rock.GetComponent<PolygonCollider2D>().SetPath(0, points.Select(p => p - middle).ToArray());
        rock.GetComponent<PolygonTextureClipper2D>().RebuildMesh();
    }

    static List<Vector2> Chain(List<Vector2> loop, int from, int to) {
        var l = new List<Vector2>();
        for (int i = from; ; i = (i + 1) % loop.Count) {
            l.Add(loop[i]);
            if (i == to) return l;
        }
    }

    static float Area(List<Vector2> l) {
        float a = 0f;
        for (int i = 0; i < l.Count; i++) a += l[i].x * l[(i + 1) % l.Count].y - l[(i + 1) % l.Count].x * l[i].y;
        return a * 0.5f;
    }

    static List<Vector2> Thin(List<Vector2> l) {
        var thin = new List<Vector2> { l[0] };
        foreach (var p in l) if (Vector2.Distance(p, thin[^1]) > Step) thin.Add(p);
        return thin;
    }

    // Marching squares over the route's field: closed loops with the water on their left, the longest first
    static List<List<Vector2>> Outline(List<Vector3> route, float roughness, int seed) {
        float pad = roughness + 8f, x0 = route.Min(p => p.x - p.z) - pad, y0 = route.Min(p => p.y - p.z) - pad;
        int nx = (int)((route.Max(p => p.x + p.z) + pad - x0) / Cell) + 2, ny = (int)((route.Max(p => p.y + p.z) + pad - y0) / Cell) + 2;
        var h = new float[nx, ny];
        for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) h[i, j] = CaveRoute.Field(route, new Vector2(x0 + i * Cell, y0 + j * Cell), roughness, seed);

        // An edge of the grid: its lower left corner, and whether it runs along x (0) or y (1)
        var next = new Dictionary<(int, int, int), (int, int, int)>();
        (int, int, int) Edge(int i, int j, int side) => side switch { 0 => (i, j, 0), 1 => (i + 1, j, 1), 2 => (i, j + 1, 0), _ => (i, j, 1) };
        Vector2 Point((int i, int j, int along) e) {
            float a = h[e.i, e.j], b = e.along == 0 ? h[e.i + 1, e.j] : h[e.i, e.j + 1], t = a / (a - b);
            return new Vector2(x0 + (e.i + (e.along == 0 ? t : 0f)) * Cell, y0 + (e.j + (e.along == 1 ? t : 0f)) * Cell);
        }
        // For each of the 16 cases: pairs of sides (bottom 0, right 1, top 2, left 3) a wall runs from and to
        int[][] cases = { new int[0], new[] { 0, 3 }, new[] { 1, 0 }, new[] { 1, 3 }, new[] { 2, 1 }, new[] { 0, 3, 2, 1 }, new[] { 2, 0 }, new[] { 2, 3 },
                          new[] { 3, 2 }, new[] { 0, 2 }, new[] { 1, 0, 3, 2 }, new[] { 1, 2 }, new[] { 3, 1 }, new[] { 0, 1 }, new[] { 3, 0 }, new int[0] };
        for (int i = 0; i < nx - 1; i++) {
            for (int j = 0; j < ny - 1; j++) {
                int c = (h[i, j] > 0 ? 1 : 0) | (h[i + 1, j] > 0 ? 2 : 0) | (h[i + 1, j + 1] > 0 ? 4 : 0) | (h[i, j + 1] > 0 ? 8 : 0);
                for (int k = 0; k < cases[c].Length; k += 2) next[Edge(i, j, cases[c][k])] = Edge(i, j, cases[c][k + 1]);
            }
        }
        var loops = new List<List<Vector2>>();
        while (next.Count > 0) {
            var e = next.Keys.First();
            var loop = new List<Vector2>();
            while (next.Remove(e, out var n)) {
                loop.Add(Point(e));
                e = n;
            }
            loops.Add(loop);
        }
        return loops.OrderByDescending(l => l.Count).ToList();
    }
}

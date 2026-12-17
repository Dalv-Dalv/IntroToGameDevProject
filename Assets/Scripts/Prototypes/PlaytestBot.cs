#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Dev tool, editor only: a virtual crew plays the real levels over and over and writes what happened to Logs/playtest.csv.
// Start it in Play Mode with the menu Lumens > Playtest Bot, or PlaytestBot.Begin(...). Effects are off and time runs faster, the physics
// step stays the same, so the results don't change.
// The crew is human on purpose: it reacts late, aims badly, and a gunner has to walk to another turret. It drives the ship's modules
// directly, so it doesn't test the cabin itself.
//   1 diver: helm only · 2: helm + gunner · 3: helm + gunner + shield · 4: helm + two gunners + shield
public class PlaytestBot : MonoBehaviour {
    public const string CsvPath = "Logs/playtest.csv";

    public struct Plan { public LevelConfig level; public int crew; }

    class Gunner { public WeaponFire at, goal; public float arrives, noise; }

    const float Cell = 2f, ShipRadius = 10.9f;
    const float ReactionTime = 0.4f, WalkTime = 1.8f, AimError = 9f, GunRange = 32f, TimeLimit = 240f;

    // Runs when a level has loaded, before the crew starts: a test can add things to it without saving a changed layout
    public static System.Action<LevelConfig, List<Vector2>> Prepare;

    static PlaytestBot instance;
    public static bool Running => instance != null;
    public static string Status { get; private set; } = "";

    readonly Queue<Plan> plans = new();
    float speed = 4f;
    Plan plan;
    bool playing;

    // This run
    LevelManager level;
    Rigidbody2D ship;
    Damageable hull;
    MovementModule engine;
    ShieldModule shield;
    WeaponFire[] guns;
    readonly List<Gunner> gunners = new();
    List<Vector2> path;
    float startTime, lastSeen, quiet, longestQuiet, fightTime, wallDamage, enemyDamage, thinkTimer, stuck, lowest;
    int kills, drops, wallHits, enemyHits, shieldSaves;
    Vector2 shieldWant, lastPosition;
    float shieldReady, travelled, gateTime, lastStep;
    int lastCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        instance = null;
        Prepare = null;
        Status = "";
    }

    [UnityEditor.MenuItem("Lumens/Playtest Bot (Play Mode, all levels, crews of 1 to 4)")]
    static void FromMenu() {
        if (!Application.isPlaying) { Debug.LogWarning("Enter Play Mode first."); return; }
        var levels = UnityEditor.AssetDatabase.FindAssets("t:LevelConfig").Select(g => UnityEditor.AssetDatabase.LoadAssetAtPath<LevelConfig>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)));
        Begin(levels, new[] { 1, 2, 3, 4 }, 3, 4f);
    }

    public static void Begin(IEnumerable<LevelConfig> levels, int[] crews, int repeats, float timeScale) {
        if (instance != null) return;
        var go = new GameObject("PlaytestBot");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<PlaytestBot>();
        instance.speed = timeScale;
        var list = levels.ToList();
        for (int r = 0; r < repeats; r++) foreach (var l in list) foreach (int c in crews) instance.plans.Enqueue(new Plan { level = l, crew = c });
        if (!File.Exists(CsvPath)) File.WriteAllText(CsvPath, "level,crew,result,seconds,hull,lowest,wallDamage,enemyDamage,wallHits,enemyHits,shieldSaves,kills,light,fightShare,longestQuiet,distance,gateSeconds,endX,endY\n");
        instance.Next();
    }

    void OnEnable() {
        Damageable.AnyDied += HandleDied;
        Pickup.AnySpawned += HandleDrop;
        ShieldModule.AnyBlocked += HandleSave;
        ShieldModule.AnyWallBounced += HandleCushion;
        SceneManager.sceneLoaded += HandleScene;
        JuiceCoordinator.Enabled = false;
    }

    void OnDisable() {
        Damageable.AnyDied -= HandleDied;
        Pickup.AnySpawned -= HandleDrop;
        ShieldModule.AnyBlocked -= HandleSave;
        ShieldModule.AnyWallBounced -= HandleCushion;
        SceneManager.sceneLoaded -= HandleScene;
        JuiceCoordinator.Enabled = true;
        Time.timeScale = 1f;
        CrewSize.Override = 0;
        if (instance == this) instance = null;
    }

    void HandleDied(Damageable d) { if (d.gameObject.layer == 13) kills++; }
    void HandleDrop(Pickup p) => drops++;
    void HandleSave(ShieldModule s, Vector2 at) => shieldSaves++;
    void HandleCushion(ShieldModule s, Vector2 at, Vector2 n, float v) => shieldSaves++;

    void Next() {
        playing = false;
        if (plans.Count == 0) {
            Status = "done";
            Destroy(gameObject);
            return;
        }
        plan = plans.Dequeue();
        CrewSize.Override = plan.crew;
        RunManager.CreateRun();
        var node = RunManager.State.map.Row(0)[0];
        node.level = plan.level;
        RunManager.State.PendingNode = node;
        if (PlayerRoster.Count == 0 && Keyboard.current != null) PlayerRoster.Add("KeyboardP1", Keyboard.current);
        SceneManager.LoadScene(SceneNames.Gameplay);
    }

    void HandleScene(Scene scene, LoadSceneMode mode) {
        if (scene.name == SceneNames.Gameplay) Invoke(nameof(Setup), 0.2f);
    }

    void Setup() {
        level = LevelManager.Instance;
        ship = level.Ship;
        hull = ship.GetComponent<Damageable>();
        engine = ship.GetComponentInChildren<MovementModule>();
        shield = FindAnyObjectByType<ShieldModule>();
        guns = ship.GetComponentsInChildren<WeaponFire>();
        hull.OnDamaged += h => {
            if (h.source == ship.gameObject) { wallDamage += h.amount; wallHits++; } else { enemyDamage += h.amount; enemyHits++; }
            lowest = Mathf.Min(lowest, hull.Health);
        };
        gunners.Clear();
        int count = plan.crew >= 4 ? 2 : plan.crew >= 2 ? 1 : 0;
        for (int i = 0; i < count; i++) gunners.Add(new Gunner { at = guns[i * 2 % guns.Length], noise = Random.value * 100f });
        path = FindPath(ship.position, FindAnyObjectByType<GoalZone>().transform.position);
        if (path != null && Prepare != null) Prepare(plan.level, path);
        startTime = lastSeen = lastStep = Time.time;
        quiet = longestQuiet = fightTime = wallDamage = enemyDamage = stuck = travelled = gateTime = 0f;
        kills = drops = wallHits = enemyHits = shieldSaves = 0;
        lowest = hull.Health;
        lastPosition = ship.position;
        shieldWant = Vector2.up;
        playing = path != null;
        Status = $"{plan.level.displayName}, crew of {plan.crew}, {plans.Count} to go";
        if (path == null) Finish("NOPATH");
    }

    void FixedUpdate() {
        if (!playing) return;
        if (Time.timeScale != speed) Time.timeScale = speed;
        if (level == null) { playing = false; return; }
        if (level.State != LevelManager.LevelState.Playing) { Finish(level.State == LevelManager.LevelState.Won ? "won" : "lost"); return; }
        if (Time.time - startTime > TimeLimit) { Finish("timeout"); return; }
        float dt = Time.fixedDeltaTime;
        travelled += Vector2.Distance(ship.position, lastPosition);
        lastPosition = ship.position;

        // Threats: whatever is hunting the ship, and shots on their way
        var enemies = new List<Vector2>();
        foreach (var b in FindObjectsByType<EnemyBrain>()) if (b.CurrentState == EnemyBrain.State.Engaged) enemies.Add(b.transform.position);
        var targets = new List<Vector2>();
        foreach (var b in FindObjectsByType<EnemyBrain>()) if (b.CurrentState == EnemyBrain.State.Engaged && CanHurt(b)) targets.Add(b.transform.position);
        if (enemies.Count > 0) {
            fightTime += dt;
            longestQuiet = Mathf.Max(longestQuiet, Time.time - lastSeen);
            lastSeen = Time.time;
        }
        while (path.Count > 1 && Vector2.Distance(ship.position, path[0]) < 5f) path.RemoveAt(0);
        var barrier = Barrier();
        if (barrier == null && plan.crew >= 3 && Wreck()) { // enough hands to hold a wreck: parks next to it until the cargo is out
            engine.SetMoveInput(Vector2.ClampMagnitude(-ship.linearVelocity * 0.15f, 0.6f));
        } else if (barrier != null) {
            // Holds still in front of it. Alone, the pilot has to leave the wheel and find a turret
            engine.SetMoveInput(Vector2.ClampMagnitude(-ship.linearVelocity * 0.15f, 0.6f));
            gateTime += dt;
            if (plan.crew == 1 && gunners.Count == 0) gunners.Add(new Gunner { at = guns[0], noise = Random.value * 100f });
            if (!targets.Any(CanShoot)) { // nothing the guns can reach: work on the crystal
                targets.Add(crystalSpot);
            }
        } else {
            if (plan.crew == 1 && gunners.Count > 0) {
                Rest(gunners[0].at);
                gunners.Clear();
            }
            Fly(dt);
        }
        foreach (var g in gunners) Shoot(g, targets);
        if (plan.crew >= 3) Guard(enemies);
    }

    // ---------- Helm ----------

    void Fly(float dt) {
        Vector2 at = ship.position;
        // Cuts corners a little, the way people do: aims at the furthest of the next points it can see
        Vector2 aim = path[0];
        for (int i = Mathf.Min(6, path.Count - 1); i > 0; i--) if (Free(at, path[i])) { aim = path[i]; break; }
        Vector2 to = aim - at;
        float wobble = (Mathf.PerlinNoise(Time.time * 0.5f, 3f) - 0.5f) * 34f;
        Vector2 steer = Quaternion.Euler(0f, 0f, wobble) * to.normalized;
        // Eases off before a turn and near walls
        Vector2 next = path.Count > 3 ? (path[3] - path[0]).normalized : to.normalized;
        float turn = Vector2.Angle(ship.linearVelocity, next) / 90f;
        float throttle = Mathf.Lerp(0.95f, 0.45f, Mathf.Clamp01(turn));
        engine.SetMoveInput(steer * throttle);

        // Standing still, or no new waypoint for a while (a jet threw it off its route): looks for a new way
        stuck = ship.linearVelocity.magnitude < 1f ? stuck + dt : 0f;
        if (path.Count != lastCount) (lastCount, lastStep) = (path.Count, Time.time);
        if (stuck < 3f && Time.time < lastStep + 7f) return;
        stuck = 0f;
        lastStep = Time.time;
        path = FindPath(at, path[^1]) ?? path;
    }

    bool Free(Vector2 a, Vector2 b) {
        foreach (var h in Physics2D.CircleCastAll(a, 10.2f, b - a, Vector2.Distance(a, b), 1 << 0)) if (IsRock(h.collider)) return false;
        return true;
    }

    // Crystal isn't rock to the pathfinder: the crew knows it can shoot its way through
    static bool IsRock(Collider2D c) => !c.isTrigger && c.attachedRigidbody == null && !c.TryGetComponent(out BrittleCrystal _);

    bool Wreck() {
        foreach (var w in FindObjectsByType<SunkenWreck>()) if (!w.IsOpen && w.IsWinching && Vector2.Distance(w.transform.position, ship.position) < 21f) return true;
        return false;
    }

    // A crystal close ahead on the route
    BrittleCrystal Barrier() {
        foreach (var h in Physics2D.CircleCastAll(ship.position, 8f, (path[0] - ship.position).normalized, 22f, 1 << 0)) if (h.collider.TryGetComponent(out BrittleCrystal c) && FindSpot(c)) return c;
        return null;
    }

    // The closest part of the crystal that can be seen: its ends are inside the rock
    Vector2 crystalSpot;
    bool FindSpot(BrittleCrystal c) {
        var box = c.GetComponent<BoxCollider2D>();
        float best = GunRange;
        for (int i = 0; i <= 20; i++) {
            Vector2 p = c.transform.TransformPoint(box.offset + Vector2.up * ((i / 20f - 0.5f) * box.size.y));
            float d = Vector2.Distance(p, ship.position);
            if (d >= best || !CanShoot(p)) continue;
            best = d;
            crystalSpot = p;
        }
        return best < GunRange;
    }

    // ---------- Gunners ----------

    void Shoot(Gunner g, List<Vector2> enemies) {
        Vector2 hub = ship.position;
        Vector2? target = null;
        float best = GunRange;
        foreach (var e in enemies) if (Vector2.Distance(e, hub) < best && CanShoot(e)) { best = Vector2.Distance(e, hub); target = e; }
        if (target is not { } t) { Rest(g.at); return; }

        // Already walking: finishes the walk, even if the enemy moved on. Nobody shoots meanwhile
        if (g.goal != null) {
            if (Time.time < g.arrives) return;
            g.at = g.goal;
            g.goal = null;
        }
        // Stays while the enemy is roughly on this side, else walks to the best turret no other gunner has or is heading for
        float Off(WeaponFire w) => Vector2.Angle((Vector2)w.transform.position - hub, t - hub);
        var right = guns.OrderBy(Off).First(w => gunners.All(o => o == g || o.at != w && o.goal != w));
        if (right != g.at && Off(g.at) > 60f) {
            g.goal = right;
            g.arrives = Time.time + WalkTime;
            Rest(g.at);
            return;
        }
        float miss = (Mathf.PerlinNoise(Time.time * 1.1f, g.noise) - 0.5f) * 2f * AimError;
        Vector2 aim = Quaternion.Euler(0f, 0f, miss) * (t - (Vector2)g.at.transform.position).normalized;
        g.at.SetMoveInput(aim);
        g.at.SetInteractInput(Vector2.Angle(g.at.AimDirection, aim) < 12f);
    }

    // Guns do nothing to a leech that already sits on the hull, or to a shellback that faces the ship
    bool CanHurt(EnemyBrain b) {
        if (b.TryGetComponent(out HullAttacher leech) && leech.IsAttached) return false;
        return !b.TryGetComponent(out ShellbackArmor _);
    }

    // In range, with no rock in between
    bool CanShoot(Vector2 e) {
        if (Vector2.Distance(e, ship.position) >= GunRange) return false;
        foreach (var h in Physics2D.LinecastAll(ship.position, e, 1 << 0)) if (IsRock(h.collider)) return false;
        return true;
    }

    static void Rest(WeaponFire w) {
        if (w == null) return;
        w.SetMoveInput(Vector2.zero);
        w.SetInteractInput(false);
    }

    // ---------- Shield ----------

    void Guard(List<Vector2> enemies) {
        if (Time.time >= shieldReady) {
            shieldReady = Time.time + ReactionTime;
            Vector2? worst = null;
            float best = 24f;
            foreach (var e in enemies) if (Vector2.Distance(e, ship.position) < best) { best = Vector2.Distance(e, ship.position); worst = e; }
            // Nothing to block: cover the wall the ship is drifting into
            shieldWant = worst is { } w ? (w - ship.position).normalized : ship.linearVelocity.normalized;
            if (worst != null && best < 14f) shield.TryPulse();
        }
        shield.SetMoveInput(shieldWant);
    }

    // ---------- Result ----------

    void Finish(string result) {
        playing = false;
        float seconds = Time.time - startTime;
        longestQuiet = Mathf.Max(longestQuiet, Time.time - lastSeen);
        string F(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        File.AppendAllText(CsvPath, string.Join(",", plan.level.displayName, plan.crew, result, F(seconds), F(hull != null ? hull.Health : 0f), F(lowest), F(wallDamage), F(enemyDamage), wallHits, enemyHits, shieldSaves, kills, drops,
                                                (fightTime / Mathf.Max(0.1f, seconds)).ToString("0.00", CultureInfo.InvariantCulture), F(longestQuiet), F(travelled), F(gateTime), F(lastPosition.x), F(lastPosition.y)) + "\n");
        Invoke(nameof(Next), 0.1f);
    }

    // ---------- A* on a grid the whole hull fits through ----------

    static List<Vector2> FindPath(Vector2 from, Vector2 to) {
        Physics2D.SyncTransforms();
        var rocks = FindObjectsByType<PolygonCollider2D>().Where(c => c.gameObject.layer == 0 && !c.isTrigger && c.attachedRigidbody == null).ToList();
        if (rocks.Count == 0) return null;
        Bounds b = rocks[0].bounds;
        foreach (var r in rocks) b.Encapsulate(r.bounds);
        int nx = Mathf.CeilToInt(b.size.x / Cell), ny = Mathf.CeilToInt(b.size.y / Cell);
        Vector2 World(int i) => new(b.min.x + (i % nx + 0.5f) * Cell, b.min.y + (i / nx + 0.5f) * Cell);
        int Index(Vector2 p) => Mathf.Clamp((int)((p.y - b.min.y) / Cell), 0, ny - 1) * nx + Mathf.Clamp((int)((p.x - b.min.x) / Cell), 0, nx - 1);
        bool Blocked(Vector2 p, float radius) {
            foreach (var c in Physics2D.OverlapCircleAll(p, radius, 1 << 0)) if (IsRock(c)) return true;
            return false;
        }
        var cost = new float[nx * ny]; // 0 = not looked at yet, infinity = rock
        float Cost(int i) {
            if (cost[i] != 0f) return cost[i];
            Vector2 p = World(i);
            return cost[i] = Blocked(p, ShipRadius) ? float.PositiveInfinity : Blocked(p, ShipRadius + 2.5f) ? 2.6f : 1f; // rather not scrape along walls
        }
        int start = Index(from), goal = Index(to);
        var g = new Dictionary<int, float> { [start] = 0f };
        var came = new Dictionary<int, int>();
        var open = new SortedSet<(float f, int i)> { (0f, start) };
        while (open.Count > 0) {
            var (f, i) = open.Min;
            open.Remove((f, i));
            if (Vector2.Distance(World(i), World(goal)) < 8f) {
                var path = new List<Vector2> { to };
                for (int k = i; came.ContainsKey(k); k = came[k]) path.Add(World(k));
                path.Reverse();
                return path;
            }
            int x = i % nx, y = i / nx;
            for (int dy = -1; dy <= 1; dy++) {
                for (int dx = -1; dx <= 1; dx++) {
                    if (dx == 0 && dy == 0 || x + dx < 0 || x + dx >= nx || y + dy < 0 || y + dy >= ny) continue;
                    int n = i + dy * nx + dx;
                    float c = Cost(n);
                    if (float.IsInfinity(c)) continue;
                    float next = g[i] + c * (dx != 0 && dy != 0 ? 1.414f : 1f);
                    if (g.TryGetValue(n, out float old) && old <= next) continue;
                    if (g.ContainsKey(n)) open.Remove((old + Vector2.Distance(World(n), to) / Cell, n));
                    g[n] = next;
                    came[n] = i;
                    open.Add((next + Vector2.Distance(World(n), to) / Cell, n));
                }
            }
        }
        return null;
    }
}
#endif

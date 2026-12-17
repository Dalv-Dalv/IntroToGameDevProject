using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Random = UnityEngine.Random;

// DeepSeaPrototypesScene only (not in Build Settings): zones to visit, keys to spawn things, and helpers to test alone.
// F1 shows every command; each one is also a button. Keys avoid all player bindings. Other prototypes add theirs with Add().
[DefaultExecutionOrder(-50)]
public class PrototypeSandbox : MonoBehaviour {
    public const string SceneName = "DeepSeaPrototypesScene";

    [Serializable]
    public class Zone {
        public string title, hint;
        public Transform spot;
        public float radius = 34f;
    }

    [Serializable]
    public class Spawnable {
        public string label;
        public GameObject prefab;
        public int count = 1;
    }

    class Command { public Key key; public string label; public Action run; public Func<bool> on; public Button button; }

    [SerializeField] Zone[] zones = Array.Empty<Zone>();
    [Tooltip("Keys 1, 2, 3...")]
    [SerializeField] Spawnable[] spawnables = Array.Empty<Spawnable>();
    [SerializeField] CaveBiome[] biomes = Array.Empty<CaveBiome>();
    [SerializeField] PanelSettings panel;
    [SerializeField] StyleSheet style;
    [SerializeField] float restartDelay = 3f;

    public static PrototypeSandbox Instance { get; private set; }
    public bool AutoFire {
        get => autoFire;
        set {
            autoFire = value;
            if (!value) ReleaseTurrets();
        }
    }

    bool autoFire;
    public bool GodMode { get; set; }

    readonly List<Command> commands = new();
    VisualElement legend, toast;
    Label toastTitle, toastHint;
    int zone = -1, biome = -1;
    float toastUntil;
    bool legendOn;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

#if UNITY_EDITOR
    // Like DevBootstrap: pressing Play here gives you a keyboard player without the join screen
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap() {
        if (SceneManager.GetActiveScene().name != SceneName) return;
        if (Keyboard.current != null && !PlayerRoster.UsesScheme("KeyboardP1")) PlayerRoster.Add("KeyboardP1", Keyboard.current);
    }
#endif

    void Awake() {
        Instance = this;
        Add(Key.F1, "Show / hide this list", () => legendOn = !legendOn);
        Add(Key.F2, "Next zone", () => GoTo((zone + 1) % Mathf.Max(1, zones.Length)));
        Add(Key.F3, "Clear enemies", ClearEnemies);
        Add(Key.F6, "Reload", Reload);
        Add(Key.F7, "Auto-fire", () => AutoFire = !AutoFire, () => AutoFire);
        Add(Key.F8, "God mode", () => GodMode = !GodMode, () => GodMode);
        Add(Key.Digit0, "Next biome", NextBiome);
        for (int i = 0; i < spawnables.Length && i < 9; i++) {
            var s = spawnables[i];
            Add(Key.Digit1 + i, s.label, () => Spawn(s));
        }
        LevelManager.AnyStateChanged += HandleLevelEnded;
    }

    void OnDestroy() {
        LevelManager.AnyStateChanged -= HandleLevelEnded;
        if (Instance == this) Instance = null;
    }

    void Start() => BuildUi();

    public void Add(Key key, string label, Action run, Func<bool> on = null) {
        var c = new Command { key = key, label = label, run = run, on = on };
        commands.Add(c);
        if (legend != null) AddButton(c);
    }

    // ---------- Commands ----------

    static Rigidbody2D Ship => LevelManager.Instance != null ? LevelManager.Instance.Ship : null;

    public void GoTo(int index) {
        if (zones.Length == 0 || Ship == null) return;
        Vector2 from = Ship.position;
        Ship.position = zones[index].spot.position;
        Ship.linearVelocity = Vector2.zero;
        Ship.transform.position = zones[index].spot.position;
        var cam = Camera.main;
        if (cam != null) cam.transform.position += (Vector3)(Ship.position - from);
    }

    public List<GameObject> Spawn(Spawnable s) {
        var made = new List<GameObject>();
        if (Ship == null || s.prefab == null) return made;
        float start = Random.Range(0f, 360f);
        for (int i = 0; i < s.count; i++) {
            // In open water around the ship, on screen
            Vector2 at = Ship.position;
            for (int tries = 0; tries < 24; tries++) {
                Vector2 dir = Quaternion.Euler(0f, 0f, start + i * 360f / s.count + tries * 37f) * Vector2.right;
                at = Ship.position + dir * Random.Range(19f, 23f);
                if (!Physics2D.OverlapCircle(at, 2.5f, (1 << 0) | (1 << 8) | (1 << 13))) break;
            }
            var go = Instantiate(s.prefab, at, Quaternion.identity);
            JuiceCoordinator.WarpIn(go);
            made.Add(go);
        }
        return made;
    }

    static void ClearEnemies() {
        foreach (var brain in FindObjectsByType<EnemyBrain>()) if (brain.TryGetComponent(out Damageable d)) d.Kill();
    }

    void NextBiome() {
        biome = biome + 1 >= biomes.Length ? -1 : biome + 1;
        CaveBiome.Switch(biome < 0 ? null : biomes[biome]);
        Toast(CaveBiome.Look.displayName, biome < 0 ? "The default look" : $"Depth biome {biome + 1} of {biomes.Length}");
    }

    void HandleLevelEnded(LevelManager.LevelState state) => Invoke(nameof(Reload), restartDelay * Mathf.Max(0.1f, Time.timeScale));

    void Reload() => JuiceFade.Out(() => {
        JuiceTime.ResetTime();
        var scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(scene.buildIndex);
#endif
    });

    // ---------- Per frame ----------

    void Update() {
        var kb = Keyboard.current;
        if (kb != null && !PauseMenu.IsOpen) {
            for (int i = 0; i < commands.Count; i++) {
                if (commands[i].key != Key.None && kb[commands[i].key].wasPressedThisFrame) commands[i].run();
            }
        }
        if (LevelGate.IsPlaying) {
            if (GodMode && Ship.TryGetComponent(out Damageable hp) && hp.Health < hp.MaxHealth) hp.Heal(hp.MaxHealth);
            if (AutoFire) DriveTurrets();
        }
        UpdateZone();
        UpdateUi();
    }

    void UpdateZone() {
        if (Ship == null) return;
        for (int i = 0; i < zones.Length; i++) {
            if (i == zone || Vector2.Distance(Ship.position, zones[i].spot.position) > zones[i].radius) continue;
            zone = i;
            Toast(zones[i].title, zones[i].hint);
            return;
        }
    }

    // Every turret aims at the closest target it can reach and fires, unless somebody sits at it
    void DriveTurrets() {
        var targets = FindObjectsByType<Damageable>();
        foreach (var gun in FindObjectsByType<WeaponFire>()) {
            Vector2 muzzle = gun.transform.position, outward = (muzzle - Ship.position).normalized;
            Damageable best = null;
            float bestDistance = 34f;
            foreach (var d in targets) {
                if (d == null || d.IsDead || d.gameObject.layer != 13) continue;
                Vector2 to = (Vector2)d.transform.position - muzzle;
                if (to.magnitude > bestDistance || Vector2.Angle(outward, to) > 72f) continue;
                best = d;
                bestDistance = to.magnitude;
            }
            Vector2 aim = best != null ? ((Vector2)best.transform.position - muzzle).normalized : Vector2.zero;
            gun.SetMoveInput(aim);
            gun.SetInteractInput(best != null && Vector2.Angle(gun.AimDirection, aim) < 6f);
        }
    }

    static void ReleaseTurrets() {
        foreach (var gun in FindObjectsByType<WeaponFire>()) {
            gun.SetMoveInput(Vector2.zero);
            gun.SetInteractInput(false);
        }
    }

    // ---------- UI ----------

    public void Toast(string title, string hint, float seconds = 3.2f) {
        if (toast == null) return;
        toastTitle.text = title.ToUpperInvariant();
        toastHint.text = hint;
        toastUntil = Time.unscaledTime + seconds;
    }

    void BuildUi() {
        var go = new GameObject("PrototypeUI");
        go.transform.SetParent(transform, false);
        var document = go.AddComponent<UIDocument>();
        document.panelSettings = panel;
        document.sortingOrder = 5f;
        var root = document.rootVisualElement;
        root.styleSheets.Add(style);
        root.pickingMode = PickingMode.Ignore;
        root.style.position = Position.Absolute;
        root.style.left = root.style.top = root.style.right = root.style.bottom = 0f;

        toast = new VisualElement { pickingMode = PickingMode.Ignore };
        toast.AddToClassList("toast");
        toastTitle = new Label { pickingMode = PickingMode.Ignore };
        toastTitle.AddToClassList("toast__title");
        toastHint = new Label { pickingMode = PickingMode.Ignore };
        toastHint.AddToClassList("toast__hint");
        toast.Add(toastTitle);
        toast.Add(toastHint);
        root.Add(toast);

        legend = new VisualElement();
        legend.AddToClassList("legend");
        root.Add(legend);
        foreach (var c in commands) AddButton(c);
    }

    void AddButton(Command c) {
        string key = c.key == Key.None ? "" : c.key.ToString().Replace("Digit", "");
        c.button = new Button(c.run) { text = key.Length > 0 ? $"{key}   {c.label}" : c.label, focusable = false };
        c.button.AddToClassList("legend__item");
        legend.Add(c.button);
    }

    void UpdateUi() {
        if (toast == null) return;
        toast.EnableInClassList("toast--on", Time.unscaledTime < toastUntil);
        legend.style.display = legendOn ? DisplayStyle.Flex : DisplayStyle.None;
        foreach (var c in commands) if (c.on != null) c.button.EnableInClassList("legend__item--on", c.on());
    }
}

using UnityEngine;
using UnityEngine.SceneManagement;

// The single runtime root for all juice. Spawned once before the first scene loads (Resources/Juice/JuiceRoot)
// and kept alive across scenes, so no scene or prefab needs to contain it.
// This is the ONLY place that maps "game event -> feedback" (routing is filled in during Phases 3-4).
// Everything it attaches to scene objects is runtime AddComponent: no scene/prefab diffs.
[DefaultExecutionOrder(-500)]
public class JuiceCoordinator : MonoBehaviour {
    public const string RootResourcePath = "Juice/JuiceRoot";

    // Kill switch: every juice facade does nothing while this is false
    public static bool Enabled = true;
    public static JuiceCoordinator Instance { get; private set; }

    PlayerJoinManager joinManager;

    // Domain reload is off: statics survive between Play Mode sessions unless we reset them
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        Instance = null;
        Enabled = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap() {
        if (!Enabled || Instance != null) return;

        var prefab = Resources.Load<GameObject>(RootResourcePath);
        GameObject root;
        if (prefab != null) {
            root = Instantiate(prefab);
        } else {
            // Still works without the prefab, just with no clip overrides / authored materials
            Debug.LogWarning($"[Juice] Resources/{RootResourcePath} not found, building a bare JuiceRoot.");
            root = new GameObject();
            root.AddComponent<JuiceCoordinator>();
            root.AddComponent<JuiceTime>();
            root.AddComponent<JuiceAudio>();
            root.AddComponent<JuiceVfx>();
            root.AddComponent<JuiceRumble>();
        }
        root.name = "JuiceRoot";
        DontDestroyOnLoad(root);
    }

    void Awake() {
        if (Instance != null && Instance != this) {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy() {
        if (Instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Instance = null;
    }

    void Start() {
        WireScene(); // in case sceneLoaded for the first scene fired before we subscribed
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) {
        WireScene();
    }

    // Idempotent: safe to call more than once per scene
    void WireScene() {
        if (!Enabled) return;

        var cam = Camera.main;
        if (cam != null && !cam.TryGetComponent(out JuiceCamera _)) cam.gameObject.AddComponent<JuiceCamera>();
        JuiceAudio.OnSceneWired();

        var join = FindAnyObjectByType<PlayerJoinManager>();
        if (join != null && join != joinManager) {
            join.OnPlayerJoined -= HandlePlayerJoined;
            join.OnPlayerJoined += HandlePlayerJoined;
        }
        joinManager = join;

        // Phase 3: ShipJuice on LevelManager.Instance.Ship, TurretJuice on each WeaponFire, event routing.
        // Phase 4: CrewJuice per player, ShipHud.
    }

    void HandlePlayerJoined(GameObject player) {
        // Phase 4: add CrewJuice to the visual player
    }
}

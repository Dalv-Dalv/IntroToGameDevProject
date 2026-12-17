using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The single runtime root for all juice. Spawned once before the first scene loads (Resources/Juice/JuiceRoot)
// and kept alive across scenes, so no scene or prefab needs to contain it.
// This is the ONLY place that maps "game event -> feedback". It listens to the static "Any..." hooks on shared
// components, so every enemy on layer 13 with a Damageable gets the full treatment with no setup.
// Everything it attaches to scene objects is runtime AddComponent: no scene/prefab diffs.
[DefaultExecutionOrder(-500)]
public class JuiceCoordinator : MonoBehaviour {
    public const string RootResourcePath = "Juice/JuiceRoot";
    public const string SandboxSceneName = "JuiceTestScene", MenuSceneName = "MainMenu";

    // Layers (see GAME_API.md)
    const int ShipLayer = 8, EnemyLayer = 13, EnemyProjectileLayer = 14, ShipProjectileLayer = 15, ShieldLayer = 17;

    // Kill switch: every juice facade does nothing while this is false
    public static bool Enabled = true;
    public static JuiceCoordinator Instance { get; private set; }

    [Header("Feature toggles (flip them live in Play Mode on the JuiceRoot under DontDestroyOnLoad)")]
    [Tooltip("Steering console + Interact: a burst of speed in the steering direction (gameplay + juice)")]
    [SerializeField] bool enableBoost = true;
    [Tooltip("Shield console + Interact: reflects enemy shots and blasts enemies in front of the arc (gameplay + juice)")]
    [SerializeField] bool enableShieldPulse = true;
    [Tooltip("Grabbing a console fires an energy beam to the module it controls")]
    [SerializeField] bool enableConsoleTether = true;
    [Tooltip("A manned turret's barrel glow and a manned shield's edges take the operator's color")]
    [SerializeField] bool enablePlayerColoredModules = true;
    [Tooltip("Thin aim line from every manned turret")]
    [SerializeField] bool enableTurretAimSight = true;
    [Tooltip("Cabin sparks + crew stagger when the hull is hit or bounces off a wall")]
    [SerializeField] bool enableInteriorReactions = true;
    [Tooltip("Chevrons around the hull pointing at latched and engaged enemies")]
    [SerializeField] bool enableThreatPings = true;
    [Tooltip("HUD arrow around the ship pointing at the level's exit while it is off screen")]
    [SerializeField] bool enableGoalArrow = true;
    [Tooltip("Quiet deep-ocean loop in gameplay scenes")]
    [SerializeField] bool enableUnderwaterAmbience = true;
    [SerializeField, Range(0f, 1f)] float ambienceVolume = 0.12f;
    [Tooltip("Fade in from the abyss after every scene load")]
    [SerializeField] bool enableSceneFade = true;

    public static bool ConsoleTetherOn => Enabled && Instance != null && Instance.enableConsoleTether;
    public static bool PlayerColoredModulesOn => Enabled && Instance != null && Instance.enablePlayerColoredModules;
    public static bool TurretAimSightOn => Enabled && Instance != null && Instance.enableTurretAimSight;
    public static bool InteriorReactionsOn => Enabled && Instance != null && Instance.enableInteriorReactions;
    public static bool ThreatPingsOn => Enabled && Instance != null && Instance.enableThreatPings;
    public static bool GoalArrowOn => Enabled && Instance != null && Instance.enableGoalArrow;
    public static bool SceneFadeOn => Enabled && Instance != null && Instance.enableSceneFade;

    [Header("Deep-sea look (real levels)")]
    [Tooltip("Teal water gradient, distant cavern silhouettes, mist and light shafts in front of the level's Background")]
    [SerializeField] bool enableLevelBackdrop = true;
    [Tooltip("Broken, mossy rock edges and living plants on every CaveRock (CaveDressing)")]
    [SerializeField] bool enableCaveDressing = true;
    [Tooltip("The beam that follows the steering direction (look only, see ShipSearchlight.Power)")]
    [SerializeField] bool enableSearchlight = true;

    public static bool LevelBackdropOn => Enabled && Instance != null && Instance.enableLevelBackdrop;

    [Header("Ship, stations, crew and pickups")]
    [Tooltip("Terminals with a hologram icon (wheel, shield, crosshair + arrow) and recharge / heat rings instead of plain squares")]
    [SerializeField] bool enableStationHolograms = true;
    [Tooltip("Little divers in the player colors instead of plain circles")]
    [SerializeField] bool enableDiverCrew = true;
    [Tooltip("Visible turret head, barrel and muzzle brake")]
    [SerializeField] bool enableTurretModels = true;
    [Tooltip("Hull overlay layers from Art/Ship: plates, rim light, portholes, cabin wall, glass")]
    [SerializeField] bool enableHullDetail = true;
    [Tooltip("Cracks, leaks and sparks below 75 / 50 / 25 % HP")]
    [SerializeField] bool enableHullDamage = true;
    [Tooltip("Glowing plumes on the active nozzles and a soft water wake instead of loose bubbles")]
    [SerializeField] bool enableHydroWake = true;
    [Tooltip("Pulsing glow, trail and collect burst on Light orbs")]
    [SerializeField] bool enablePickupGlow = true;
    [SerializeField] HullSprites hullSprites = new();

    // Art/Ship PNGs, all centred on the ship at 100 px per unit. Swap them here (or overwrite the files)
    [System.Serializable]
    public class HullSprites {
        public Sprite plating, rim, lights, cabin, glass;
        public Sprite[] cracks;
    }

    public static bool StationHologramsOn => Enabled && Instance != null && Instance.enableStationHolograms;
    public static bool DiverCrewOn => Enabled && Instance != null && Instance.enableDiverCrew;
    public static bool TurretModelsOn => Enabled && Instance != null && Instance.enableTurretModels;
    public static bool HullDetailOn => Enabled && Instance != null && Instance.enableHullDetail;
    public static bool HullDamageOn => Enabled && Instance != null && Instance.enableHullDamage;
    public static bool HydroWakeOn => Enabled && Instance != null && Instance.enableHydroWake;
    public static bool PickupGlowOn => Enabled && Instance != null && Instance.enablePickupGlow;
    [Header("Game feel, combat and sound")]
    [Tooltip("Look-ahead, zoom-out at speed, a tiny roll while turning and the surge on a boost. Off = the camera stays glued to the ship")]
    [SerializeField] bool enableSpeedCamera = true;
    [Tooltip("Enemies die in 3 beats that follow their size and the killing shot. Off = the same round explosion for all")]
    [SerializeField] bool enableVariedDeaths = true;
    [Tooltip("Cabin light flickers on hits, plants and plankton are thrown back by blasts, the crew braces on boosts and looks at threats")]
    [SerializeField] bool enableMicroReactions = true;
    [Tooltip("Calm pad in every level, plus a combat pulse while enemies are engaged (own tracks: Resources/Juice/Music)")]
    [SerializeField] bool enableMusic = true;
    [SerializeField, Range(0f, 1f)] float musicVolume = 0.35f;
    [Tooltip("Music, ambience and engine loops dip under big impacts")]
    [SerializeField] bool enableDucking = true;
    [Tooltip("Everything sounds muffled while the hull is below 30 %")]
    [SerializeField] bool enableLowHullMuffle = true;

    [Tooltip("The camera widens and drifts a little toward enemies that hunt the ship from the edge of the screen (CombatFraming)")]
    [SerializeField] bool enableCombatFraming = false;

    public static bool CombatFramingOn => Enabled && Instance != null && Instance.enableCombatFraming;
    public static bool SpeedCameraOn => Enabled && Instance != null && Instance.enableSpeedCamera;
    public static bool MicroReactionsOn => Enabled && Instance != null && Instance.enableMicroReactions;
    public static bool DuckingOn => Enabled && Instance != null && Instance.enableDucking;
    public static bool LowHullMuffleOn => Enabled && Instance != null && Instance.enableLowHullMuffle;
    public static float MusicVolume => Enabled && Instance != null && Instance.enableMusic ? Instance.musicVolume : 0f;

    [Header("Depth biomes (CaveBiome, looks only)")]
    [Tooltip("The map row picks the biome, in even parts from the first row to the boss. Off = every level looks the same")]
    [SerializeField] bool enableDepthBiomes = false;
    [Tooltip("Shows this one in every level, also live in Play Mode. Empty = the setting above decides")]
    [SerializeField] CaveBiome previewBiome;
    [SerializeField] CaveBiome[] depthBiomes = System.Array.Empty<CaveBiome>(); // top to bottom

    CaveBiome shownPreview;

    // Before the rocks' Start, so they are dressed once
    void ApplyBiome() {
        shownPreview = previewBiome;
        CaveBiome biome = previewBiome;
        if (biome == null && enableDepthBiomes && depthBiomes.Length > 0 && RunManager.State?.PendingNode is { } node) {
            int rows = Mathf.Max(1, RunManager.State.map.RowCount);
            biome = depthBiomes[Mathf.Min(node.row * depthBiomes.Length / rows, depthBiomes.Length - 1)];
        }
        CaveBiome.Switch(biome);
    }

    [Header("Main menu and join screen")]
    [Tooltip("The real ship, cave and water behind both screens, and the diver cards (MenuStage). Off = the old screens")]
    [SerializeField] bool enableMenuStage = true;
    [SerializeField] GameObject menuStage, lobbyStage; // Prefabs/Juice

    public static bool MenuStageOn => Enabled && Instance != null && Instance.enableMenuStage && Instance.menuStage != null;

    [Header("Pause menu and first-level help")]
    [Tooltip("Esc / Start in a level: resume, volumes, comfort, abandon run, quit; restart in sandboxes (UI/Juice/PauseMenu.uxml)")]
    [SerializeField] bool enablePauseMenu = true;
    [Tooltip("Keys beside the hull bar in the first level of a run; each one goes away once somebody has used it")]
    [SerializeField] bool enableControlsHint = true;
    [SerializeField] UnityEngine.UIElements.VisualTreeAsset pauseLayout;

    public static bool PauseMenuOn => Instance != null && Instance.enablePauseMenu;
    public static bool ControlsHintOn => Enabled && Instance != null && Instance.enableControlsHint;

    public static HullSprites HullArt => Instance != null ? Instance.hullSprites : null;

    [Header("Gameplay-affecting (documented in MERGE_GUIDE.md)")]
    [Tooltip("Enemy launchers hold each shot this long while a charge orb telegraphs it (ProjectileLauncher.DefaultWindup)")]
    [SerializeField] float enemyWindup = 0.35f;

    [Header("Plasma bolts")]
    [SerializeField] float boltGlow = 3f;
    [Tooltip("Shorter than the gap between shots (10/s at 40 u/s = 4 u), so bolts read as bolts, not a beam")]
    [SerializeField] float shipTrailTime = 0.08f;
    [SerializeField] float enemyTrailTime = 0.18f;
    [SerializeField] float shipTrailWidth = 0.55f;
    [SerializeField] float enemyTrailWidth = 0.6f;

    [Header("Background")]
    [Tooltip("Transparent marine snow, plankton clouds, bubbles, speed streaks and bubble vents in every gameplay scene")]
    [SerializeField] bool enableAmbientParticles = true;

    [Header("Combat HUD (UI/Juice)")]
    [SerializeField] UnityEngine.UIElements.VisualTreeAsset hudLayout;
    [SerializeField] UnityEngine.UIElements.PanelSettings hudPanel;

    [Header("Win / lose (must fit inside LevelManager.resultDelay = 2 s realtime)")]
    [SerializeField] float winSlowMo = 0.3f;
    [SerializeField] float loseSlowMo = 0.2f;

    PlayerJoinManager joinManager;
    Coroutine endSequence;
    float lastShipExplosion = -10f;

    // --- Runtime state (all juice-only) ---
    class ScaleAnim { public Transform t; public Vector3 baseScale; public float time; public bool warp; }
    class ChargeOrb {
        public ProjectileLauncher launcher; public SpriteRenderer halo, core; public float time, dur, moteTimer;
        // Halo and core are siblings: show/hide their parent, so the core never lingers after the shot
        GameObject Root => halo.transform.parent.gameObject;
        public bool Visible { get => Root.activeSelf; set => Root.SetActive(value); }
    }

    readonly Dictionary<Projectile, TrailRenderer> trails = new();
    readonly Dictionary<Transform, ScaleAnim> scaleAnims = new();
    readonly List<ChargeOrb> orbs = new();
    readonly Dictionary<GameObject, Color> enemyColors = new(); // sprite color (before any hit flash)
    readonly Dictionary<GameObject, Vector2> lastHitDir = new();
    readonly Dictionary<EnemyBrain, float> lastAlert = new();
    readonly Dictionary<SpaceshipModule, SpaceshipController> consoles = new();
    readonly Dictionary<ShieldModule, ShieldJuice> shieldJuice = new();
    readonly Dictionary<WeaponFire, TurretJuice> turretJuice = new();
    readonly List<Projectile> stale = new();
    readonly List<Transform> finished = new();
    float attachTick, bubbleTick, chargeTick, lastAggroSfx = -10f, lastHitKick = -10f;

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
            root.AddComponent<JuiceMusic>();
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
        Subscribe(true);
        ProjectileLauncher.DefaultWindup = enemyWindup;
        PushToggles();
        JuiceFade.Create(transform, hudPanel);
        PauseMenu.Create(transform, hudPanel, pauseLayout);
        JuiceSprites.Get(JuiceSprites.Shape.Helm); // builds the atlas now, not in the middle of a level load
    }

    void Update() {
        PushToggles();
        if (previewBiome != shownPreview && LevelManager.Instance != null) ApplyBiome();
        // Keep-alive loop: it fades out by itself when the gameplay scene (or the toggle) goes away
        if (Enabled && enableUnderwaterAmbience && (LevelManager.Instance != null || MenuStage.Active)) JuiceAudio.LoopAmbient(Sfx.Ambience, this, ambienceVolume);
    }

    // These toggles live on their own components, which know nothing about juice
    void PushToggles() {
        MovementModule.BoostEnabled = enableBoost;
        ShieldModule.PulseEnabled = enableShieldPulse;
        CaveDressing.Visible = enableCaveDressing;
        ShipSearchlight.BeamEnabled = enableSearchlight;
    }

    void OnDestroy() {
        if (Instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Subscribe(false);
        ProjectileLauncher.DefaultWindup = 0f;
        JuiceSprites.Release();
        Instance = null;
    }

    void Subscribe(bool on) {
        if (on) {
            WeaponFire.AnyFired += HandleFired;
            Projectile.AnyLaunched += HandleLaunched;
            Projectile.AnyImpact += HandleImpact;
            Projectile.AnyBlocked += HandleShotBlocked;
            Projectile.AnyExpired += HandleExpired;
            EnemySpawner.AnySpawned += HandleSpawned;
            ProjectileLauncher.AnyWindup += HandleWindup;
            Damageable.AnyDamaged += HandleDamaged;
            Damageable.AnyDied += HandleDied;
            EnemyBrain.AnyStateChanged += HandleBrainState;
            HullAttacher.AnyAttached += HandleAttached;
            ShipCrashDetector.AnyCrash += HandleCrash;
            ShipCrashDetector.AnyWallBounce += HandleHullWallBounce;
            ShieldModule.AnyBlocked += HandleShieldBlocked;
            ShieldModule.AnyBumped += HandleShieldBumped;
            ShieldModule.AnyScraped += HandleShieldScraped;
            ShieldModule.AnyWallBounced += HandleShieldWallBounced;
            ShieldModule.AnyPulsed += HandleShieldPulsed;
            ShieldModule.AnyReflected += HandleShieldReflected;
            MovementModule.AnyBoosted += HandleBoosted;
            MovementModule.AnyBoostReady += HandleBoostReady;
            PlayerMovement.AnyJumped += HandleJumped;
            PlayerMovement.AnyLanded += HandleLanded;
            SpaceshipController.AnyOccupied += HandleOccupied;
            SpaceshipController.AnyReleased += HandleReleased;
            LevelManager.AnyStateChanged += HandleLevelState;
            Pickup.AnySpawned += HandlePickupSpawned;
            Pickup.AnyCollected += HandlePickupCollected;
            Beacon.AnyCharging += HandleBeaconCharging;
            Beacon.AnyLit += HandleBeaconLit;
            LevelManager.AnyObjectivesCompleted += HandleObjectivesCompleted;
            GoalZone.AnyLockedBump += HandleLockedBump;
        } else {
            WeaponFire.AnyFired -= HandleFired;
            Projectile.AnyLaunched -= HandleLaunched;
            Projectile.AnyImpact -= HandleImpact;
            Projectile.AnyBlocked -= HandleShotBlocked;
            Projectile.AnyExpired -= HandleExpired;
            EnemySpawner.AnySpawned -= HandleSpawned;
            ProjectileLauncher.AnyWindup -= HandleWindup;
            Damageable.AnyDamaged -= HandleDamaged;
            Damageable.AnyDied -= HandleDied;
            EnemyBrain.AnyStateChanged -= HandleBrainState;
            HullAttacher.AnyAttached -= HandleAttached;
            ShipCrashDetector.AnyCrash -= HandleCrash;
            ShipCrashDetector.AnyWallBounce -= HandleHullWallBounce;
            ShieldModule.AnyBlocked -= HandleShieldBlocked;
            ShieldModule.AnyBumped -= HandleShieldBumped;
            ShieldModule.AnyScraped -= HandleShieldScraped;
            ShieldModule.AnyWallBounced -= HandleShieldWallBounced;
            ShieldModule.AnyPulsed -= HandleShieldPulsed;
            ShieldModule.AnyReflected -= HandleShieldReflected;
            MovementModule.AnyBoosted -= HandleBoosted;
            MovementModule.AnyBoostReady -= HandleBoostReady;
            PlayerMovement.AnyJumped -= HandleJumped;
            PlayerMovement.AnyLanded -= HandleLanded;
            SpaceshipController.AnyOccupied -= HandleOccupied;
            SpaceshipController.AnyReleased -= HandleReleased;
            LevelManager.AnyStateChanged -= HandleLevelState;
            Pickup.AnySpawned -= HandlePickupSpawned;
            Pickup.AnyCollected -= HandlePickupCollected;
            Beacon.AnyCharging -= HandleBeaconCharging;
            Beacon.AnyLit -= HandleBeaconLit;
            LevelManager.AnyObjectivesCompleted -= HandleObjectivesCompleted;
            GoalZone.AnyLockedBump -= HandleLockedBump;
        }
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
        ClearSceneState();
        ProjectileLauncher.DefaultWindup = enemyWindup;

        var cam = Camera.main;
        var level = LevelManager.Instance;
        if (level == null && enableMenuStage) {
            string scene = SceneManager.GetActiveScene().name;
            var stage = scene == MenuSceneName ? menuStage : scene == SceneNames.PlayerJoin ? lobbyStage : null;
            if (stage != null) {
                if (cam == null) cam = FindAnyObjectByType<Camera>();
                MenuStage.Spawn(stage, cam, hudPanel);
            }
        }
        if (cam != null && !cam.TryGetComponent(out JuiceCamera _)) cam.gameObject.AddComponent<JuiceCamera>();
        JuiceAudio.OnSceneWired();

        var join = FindAnyObjectByType<PlayerJoinManager>();
        if (join != null && join != joinManager) {
            join.OnPlayerJoined -= HandlePlayerJoined;
            join.OnPlayerJoined += HandlePlayerJoined;
        }
        joinManager = join;

        // Scenes with a ship (sandbox, level, menus): backdrop, ship, turrets, shields
        if (level == null) CaveBiome.Switch(null); // menus and the map
        if (level == null && !MenuStage.Active) return;
        // The sandbox gets an opaque backdrop, real levels a see-through one in front of the team's Background
        bool sandbox = SceneManager.GetActiveScene().name == SandboxSceneName;
        if (level != null && !sandbox) ApplyBiome(); else CaveBiome.Switch(null);
        if (cam != null) JuiceAbyss.Attach(cam, sandbox, enableAmbientParticles);

        var ship = level == null ? MenuStage.Ship : level.Ship != null ? level.Ship.transform : null;
        if (ship != null && !ship.TryGetComponent(out ShipJuice _)) ship.gameObject.AddComponent<ShipJuice>();
        if (level != null && ship != null && !ship.TryGetComponent(out ThreatPings _)) ship.gameObject.AddComponent<ThreatPings>();
        if (level != null && ship != null && !ship.TryGetComponent(out CombatFraming _)) ship.gameObject.AddComponent<CombatFraming>();
        foreach (var console in FindObjectsByType<SpaceshipController>(FindObjectsInactive.Include)) {
            if (console.Module != null) consoles[console.Module] = console;
            if (!console.TryGetComponent(out ConsoleJuice _)) console.gameObject.AddComponent<ConsoleJuice>();
        }
        foreach (var weapon in FindObjectsByType<WeaponFire>(FindObjectsInactive.Include)) {
            if (!weapon.TryGetComponent(out TurretJuice tj)) tj = weapon.gameObject.AddComponent<TurretJuice>();
            turretJuice[weapon] = tj;
        }
        foreach (var shield in FindObjectsByType<ShieldModule>(FindObjectsInactive.Include)) {
            if (!shield.TryGetComponent(out ShieldJuice sj)) sj = shield.gameObject.AddComponent<ShieldJuice>();
            shieldJuice[shield] = sj;
        }
        foreach (var d in FindObjectsByType<Damageable>()) {
            if (d.gameObject.layer == EnemyLayer) CacheEnemyColor(d.gameObject);
        }
        foreach (var player in FindObjectsByType<PlayerInteract>()) AddCrew(player.gameObject);
        foreach (var pickup in FindObjectsByType<Pickup>()) HandlePickupSpawned(pickup); // placed in the scene
        if (level != null) SpawnHud(level, sandbox);
    }

    void SpawnHud(LevelManager level, bool sandbox) {
        if (hudLayout == null || hudPanel == null || ShipHud.Instance != null) return;
        // Created in the active scene, so it goes away with it
        var go = new GameObject("JuiceShipHud");
        var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
        doc.panelSettings = hudPanel;
        doc.visualTreeAsset = hudLayout;
        var hud = go.AddComponent<ShipHud>();
        hud.Init(level.Ship != null ? level.Ship.GetComponent<Damageable>() : null);
        if (sandbox) return;
        hud.TrackGoal(level.Ship, FindAnyObjectByType<GoalZone>());
        bool firstLevel = RunManager.State == null || RunManager.State.visitedNodeIds.Count == 0;
        if (firstLevel && enableControlsHint) go.AddComponent<ControlsHint>();
    }

    void ClearSceneState() {
        trails.Clear();
        scaleAnims.Clear();
        foreach (var o in orbs) if (o.halo != null) o.Visible = false;
        enemyColors.Clear();
        lastHitDir.Clear();
        lastAlert.Clear();
        consoles.Clear();
        shieldJuice.Clear();
        turretJuice.Clear();
        if (endSequence != null) StopCoroutine(endSequence);
        endSequence = null;
    }

    void HandlePickupSpawned(Pickup pickup) {
        if (Enabled && pickup != null && LevelManager.Instance != null && !pickup.TryGetComponent(out PickupJuice _)) pickup.gameObject.AddComponent<PickupJuice>();
    }

    void HandlePickupCollected(Pickup pickup, float amount) {
        if (!PickupGlowOn || pickup == null) return;
        PickupJuice.CollectBurst(pickup.transform.position);
        JuiceAudio.Play(Sfx.BoostReady, pickup.transform.position, 0.45f, 1.5f);
    }

    void HandlePlayerJoined(GameObject player) => AddCrew(player);

    // Warp-in pop for enemies that don't come from an EnemySpawner (the sandbox showcase)
    public static void WarpIn(GameObject enemy) {
        if (Instance != null) Instance.HandleSpawned(null, enemy);
    }

    // Gameplay scenes only: the player here is the VISUAL one (PlayerAndSpaceshipSync parents it to the ship)
    void AddCrew(GameObject player) {
        if (!Enabled || player == null || LevelManager.Instance == null && !MenuStage.Active) return;
        if (!player.TryGetComponent(out CrewJuice _)) player.AddComponent<CrewJuice>();
    }

    // =================================================================================================
    // Crew + consoles
    // =================================================================================================

    void HandleJumped(PlayerMovement m) {
        if (Enabled && m != null && m.TryGetComponent(out CrewJuice crew)) crew.Jumped();
    }

    void HandleLanded(PlayerMovement m, float fallSpeed) {
        if (Enabled && m != null && m.TryGetComponent(out CrewJuice crew)) crew.Landed(fallSpeed);
    }

    void HandleOccupied(SpaceshipController console, PlayerInteract player) {
        if (!Enabled || console == null || player == null) return;
        ConsoleFeedback(console, player, true);
    }

    void HandleReleased(SpaceshipController console, PlayerInteract player) {
        // PlayerInteract.OnDisable releases too (scene teardown): no click for that
        if (!Enabled || console == null || player == null || !player.isActiveAndEnabled || !LevelGate.IsPlaying) return;
        ConsoleFeedback(console, player, false);
    }

    void ConsoleFeedback(SpaceshipController console, PlayerInteract player, bool grab) {
        Color color = CrewJuice.ColorOf(player);
        if (console.TryGetComponent(out ConsoleJuice cj)) {
            cj.Pulse(color, grab ? 1f : 0.6f);
            if (grab && enableConsoleTether) {
                cj.Tether(TetherTarget(console.Module), color);
                if (console.Module is MovementModule && console.Module.GetComponentInParent<ShipJuice>() is { } engine) engine.EnginePulse();
            }
        }
        if (player.TryGetComponent(out CrewJuice crew)) {
            if (grab) crew.Grabbed(); else crew.Released();
        }
        JuiceAudio.Play(grab ? Sfx.ConsoleIn : Sfx.ConsoleOut, console.transform.position);
        JuiceRumble.Player(player.Input, grab ? 0.2f : 0.12f, grab ? 0.35f : 0.2f, grab ? 0.09f : 0.06f);
    }

    // Where a console's energy tether lands: turret barrel, middle of the shield arc, or the ship's engine
    System.Func<Vector2> TetherTarget(SpaceshipModule module) {
        switch (module) {
            case WeaponFire w:
                return () => w == null ? Vector2.zero : turretJuice.TryGetValue(w, out var tj) && tj != null ? tj.Tip : (Vector2)w.transform.position;
            case ShieldModule s:
                return () => s == null || s.Ship == null ? Vector2.zero : (Vector2)s.Ship.transform.position + s.CenterDirection * s.MidRadius;
            case null:
                return null;
            default:
                return () => module == null ? Vector2.zero : (Vector2)module.transform.position;
        }
    }

    // =================================================================================================
    // Objectives: beacons and the exit (their lights live in BeaconJuice and GoalZone)
    // =================================================================================================

    void HandleBeaconCharging(Beacon beacon) {
        if (!Enabled || beacon == null) return;
        float c = beacon.Charge01;
        JuiceAudio.Loop(Sfx.BeaconCharge, beacon, 0.45f + 0.55f * c, 0.8f + 0.75f * c);
        chargeTick -= Time.deltaTime;
        if (chargeTick > 0f) return;
        chargeTick = Mathf.Lerp(0.26f, 0.1f, c); // faster and faster
        JuiceVfx.Implode(beacon.transform.position, 3, BeaconJuice.Gold, Mathf.Lerp(5f, 3f, c), 0.6f);
        JuiceRumble.All(0.04f + 0.1f * c, 0.06f + 0.1f * c, 0.09f);
    }

    void HandleBeaconLit(Beacon beacon) {
        if (!Enabled || beacon == null) return;
        Vector2 pos = beacon.transform.position;
        Color mint = BeaconJuice.Mint, gold = BeaconJuice.Gold;
        JuiceVfx.Flash(pos, 9f, JuiceVfx.Hdr(Color.Lerp(mint, Color.white, 0.5f), 2.5f), 0.35f);
        JuiceVfx.Ring(pos, beacon.Range, beacon.Range * 2.6f, JuiceVfx.Hdr(mint, 3f), 0.6f, 0.35f);
        JuiceVfx.GlowRing(pos, 1.5f, 15f, JuiceVfx.Hdr(mint, 1.1f), 1.1f);
        JuiceVfx.Burst(pos, Vector2.zero, 360f, 26, 34f, mint, 0.5f, 0.8f);
        JuiceVfx.Burst(pos, Vector2.zero, 360f, 14, 24f, gold, 0.5f, 0.9f);
        JuiceVfx.Motes(pos, 16, mint, 6f);
        JuiceVfx.Motes(pos, 8, gold, 4f);
        JuiceVfx.Bubbles(pos, 14, 2f, 0.9f);
        JuiceVfx.Blast(pos, 0.7f);
        JuiceAudio.Play(Sfx.BeaconLit, pos);
        JuiceCamera.Shake(0.2f);
        JuiceRumble.All(0.3f, 0.45f, 0.3f);
    }

    void HandleObjectivesCompleted() {
        if (Enabled) StartCoroutine(ExitOpens());
    }

    // A moment after the last beacon, so its bells ring out first
    IEnumerator ExitOpens() {
        yield return WaitUnscaled(0.55f);
        if (!Enabled || !LevelGate.IsPlaying) yield break;
        JuiceAudio.Play(Sfx.ExitOpen);
        JuiceRumble.All(0.35f, 0.2f, 0.4f);
        var goal = FindAnyObjectByType<GoalZone>();
        if (goal == null) yield break;
        Vector2 pos = goal.transform.position;
        JuiceVfx.GlowRing(pos, 4f, 20f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 1.1f), 1.2f);
        JuiceVfx.Ring(pos, 6.5f, 16f, JuiceVfx.Hdr(BeaconJuice.Gold, 3f), 0.7f, 0.4f);
        JuiceVfx.Motes(pos, 24, BeaconJuice.Mint, 8f);
        JuiceVfx.Motes(pos, 10, BeaconJuice.Gold, 6f);
    }

    // The closed exit answers with a dull thud. The message is in ShipHud
    void HandleLockedBump(GoalZone goal, Vector2 point) {
        if (!Enabled) return;
        JuiceVfx.GlowRing(point, 0.5f, 5f, JuiceVfx.Hdr(BeaconJuice.Gold, 1.3f), 0.5f);
        JuiceVfx.Bubbles(point, 6, 1.5f, 0.7f);
        JuiceAudio.Play(Sfx.ShieldBump, point, 0.8f, 0.65f);
        JuiceRumble.All(0.3f, 0.1f, 0.18f);
    }

    // =================================================================================================
    // Win / lose: slow-mo moments that fit inside LevelManager.resultDelay (2 s realtime). JuiceTime eases
    // back to timeScale 1 on its own and resets again on the next scene load.
    // =================================================================================================

    void HandleLevelState(LevelManager.LevelState state) {
        if (!Enabled || state == LevelManager.LevelState.Playing) return;
        var level = LevelManager.Instance;
        Transform ship = level != null && level.Ship != null ? level.Ship.transform : null;
        if (endSequence != null) StopCoroutine(endSequence);
        endSequence = StartCoroutine(state == LevelManager.LevelState.Won ? WinSequence(ship) : LoseSequence(ship));
    }

    // Like WaitForSecondsRealtime, on Time.unscaledTime (the same clock JuiceTime uses for slow-mo)
    static IEnumerator WaitUnscaled(float seconds) {
        float end = Time.unscaledTime + seconds;
        while (Time.unscaledTime < end) yield return null;
    }

    IEnumerator WinSequence(Transform ship) {
        Vector2 center = ship != null ? (Vector2)ship.position : Vector2.zero;
        float r = ship != null ? HullRadius(ship.gameObject) : 8f;
        JuiceTime.SlowMo(winSlowMo, 1.1f, 0.45f);
        JuiceAudio.PlaySteady(Sfx.Win, center);
        JuiceRumble.All(0.15f, 0.35f, 0.3f);
        JuiceCamera.ZoomPunch(-0.06f);
        JuiceCamera.Vignette(0.35f, JuiceVfx.Turquoise);
        ShipHud.Instance?.ShowBanner(true, 0.12f);

        JuiceVfx.Flash(center, r * 1.3f, JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Turquoise, Color.white, 0.4f), 1.5f), 0.18f);
        JuiceVfx.GlowRing(center, r * 0.9f, r * 2.4f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 1.6f), 0.8f);
        JuiceVfx.Ring(center, r, r * 2.2f, JuiceVfx.Hdr(Color.white, 4f), 0.6f, 0.35f);

        // Waves of bioluminescent plankton + rising bubbles in the crew's colors, blooming outward from the hull
        var colors = new List<Color>();
        foreach (var crew in CrewJuice.All) if (crew != null) colors.Add(crew.Color);
        if (colors.Count == 0) colors.AddRange(CrewJuice.Palette);
        for (int wave = 0; wave < 5; wave++) {
            int n = 14;
            for (int i = 0; i < n; i++) {
                float a = (i / (float)n + wave * 0.13f) * Mathf.PI * 2f;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Color c = colors[(i + wave) % colors.Count];
                Vector2 p = center + dir * r * Random.Range(0.95f, 1.15f);
                JuiceVfx.Emit(JuiceVfx.Layer.Sparks, p, dir, 30f, 2, Random.Range(14f, 26f), c, Random.Range(0.4f, 0.7f), Random.Range(0.8f, 1.3f));
                JuiceVfx.Motes(p + dir * Random.Range(1f, 4f), 2, c, 1.5f);
            }
            JuiceVfx.Bubbles(center + Random.insideUnitCircle * r, 12, r * 0.8f, 1f);
            JuiceVfx.GlowRing(center, r * (1f + wave * 0.25f), r * (2f + wave * 0.4f), JuiceVfx.Hdr(colors[wave % colors.Count], 1.8f), 0.8f);
            yield return WaitUnscaled(0.14f);
        }
        endSequence = null;
    }

    IEnumerator LoseSequence(Transform ship) {
        Vector2 center = ship != null ? (Vector2)ship.position : Vector2.zero;
        float r = ship != null ? HullRadius(ship.gameObject) : 8f;
        JuiceTime.SlowMo(loseSlowMo, 1.3f, 0.5f);
        JuiceAudio.PlaySteady(Sfx.Lose, center);
        // Death/crash already blew the hull this frame; F5 or other fails get the opening blast here
        if (Time.unscaledTime > lastShipExplosion + 0.25f) ShipExplosion(center + Random.insideUnitCircle * r * 0.5f);
        ShipHud.Instance?.ShowBanner(false, 0.3f);

        // Chained hull explosions over 0.8 s (realtime), walking around the hull
        int count = 4;
        float angle = Random.value * 360f;
        for (int i = 0; i < count; i++) {
            yield return WaitUnscaled(0.2f);
            if (ship != null) center = ship.position;
            angle += Random.Range(70f, 140f);
            Vector2 dir = Quaternion.Euler(0f, 0f, angle) * Vector2.right;
            Vector2 p = center + dir * r * Random.Range(0.55f, 1f);
            bool last = i == count - 1;
            Color glow = Color.Lerp(JuiceVfx.Amber, new Color(1f, 0.25f, 0.2f), Random.value);
            JuiceVfx.Explosion(p, glow, last ? 1.5f : Random.Range(0.9f, 1.2f), new Color(0.25f, 0.35f, 0.45f));
            JuiceVfx.Debris(p, dir, 120f, 6, 20f, new Color(0.25f, 0.35f, 0.45f), 0.5f, 0.9f);
            JuiceAudio.Play(last ? Sfx.ShipExplode : Sfx.EnemyDie, p, last ? 1f : 0.8f, Random.Range(0.75f, 0.9f));
            JuiceAudio.Play(Sfx.ShipHit, p, 0.6f, Random.Range(0.8f, 0.95f));
            JuiceCamera.Shake(last ? 1f : 0.7f);
            JuiceCamera.Kick(-dir, last ? 1.6f : 0.9f);
            JuiceCamera.Vignette(1f, new Color(0.7f, 0f, 0.06f));
            JuiceRumble.All(last ? 0.9f : 0.6f, last ? 0.9f : 0.5f, last ? 0.6f : 0.25f);
        }
        endSequence = null;
    }

    // =================================================================================================
    // Turrets + plasma bolts
    // =================================================================================================

    void HandleFired(WeaponFire weapon, Projectile shot) {
        if (!Enabled || weapon == null) return;
        if (!turretJuice.TryGetValue(weapon, out var tj) || tj == null) {
            if (!weapon.TryGetComponent(out tj)) tj = weapon.gameObject.AddComponent<TurretJuice>();
            turretJuice[weapon] = tj;
        }
        tj.Fire();
        JuiceAudio.Play(Sfx.Shoot, tj.Tip);
        JuiceCamera.Kick(-weapon.AimDirection, 0.12f);
    }

    void HandleLaunched(Projectile shot) {
        if (!Enabled || shot == null) return;
        bool enemyShot = shot.gameObject.layer == EnemyProjectileLayer
                         || (shot.Owner != null && shot.Owner.layer == EnemyLayer);
        Color color = enemyShot ? JuiceVfx.Danger : JuiceVfx.Aqua;
        float white = enemyShot ? 0.1f : 0.35f; // a whiter core would wash the red-orange out to yellow
        float scale = Mathf.Max(0.01f, Mathf.Abs(shot.transform.lossyScale.x));

        // Glowing bolt: HDR tint (unlit, so it blooms). Only a sprite on a child gets stretched along the
        // velocity (the root's scale would also scale the collider)
        foreach (var sr in shot.GetComponentsInChildren<SpriteRenderer>()) {
            if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
            sr.color = JuiceVfx.Hdr(Color.Lerp(color, Color.white, white), boltGlow);
            if (sr.transform != shot.transform) sr.transform.localScale = Vector3.Scale(sr.transform.localScale, new Vector3(1.8f, 0.6f, 1f));
        }

        // Soft halo around the bolt
        var halo = JuiceVfx.HaloSprite;
        if (halo != null) {
            var go = new GameObject("JuiceBoltHalo");
            go.transform.SetParent(shot.transform, false);
            go.transform.localScale = new Vector3(2.6f, 1.6f, 1f) / scale * (enemyShot ? 1.1f : 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = halo;
            if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
            sr.sortingOrder = 4;
            sr.color = JuiceVfx.Hdr(color, 1.6f) * new Color(1f, 1f, 1f, 0.75f);
        }

        // Trail on its own child, so it can be detached and left to fade when the shot dies
        var lineMat = JuiceVfx.LineMaterial(boltGlow);
        if (lineMat != null) {
            var go = new GameObject("JuiceTrail");
            go.transform.SetParent(shot.transform, false);
            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = lineMat;
            trail.time = enemyShot ? enemyTrailTime : shipTrailTime;
            trail.widthMultiplier = enemyShot ? enemyTrailWidth : shipTrailWidth;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
            var g = new Gradient();
            Color head = Color.Lerp(color, Color.white, white);
            g.SetKeys(new[] { new GradientColorKey(head, 0f), new GradientColorKey(color, 0.35f), new GradientColorKey(color, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = g;
            trail.minVertexDistance = 0.15f;
            trail.numCapVertices = 3;
            trail.textureMode = LineTextureMode.Stretch;
            trail.sortingOrder = 4;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.Clear();
            trails[shot] = trail;
        }

        if (enemyShot) JuiceAudio.Play(Sfx.EnemyShoot, shot.transform.position);
    }

    // The glowing trace lingers and fades on its own instead of vanishing with the shot
    void DetachTrail(Projectile shot) {
        if (shot == null || !trails.Remove(shot, out var trail) || trail == null) return;
        trail.transform.SetParent(null, true);
        trail.emitting = false;
        Destroy(trail.gameObject, trail.time + 0.05f);
    }

    Color ShotColor(Projectile shot) => shot.gameObject.layer == EnemyProjectileLayer ? JuiceVfx.Danger : JuiceVfx.Aqua;

    void HandleImpact(Projectile shot, Collider2D other) {
        if (shot == null) return;
        DetachTrail(shot);
        if (!Enabled) return;
        int layer = other != null ? other.gameObject.layer : -1;
        Vector2 pos = shot.transform.position;
        Vector2 back = shot.Velocity.sqrMagnitude > 1e-4f ? -shot.Velocity.normalized : Vector2.zero;
        Color color = ShotColor(shot);
        if (layer == ShieldLayer) return; // the shield's own block effect covers it
        if (layer == EnemyLayer || layer == ShipLayer) {
            // The damage handlers do the big part; this is the bolt's own splash
            JuiceVfx.Flash(pos, 2.6f, JuiceVfx.Hdr(color, 3.5f), 0.1f);
            return;
        }
        JuiceVfx.Impact(pos, back, color, 0.55f);
        JuiceAudio.Play(Sfx.Hit, pos, 0.35f, 1.15f);
    }

    void HandleShotBlocked(Projectile shot, Collider2D by) => DetachTrail(shot);

    void HandleExpired(Projectile shot) {
        if (shot == null) return;
        DetachTrail(shot);
        if (!Enabled) return;
        Vector2 pos = shot.transform.position;
        JuiceVfx.Flash(pos, 1.6f, JuiceVfx.Hdr(ShotColor(shot), 1.8f), 0.15f);
        if (Random.value < 0.4f) JuiceVfx.Bubbles(pos, 1, 0.3f, 0.45f);
    }

    // =================================================================================================
    // Enemies
    // =================================================================================================

    void HandleSpawned(EnemySpawner spawner, GameObject enemy) {
        if (!Enabled || enemy == null) return;
        CacheEnemyColor(enemy);
        Vector2 pos = enemy.transform.position;
        Color glow = GlowColor(enemy);
        JuiceVfx.Ring(pos, 0.3f, 4f, JuiceVfx.Hdr(glow, 3.5f), 0.4f, 0.2f);
        JuiceVfx.GlowRing(pos, 0.5f, 3f, JuiceVfx.Hdr(glow, 2f), 0.45f);
        JuiceVfx.Flash(pos, 3.2f, JuiceVfx.Hdr(Color.Lerp(glow, Color.white, 0.5f), 4.5f), 0.2f);
        JuiceVfx.Bubbles(pos, 7, 1f, 0.6f);
        JuiceAudio.Play(Sfx.Spawn, pos, 0.8f);

        // Elastic scale-in from 0.2 (never 0: zero-size colliders log errors)
        if (enemy.TryGetComponent(out HullAttacher a) && a.IsAttached) return;
        var t = enemy.transform;
        var anim = new ScaleAnim { t = t, baseScale = t.localScale, warp = true };
        scaleAnims[t] = anim;
        t.localScale = anim.baseScale * 0.2f;
    }

    void HandleWindup(ProjectileLauncher launcher, float duration) {
        if (!Enabled || launcher == null || duration <= 0f) return;
        var body = launcher.GetComponentInParent<Rigidbody2D>();
        int layer = body != null ? body.gameObject.layer : launcher.gameObject.layer;
        if (layer != EnemyLayer) return;

        ChargeOrb orb = null;
        foreach (var o in orbs) if (!o.Visible) { orb = o; break; }
        if (orb == null) {
            var go = new GameObject("JuiceChargeOrb");
            go.transform.SetParent(transform, false);
            orb = new ChargeOrb { halo = MakeSprite(go.transform, "Halo", JuiceVfx.EffectSortingOrder + 3) };
            orb.core = MakeSprite(go.transform, "Core", JuiceVfx.EffectSortingOrder + 4);
            orbs.Add(orb);
        }
        orb.launcher = launcher;
        orb.time = 0f;
        orb.dur = duration;
        orb.moteTimer = 0f;
        orb.Visible = true;
        UpdateOrb(orb, 0f);
        JuiceAudio.Play(Sfx.Charge, launcher.MuzzlePosition, 0.7f, 0.35f / Mathf.Max(0.1f, duration));
    }

    SpriteRenderer MakeSprite(Transform parent, string name, int order) {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = JuiceVfx.HaloSprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingOrder = order;
        return sr;
    }

    // Glowing hot orb at the muzzle that grows and brightens, sucking in plankton, then pops as the shot leaves
    void UpdateOrb(ChargeOrb orb, float dt) {
        var l = orb.launcher;
        var root = orb.halo.transform.parent;
        if (l == null || !l.isActiveAndEnabled || !l.IsWindingUp && orb.time > 0f) {
            if (l != null && orb.time >= orb.dur * 0.9f) {
                JuiceVfx.Flash(root.position, 3f, JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Danger, Color.white, 0.3f), 5f), 0.12f);
            }
            orb.Visible = false;
            return;
        }
        orb.time += dt;
        float k = Mathf.Clamp01(orb.time / orb.dur);

        Vector2 muzzle = l.MuzzlePosition;
        Vector2 aim = Vector2.zero;
        if (LevelManager.Instance != null && LevelManager.Instance.Ship != null) aim = (LevelManager.Instance.Ship.position - muzzle).normalized;
        Vector2 pos = muzzle + aim * 0.6f;
        root.position = pos;

        float ease = k * k;
        float flicker = k > 0.75f ? 0.8f + 0.2f * Mathf.Sin(orb.time * 70f) : 1f;
        orb.halo.transform.localScale = Vector3.one * Mathf.Lerp(0.8f, 3.4f, ease) * flicker;
        orb.core.transform.localScale = Vector3.one * Mathf.Lerp(0.3f, 1.1f, ease);
        orb.halo.color = JuiceVfx.Hdr(JuiceVfx.Danger, Mathf.Lerp(1.2f, 3.2f, k) * flicker) * new Color(1f, 1f, 1f, Mathf.Lerp(0.4f, 0.95f, k));
        orb.core.color = JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Danger, Color.white, 0.35f), Mathf.Lerp(1.5f, 5.5f, ease));

        orb.moteTimer -= dt;
        if (orb.moteTimer <= 0f && dt > 0f) {
            orb.moteTimer = 0.05f;
            JuiceVfx.Implode(pos, 2, JuiceVfx.Danger, Mathf.Lerp(3f, 1.8f, k), 0.45f);
        }
    }

    void HandleDamaged(Damageable d, DamageInfo hit) {
        if (!Enabled || d == null) return;
        int layer = d.gameObject.layer;
        if (layer == EnemyLayer) EnemyHit(d, hit);
        else if (layer == ShipLayer) ShipHit(d, hit);
    }

    void EnemyHit(Damageable d, DamageInfo hit) {
        Vector2 pos = d.transform.position;
        Vector2 from = hit.sourcePos ?? pos - Random.insideUnitCircle.normalized;
        Vector2 dir = pos - from;
        dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Random.insideUnitCircle.normalized;
        lastHitDir[d.gameObject] = dir;

        float r = Radius(d.gameObject);
        Vector2 point = pos - dir * r * 0.8f;
        if (!d.IsDead || !enableVariedDeaths) JuiceVfx.Impact(point, dir, GlowColor(d.gameObject), 0.7f);
        JuiceAudio.Play(Sfx.Hit, point);
        if (Time.unscaledTime > lastHitKick + 0.06f) { // a nudge along the shot; 4 turrets at once don't add up to a rattle
            lastHitKick = Time.unscaledTime;
            JuiceCamera.Kick(dir, 0.18f);
        }

        // Squash punch on the root (skipped while attached: HullAttacher caches its radius)
        if (d.TryGetComponent(out HullAttacher a) && a.IsAttached) return;
        var t = d.transform;
        if (scaleAnims.TryGetValue(t, out var anim)) {
            if (!anim.warp) anim.time = 0f;
        } else {
            scaleAnims[t] = new ScaleAnim { t = t, baseScale = t.localScale };
        }
    }

    const float HeavyRadius = 1.4f, HeavyHealth = 90f; // enemies at least this big or tough get the shockwave rings

    void HandleDied(Damageable d) {
        if (!Enabled || d == null) return;
        // Damageable destroys the object right after this event: read everything now, spawn detached VFX
        int layer = d.gameObject.layer;
        var id = d.gameObject;
        if (layer == EnemyLayer) {
            Vector2 pos = d.transform.position;
            Color glow = GlowColor(d.gameObject);
            Color body = SpriteColor(d.gameObject);
            Vector2 extents = SpriteExtents(d.gameObject);
            float r = Mathf.Max(extents.x, extents.y);
            bool heavy = r > HeavyRadius || d.MaxHealth >= HeavyHealth;
            lastHitDir.TryGetValue(id, out var dir); // zero = no known shot
            if (enableVariedDeaths) JuiceVfx.Death(pos, dir, extents, glow, body, heavy);
            else JuiceVfx.Explosion(pos, glow, Mathf.Clamp(r / 0.72f, 0.6f, 1.8f) * 0.85f, body);
            JuiceAudio.Play(Sfx.EnemyDie, pos, 1f, Mathf.Clamp(Mathf.Pow(0.6f / Mathf.Max(0.1f, r), 0.3f), 0.7f, 1.1f)); // bigger = deeper
            JuiceCamera.Shake(heavy ? 0.5f : 0.29f);
            JuiceCamera.Kick(dir, heavy ? 0.6f : 0.2f);
            JuiceTime.Hitstop(heavy ? 0.07f : 0.04f);
            JuiceRumble.All(heavy ? 0.5f : 0.2f, heavy ? 0.6f : 0.3f, heavy ? 0.25f : 0.12f);
        } else if (layer == ShipLayer) {
            ShipExplosion(d.transform.position);
        }
        scaleAnims.Remove(d.transform);
        lastHitDir.Remove(id);
        enemyColors.Remove(id);
    }

    void HandleBrainState(EnemyBrain brain, EnemyBrain.State from, EnemyBrain.State to) {
        if (!Enabled || brain == null || to != EnemyBrain.State.Engaged) return;
        CacheEnemyColor(brain.gameObject);
        if (lastAlert.TryGetValue(brain, out float last) && Time.time < last + 2f) return;
        lastAlert[brain] = Time.time;
        JuiceVfx.Alert(brain.transform, 0.6f);
        if (Time.unscaledTime > lastAggroSfx + 0.35f) {
            lastAggroSfx = Time.unscaledTime;
            JuiceAudio.Play(Sfx.Aggro, brain.transform.position, 0.8f);
        }
    }

    void HandleAttached(HullAttacher a) {
        if (!Enabled || a == null || a.AttachedShip == null) return;
        Vector2 pos = a.transform.position;
        Vector2 outward = (pos - a.AttachedShip.position).normalized;
        Vector2 contact = pos - outward * a.BodyRadius;
        JuiceVfx.Burst(contact, outward, 140f, 16, 26f, Color.Lerp(JuiceVfx.Amber, Color.white, 0.3f), 0.35f, 0.35f);
        JuiceVfx.Flash(contact, 2.6f, JuiceVfx.Hdr(Color.white, 4f), 0.1f);
        JuiceVfx.Bubbles(contact, 6, 0.8f, 0.6f);
        JuiceAudio.Play(Sfx.Latch, contact);
        JuiceCamera.Shake(0.25f);
        JuiceRumble.All(0.25f, 0.35f, 0.15f);
    }

    // =================================================================================================
    // Ship
    // =================================================================================================

    void ShipHit(Damageable ship, DamageInfo hit) {
        if (hit.source == ship.gameObject) return; // flew into a wall: HandleHullWallBounce covers it
        Vector2 center = ship.transform.position;
        Vector2 from = hit.sourcePos ?? center + Random.insideUnitCircle.normalized * 20f;
        Vector2 toSource = from - center;
        toSource = toSource.sqrMagnitude > 1e-4f ? toSource.normalized : Random.insideUnitCircle.normalized;
        Vector2 point = center + toSource * HullRadius(ship.gameObject);

        if (ship.TryGetComponent(out ShipJuice hull)) hull.HullHit(point);
        // A latched enemy gnaws twice a second: that must not freeze the game or shake it like a real hit
        bool gnaw = hit.source != null && hit.source.TryGetComponent(out HullAttacher latched) && latched.IsAttached;
        JuiceVfx.Impact(point, toSource, JuiceVfx.Amber, gnaw ? 0.7f : 1.1f);
        JuiceVfx.Burst(point, toSource, 110f, 18, 38f, Color.Lerp(JuiceVfx.Amber, Color.white, 0.4f), 0.4f, 0.45f);
        JuiceVfx.Debris(point, toSource, 100f, 5, 18f, new Color(0.25f, 0.35f, 0.45f), 0.45f, 0.8f);
        // Blown outward first, so they don't all drift up across the interior
        JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, point, toSource, 80f, 8, 12f, new Color(0.75f, 0.95f, 1f), 0.8f, 1.4f);
        JuiceCamera.Shake(gnaw ? 0.22f : 0.48f);
        JuiceCamera.Kick(-toSource, gnaw ? 0.2f : 0.4f);
        JuiceCamera.Vignette(0.45f, new Color(1f, 0.1f, 0.12f));
        JuiceAudio.Play(Sfx.ShipHit, point, gnaw ? 0.5f : 1f, gnaw ? 1.2f : 1f);
        JuiceRumble.All(gnaw ? 0.25f : 0.5f, gnaw ? 0.3f : 0.6f, gnaw ? 0.15f : 0.25f);
        if (!gnaw) JuiceTime.Hitstop(0.06f);
        InteriorReaction(ship.transform, point, -toSource, 0.8f);
    }

    // Inside the cabin: sparks on the side that was hit, and the whole crew staggers (visuals only)
    void InteriorReaction(Transform ship, Vector2 point, Vector2 crewDir, float strength) {
        if (!enableInteriorReactions || ship == null) return;
        if (ship.TryGetComponent(out ShipJuice sj)) {
            sj.InteriorSparks(point, strength);
            sj.FlickerLights(strength);
        }
        CrewJuice.JoltAll(crewDir, strength);
    }

    void HandleBoosted(MovementModule m, Vector2 dir) {
        if (Enabled && m != null && m.GetComponentInParent<ShipJuice>() is { } sj) sj.Boosted(dir);
    }

    void HandleBoostReady(MovementModule m) {
        if (Enabled && m != null && m.GetComponentInParent<ShipJuice>() is { } sj) sj.BoostReady();
    }

    void HandleCrash(Collision2D c) {
        if (!Enabled || c == null) return;
        Vector2 point = c.contactCount > 0 ? c.GetContact(0).point : (Vector2)c.otherCollider.transform.position;
        ShipExplosion(point);
    }

    // Bare hull against a wall: hot metal sparks skidding both ways along the surface, a shove away from it, and a clang.
    // Scaled by impact speed; a gentle brush (no damage) is only a scuff.
    void HandleHullWallBounce(ShipCrashDetector.WallBounce b) {
        if (!Enabled) return;
        if (b.ship != null && b.ship.TryGetComponent(out ShipJuice hull)) hull.HullHit(b.point);
        Vector2 tangent = new Vector2(-b.normal.y, b.normal.x);
        Color hot = Color.Lerp(JuiceVfx.Amber, Color.white, 0.4f);
        // Inertia throws the crew toward the wall
        InteriorReaction(b.ship != null ? b.ship.transform : null, b.point, -b.normal, b.damage <= 0f ? 0.35f : Mathf.Lerp(0.7f, 1.1f, b.speed / 12f));
        if (b.damage <= 0f) {
            float soft = Mathf.Clamp01(b.speed / 4f);
            JuiceVfx.Burst(b.point, b.normal, 150f, 6, 16f, hot, 0.3f, 0.3f);
            JuiceVfx.Bubbles(b.point, 3, 0.8f, 0.6f);
            JuiceAudio.Play(Sfx.ShipHit, b.point, 0.2f + 0.2f * soft, 1.25f);
            JuiceCamera.Kick(b.normal, 0.3f);
            JuiceRumble.All(0.1f, 0.15f, 0.08f);
            return;
        }

        float k = Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(3.5f, 12f, b.speed)); // ShipCrashDetector's damage range
        JuiceVfx.Impact(b.point, b.normal, JuiceVfx.Amber, 1.2f * k);
        JuiceVfx.Burst(b.point, tangent + b.normal * 0.35f, 45f, Mathf.RoundToInt(22 * k), 46f * k, hot, 0.4f, 0.5f);
        JuiceVfx.Burst(b.point, -tangent + b.normal * 0.35f, 45f, Mathf.RoundToInt(22 * k), 46f * k, hot, 0.4f, 0.5f);
        JuiceVfx.Debris(b.point, b.normal, 120f, Mathf.RoundToInt(7 * k), 18f, new Color(0.25f, 0.35f, 0.45f), 0.45f, 0.8f);
        JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, b.point, b.normal, 120f, 10, 10f, new Color(0.75f, 0.95f, 1f), 0.8f, 1.4f);
        JuiceVfx.Blast(b.point, 0.6f * k);
        JuiceCamera.Shake(0.6f * k);
        JuiceCamera.Kick(b.normal, 0.6f * k);
        JuiceCamera.Vignette(0.45f, new Color(1f, 0.1f, 0.12f));
        JuiceAudio.Play(Sfx.ShipHit, b.point, 1f, 0.85f);
        JuiceAudio.Play(Sfx.Latch, b.point, 0.6f * k, 0.7f);
        JuiceRumble.All(0.7f * k, 0.6f * k, 0.3f);
    }

    void ShipExplosion(Vector2 point) {
        lastShipExplosion = Time.unscaledTime;
        JuiceVfx.Explosion(point, Color.Lerp(JuiceVfx.Amber, JuiceVfx.Jelly, 0.35f), 1.6f, new Color(0.25f, 0.35f, 0.45f));
        JuiceAudio.Play(Sfx.ShipExplode, point);
        JuiceCamera.Shake(0.9f);
        JuiceCamera.Vignette(0.6f, new Color(1f, 0.08f, 0.1f));
        JuiceRumble.All(0.8f, 0.8f, 0.6f);
    }

    // =================================================================================================
    // Shield
    // =================================================================================================

    ShieldJuice ShieldFx(ShieldModule s) {
        if (s == null) return null;
        if (!shieldJuice.TryGetValue(s, out var sj) || sj == null) {
            if (!s.TryGetComponent(out sj)) sj = s.gameObject.AddComponent<ShieldJuice>();
            shieldJuice[s] = sj;
        }
        return sj;
    }

    SpaceshipController ConsoleOf(SpaceshipModule m) => m != null && consoles.TryGetValue(m, out var c) ? c : null;

    Vector2 Outward(ShieldModule s, Vector2 point) {
        Vector2 o = s.Ship != null ? point - s.Ship.position : s.CenterDirection;
        return o.sqrMagnitude > 1e-4f ? o.normalized : s.CenterDirection;
    }

    void HandleShieldBlocked(ShieldModule s, Vector2 point) {
        if (!Enabled || s == null) return;
        Vector2 outward = Outward(s, point);
        ShieldFx(s)?.Flash(0.8f);
        JuiceVfx.Impact(point, outward, JuiceVfx.Turquoise, 0.9f);
        JuiceVfx.GlowRing(point, 0.4f, 3f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 2.2f), 0.35f);
        JuiceAudio.Play(Sfx.ShieldBlock, point);
        JuiceCamera.Shake(0.15f);
        JuiceRumble.Operator(ConsoleOf(s), 0.15f, 0.3f, 0.08f);
    }

    void HandleShieldBumped(ShieldModule s, Rigidbody2D enemy, Vector2 point) {
        if (!Enabled || s == null) return;
        Vector2 outward = Outward(s, point);
        ShieldFx(s)?.Flash(0.6f);
        JuiceVfx.Burst(point, outward, 100f, 14, 26f, JuiceVfx.Turquoise, 0.4f, 0.4f);
        JuiceVfx.Bubbles(point, 6, 1f, 0.7f);
        JuiceVfx.Ring(point, 0.3f, 3f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 3f), 0.25f, 0.15f);
        JuiceAudio.Play(Sfx.ShieldBump, point);
        JuiceCamera.Shake(0.2f);
        JuiceRumble.Operator(ConsoleOf(s), 0.25f, 0.2f, 0.1f);
    }

    // The arc cushions a wall: bright ripple racing along the arc, cyan sparks + bubbles, a bouncy crystalline thud
    void HandleShieldWallBounced(ShieldModule s, Vector2 point, Vector2 normal, float speed) {
        if (!Enabled || s == null) return;
        float k = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(speed / 10f));
        ShieldFx(s)?.Ripple(point, 1.1f * k);
        Color bright = Color.Lerp(JuiceVfx.Aqua, JuiceVfx.Turquoise, 0.4f);
        JuiceVfx.Flash(point, 4f * k, JuiceVfx.Hdr(Color.white, 4f), 0.12f);
        JuiceVfx.GlowRing(point, 0.5f, 5f * k, JuiceVfx.Hdr(bright, 2.6f), 0.4f);
        JuiceVfx.Burst(point, normal, 150f, Mathf.RoundToInt(22 * k), 32f * k, bright, 0.4f, 0.45f);
        JuiceVfx.Bubbles(point, Mathf.RoundToInt(12 * k), 1.6f, 0.9f);
        JuiceAudio.Play(Sfx.ShieldBump, point, 1f, 0.9f);
        JuiceAudio.Play(Sfx.ShieldBlock, point, 0.6f * k, 1.15f);
        JuiceCamera.Shake(0.35f * k);
        JuiceCamera.Kick(normal, 0.7f * k);
        JuiceRumble.Operator(ConsoleOf(s), 0.35f * k, 0.45f * k, 0.15f);
    }

    static readonly Color ReflectCyan = new(0.25f, 1f, 1f);

    // Hydro-Pulse: the arc throws a wall of water outward
    void HandleShieldPulsed(ShieldModule s) {
        if (!Enabled || s == null || s.Ship == null) return;
        ShieldFx(s)?.Pulse();
        Vector2 center = s.Ship.position, facing = s.CenterDirection;
        Color bright = Color.Lerp(JuiceVfx.Aqua, JuiceVfx.Turquoise, 0.5f);
        for (int i = -3; i <= 3; i++) {
            Vector2 dir = Quaternion.Euler(0f, 0f, s.ArcDegrees * 0.45f * i / 3f) * facing;
            Vector2 p = center + dir * s.OuterRadius;
            JuiceVfx.Flash(p, 3.2f, JuiceVfx.Hdr(Color.Lerp(bright, Color.white, 0.25f), 1.6f), 0.22f);
            JuiceVfx.Burst(p, dir, 50f, 6, 52f, Color.Lerp(bright, Color.white, 0.3f), 0.45f, 0.5f);
            JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, dir, 60f, 4, 18f, new Color(0.75f, 0.95f, 1f), 0.7f, 1.3f);
        }
        Vector2 mid = center + facing * (s.OuterRadius + 0.5f);
        JuiceVfx.Ring(mid, 1f, 8f, JuiceVfx.Hdr(bright, 2.2f), 0.4f, 0.25f);
        JuiceVfx.Blast(mid, 1f);
        JuiceAudio.Play(Sfx.ShieldPulse, mid);
        JuiceCamera.Shake(0.36f);
        JuiceCamera.Kick(facing, 0.8f);
        JuiceRumble.Operator(ConsoleOf(s), 0.5f, 0.6f, 0.2f);

        if (s.PulseHits.Count == 0) return;
        foreach (var hit in s.PulseHits) {
            JuiceVfx.Impact(hit, (hit - center).normalized, bright, 1.1f);
            JuiceVfx.Bubbles(hit, 6, 1f, 0.9f);
        }
        JuiceCamera.Shake(0.3f);
        JuiceTime.Hitstop(0.04f);
    }

    // The bolt is ours now: same shot, flying back out in bright cyan
    void HandleShieldReflected(ShieldModule s, Projectile shot, Vector2 point) {
        if (!Enabled || s == null || shot == null) return;
        foreach (var sr in shot.GetComponentsInChildren<SpriteRenderer>()) {
            bool halo = sr.gameObject.name == "JuiceBoltHalo";
            sr.color = halo ? JuiceVfx.Hdr(ReflectCyan, 2.2f) * new Color(1f, 1f, 1f, 0.85f)
                            : JuiceVfx.Hdr(Color.Lerp(ReflectCyan, Color.white, 0.35f), boltGlow * 1.4f);
        }
        if (trails.TryGetValue(shot, out var trail) && trail != null) {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.Lerp(ReflectCyan, Color.white, 0.5f), 0f), new GradientColorKey(ReflectCyan, 0.4f), new GradientColorKey(ReflectCyan, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = g;
            trail.widthMultiplier = enemyTrailWidth * 1.3f;
            trail.Clear(); // no pink trace left pointing the old way
        }

        Vector2 dir = shot.Velocity.normalized;
        ShieldFx(s)?.Ripple(point, 1f);
        JuiceVfx.Impact(point, dir, ReflectCyan, 0.9f);
        JuiceVfx.Ring(point, 0.3f, 3.5f, JuiceVfx.Hdr(ReflectCyan, 4f), 0.3f, 0.25f);
        JuiceVfx.Burst(point, dir, 30f, 10, 60f, Color.Lerp(ReflectCyan, Color.white, 0.5f), 0.4f, 0.4f);
        JuiceAudio.Play(Sfx.ShieldReflect, point);
        JuiceCamera.Shake(0.3f);
        JuiceTime.Hitstop(0.04f);
        JuiceRumble.Operator(ConsoleOf(s), 0.3f, 0.7f, 0.12f);
    }

    // The big one: a hydro-blast that pops a latched enemy off the hull
    void HandleShieldScraped(ShieldModule s, HullAttacher a, Vector2 point) {
        if (!Enabled || s == null) return;
        Vector2 outward = Outward(s, point);
        ShieldFx(s)?.Flash(1.4f, 1f);

        JuiceVfx.Flash(point, 6f, JuiceVfx.Hdr(Color.white, 6f), 0.18f);
        JuiceVfx.Flash(point, 11f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 2.6f), 0.45f);
        JuiceVfx.Ring(point, 0.3f, 6f, JuiceVfx.Hdr(Color.white, 5f), 0.3f, 0.32f);
        JuiceVfx.GlowRing(point, 0.4f, 6f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 3f), 0.65f);
        // Color burst: turquoise -> white -> jelly
        JuiceVfx.Burst(point, outward, 150f, 18, 48f, JuiceVfx.Turquoise, 0.5f, 0.6f);
        JuiceVfx.Burst(point, outward, 110f, 11, 58f, Color.white, 0.4f, 0.4f);
        JuiceVfx.Burst(point, outward, 170f, 11, 40f, JuiceVfx.Jelly, 0.45f, 0.55f);
        JuiceVfx.Motes(point, 10, JuiceVfx.Turquoise, 3f);
        JuiceVfx.Bubbles(point, 24, 2.2f, 1.1f);
        JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, point, outward, 70f, 12, 14f, new Color(0.75f, 0.95f, 1f), 0.8f, 1.4f);

        JuiceAudio.Play(Sfx.ShieldScrape, point);
        JuiceTime.Hitstop(0.05f);
        JuiceCamera.Shake(0.45f);
        JuiceCamera.Kick(outward, 0.6f);
        JuiceCamera.ZoomPunch(-0.05f);
        JuiceRumble.Operator(ConsoleOf(s), 0.45f, 0.6f, 0.2f);
    }

    // =================================================================================================
    // Per-frame: warp-in/punch scale, charge orbs, bolt bubbles, attached-enemy sparks
    // =================================================================================================

    void LateUpdate() {
        float dt = Time.deltaTime;

        // Scale animations restore the cached scale exactly when they end
        finished.Clear();
        foreach (var kv in scaleAnims) {
            var a = kv.Value;
            if (a.t == null) { finished.Add(kv.Key); continue; }
            if (a.t.TryGetComponent(out HullAttacher att) && att.IsAttached) { a.t.localScale = a.baseScale; finished.Add(kv.Key); continue; }
            a.time += dt;
            if (a.warp) {
                // 0.2 -> 1 with an elastic overshoot over 0.35 s
                float s = 1f - 0.8f * Mathf.Exp(-9f * a.time) * Mathf.Cos(16f * a.time);
                if (a.time >= 0.35f) { a.t.localScale = a.baseScale; finished.Add(kv.Key); continue; }
                a.t.localScale = a.baseScale * s;
            } else {
                // Squash punch, <= 12 %, 0.12 s
                if (a.time >= 0.12f) { a.t.localScale = a.baseScale; finished.Add(kv.Key); continue; }
                float k = 0.12f * Mathf.Exp(-22f * a.time) * Mathf.Cos(40f * a.time);
                a.t.localScale = Vector3.Scale(a.baseScale, new Vector3(1f + k, 1f - k * 0.6f, 1f));
            }
        }
        foreach (var t in finished) scaleAnims.Remove(t);

        foreach (var orb in orbs) if (orb.Visible) UpdateOrb(orb, dt);

        if (dt <= 0f) return;

        // A few tiny bubbles shed along live bolts
        bubbleTick -= dt;
        if (bubbleTick <= 0f) {
            bubbleTick = 0.05f;
            stale.Clear();
            foreach (var kv in trails) {
                if (kv.Key == null || kv.Value == null) { stale.Add(kv.Key); continue; }
                if (Random.value < 0.1f) JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, kv.Key.transform.position, Vector2.up, 120f, 1, 1.5f, new Color(0.75f, 0.95f, 1f), Random.Range(0.18f, 0.35f), Random.Range(0.5f, 0.9f));
            }
            foreach (var p in stale) trails.Remove(p);
        }

        // Latched enemies grind on the hull: a spark tick every 0.5 s
        attachTick -= dt;
        if (attachTick <= 0f && LevelGate.IsPlaying) {
            attachTick = 0.5f;
            var attached = HullAttacher.Attached;
            for (int i = 0; i < attached.Count; i++) {
                var a = attached[i];
                if (a == null || a.AttachedShip == null) continue;
                Vector2 pos = a.transform.position;
                Vector2 outward = (pos - a.AttachedShip.position).normalized;
                Vector2 tangent = new Vector2(-outward.y, outward.x) * (Random.value < 0.5f ? 1f : -1f);
                Vector2 contact = pos - outward * a.BodyRadius;
                JuiceVfx.Burst(contact, tangent + outward * 0.4f, 60f, 4, 18f, JuiceVfx.Amber, 0.28f, 0.25f);
                JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, contact, outward, 80f, 1, 3f, new Color(0.75f, 0.95f, 1f), 0.4f, 1f);
            }
        }
    }

    // =================================================================================================
    // Helpers
    // =================================================================================================

    void CacheEnemyColor(GameObject enemy) {
        if (enemy == null) return;
        if (enemyColors.ContainsKey(enemy)) return;
        var sr = enemy.GetComponentInChildren<SpriteRenderer>();
        if (sr != null && !IsFlashColor(sr.color)) enemyColors[enemy] = sr.color;
    }

    // DamageFlash tints sprites white (or light blue) for 0.1 s; never cache that as the enemy's color
    static bool IsFlashColor(Color c) {
        Color.RGBToHSV(c, out _, out float s, out float v);
        return s < 0.12f && v > 0.9f || c == new Color(0.4f, 0.8f, 1f);
    }

    Color SpriteColor(GameObject enemy) {
        CacheEnemyColor(enemy);
        return enemyColors.TryGetValue(enemy, out var c) ? c : JuiceVfx.Violet;
    }

    // The enemy's color, saturated and at full value, as a glow tint
    Color GlowColor(GameObject enemy) {
        Color.RGBToHSV(SpriteColor(enemy), out float h, out float s, out _);
        return Color.HSVToRGB(h, Mathf.Max(s, 0.55f), 1f);
    }

    // Half the size of the enemy's own sprite (the first one, like its color), so the effects fit any art and not just circles
    static Vector2 SpriteExtents(GameObject enemy) {
        var sr = enemy.GetComponentInChildren<SpriteRenderer>();
        return sr != null && sr.sprite != null ? sr.bounds.extents : Vector2.one * Radius(enemy);
    }

    static float Radius(GameObject go) {
        var col = go.GetComponent<Collider2D>();
        if (col != null) return Mathf.Max(col.bounds.extents.x, col.bounds.extents.y);
        var sr = go.GetComponentInChildren<SpriteRenderer>();
        return sr != null ? Mathf.Max(sr.bounds.extents.x, sr.bounds.extents.y) : 0.6f;
    }

    static float HullRadius(GameObject ship) {
        if (ship.TryGetComponent(out CircleCollider2D hull)) {
            Vector3 s = ship.transform.lossyScale;
            return hull.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
        }
        return Radius(ship);
    }
}

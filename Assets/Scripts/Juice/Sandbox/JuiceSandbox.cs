using System;
using System.Collections;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

// JuiceTestScene only: debug keys + a clickable legend for the juice + shield sandbox, and an automatic restart
// when the level ends. Keys avoid every player binding (letters/arrows are taken by KeyboardP1-P4) and Unity's
// editor shortcuts (Ctrl+digit switches editor windows):
//   F1 legend · F2 damage ship 10 · F3 kill all enemies · F4 win · F5 fail · F6 reload · [ / ] spin the shield
// Phase 2 effect keys, plain top-row digits (unbound in PlayerControls):
//   1 next SFX (Shift+1 previous) · 2 shake 0.3 · 3 shake 1.0 · 4 kick · 5 zoom punch · 6 hitstop 0.08
//   7 slow-mo 0.3 for 1 s · 8 layered underwater explosion · 9 rumble all · 0 red pulse
// Every item in the legend is also a button, plus buttons for Impact / Bubbles / Plankton / Alert / Ship dust
// and a grid that plays any sound.
// Phase 3 toggles (hands-free combat testing): F7 auto-fire (every turret aims at the nearest enemy and fires)
//   · F8 god mode (ship HP refills) · F9 thrust demo (the ship cruises in a slow loop) · F10 ship HP to 25 % (low-HP state)
// Upgrades (buttons only): Hydro-Boost · Shield pulse · Test reflect (a shot at the shield, pulsed back at a dummy enemy).
// Phase 4: F11 = choreographed ~30 s showcase (overlay hidden): crew → boost + combat → shield reflect + scrape → wall bounces → win.
//   Shift+F11 also records it in real time (async GPU readback, JPEG encoded off the main thread, so the game keeps
//   its frame rate) into Temp/JuiceShowcase/ + a timestamped frames.ffconcat for ffmpeg:
//     ffmpeg -f concat -safe 0 -i Temp/JuiceShowcase/frames.ffconcat -vf fps=30 -c:v libx264 -pix_fmt yuv420p demo_showcase.mp4
//   The recording has no audio: use Win+Alt+R on plain F11 for that.
public class JuiceSandbox : MonoBehaviour {
    public const string SceneName = "JuiceTestScene";

    [SerializeField] float shipDamage = 10f;
    [SerializeField] float restartDelay = 2.5f; // realtime, after win/lose
    [SerializeField] bool showLegend = true;

    // One table drives both the keyboard and the legend buttons, so they can never drift apart
    struct Command {
        public Key key;
        public string label;
        public Action run;
        public Command(Key key, string label, Action run) { this.key = key; this.label = label; this.run = run; }
    }

    Command[] levelCommands, effectCommands, extraCommands, combatCommands, upgradeCommands;
    bool autoFire, godMode, thrustDemo;
    Vector2 thrustHome;
    ShieldModule shield;
    bool drivingShield;
    float guiShieldInput;
    float spinAngle; // world degrees, while [ / ] spins the shield
    const float SpinSpeed = 220f;
    int sfxIndex = -1;
    float loopPreviewUntil;
    bool showSfxGrid;
    string lastEffect = "";
    GUIStyle buttonStyle, labelStyle;

#if UNITY_EDITOR
    // Like DevBootstrap: pressing Play in this scene gives you a keyboard player without the join screen
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap() {
        if (SceneManager.GetActiveScene().name != SceneName) return;
        if (Keyboard.current != null && !PlayerRoster.UsesScheme("KeyboardP1")) PlayerRoster.Add("KeyboardP1", Keyboard.current);
    }
#endif

    void Awake() {
        levelCommands = new[] {
            new Command(Key.F2, "F2 Hit ship", DamageShip),
            new Command(Key.F3, "F3 Kill enemies", KillAllEnemies),
            new Command(Key.F4, "F4 Win", () => { if (LevelManager.Instance != null) LevelManager.Instance.Complete(); }),
            new Command(Key.F5, "F5 Fail", () => { if (LevelManager.Instance != null) LevelManager.Instance.Fail(); }),
            new Command(Key.F6, "F6 Reload", Reload),
        };
        effectCommands = new[] {
            new Command(Key.Digit2, "2 Shake 0.3", () => Effect("Shake 0.3", () => JuiceCamera.Shake(0.3f))),
            new Command(Key.Digit3, "3 Shake 1.0", () => Effect("Shake 1.0", () => JuiceCamera.Shake(1f))),
            new Command(Key.Digit4, "4 Kick", () => Effect("Kick", () => JuiceCamera.Kick(Random.insideUnitCircle.normalized, 1.5f))),
            new Command(Key.Digit5, "5 Zoom punch", () => Effect("Zoom punch", () => JuiceCamera.ZoomPunch(-0.08f))),
            new Command(Key.Digit6, "6 Hitstop", () => Effect("Hitstop 0.08 s", () => JuiceTime.Hitstop(0.08f))),
            new Command(Key.Digit7, "7 Slow-mo", () => Effect("Slow-mo 0.3 for 1 s", () => JuiceTime.SlowMo(0.3f, 1f))),
            new Command(Key.Digit8, "8 Explosion", () => Effect("Explosion", Explosion)),
            new Command(Key.Digit9, "9 Rumble", () => Effect("Rumble all (gamepads)", () => JuiceRumble.All(0.6f, 0.8f, 0.5f))),
            new Command(Key.Digit0, "0 Red pulse", () => Effect("Red pulse", () => JuiceCamera.Vignette(0.45f, new Color(1f, 0.1f, 0.1f)))),
        };
        combatCommands = new[] {
            new Command(Key.F7, "F7 Auto-fire", () => { autoFire = !autoFire; if (!autoFire) ReleaseTurrets(); lastEffect = "Auto-fire " + (autoFire ? "ON" : "off"); }),
            new Command(Key.F8, "F8 God mode", () => { godMode = !godMode; lastEffect = "God mode " + (godMode ? "ON" : "off"); }),
            new Command(Key.F9, "F9 Thrust demo", ToggleThrustDemo),
            new Command(Key.F10, "F10 HP 25%", LowHealth),
        };
        // Buttons only (no key)
        upgradeCommands = new[] {
            new Command(Key.None, "Hydro-Boost", HydroBoost),
            new Command(Key.None, "Shield pulse", ShieldPulse),
            new Command(Key.None, "Test reflect", TestReflect),
        };
        // Buttons only (no key): the remaining VFX primitives
        extraCommands = new[] {
            new Command(Key.None, "Impact", () => Effect("Impact", Impact)),
            new Command(Key.None, "Bubbles", () => Effect("Bubbles", () => JuiceVfx.Bubbles(NearShip(13f), 16, 2f, 1.1f))),
            new Command(Key.None, "Plankton", () => Effect("Plankton motes", () => JuiceVfx.Motes(NearShip(13f), 16, JuiceVfx.Turquoise, 3f))),
            new Command(Key.None, "Alert !", () => Effect("Alert", () => { var ship = LevelManager.Instance != null ? LevelManager.Instance.Ship : null; if (ship != null) JuiceVfx.Alert(ship.transform); JuiceAudio.Play(Sfx.Aggro); })),
            new Command(Key.None, "Ship dust", () => Effect("Ship dust", ShipDust)),
        };
    }

    void OnEnable() {
        LevelManager.AnyStateChanged += HandleLevelEnded;
    }

    void OnDisable() {
        LevelManager.AnyStateChanged -= HandleLevelEnded;
    }

    void Start() {
        shield = FindAnyObjectByType<ShieldModule>();
        spawner = FindAnyObjectByType<EnemySpawner>();
    }

    // --- Hydro-Boost / Hydro-Pulse (public: also callable from tooling) ---

    static readonly FieldInfo LauncherPrefabField = typeof(ProjectileLauncher).GetField("projectilePrefab", BindingFlags.Instance | BindingFlags.NonPublic);
    Coroutine reflectTest;

    public void HydroBoost() {
        var ship = LevelManager.Instance != null ? LevelManager.Instance.Ship : null;
        if (ship == null || !ship.TryGetComponent(out MovementModule movement)) return;
        lastEffect = movement.TryBoost() ? "Hydro-Boost" : $"Hydro-Boost recharging ({movement.BoostCooldown01 * 100f:0} %) or off";
    }

    public void ShieldPulse() {
        if (shield == null) return;
        lastEffect = shield.TryPulse() ? $"Shield pulse: {shield.PulseHits.Count} blasted" : $"Shield pulse recharging ({shield.PulseCooldown01 * 100f:0} %) or off";
    }

    public void TestReflect() {
        if (reflectTest != null || shield == null || shield.Ship == null || !LevelGate.IsPlaying) return;
        reflectTest = StartCoroutine(ReflectTest());
    }

    // An enemy waits in front of the arc and "fires" at it; the shield pulses just before the shot lands
    IEnumerator ReflectTest() {
        lastEffect = "Test reflect";
        yield return null; // so reflectTest is set before anything below can clear it
        Projectile prefab = EnemyShotPrefab();
        Vector2 dir = shield.CenterDirection;
        GameObject dummy = FindEnemyPrefab("Basic") ?? FindEnemyPrefab("Shooter");
        if (prefab == null || dummy == null) {
            lastEffect = "Test reflect: no enemy shot found in the spawner's list";
            reflectTest = null;
            yield break;
        }
        Vector2 shipPos = shield.Ship.position;
        dummy = Instantiate(dummy, shipPos + dir * (shield.OuterRadius + 11f), Quaternion.identity);
        JuiceCoordinator.WarpIn(dummy);
        if (dummy.TryGetComponent(out EnemyMover mover)) mover.PauseSteering(4f); // holds still for the demo
        yield return new WaitForSeconds(0.5f);
        if (shield == null || dummy == null) { reflectTest = null; yield break; }

        Vector2 from = dummy.transform.position;
        var shot = Instantiate(prefab, from, Quaternion.identity);
        shot.Launch(shield.Ship.position - from, dummy);
        while (shot != null && shield != null) {
            float gap = Vector2.Distance(shot.transform.position, shield.Ship.position) - shield.OuterRadius;
            if (gap < shot.Velocity.magnitude * 0.08f) {
                shield.TryPulse(true);
                break;
            }
            yield return null;
        }
        reflectTest = null;
    }

    Projectile EnemyShotPrefab() {
        if (spawner == null || SpawnerEntriesField == null || LauncherPrefabField == null) return null;
        if (SpawnerEntriesField.GetValue(spawner) is not EnemySpawner.Entry[] entries) return null;
        foreach (var e in entries) {
            var launcher = e != null && e.prefab != null ? e.prefab.GetComponentInChildren<ProjectileLauncher>(true) : null;
            if (launcher != null && LauncherPrefabField.GetValue(launcher) is Projectile p && p != null) return p;
        }
        return null;
    }

    void Update() {
        var kb = Keyboard.current;
        if (kb != null && kb.f11Key.wasPressedThisFrame && showcase == null) StartShowcase(kb.shiftKey.isPressed);
        if (showcase != null) {
            DriveCombat();
            DriveShowcaseShield();
            DriveShowcaseFlight();
            var jc = JuiceCamera.Main;
            if (jc != null && zoomTarget != null) jc.BaseSize = Mathf.Lerp(jc.BaseSize, zoomTarget.Value, 1f - Mathf.Exp(-3.5f * Time.unscaledDeltaTime));
            return; // hands off: the showcase owns every toggle until it ends
        }
        if (kb != null) {
            if (kb.f1Key.wasPressedThisFrame) showLegend = !showLegend;
            foreach (var c in levelCommands) if (kb[c.key].wasPressedThisFrame) c.run();
            foreach (var c in effectCommands) if (kb[c.key].wasPressedThisFrame) c.run();
            foreach (var c in combatCommands) if (kb[c.key].wasPressedThisFrame) c.run();
            if (kb.digit1Key.wasPressedThisFrame) StepSfx(kb.shiftKey.isPressed ? -1 : 1);
        }

        DriveShield(kb);
        DriveCombat();
        if (loopPreviewUntil > Time.unscaledTime) JuiceAudio.Loop((Sfx)sfxIndex, this);
    }

    void Effect(string label, Action run) {
        run();
        lastEffect = label;
    }

    void StepSfx(int step) {
        int n = JuiceAudio.Count;
        PlaySfx(sfxIndex < 0 && step < 0 ? n - 1 : (sfxIndex + step + n) % n);
    }

    void PlaySfx(int index) {
        sfxIndex = index;
        var sfx = (Sfx)sfxIndex;
        if (JuiceAudio.IsLoop(sfx)) {
            loopPreviewUntil = Time.unscaledTime + 1.5f;
        } else {
            var ship = LevelManager.Instance != null ? LevelManager.Instance.Ship : null;
            JuiceAudio.Play(sfx, ship != null ? ship.position : Vector2.zero);
        }
        lastEffect = $"SFX {sfxIndex + 1}/{JuiceAudio.Count}: {sfx}{(JuiceAudio.IsLoop(sfx) ? " (loop)" : "")}";
    }

    Vector2 ShipPos => LevelManager.Instance != null && LevelManager.Instance.Ship != null ? LevelManager.Instance.Ship.position : Vector2.zero;
    Vector2 NearShip(float distance) => ShipPos + Random.insideUnitCircle.normalized * distance;

    // The full layered underwater explosion just outside the hull, with the matching sound and feel
    void Explosion() {
        Vector2 dir = Random.insideUnitCircle.normalized;
        Vector2 p = ShipPos + dir * 14f;
        JuiceVfx.Explosion(p, Random.value < 0.5f ? JuiceVfx.Turquoise : JuiceVfx.Jelly, 1f, new Color(0.55f, 0.25f, 0.6f));
        JuiceAudio.Play(Sfx.EnemyDie, p);
        JuiceCamera.Shake(0.3f);
        JuiceCamera.Kick(-dir, 1f);
        JuiceTime.Hitstop(0.04f);
        JuiceRumble.All(0.2f, 0.3f, 0.12f);
    }

    void Impact() {
        Vector2 dir = Random.insideUnitCircle.normalized;
        Vector2 p = ShipPos + dir * 11f;
        JuiceVfx.Impact(p, dir, JuiceVfx.Aqua);
        JuiceAudio.Play(Sfx.Hit, p);
        JuiceCamera.Shake(0.08f);
    }

    void ShipDust() {
        JuiceVfx.ShipBurst(ShipPos + Vector2.down * 6f, Vector2.up, 120f, 14, 6f, new Color(0.7f, 0.85f, 0.9f, 0.7f), 0.6f, 0.6f);
        JuiceAudio.Play(Sfx.Land, ShipPos);
    }

    // Only writes the shield input while a bracket key (or legend button) is held, and zeroes it once on release,
    // so a crew member at the Shield Console keeps control otherwise
    void DriveShield(Keyboard kb) {
        float x = guiShieldInput;
        guiShieldInput = 0f;
        if (shield == null) return;
        if (kb != null) x += (kb.rightBracketKey.isPressed ? 1f : 0f) - (kb.leftBracketKey.isPressed ? 1f : 0f);
        x = Mathf.Clamp(x, -1f, 1f);
        if (x != 0f && shield.Ship != null) {
            if (!drivingShield) spinAngle = shield.Ship.rotation + shield.Angle;
            spinAngle -= x * SpinSpeed * Time.deltaTime; // ] = clockwise
            AimShield(spinAngle);
            drivingShield = true;
        } else if (drivingShield) {
            shield.SetMoveInput(Vector2.zero);
            drivingShield = false;
        }
    }

    // --- Phase 3 combat toggles ---

    void DriveCombat() {
        var level = LevelManager.Instance;
        var ship = level != null ? level.Ship : null;
        if (ship == null) return;

        if (godMode && ship.TryGetComponent(out Damageable hp) && !hp.IsDead) hp.Heal(hp.MaxHealth);

        if (autoFire) {
            foreach (var weapon in FindObjectsByType<WeaponFire>()) {
                Transform target = NearestEnemy(weapon.transform.position);
                if (target != null) weapon.SetMoveInput(((Vector2)(target.position - weapon.transform.position)).normalized);
                weapon.SetInteractInput(target != null);
            }
        }

        if (thrustDemo && ship.TryGetComponent(out MovementModule movement)) {
            // A slow loop that keeps pulling back toward where the demo started (so it doesn't hit the arena walls)
            float a = Time.time * 0.6f;
            Vector2 loop = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 home = Vector2.ClampMagnitude((thrustHome - ship.position) * 0.04f, 1f);
            movement.SetMoveInput(Vector2.ClampMagnitude(loop + home, 1f));
        }
    }

    static Transform NearestEnemy(Vector2 from) {
        Transform best = null;
        float bestDist = 45f * 45f; // about the visible range
        foreach (var d in FindObjectsByType<Damageable>()) {
            if (d.gameObject.layer != 13 || d.IsDead) continue;
            float dist = ((Vector2)d.transform.position - from).sqrMagnitude;
            if (dist < bestDist) { bestDist = dist; best = d.transform; }
        }
        return best;
    }

    static void ReleaseTurrets() {
        foreach (var weapon in FindObjectsByType<WeaponFire>()) {
            weapon.SetInteractInput(false);
            weapon.SetMoveInput(Vector2.zero);
        }
    }

    void ToggleThrustDemo() {
        thrustDemo = !thrustDemo;
        var ship = LevelManager.Instance != null ? LevelManager.Instance.Ship : null;
        if (ship != null) {
            thrustHome = ship.position;
            if (!thrustDemo && ship.TryGetComponent(out MovementModule movement)) movement.SetMoveInput(Vector2.zero);
        }
        lastEffect = "Thrust demo " + (thrustDemo ? "ON" : "off");
    }

    void LowHealth() {
        godMode = false;
        var level = LevelManager.Instance;
        if (level == null || level.Ship == null || !level.Ship.TryGetComponent(out Damageable hp)) return;
        float target = hp.MaxHealth * 0.25f;
        if (hp.Health < target) hp.Heal(target - hp.Health);
        else if (hp.Health > target) hp.DealDamage(new DamageInfo(hp.Health - target, DamageType.Generic, level.Ship.position + Vector2.up * 15f, gameObject));
        lastEffect = "Ship HP 25 % (god mode off)";
    }

    void DamageShip() {
        var level = LevelManager.Instance;
        if (level == null || level.Ship == null) return;
        if (level.Ship.TryGetComponent(out Damageable hp)) {
            Vector2 from = level.Ship.position + Random.insideUnitCircle.normalized * 15f;
            hp.DealDamage(new DamageInfo(shipDamage, DamageType.Generic, from, gameObject));
        }
    }

    static void KillAllEnemies() {
        foreach (var d in FindObjectsByType<Damageable>()) {
            if (d.gameObject.layer == 13) d.Kill();
        }
    }

    void HandleLevelEnded(LevelManager.LevelState result) {
        if (showcase != null) return; // the showcase restarts the scene itself, after its own (frame-timed) outro
        StartCoroutine(RestartAfterDelay());
    }

    IEnumerator RestartAfterDelay() {
        yield return new WaitForSecondsRealtime(restartDelay);
        Reload();
    }

    static void Reload() => JuiceFade.Out(ReloadNow);

    static void ReloadNow() {
        Time.timeScale = 1f;
        Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        // The sandbox isn't in Build Settings (merge safety), so load it by path in the editor
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
#endif
    }

    // =================================================================================================
    // F11 showcase: a choreographed ~30 s tour of every juice feature. Sandbox-only puppeting of the crew uses
    // reflection on PlayerMovement/PlayerInteract privates, so no shared script needs a "demo mode".
    // Timing runs on Time.unscaledTime (real time), unaffected by slow-mo and hitstop.
    // =================================================================================================

    public const string ShowcaseFrameFolder = "Temp/JuiceShowcase"; // relative to the project root (gitignored)
    public static bool ShowcaseRunning { get; private set; }
    public static int ShowcaseFramesWritten { get; private set; }

    Coroutine showcase;
    bool recording;
    string frameDir;
    int frameIndex, pendingReadbacks, pendingEncodes;
    double recordStart;
    readonly List<double> frameTimes = new();
    RenderTexture grabRT, outRT;
    [SerializeField] Vector2Int recordSize = new(1280, 720);
    float? zoomTarget;   // camera base size the showcase eases toward
    float zoomRestore;
    PlayerMovement puppet;
    PlayerInteract puppetInteract;
    float puppetMoveX;
    Vector2? flyTo;      // where the showcase steers the ship; null = hands off
    float? shieldAimWorld; // degrees, world space; null = leave the shield alone
    EnemySpawner spawner;

    static readonly FieldInfo MoveInputField = typeof(PlayerMovement).GetField("moveInput", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly MethodInfo JumpMethod = typeof(PlayerMovement).GetMethod("Jump", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo CurrentModuleField = typeof(PlayerInteract).GetField("currentModule", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo SpawnerEntriesField = typeof(EnemySpawner).GetField("entries", BindingFlags.Instance | BindingFlags.NonPublic);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetShowcaseStatics() {
        ShowcaseRunning = false;
        ShowcaseFramesWritten = 0;
    }

    // Also callable from tooling (e.g. Unity MCP) to record without a key press
    public void StartShowcase(bool record) {
        if (showcase != null || LevelManager.Instance == null || !LevelGate.IsPlaying) return;
        showcase = StartCoroutine(Showcase(record));
    }

    static IEnumerator Wait(float seconds) {
        float end = Time.unscaledTime + seconds;
        while (Time.unscaledTime < end) yield return null;
    }

    IEnumerator Showcase(bool record) {
        ShowcaseRunning = true;
        showLegend = false;
        autoFire = godMode = thrustDemo = false;
        lastEffect = "Showcase";
        var level = LevelManager.Instance;
        var ship = level.Ship;
        shield = FindAnyObjectByType<ShieldModule>();
        spawner = FindAnyObjectByType<EnemySpawner>();
        if (spawner != null) spawner.enabled = false;
        // Clean slate: remove current enemies silently, full HP
        foreach (var d in FindObjectsByType<Damageable>()) if (d.gameObject.layer == 13) Destroy(d.gameObject);
        if (ship.TryGetComponent(out Damageable hp)) hp.Heal(hp.MaxHealth);
        puppetInteract = FindAnyObjectByType<PlayerInteract>();
        puppet = puppetInteract != null ? puppetInteract.GetComponent<PlayerMovement>() : null;

        if (JuiceCamera.Main != null) {
            zoomRestore = JuiceCamera.Main.BaseSize;
            zoomTarget = zoomRestore * 0.42f; // close on the crew deck
        }
        if (record) BeginRecording();
        yield return Wait(0.5f);

        // ---- 1. Crew & clarity (≈ 4 s): run + hop, jump (dust), console glow + prompt, grab (tether, player-colored turret, aim sight)
        if (puppet != null) {
            var target = NearestSameDeckConsole(); // while standing: it compares deck heights
            puppetMoveX = -1f;
            yield return Wait(0.4f);
            Jump();
            yield return Wait(0.5f);
            float until = Time.unscaledTime + 2.5f;
            bool hopped = false;
            while (target != null && Time.unscaledTime < until && puppetInteract.Focus != target) {
                float dx = ShipLocal(target.transform).x - ShipLocal(puppet.transform).x;
                puppetMoveX = Mathf.Sign(dx);
                if (!hopped && Mathf.Abs(dx) < 5f) { hopped = true; Jump(); }
                yield return null;
            }
            puppetMoveX = 0f;
            yield return Wait(0.6f);
            if (target != null) Grab(target);
            if (target != null && target.Module is WeaponFire turret) {
                // Swing the barrel so the aim sight reads (the crew member's own input is idle and writes zero every frame)
                Quaternion rest = turret.transform.localRotation;
                for (float t = 0f; t < 1.3f; t += Time.unscaledDeltaTime) {
                    turret.transform.localRotation = rest * Quaternion.Euler(0f, 0f, 28f * Mathf.Sin(t * 4.5f));
                    yield return null;
                }
                turret.transform.localRotation = rest;
            }
            puppetInteract.ReleaseCurrentModule(); // an operator's idle input would hold this turret's fire
            puppetMoveX = -1f; // step away so the prompt clears
        }

        // ---- 2. Flight, boost & combat (≈ 6 s): S-curve to a spot in front of the nearest pillar, boosts, turrets, kills, pings
        ship.TryGetComponent(out MovementModule move);
        Transform pillar = NearestPillar(ship.position);
        Vector2 start = ship.position;
        Vector2 toPillar = pillar != null ? (Vector2)pillar.position - start : new Vector2(50f, 0f);
        Vector2 stop = start + toPillar - toPillar.normalized * 27f;
        float heading = AngleTo(Vector2.zero, toPillar);
        zoomTarget = zoomRestore * 0.8f;
        flyTo = start + (Vector2)(Quaternion.Euler(0f, 0f, 65f) * toPillar.normalized * 26f);
        yield return Wait(0.6f);
        puppetMoveX = 0f;
        if (move != null) move.TryBoost();
        yield return Wait(0.8f);
        for (int i = 0; i < 3; i++) Spawn(i == 1 ? "Rammer" : "Basic", "Basic", ship, heading - 70f + i * 85f, 7.5f);
        flyTo = stop;
        yield return Wait(0.7f); // pings point them out before the turrets open up
        autoFire = true;
        yield return Wait(1.0f);
        Spawn("Basic", "Rammer", ship, heading + 60f, 7.5f);
        Spawn("Rammer", "Basic", ship, heading - 50f, 7.5f);
        yield return Wait(0.5f);
        if (move != null) move.TryBoost();
        yield return Wait(1.9f);
        KillAllEnemies();
        autoFire = false;
        ReleaseTurrets();

        // ---- 3. Shield (≈ 7 s): shooter charges pink, Hydro-Pulse sends the bolt back cyan; a latcher gets scraped off
        float shooterAngle = AngleTo(ship.position, pillar != null ? (Vector2)pillar.position : stop) - 110f;
        zoomTarget = zoomRestore * 0.75f;
        shieldAimWorld = shooterAngle;
        yield return Wait(0.5f);
        var shooter = Spawn("Shooter", null, ship, shooterAngle, 7.5f);
        if (shooter != null) {
            if (shooter.TryGetComponent(out EnemyMover mover)) mover.PauseSteering(6f); // holds its range, just outside the pulse
            if (shooter.TryGetComponent(out Damageable shooterHp)) SetHealth(shooterHp, 1f);  // so its own bolt finishes it
        }
        Projectile bolt = null;
        float boltUntil = Time.unscaledTime + 3.5f;
        while (Time.unscaledTime < boltUntil) {
            if (shooter != null) shieldAimWorld = AngleTo(ship.position, shooter.transform.position);
            if (bolt == null) foreach (var shot in FindObjectsByType<Projectile>()) if (shot.gameObject.layer == 14 && !shot.IsSpent) bolt = shot;
            if (bolt != null && shield != null &&
                Vector2.Distance(bolt.transform.position, ship.position) - shield.OuterRadius < bolt.Velocity.magnitude * 0.08f) {
                shield.TryPulse(true);
                break;
            }
            yield return null;
        }
        yield return Wait(0.9f); // the bolt flies home
        if (shooter != null && shooter.TryGetComponent(out Damageable left)) left.Kill();

        shieldAimWorld ??= shooterAngle; // hold the arc while the latcher sticks on the far side
        var latcher = Spawn("Latcher", null, ship, shieldAimWorld.Value + 130f, 2.5f);
        HullAttacher attacher = latcher != null ? latcher.GetComponent<HullAttacher>() : null;
        float latchUntil = Time.unscaledTime + 2.5f;
        while (attacher != null && !attacher.IsAttached && Time.unscaledTime < latchUntil) yield return null;
        yield return Wait(0.9f); // urgent ping + clang
        if (attacher != null && attacher.IsAttached) {
            shieldAimWorld = AngleTo(ship.position, attacher.transform.position) + 40f; // sweep past it: scrape blast
            float sweepUntil = Time.unscaledTime + 1.5f;
            while (attacher != null && attacher.IsAttached && Time.unscaledTime < sweepUntil) yield return null;
        }
        yield return Wait(0.6f);
        KillAllEnemies();

        // ---- 4. Wall cushion vs bare crash (≈ 6 s)
        if (hp != null) hp.Heal(hp.MaxHealth);
        bool cushioned = false, crashed = false;
        Action<ShieldModule, Vector2, Vector2, float> onCushion = (_, _, _, _) => cushioned = true;
        Action<ShipCrashDetector.WallBounce> onCrash = _ => crashed = true;
        ShieldModule.AnyWallBounced += onCushion;
        ShipCrashDetector.AnyWallBounce += onCrash;
        if (pillar != null) {
            zoomTarget = zoomRestore * 0.75f;
            shieldAimWorld = AngleTo(ship.position, pillar.position);
            yield return Wait(0.6f); // the arc swings to face the rock
            flyTo = pillar.position;
            if (move != null) move.TryBoost();
            float bounceUntil = Time.unscaledTime + 2.5f;
            while (!cushioned && Time.unscaledTime < bounceUntil) yield return null;
            flyTo = null;
            if (move != null) move.SetMoveInput(Vector2.zero);
            yield return Wait(0.5f);
            shieldAimWorld = AngleTo(ship.position, pillar.position) + 140f; // arc out of the way: bare hull next
            yield return Wait(0.7f);
            flyTo = pillar.position;
            crashed = false;
            bool weakened = false;
            float crashUntil = Time.unscaledTime + 2.5f;
            while (!crashed && Time.unscaledTime < crashUntil) {
                // Just before contact, so the crash itself drops the bar into critical in one chunk
                if (!weakened && hp != null && HullGap(ship, pillar) < 0.35f) { weakened = true; SetHealth(hp, 42f * hp.MaxHealth / 100f); }
                yield return null;
            }
            flyTo = null;
            if (move != null) move.SetMoveInput(Vector2.zero);
        }
        ShieldModule.AnyWallBounced -= onCushion;
        ShipCrashDetector.AnyWallBounce -= onCrash;
        yield return Wait(2f); // sparks, stagger, HULL CRITICAL
        shieldAimWorld = null;
        if (shield != null) shield.SetMoveInput(Vector2.zero);

        // ---- 5. Finale (≈ 4 s): slow-mo bioluminescent celebration + banner, then restart
        zoomTarget = zoomRestore * 0.7f;
        level.Complete();
        yield return Wait(3.8f);

        yield return FinishRecording();
        ShowcaseRunning = false;
        showcase = null;
        Reload();
    }

    void LateUpdate() {
        if (showcase == null) return;
        // PlayerMovement.Update re-reads its input every frame; writing it here (after Update, before CrewJuice and
        // the next FixedUpdate) puppets the crew member without touching the shared script
        if (puppet != null && MoveInputField != null) MoveInputField.SetValue(puppet, new Vector2(puppetMoveX, 0f));
    }

    void OnDestroy() {
        recording = false;
        ShowcaseRunning = false;
        if (grabRT != null) grabRT.Release();
        if (outRT != null) outRT.Release();
    }

    void BeginRecording() {
        frameDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ShowcaseFrameFolder));
        Directory.CreateDirectory(frameDir);
        foreach (var f in Directory.GetFiles(frameDir)) File.Delete(f);
        frameIndex = 0;
        ShowcaseFramesWritten = 0;
        frameTimes.Clear();
        recordStart = Time.realtimeSinceStartupAsDouble;
        recording = true;
        StartCoroutine(CaptureLoop());
    }

    // Real-time capture: grab the finished frame (incl. the UI Toolkit HUD), downscale on the GPU, read it back
    // asynchronously and JPEG-encode on the thread pool. Frames are dropped (not stalled) if the GPU falls behind.
    IEnumerator CaptureLoop() {
        var eof = new WaitForEndOfFrame();
        while (recording) {
            yield return eof;
            if (!recording) break;
            int w = Screen.width, h = Screen.height;
            if (grabRT == null || grabRT.width != w || grabRT.height != h) {
                if (grabRT != null) grabRT.Release();
                grabRT = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
            }
            if (outRT == null) outRT = new RenderTexture(recordSize.x, recordSize.y, 0, RenderTextureFormat.ARGB32);
            if (pendingReadbacks > 8) continue;

            ScreenCapture.CaptureScreenshotIntoRenderTexture(grabRT);
            if (SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(grabRT, outRT, new Vector2(1f, -1f), new Vector2(0f, 1f));
            else Graphics.Blit(grabRT, outRT);

            int index = frameIndex++;
            frameTimes.Add(Time.realtimeSinceStartupAsDouble - recordStart);
            string path = Path.Combine(frameDir, $"frame_{index:00000}.jpg");
            int fw = outRT.width, fh = outRT.height;
            pendingReadbacks++;
            AsyncGPUReadback.Request(outRT, 0, TextureFormat.RGBA32, req => {
                pendingReadbacks--;
                if (req.hasError) return;
                byte[] pixels = req.GetData<byte>().ToArray();
                Interlocked.Increment(ref pendingEncodes);
                ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        File.WriteAllBytes(path, ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_UNorm, (uint)fw, (uint)fh, 0, 92));
                    } finally {
                        Interlocked.Decrement(ref pendingEncodes);
                    }
                });
            });
            ShowcaseFramesWritten = frameIndex;
        }
    }

    // Stop capturing, wait for the readbacks/encodes in flight, then write the ffmpeg concat list with each frame's
    // real duration (ffmpeg -vf fps=30 turns it into a constant 30 fps video with the original timing)
    IEnumerator FinishRecording() {
        if (!recording) yield break;
        recording = false;
        float timeout = Time.realtimeSinceStartup + 15f;
        while ((pendingReadbacks > 0 || Volatile.Read(ref pendingEncodes) > 0) && Time.realtimeSinceStartup < timeout) yield return null;

        var sb = new System.Text.StringBuilder("ffconcat version 1.0\n");
        string last = null;
        int written = 0;
        for (int i = 0; i < frameTimes.Count; i++) {
            string name = $"frame_{i:00000}.jpg";
            if (!File.Exists(Path.Combine(frameDir, name))) continue;
            double next = i + 1 < frameTimes.Count ? frameTimes[i + 1] : frameTimes[i] + 1.0 / 30.0;
            sb.Append($"file '{name}'\nduration {(next - frameTimes[i]).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)}\n");
            last = name;
            written++;
        }
        if (last != null) sb.Append($"file '{last}'\n"); // concat demuxer quirk: repeat the last file so its duration counts
        File.WriteAllText(Path.Combine(frameDir, "frames.ffconcat"), sb.ToString());
        double seconds = frameTimes.Count > 0 ? frameTimes[^1] : 0.0;
        Debug.Log($"[Juice] Showcase recorded {written} frames over {seconds:0.0} s ({written / System.Math.Max(0.01, seconds):0} fps) to {frameDir}");
    }

    void Jump() {
        if (puppet != null && JumpMethod != null) JumpMethod.Invoke(puppet, null);
    }

    void Grab(SpaceshipController console) {
        if (puppetInteract == null || CurrentModuleField == null || !console.TryOccupy(puppetInteract)) return;
        CurrentModuleField.SetValue(puppetInteract, console);
        puppet.SetUsingModule(true);
    }

    Vector2 ShipLocal(Transform t) {
        var ship = LevelManager.Instance != null ? LevelManager.Instance.Ship : null;
        return ship != null ? (Vector2)ship.transform.InverseTransformPoint(t.position) : (Vector2)t.position;
    }

    // The console on the crew member's deck, preferring one they're facing away from (so they cross the room)
    SpaceshipController NearestSameDeckConsole() {
        SpaceshipController best = null;
        float bestScore = float.MaxValue;
        Vector2 me = ShipLocal(puppet.transform);
        foreach (var c in FindObjectsByType<SpaceshipController>()) {
            Vector2 p = ShipLocal(c.transform);
            float dy = Mathf.Abs(p.y - me.y);
            if (dy > 1.2f || c.IsOccupied) continue;
            float score = Mathf.Abs(p.x - me.x) - (p.x > me.x ? 2f : 0f);
            if (score < bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    static float AngleTo(Vector2 from, Vector2 to) {
        Vector2 d = to - from;
        return Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
    }

    void DriveShowcaseShield() {
        if (shield == null || shieldAimWorld == null || shield.Ship == null) return;
        AimShield(shieldAimWorld.Value);
    }

    // Steer the (unmanned) shield toward a world angle with the same input a crew member would use
    void AimShield(float worldDegrees) {
        if (shield.Mode == ShieldModule.ControlMode.Point) {
            float a = worldDegrees * Mathf.Deg2Rad;
            shield.SetMoveInput(new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
            return;
        }
        float delta = Mathf.DeltaAngle(shield.Angle, worldDegrees - shield.Ship.rotation);
        shield.SetMoveInput(new Vector2(-Mathf.Clamp(delta / 18f, -1f, 1f), 0f)); // right = clockwise
    }

    void DriveShowcaseFlight() {
        var ship = LevelManager.Instance != null ? LevelManager.Instance.Ship : null;
        if (flyTo == null || ship == null || !ship.TryGetComponent(out MovementModule movement)) return;
        movement.SetMoveInput(Vector2.ClampMagnitude((flyTo.Value - ship.position) * 0.2f, 1f));
    }

    static Transform NearestPillar(Vector2 from) {
        Transform best = null;
        foreach (var c in FindObjectsByType<Collider2D>()) {
            if (!c.name.StartsWith("Pillar")) continue;
            if (best == null || ((Vector2)c.transform.position - from).sqrMagnitude < ((Vector2)best.position - from).sqrMagnitude) best = c.transform;
        }
        return best;
    }

    static float HullGap(Rigidbody2D ship, Transform wall) =>
        ship.TryGetComponent(out Collider2D hull) && wall.TryGetComponent(out Collider2D rock) ? hull.Distance(rock).distance : float.MaxValue;

    // Silent (no damage event): the next real hit shows the whole drop as one chunk
    static void SetHealth(Damageable d, float value) => typeof(Damageable).GetProperty(nameof(Damageable.Health)).SetValue(d, value);

    // Spawns a prefab from the scene's EnemySpawner list (by name), with the coordinator's warp-in pop
    GameObject Spawn(string name, string fallback, Rigidbody2D ship, float angleDeg, float fromHull) {
        GameObject prefab = FindEnemyPrefab(name) ?? (fallback != null ? FindEnemyPrefab(fallback) : null);
        if (prefab == null || ship == null) return null;
        float hull = ship.TryGetComponent(out CircleCollider2D c) ? c.radius * Mathf.Abs(ship.transform.lossyScale.x) : 9.65f;
        for (int i = 0; i < 8; i++) {
            float a = (angleDeg + i * 37f) * Mathf.Deg2Rad;
            Vector2 pos = ship.position + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (hull + fromHull);
            if (Physics2D.OverlapCircle(pos, 1.2f, (1 << 0) | (1 << 6) | (1 << 8) | (1 << 13)) != null) continue;
            var go = Instantiate(prefab, pos, Quaternion.identity);
            JuiceCoordinator.WarpIn(go);
            return go;
        }
        return null;
    }

    GameObject FindEnemyPrefab(string name) {
        if (spawner == null || SpawnerEntriesField == null) return null;
        if (SpawnerEntriesField.GetValue(spawner) is not EnemySpawner.Entry[] entries) return null;
        foreach (var e in entries) if (e != null && e.prefab != null && e.prefab.name.Contains(name)) return e.prefab;
        return null;
    }

    // --- Clickable legend ---

    void OnGUI() {
        if (showcase != null) return; // clean frame for the showcase
        buttonStyle ??= new GUIStyle(GUI.skin.button) { fontSize = 11, padding = new RectOffset(6, 6, 2, 2), margin = new RectOffset(2, 2, 2, 2) };
        labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 11, margin = new RectOffset(4, 4, 2, 2) };

        if (!showLegend) {
            if (GUI.Button(new Rect(10, 10, 90, 20), "F1 Juice ▸", buttonStyle)) showLegend = true;
            return;
        }

        const float width = 560f;
        float height = showSfxGrid ? 326f : 204f;
        GUI.Box(new Rect(6, 6, width + 8, height), GUIContent.none);
        GUILayout.BeginArea(new Rect(10, 10, width, height - 4));

        GUILayout.BeginHorizontal();
        GUILayout.Label("JUICE SANDBOX", labelStyle);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("F1 Hide", buttonStyle)) showLegend = false;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        foreach (var c in levelCommands) if (GUILayout.Button(c.label, buttonStyle)) c.run();
        if (GUILayout.RepeatButton("[ Spin", buttonStyle)) guiShieldInput = -1f;
        if (GUILayout.RepeatButton("Spin ]", buttonStyle)) guiShieldInput = 1f;
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        for (int i = 0; i < 5; i++) if (GUILayout.Button(effectCommands[i].label, buttonStyle)) effectCommands[i].run();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        for (int i = 5; i < effectCommands.Length; i++) if (GUILayout.Button(effectCommands[i].label, buttonStyle)) effectCommands[i].run();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        foreach (var c in extraCommands) if (GUILayout.Button(c.label, buttonStyle)) c.run();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        foreach (var c in upgradeCommands) if (GUILayout.Button(c.label, buttonStyle)) c.run();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        string[] state3 = { autoFire ? " ●" : "", godMode ? " ●" : "", thrustDemo ? " ●" : "", "" };
        for (int i = 0; i < combatCommands.Length; i++) if (GUILayout.Button(combatCommands[i].label + state3[i], buttonStyle)) combatCommands[i].run();
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("◂ Shift+1", buttonStyle)) StepSfx(-1);
        string current = !JuiceAudio.Ready ? "rendering..." : sfxIndex >= 0 ? ((Sfx)sfxIndex).ToString() : "-";
        if (GUILayout.Button($"Play SFX: {current}", buttonStyle, GUILayout.MinWidth(150))) {
            if (sfxIndex < 0) StepSfx(1); else PlaySfx(sfxIndex);
        }
        if (GUILayout.Button("1 ▸", buttonStyle)) StepSfx(1);
        if (GUILayout.Button(showSfxGrid ? "All sounds ▴" : "All sounds ▾", buttonStyle)) showSfxGrid = !showSfxGrid;
        GUILayout.EndHorizontal();

        if (showSfxGrid) {
            const int perRow = 6;
            for (int row = 0; row * perRow < JuiceAudio.Count; row++) {
                GUILayout.BeginHorizontal();
                for (int i = row * perRow; i < Mathf.Min(JuiceAudio.Count, (row + 1) * perRow); i++) {
                    if (GUILayout.Button(((Sfx)i).ToString(), buttonStyle, GUILayout.Width(width / perRow - 4))) PlaySfx(i);
                }
                GUILayout.EndHorizontal();
            }
        }

        string state = "";
        var level = LevelManager.Instance;
        if (level != null && level.Ship != null && level.Ship.TryGetComponent(out Damageable hp)) state = $"Ship HP {hp.Health:0}/{hp.MaxHealth:0}";
        if (shield != null) state += $"   Shield {Mathf.Repeat(shield.Angle, 360f):0}°{(shield.IsManned ? " (manned)" : "")}";
        state += $"   timeScale {Time.timeScale:0.00}";
        if (lastEffect.Length > 0) state += "   |  " + lastEffect;
        GUILayout.Label(state, labelStyle);

        GUILayout.EndArea();
    }
}

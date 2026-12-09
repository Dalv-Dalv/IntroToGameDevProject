using System;
using System.Collections;
using UnityEngine;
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

    Command[] levelCommands, effectCommands, extraCommands, combatCommands;
    bool autoFire, godMode, thrustDemo;
    Vector2 thrustHome;
    ShieldModule shield;
    bool drivingShield;
    float guiShieldInput;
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
    }

    void Update() {
        var kb = Keyboard.current;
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
        if (x != 0f) {
            shield.SetMoveInput(new Vector2(x, 0f));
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
        StartCoroutine(RestartAfterDelay());
    }

    IEnumerator RestartAfterDelay() {
        yield return new WaitForSecondsRealtime(restartDelay);
        Reload();
    }

    static void Reload() {
        Time.timeScale = 1f;
        Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        // The sandbox isn't in Build Settings (merge safety), so load it by path in the editor
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        if (scene.buildIndex >= 0) SceneManager.LoadScene(scene.buildIndex);
#endif
    }

    // --- Clickable legend ---

    void OnGUI() {
        buttonStyle ??= new GUIStyle(GUI.skin.button) { fontSize = 11, padding = new RectOffset(6, 6, 2, 2), margin = new RectOffset(2, 2, 2, 2) };
        labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 11, margin = new RectOffset(4, 4, 2, 2) };

        if (!showLegend) {
            if (GUI.Button(new Rect(10, 10, 90, 20), "F1 Juice ▸", buttonStyle)) showLegend = true;
            return;
        }

        const float width = 560f;
        float height = showSfxGrid ? 272f : 178f;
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

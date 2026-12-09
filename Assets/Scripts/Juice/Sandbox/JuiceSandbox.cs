using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// JuiceTestScene only: debug keys for the juice + shield sandbox, and an automatic restart when the level ends.
// Keys avoid every player binding (letters/arrows are taken by KeyboardP1-P4):
//   F1 legend · F2 damage ship 10 · F3 kill all enemies · F4 win · F5 fail · F6 reload
//   [ / ] spin the shield without a crew member
public class JuiceSandbox : MonoBehaviour {
    public const string SceneName = "JuiceTestScene";

    [SerializeField] float shipDamage = 10f;
    [SerializeField] float restartDelay = 2.5f; // realtime, after win/lose
    [SerializeField] bool showLegend = true;

    ShieldModule shield;
    bool drivingShield;

#if UNITY_EDITOR
    // Like DevBootstrap: pressing Play in this scene gives you a keyboard player without the join screen
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap() {
        if (SceneManager.GetActiveScene().name != SceneName) return;
        if (Keyboard.current != null && !PlayerRoster.UsesScheme("KeyboardP1")) PlayerRoster.Add("KeyboardP1", Keyboard.current);
    }
#endif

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
        if (kb == null) return;

        if (kb.f1Key.wasPressedThisFrame) showLegend = !showLegend;
        if (kb.f2Key.wasPressedThisFrame) DamageShip();
        if (kb.f3Key.wasPressedThisFrame) KillAllEnemies();
        if (kb.f4Key.wasPressedThisFrame && LevelManager.Instance != null) LevelManager.Instance.Complete();
        if (kb.f5Key.wasPressedThisFrame && LevelManager.Instance != null) LevelManager.Instance.Fail();
        if (kb.f6Key.wasPressedThisFrame) Reload();

        DriveShield(kb);
    }

    // Only writes the shield input while a bracket key is held (and zeroes it once on release),
    // so a crew member at the Shield Console keeps control otherwise
    void DriveShield(Keyboard kb) {
        if (shield == null) return;
        float x = (kb.rightBracketKey.isPressed ? 1f : 0f) - (kb.leftBracketKey.isPressed ? 1f : 0f);
        if (x != 0f) {
            shield.SetMoveInput(new Vector2(x, 0f));
            drivingShield = true;
        } else if (drivingShield) {
            shield.SetMoveInput(Vector2.zero);
            drivingShield = false;
        }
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

    void OnGUI() {
        if (!showLegend) return;
        string state = "";
        var level = LevelManager.Instance;
        if (level != null && level.Ship != null && level.Ship.TryGetComponent(out Damageable hp)) state = $"Ship HP {hp.Health:0}/{hp.MaxHealth:0}";
        if (shield != null) state += $"   Shield {Mathf.Repeat(shield.Angle, 360f):0}°{(shield.IsManned ? " (manned)" : "")}";

        GUI.Label(new Rect(10, 10, 700, 60),
            "JUICE SANDBOX  F1 legend · F2 hit ship · F3 kill enemies · F4 win · F5 fail · F6 reload · [ ] spin shield\n" + state);
    }
}

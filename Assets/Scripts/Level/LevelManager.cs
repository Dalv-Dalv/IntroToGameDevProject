using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class LevelManager : MonoBehaviour {
    public enum LevelState { Playing, Won, Lost }

    public static LevelManager Instance { get; private set; }

    [SerializeField] private Rigidbody2D ship;
    [SerializeField] private float resultDelay = 2f;
    [SerializeField] private float startGracePeriod = 0.5f;

    public Rigidbody2D Ship => ship;
    public LevelState State { get; private set; } = LevelState.Playing;
    public bool IsInGracePeriod => Time.time < startTime + startGracePeriod;

    private float startTime;

    void Awake() {
        Instance = this;
        startTime = Time.time;
    }

    void OnDestroy() {
        if (Instance == this) Instance = null;
    }

    public void Complete() {
        End(LevelState.Won);
    }

    public void Fail() {
        End(LevelState.Lost);
    }

    private void End(LevelState result) {
        if (State != LevelState.Playing) return;
        State = result;

        // Freeze the ship
        ship.linearVelocity = Vector2.zero;
        ship.angularVelocity = 0f;
        ship.simulated = false;

        StartCoroutine(FinishAfterDelay());
        AnyStateChanged?.Invoke(result);
    }

    private IEnumerator FinishAfterDelay() {
        yield return new WaitForSecondsRealtime(resultDelay);
        if (sandboxMode) yield break; // test scenes handle their own restart

        if (State == LevelState.Won) RunManager.CompletePendingNode();
        else RunManager.FailRun();
    }

    void OnGUI() {
        if (State == LevelState.Playing) return;
        if (!ShowResultText) return;

        bool won = State == LevelState.Won;
        DebugText.Draw(won ? "LEVEL COMPLETE" : "SHIP DESTROYED", 48, won ? Color.green : Color.red, TextAnchor.MiddleCenter);
    }

    // --- Objectives ---
    // The exit (GoalZone) opens once all of them are complete. No objectives = open from the start
    private readonly List<LevelObjective> objectives = new List<LevelObjective>();
    private bool announcedComplete;

    public IReadOnlyList<LevelObjective> Objectives => objectives;
    public bool ObjectivesComplete => objectives.TrueForAll(o => o.IsComplete);
    public event System.Action OnObjectivesChanged; // one was added, removed or made progress

    public void Register(LevelObjective objective) {
        if (objective == null || objectives.Contains(objective)) return;
        objectives.Add(objective);
        objective.Changed += HandleObjectiveChanged;
        OnObjectivesChanged?.Invoke();
    }

    public void Unregister(LevelObjective objective) {
        if (!objectives.Remove(objective)) return;
        objective.Changed -= HandleObjectiveChanged;
        OnObjectivesChanged?.Invoke();
    }

    private void HandleObjectiveChanged() {
        if (ObjectivesComplete && !announcedComplete) {
            announcedComplete = true;
            AnyObjectivesCompleted?.Invoke();
        }
        OnObjectivesChanged?.Invoke();
    }

    // --- Juice / sandbox hooks ---
    [Tooltip("Test scenes: don't report the result to RunManager (no scene change)")]
    [SerializeField] private bool sandboxMode = false;
    public bool IsSandbox => sandboxMode;

    public static event System.Action<LevelState> AnyStateChanged; // Won or Lost
    public static event System.Action AnyObjectivesCompleted;      // the crew just finished the last one, the exit opens
    public static bool ShowResultText = true;                       // the juice HUD draws its own banners

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetJuiceHooks() {
        AnyStateChanged = null;
        AnyObjectivesCompleted = null;
        ShowResultText = true;
    }
}

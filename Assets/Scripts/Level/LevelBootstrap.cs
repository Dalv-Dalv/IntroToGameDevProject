using UnityEngine;

// Loads the layout of the level the player picked on the map and puts the ship at its start
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(LevelManager))]
public class LevelBootstrap : MonoBehaviour {
    [SerializeField] private float nameShowTime = 2f;

    private string title;

    void Awake() {
        var level = RunManager.State.PendingNode.level;
        var layout = Instantiate(level.layoutPrefab).GetComponent<LevelLayout>();

        // Move the ship before the physics run
        var ship = GetComponent<LevelManager>().Ship;
        ship.transform.SetPositionAndRotation(layout.shipStart.position, layout.shipStart.rotation);

        if (layout.GetComponentInChildren<LevelObjective>(true) == null) {
            Debug.LogWarning($"Level '{level.displayName}' has no objective: reaching the goal wins at once", layout);
        }

        title = level.displayName;
        if (!string.IsNullOrWhiteSpace(level.objectiveHint)) title += $"\n<size=24>{level.objectiveHint}</size>";
    }

    void OnGUI() {
        if (Time.timeSinceLevelLoad > nameShowTime) return;

        DebugText.Draw(title, 36, Color.white, TextAnchor.UpperCenter);
    }
}

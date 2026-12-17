using UnityEngine;

// Loads the layout of the level the player picked on the map and puts the ship at its start
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(LevelManager))]
public class LevelBootstrap : MonoBehaviour {
    [SerializeField] private float nameShowTime = 2f;

    private string title;

    void Awake() {
        // The scene was opened directly, not from the map
        var level = RunManager.State?.PendingNode?.level;
        if (level == null) {
            Debug.LogWarning("No level picked on the map, so no layout is loaded.", this);
            return;
        }

        var layout = Instantiate(level.layoutPrefab).GetComponent<LevelLayout>();

        // Move the ship before the physics run
        var ship = GetComponent<LevelManager>().Ship;
        ship.transform.SetPositionAndRotation(layout.shipStart.position, layout.shipStart.rotation);

        title = level.displayName;
        if (!string.IsNullOrWhiteSpace(level.objectiveHint)) title += $"\n<size=24>{level.objectiveHint}</size>";
    }

    void OnGUI() {
        if (title == null || Time.timeSinceLevelLoad > nameShowTime) return;

        DebugText.Draw(title, 36, Color.white, TextAnchor.UpperCenter);
    }
}

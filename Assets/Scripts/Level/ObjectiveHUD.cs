using UnityEngine;

public class ObjectiveHUD : MonoBehaviour {
    [SerializeField] private int fontSize = 24;
    [SerializeField] private Color pendingColor = Color.white;
    [SerializeField] private Color doneColor = new Color(0.4f, 1f, 0.4f);

    private GUIStyle style;

    void OnGUI() {
        var level = LevelManager.Instance;
        if (level == null || level.State != LevelManager.LevelState.Playing) return;

        var objectives = level.Objectives;
        if (objectives.Count == 0) return;

        if (style == null) {
            style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, fontStyle = FontStyle.Bold };
        }

        float lineHeight = fontSize * 1.4f;
        var rect = new Rect(20f, 20f, Screen.width - 40f, lineHeight);

        foreach (var objective in objectives) {
            bool done = objective.IsComplete;
            Draw(rect, (done ? "[x] " : "[ ] ") + objective.Description, done ? doneColor : pendingColor);
            rect.y += lineHeight;
        }

        if (level.ObjectivesComplete) Draw(rect, "Reach the exit", doneColor);
    }

    private void Draw(Rect rect, string text, Color color) {
        // The shadow keeps text readable over bright sprites.
        style.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height), text, style);
        style.normal.textColor = color;
        GUI.Label(rect, text, style);
    }
}

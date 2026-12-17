using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Plays any level directly: select a LevelConfig (Data/Levels), then Lumens > Play Selected Level. Works in and out of Play Mode, and the
// level doesn't have to be in RunConfig.
[InitializeOnLoad]
public static class PlayLevelMenu {
    const string Key = "Lumens.PlayLevel";

    static PlayLevelMenu() {
        EditorApplication.playModeStateChanged += state => {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            string path = SessionState.GetString(Key, "");
            SessionState.EraseString(Key);
            if (path.Length > 0) Jump(AssetDatabase.LoadAssetAtPath<LevelConfig>(path));
        };
    }

    [MenuItem("Lumens/Play Selected Level", true)]
    static bool CanPlay() => Selection.activeObject is LevelConfig;

    [MenuItem("Lumens/Play Selected Level")]
    static void PlaySelected() => Play(Selection.activeObject as LevelConfig);

    [MenuItem("Lumens/Play The Long Descent (prototype level)")]
    static void PlayDescent() => Play(AssetDatabase.LoadAssetAtPath<LevelConfig>("Assets/Data/Levels/Level_LongDescent.asset"));

    [MenuItem("Lumens/Play The Drowned Garden (prototype level)")]
    static void PlayGarden() => Play(AssetDatabase.LoadAssetAtPath<LevelConfig>("Assets/Data/Levels/Level_DrownedGarden.asset"));

    [MenuItem("Lumens/Play The Leviathan's Lair (prototype boss level)")]
    static void PlayLair() => Play(AssetDatabase.LoadAssetAtPath<LevelConfig>("Assets/Data/Levels/Level_LeviathanLair.asset"));

    static void Play(LevelConfig level) {
        if (level == null) return;
        if (Application.isPlaying) { Jump(level); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetString(Key, AssetDatabase.GetAssetPath(level));
        EditorApplication.EnterPlaymode();
    }

    // Like picking a first-row node on the map that holds this level
    static void Jump(LevelConfig level) {
        if (level == null) return;
        if (RunManager.State == null) RunManager.CreateRun();
        var node = RunManager.State.map.Row(0)[0];
        node.level = level;
        RunManager.State.PendingNode = node;
        SceneManager.LoadScene(SceneNames.Gameplay);
    }
}

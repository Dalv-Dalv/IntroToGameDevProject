using UnityEngine;

[CreateAssetMenu(menuName = "Run/Level Config")]
public class LevelConfig : ScriptableObject {
    public string displayName;
    public GameObject layoutPrefab;
    [TextArea] public string objectiveHint; // short line under the level name, e.g. "Light 2 of the 3 beacons". Can be empty
}

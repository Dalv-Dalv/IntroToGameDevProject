using UnityEngine;

[CreateAssetMenu(menuName = "Run/Level Config")]
public class LevelConfig : ScriptableObject {
    public string displayName;
    public GameObject layoutPrefab;
    [TextArea] public string objectiveHint; // short line shown under the level name, e.g. "Relight the beacons"
}

using UnityEngine;

// This object is only there for some crew sizes. Put it on an enemy, a spawner, a gate or a repair kit in a layout: "min 3" = only when
// three or four play. Two versions of one thing (a weak gate for 1-2, a strong one for 3-4) are two objects with different ranges.
// No numbers in code, so whoever builds the level decides what a small crew meets.
[DefaultExecutionOrder(-90)] // after LevelBootstrap made the layout, before anything on this object starts
public class CrewSize : MonoBehaviour {
    [SerializeField, Range(1, 4)] int min = 1;
    [SerializeField, Range(1, 4)] int max = 4;

    // For tests and bots. 0 = as many as have joined
    public static int Override;
    public static int Count => Mathf.Clamp(Override > 0 ? Override : PlayerRoster.Count, 1, 4);

    // Share of a full crew's trouble, for things that count instead of exist (the wreck's waves)
    public static float Share => Count switch { 1 => 0.35f, 2 => 0.55f, 3 => 0.8f, _ => 1f };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Override = 0;

    void Awake() {
        if (Count < min || Count > max) gameObject.SetActive(false);
    }
}

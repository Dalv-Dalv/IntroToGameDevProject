using System.Collections.Generic;
using UnityEngine;

// Put on a vision cone light. The screen mask (VisionConeMaskFeature) only runs while at least one is active
[ExecuteAlways]
public class VisionConeSource : MonoBehaviour {
    static readonly List<VisionConeSource> active = new List<VisionConeSource>();

    public static bool HasActive => active.Count > 0;

    void OnEnable() {
        if (!active.Contains(this)) active.Add(this);
    }

    void OnDisable() {
        active.Remove(this);
    }

    void OnDestroy() {
        active.Remove(this);
    }

    // Statics are not reset when domain reload is disabled for play mode, so clear them on start
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetActive() {
        active.Clear();
    }
}

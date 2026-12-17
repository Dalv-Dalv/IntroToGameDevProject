using UnityEditor;
using UnityEngine;

// Put an Encounter_CrystalGate (or a plain Hazard_BrittleCrystal) in a passage, turn it across the way, then Lumens > Fit Selected Gate:
// it measures the cave on both sides and makes the crystal exactly as long as the gap, with its ends inside the rock.
public static class GateFitter {
    const float Reach = 70f, Overlap = 2f;

    [MenuItem("Lumens/Fit Selected Gate To The Cave", true)]
    static bool CanFit() => Selection.activeGameObject != null && Selection.activeGameObject.GetComponentInChildren<BrittleCrystal>(true) != null;

    [MenuItem("Lumens/Fit Selected Gate To The Cave")]
    static void FitSelected() {
        foreach (var crystal in Selection.activeGameObject.GetComponentsInChildren<BrittleCrystal>(true)) {
            foreach (var c in crystal.GetComponentsInChildren<BoxCollider2D>(true)) Undo.RecordObject(c, "Fit gate");
            Undo.RecordObject(crystal.transform, "Fit gate");
            if (!crystal.TryGetComponent(out BoxCollider2D _) || !Fit(crystal)) Debug.LogWarning($"{crystal.name}: no rock within {Reach} units on both sides.", crystal);
        }
    }

    // Also used by tests. False = open water on a side, nothing changed
    public static bool Fit(BrittleCrystal crystal) {
        Physics2D.SyncTransforms();
        Vector2 at = crystal.transform.position, up = crystal.transform.up;
        if (!Side(at, up, crystal, out float above) || !Side(at, -up, crystal, out float below)) return false;
        crystal.transform.position = at + up * ((above - below) * 0.5f);
        foreach (var c in crystal.GetComponentsInChildren<BoxCollider2D>(true)) {
            c.size = new Vector2(c.size.x, above + below + Overlap * 2f);
            c.offset = Vector2.zero;
            if (!Application.isPlaying) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
        }
        if (!Application.isPlaying) PrefabUtility.RecordPrefabInstancePropertyModifications(crystal.transform);
        return true;
    }

    static bool Side(Vector2 at, Vector2 dir, BrittleCrystal self, out float distance) {
        distance = Reach;
        foreach (var h in Physics2D.RaycastAll(at, dir, Reach, 1 << 0)) {
            if (h.collider.isTrigger || h.collider.GetComponentInParent<BrittleCrystal>() != null) continue;
            distance = Mathf.Min(distance, h.distance);
        }
        return distance < Reach;
    }
}

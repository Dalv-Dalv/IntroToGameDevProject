using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Debug builds map F8 to relight, F9 to win, and F10 to lose.
public class LevelDebugKeys : MonoBehaviour {
    void Update() {
        var kb = Keyboard.current;
        if (!Debug.isDebugBuild || kb == null) return;

        if (kb.f8Key.wasPressedThisFrame) {
            // Lighting can change listeners, so iterate over a copy.
            foreach (var beacon in new List<Beacon>(Beacon.All)) beacon.ForceLight();
        }
        if (kb.f9Key.wasPressedThisFrame) LevelManager.Instance.Complete();
        if (kb.f10Key.wasPressedThisFrame) LevelManager.Instance.Fail();
    }
}

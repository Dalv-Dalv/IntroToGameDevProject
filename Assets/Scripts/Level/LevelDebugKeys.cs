using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Editor and development builds only: F8 lights every beacon, F9 wins the level, F10 loses it
public class LevelDebugKeys : MonoBehaviour {
    void Update() {
        var kb = Keyboard.current;
        var level = LevelManager.Instance;
        if (!Debug.isDebugBuild || kb == null || level == null) return;

        if (kb.f8Key.wasPressedThisFrame) {
            foreach (var beacon in new List<Beacon>(Beacon.All)) beacon.ForceLight(); // a copy: listeners may change the list
        }
        // Winning needs a map node to complete, losing just starts a new run
        if (kb.f9Key.wasPressedThisFrame && RunManager.State?.PendingNode != null) level.Complete();
        if (kb.f10Key.wasPressedThisFrame) level.Fail();
    }
}

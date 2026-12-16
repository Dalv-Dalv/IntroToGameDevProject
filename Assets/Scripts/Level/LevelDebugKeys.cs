using UnityEngine;
using UnityEngine.InputSystem;

// Editor and development builds only: F9 wins the level, F10 loses it
public class LevelDebugKeys : MonoBehaviour {
    void Update() {
        var kb = Keyboard.current;
        var level = LevelManager.Instance;
        if (!Debug.isDebugBuild || kb == null || level == null) return;

        // Winning needs a map node to complete, losing just starts a new run
        if (kb.f9Key.wasPressedThisFrame && RunManager.State?.PendingNode != null) level.Complete();
        if (kb.f10Key.wasPressedThisFrame) level.Fail();
    }
}

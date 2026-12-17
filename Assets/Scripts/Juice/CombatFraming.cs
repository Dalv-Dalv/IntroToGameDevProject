using System.Collections.Generic;
using UnityEngine;

// Added to the ship by JuiceCoordinator. Enemies notice the ship from about as far as the screen reaches, so fights used to start at
// the very edge of the picture. This asks JuiceCamera for a little more room, just enough for the hunters that are close.
public class CombatFraming : MonoBehaviour {
    [SerializeField] float reach = 40f;        // hunters further away than this don't count
    [SerializeField] float maxWider = 0.16f;
    [SerializeField] float maxDrift = 0.14f;   // x ortho size
    [SerializeField] float margin = 3f;        // world units between a hunter and the edge
    const float LookEvery = 0.2f;

    readonly List<Vector2> hunters = new();
    float next;
    Vector2 toward;
    float wider;

    void Update() {
        if (!JuiceCoordinator.CombatFramingOn || !LevelGate.IsPlaying || JuiceCamera.Main == null) return;
        if (Time.time >= next) {
            next = Time.time + LookEvery;
            Look();
        }
        if (hunters.Count > 0) JuiceCamera.Frame(toward, wider);
    }

    void Look() {
        hunters.Clear();
        Vector2 ship = transform.position, sum = Vector2.zero;
        foreach (var brain in FindObjectsByType<EnemyBrain>()) {
            if (brain.CurrentState != EnemyBrain.State.Engaged) continue;
            Vector2 d = (Vector2)brain.transform.position - ship;
            if (d.magnitude > reach) continue;
            hunters.Add(d);
            sum += d;
        }
        if (hunters.Count == 0) return;
        float size = JuiceCamera.Main.BaseSize, aspect = Camera.main != null ? Camera.main.aspect : 1.78f;
        // Toward the middle of the group. Surrounded, the directions cancel out and only the width helps
        toward = Vector2.ClampMagnitude(sum / hunters.Count / size * 0.3f, maxDrift);
        float need = 1f;
        foreach (var d in hunters) {
            Vector2 p = d - toward * size;
            need = Mathf.Max(need, (Mathf.Abs(p.y) + margin) / size, (Mathf.Abs(p.x) + margin) / (size * aspect));
        }
        wider = Mathf.Clamp(need - 1f, 0f, maxWider);
    }
}

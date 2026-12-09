using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class ShipCrashDetector : MonoBehaviour {
    [SerializeField] private LayerMask crashLayers = ~0;

    void OnCollisionEnter2D(Collision2D c) {
        var level = LevelManager.Instance;
        if (level == null || level.IsInGracePeriod) return;
        if ((crashLayers.value & (1 << c.collider.gameObject.layer)) == 0) return;
        if (level.State == LevelManager.LevelState.Playing) AnyCrash?.Invoke(c);
        level.Fail();
    }

    // --- Juice hook ---
    public static event System.Action<Collision2D> AnyCrash;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetJuiceHooks() {
        AnyCrash = null;
    }
}

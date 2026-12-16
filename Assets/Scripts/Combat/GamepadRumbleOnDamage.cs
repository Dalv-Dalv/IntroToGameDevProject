using UnityEngine;

// Rumbles every player's gamepad when this Damageable is hit, scaled by the share of max HP lost (meant for the ship)
[RequireComponent(typeof(Damageable))]
public class GamepadRumbleOnDamage : MonoBehaviour {
    [SerializeField] private float minStrength = 0.25f;
    [SerializeField] private float maxStrength = 0.9f;
    [SerializeField] private float duration = 0.2f;

    private Damageable damageable;

    void Awake() {
        damageable = GetComponent<Damageable>();
    }

    void OnEnable() {
        damageable.OnDamaged += HandleDamaged;
        damageable.OnDied += HandleDied;
    }

    void OnDisable() {
        damageable.OnDamaged -= HandleDamaged;
        damageable.OnDied -= HandleDied;
    }

    private void HandleDamaged(DamageInfo hit) {
        float share = damageable.MaxHealth > 0f ? Mathf.Clamp01(hit.amount / damageable.MaxHealth) * 4f : 1f;
        float strength = Mathf.Lerp(minStrength, maxStrength, Mathf.Clamp01(share));
        GamepadRumble.PulseAll(strength, strength * 0.6f, duration);
    }

    private void HandleDied() {
        GamepadRumble.PulseAll(1f, 0.8f, 0.5f);
    }
}

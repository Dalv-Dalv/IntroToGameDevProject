using UnityEngine;
using UnityEngine.InputSystem;

// DeepSeaPrototypesScene: puts the upgrade prototypes on the ship and gives them keys
[RequireComponent(typeof(PrototypeSandbox))]
public class UpgradeLab : MonoBehaviour {
    [SerializeField] GameObject weldCanister;
    [SerializeField] bool overchargeOn = true;

    public SonarPing Sonar { get; private set; }
    public Overcharge Synergy { get; private set; }

    void Start() {
        var ship = LevelManager.Instance != null ? LevelManager.Instance.Ship : null;
        if (ship == null) return;
        Sonar = ship.gameObject.AddComponent<SonarPing>();
        Synergy = ship.gameObject.AddComponent<Overcharge>();
        Synergy.enabled = overchargeOn;
        var box = GetComponent<PrototypeSandbox>();
        box.Add(Key.Digit7, "Sonar ping", () => {
            if (!Sonar.TryPing()) box.Toast("Sonar", "Recharging", 0.8f);
        });
        box.Add(Key.Digit8, "Overcharge synergy", () => Synergy.enabled = !Synergy.enabled, () => Synergy.enabled);
        box.Add(Key.None, "Boost now (fire first: overcharge)", () => ship.GetComponentInChildren<MovementModule>().TryBoost());
        box.Add(Key.Digit9, "Damage hull, drop a weld canister", DamageAndDrop);
    }

    public void DamageAndDrop() {
        var ship = LevelGate.Ship;
        if (ship == null || !ship.TryGetComponent(out Damageable hp)) return;
        GetComponent<PrototypeSandbox>().GodMode = false;
        float target = hp.MaxHealth * 0.35f;
        if (hp.Health > target) hp.DealDamage(new DamageInfo(hp.Health - target, DamageType.Generic, ship.position + Random.insideUnitCircle.normalized * 15f, gameObject));
        Instantiate(weldCanister, ship.position + new Vector2(17f, 5f), Quaternion.identity);
    }
}

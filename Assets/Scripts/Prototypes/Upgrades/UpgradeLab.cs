using UnityEngine;
using UnityEngine.InputSystem;

// DeepSeaPrototypesScene: puts the upgrade prototypes on the ship and gives them keys
[RequireComponent(typeof(PrototypeSandbox))]
public class UpgradeLab : MonoBehaviour {
    [SerializeField] GameObject weldCanister;
    [SerializeField] bool overchargeOn = true;

    public SonarPing Sonar { get; private set; }
    public Overcharge Synergy { get; private set; }
    int weapon;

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
        box.Add(Key.F9, "Turret weapon: bolts / flak / lance", () => {
            weapon = (weapon + 1) % 3;
            foreach (var gun in ship.GetComponentsInChildren<WeaponFire>()) TurretVariant.Fit(gun, weapon);
            box.Toast(weapon switch { 1 => "Flak", 2 => "Plasma lance", _ => "Bolts" }, weapon switch { 1 => "Bursts near enemies. Good against groups", 2 => "Hold to charge, pierces everything in line", _ => "The normal gun" }, 2f);
        });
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

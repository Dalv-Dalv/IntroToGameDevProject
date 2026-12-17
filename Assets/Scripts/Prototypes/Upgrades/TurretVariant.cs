using System.Collections.Generic;
using UnityEngine;

// Another weapon on a normal turret. Add one of the subclasses to a WeaponFire object: the normal gun goes silent, aiming, the console
// and the turret's looks stay. Remove or disable it and the normal gun is back.
[RequireComponent(typeof(WeaponFire))]
public abstract class TurretVariant : MonoBehaviour {
    protected const int EnemyMask = 1 << 13, WallMask = (1 << 0) | (1 << 6);

    protected WeaponFire Weapon { get; private set; }
    protected GameObject ShipObject { get; private set; }
    protected Vector2 Tip => looks != null ? looks.Tip : Weapon.MuzzlePosition;
    TurretJuice looks;

    protected virtual void Awake() {
        Weapon = GetComponent<WeaponFire>();
        TryGetComponent(out looks);
        var body = GetComponentInParent<Rigidbody2D>();
        ShipObject = body != null ? body.gameObject : gameObject;
    }

    protected virtual void OnEnable() => Weapon.HoldFire = true;
    protected virtual void OnDisable() => Weapon.HoldFire = false;

    // Recoil, muzzle flash and rumble of the turret itself
    protected void Recoil() {
        if (looks != null) looks.Fire();
    }

    static readonly List<Collider2D> found = new();
    static readonly HashSet<IDamageable> done = new();

    // Hurts everything in the circle once. Damage falls off to `edge` of it at the rim
    public static int Blast(Vector2 at, float radius, float damage, float edge, GameObject owner) {
        done.Clear();
        Physics2D.OverlapCircle(at, radius, new ContactFilter2D { useLayerMask = true, layerMask = EnemyMask, useTriggers = true }, found);
        foreach (var c in found.ToArray()) {
            if (c == null || !DamageUtil.TryGetDamageable(c, out var target) || !done.Add(target)) continue;
            float k = Mathf.Clamp01(Vector2.Distance(c.ClosestPoint(at), at) / radius);
            target.DealDamage(new DamageInfo(damage * Mathf.Lerp(1f, edge, k), DamageType.Projectile, at, owner));
        }
        return done.Count;
    }

    // 0 = the normal gun, 1 = flak, 2 = lance
    public static void Fit(WeaponFire weapon, int kind) {
        foreach (var old in weapon.GetComponents<TurretVariant>()) {
            old.enabled = false;
            Destroy(old);
        }
        if (kind == 1) weapon.gameObject.AddComponent<FlakCannon>();
        if (kind == 2) weapon.gameObject.AddComponent<PlasmaLance>();
    }
}

using System.Collections.Generic;
using UnityEngine;

// Plasma lance: hold to charge, then one beam goes through every enemy in line until it meets rock. It fires by itself when full, or earlier
// (and much weaker) when you let go. The shot pushes the whole ship back: the gunner can annoy the pilot, or help them.
public class PlasmaLance : TurretVariant {
    [SerializeField] float chargeTime = 1.25f, cooldown = 0.4f;
    [SerializeField] float minDamage = 12f, fullDamage = 100f;
    [SerializeField] float range = 42f, width = 1.3f;
    [SerializeField] float push = 3.2f; // ship speed change at full charge
    const float BeamTime = 0.3f, Early = 0.25f;

    static readonly Color Glow = new(0.45f, 0.72f, 1f);

    float charge, readyAt, beamT = 1f, power, motes;
    LineRenderer beam, core, sight;
    SpriteRenderer orb, orbCore;
    Vector2 from, to;

    public float Charge01 => charge;

    protected override void Awake() {
        base.Awake();
        sight = ProtoGlow.Line("LanceSight", transform, 2, 0.12f, 1.3f, 3);
        beam = ProtoGlow.Line("LanceBeam", transform, 2, width, 3f, 5);
        core = ProtoGlow.Line("LanceCore", transform, 2, width * 0.35f, 6f, 6);
        orb = ProtoGlow.Halo("LanceOrb", transform, 6);
        orbCore = ProtoGlow.Halo("LanceOrbCore", transform, 7);
        beam.enabled = core.enabled = sight.enabled = orb.enabled = orbCore.enabled = false;
    }

    void OnDestroy() {
        foreach (Component c in new Component[] { beam, core, sight, orb, orbCore }) if (c != null) Destroy(c.gameObject);
    }

    protected override void OnDisable() {
        base.OnDisable();
        charge = 0f;
        beam.enabled = core.enabled = sight.enabled = orb.enabled = orbCore.enabled = false;
    }

    void Update() {
        float dt = Time.deltaTime;
        if (LevelGate.IsPlaying && Weapon.TriggerHeld && Time.time >= readyAt) {
            if (charge <= 0f) JuiceAudio.Play(Sfx.Charge, Tip, 0.9f, 0.35f / chargeTime);
            charge = Mathf.Min(1f, charge + dt / chargeTime);
            if (charge >= 1f) Fire();
        } else if (charge > 0f) {
            if (charge >= Early && LevelGate.IsPlaying) Fire(); else charge = 0f;
        }
        DrawCharge(dt);
        DrawBeam(dt);
    }

    // Where the beam ends. A crystal wall is solid, but the beam should hurt it: its hit zone is on the enemy layer
    Vector2 End(Vector2 start, Vector2 dir) {
        float d = range;
        foreach (var h in Physics2D.RaycastAll(start, dir, range, WallMask)) if (!h.collider.isTrigger) d = Mathf.Min(d, h.distance);
        return start + dir * d;
    }

    void Fire() {
        power = charge;
        charge = 0f;
        readyAt = Time.time + cooldown;
        beamT = 0f;
        Vector2 dir = Weapon.AimDirection;
        from = Tip;
        to = End(from, dir);
        float damage = Mathf.Lerp(minDamage, fullDamage, power * power), length = Vector2.Distance(from, to);
        var done = new HashSet<IDamageable>();
        // From behind the muzzle, so something sitting on the barrel is hit too
        foreach (var h in Physics2D.CircleCastAll(from - dir * 1.5f, width * 0.5f, dir, length + 1.5f, EnemyMask)) {
            if (h.collider == null || !DamageUtil.TryGetDamageable(h.collider, out var target) || !done.Add(target)) continue;
            JuiceVfx.Flash(h.point, 3.5f, JuiceVfx.Hdr(Color.Lerp(Glow, Color.white, 0.5f), 3.5f), 0.16f);
            JuiceVfx.Burst(h.point, dir, 50f, 8, 34f, Color.Lerp(Glow, Color.white, 0.4f), 0.4f, 0.3f);
            target.DealDamage(new DamageInfo(damage, DamageType.Projectile, from, ShipObject));
        }
        if (ShipObject.TryGetComponent(out Rigidbody2D ship)) ship.linearVelocity -= dir * (push * power);
        Recoil();
        JuiceVfx.Ring(from, 0.4f, 2.6f + 2f * power, JuiceVfx.Hdr(Glow, 3f), 0.25f, 0.22f);
        JuiceVfx.Burst(to, -dir, 120f, 10, 24f, Glow, 0.4f, 0.35f);
        for (float d = 2f; d < length; d += 3.5f) JuiceVfx.Bubbles(from + dir * d, 1, 0.5f, 0.8f); // the water boils along it
        JuiceAudio.Play(Sfx.Boost, from, 0.8f, 1.5f - 0.4f * power);
        JuiceAudio.Play(Sfx.Shoot, from, 1f, 0.4f);
        JuiceCamera.Kick(-dir, 0.5f + 0.7f * power);
        JuiceCamera.Shake(0.2f + 0.2f * power);
    }

    void DrawCharge(float dt) {
        bool on = charge > 0f;
        orb.enabled = orbCore.enabled = sight.enabled = on;
        if (!on) return;
        Vector2 tip = Tip;
        float shiver = 1f + 0.12f * charge * Mathf.Sin(Time.time * 60f);
        orb.transform.position = orbCore.transform.position = tip;
        World(orb.transform, (0.8f + 2.8f * charge) * shiver);
        World(orbCore.transform, (0.3f + 1.1f * charge) * shiver);
        orb.color = JuiceVfx.Hdr(Glow, 1f + 1.6f * charge) * new Color(1f, 1f, 1f, 0.35f + 0.4f * charge);
        orbCore.color = JuiceVfx.Hdr(Color.Lerp(Glow, Color.white, 0.6f), 2f + 4f * charge);
        sight.SetPosition(0, tip);
        sight.SetPosition(1, End(tip, Weapon.AimDirection));
        sight.startColor = ProtoGlow.Fade(Glow, 0.15f + 0.6f * charge * charge);
        sight.endColor = ProtoGlow.Fade(Glow, 0.05f + 0.35f * charge * charge);
        motes += dt * (10f + 26f * charge);
        for (; motes >= 1f; motes--) {
            Vector2 off = Random.insideUnitCircle.normalized * Random.Range(1.6f, 3f);
            JuiceVfx.Emit(JuiceVfx.Layer.Motes, tip + off, -off.normalized, 4f, 1, off.magnitude * 3.2f, Glow, 0.35f, 0.32f);
        }
    }

    // The turret bar is stretched, so sizes are set in world units
    static void World(Transform t, float size) {
        Vector3 s = t.parent.lossyScale;
        t.localScale = new Vector3(size / Mathf.Max(0.01f, Mathf.Abs(s.x)), size / Mathf.Max(0.01f, Mathf.Abs(s.y)), 1f);
    }

    void DrawBeam(float dt) {
        beam.enabled = core.enabled = beamT < 1f;
        if (beamT >= 1f) return;
        beamT += dt / BeamTime;
        from = Tip; // rides with the ship
        float k = Mathf.Clamp01(1f - beamT), wide = width * (0.5f + power) * Mathf.Pow(k, 0.6f);
        foreach (var line in new[] { beam, core }) {
            line.SetPosition(0, from);
            line.SetPosition(1, to);
        }
        beam.widthMultiplier = wide * 1.5f;
        core.widthMultiplier = wide * 0.45f;
        beam.startColor = beam.endColor = ProtoGlow.Fade(Glow, 0.75f * k);
        core.startColor = core.endColor = ProtoGlow.Fade(Color.Lerp(Glow, Color.white, 0.8f), k);
    }
}

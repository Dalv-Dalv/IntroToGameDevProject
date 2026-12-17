using System.Collections.Generic;
using UnityEngine;

// Co-op synergy: a Hydro-Boost or Hydro-Pulse while a turret is firing (within `window` seconds, either order) overcharges every
// turret for a moment. Bolts turn gold, hit harder, and each one plays the next note of a rising scale: the crew hears that they did
// it together. Add to the ship. Works only from the shared static events, no weapon or module code changes.
public class Overcharge : MonoBehaviour {
    [SerializeField] float window = 0.35f;
    [SerializeField] float duration = 2f;
    [SerializeField] float bonusDamage = 12f;
    [SerializeField] float cooldown = 3f;

    static readonly Color Gold = new(1f, 0.82f, 0.35f);
    static readonly float[] Scale = { 1f, 1.125f, 1.25f, 1.5f, 1.6667f, 2f, 2.25f, 2.5f }; // major pentatonic

    readonly HashSet<Projectile> charged = new();
    readonly List<WeaponFire> turrets = new();
    readonly List<LineRenderer> arcs = new();
    float lastShot = -10f, lastSurge = -10f, until = -10f, readyAt, arcTime;
    int note;
    LineRenderer aura;

    public bool IsActive => Time.time < until;
    public int Triggered { get; private set; }

    void OnEnable() {
        GetComponentsInChildren(true, turrets);
        WeaponFire.AnyFired += HandleFired;
        MovementModule.AnyBoosted += HandleBoosted;
        ShieldModule.AnyPulsed += HandlePulsed;
        Projectile.AnyImpact += HandleImpact;
    }

    void OnDisable() {
        WeaponFire.AnyFired -= HandleFired;
        MovementModule.AnyBoosted -= HandleBoosted;
        ShieldModule.AnyPulsed -= HandlePulsed;
        Projectile.AnyImpact -= HandleImpact;
        charged.Clear();
        until = -10f;
        foreach (var a in arcs) if (a != null) a.enabled = false;
        if (aura != null) aura.enabled = false;
    }

    void HandleBoosted(MovementModule m, Vector2 dir) => Surge();
    void HandlePulsed(ShieldModule s) => Surge();

    void Surge() {
        lastSurge = Time.time;
        if (Time.time - lastShot < window) Ignite();
    }

    void Ignite() {
        if (Time.time < readyAt || !LevelGate.IsPlaying) return;
        readyAt = Time.time + duration + cooldown;
        until = Time.time + duration;
        arcTime = 0.45f;
        note = 0;
        Triggered++;
        Vector2 at = transform.position;
        JuiceVfx.Ring(at, 9f, 15f, JuiceVfx.Hdr(Gold, 3f), 0.35f, 0.3f);
        foreach (var t in turrets) if (t != null) JuiceVfx.Flash(t.MuzzlePosition, 4.5f, JuiceVfx.Hdr(Gold, 3f), 0.3f);
        JuiceAudio.PlaySteady(Sfx.Chime, at, 1f, 1f);
        JuiceCamera.ZoomPunch(-0.04f);
        JuiceRumble.All(0.2f, 0.6f, 0.2f);
        if (PrototypeSandbox.Instance != null) PrototypeSandbox.Instance.Toast("Overcharge", "Boost or pulse while the turrets fire", 1.6f);
    }

    void HandleFired(WeaponFire weapon, Projectile shot) {
        lastShot = Time.time;
        if (Time.time - lastSurge < window) Ignite();
        if (!IsActive || shot == null) return;
        charged.RemoveWhere(s => s == null);
        charged.Add(shot);
        // JuiceCoordinator has dressed the bolt already: turn it gold and make it bigger. Only its looks, not its collider
        foreach (var sr in shot.GetComponentsInChildren<SpriteRenderer>()) {
            bool halo = sr.gameObject.name == "JuiceBoltHalo";
            sr.color = JuiceVfx.Hdr(Color.Lerp(Gold, Color.white, halo ? 0f : 0.45f), halo ? 2.4f : 5f);
            if (sr.transform != shot.transform) sr.transform.localScale *= halo ? 1.7f : 1.45f;
        }
        if (shot.GetComponentInChildren<TrailRenderer>() is { } trail) {
            trail.widthMultiplier *= 1.9f;
            trail.time *= 1.8f;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Gold, 0.3f), new GradientColorKey(JuiceVfx.Amber, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = g;
        }
        JuiceAudio.PlaySteady(Sfx.Chime, shot.transform.position, 0.3f, Scale[note % Scale.Length] * (note >= Scale.Length ? 2f : 1f));
        note = Mathf.Min(note + 1, Scale.Length * 2 - 1);
    }

    // The normal damage has just been dealt; this adds the overcharge on top
    void HandleImpact(Projectile shot, Collider2D other) {
        if (!charged.Remove(shot) || other == null || other.gameObject.layer != 13) return;
        Vector2 at = shot.transform.position;
        JuiceVfx.Impact(at, -shot.Velocity.normalized, Gold, 1.2f);
        if (DamageUtil.TryGetDamageable(other, out var target)) target.DealDamage(new DamageInfo(bonusDamage, DamageType.Projectile, at, shot.Owner));
    }

    // Lightning from the engine to the turrets, and a golden shell of light while it lasts
    void Update() {
        if (aura == null) {
            aura = ProtoGlow.Line("OverchargeAura", transform, 72, 0.8f, 2.4f, 4); // hugs the hull, the cabin stays readable
            aura.useWorldSpace = false;
            aura.loop = true;
            for (int i = 0; i < 72; i++) aura.SetPosition(i, Quaternion.Euler(0f, 0f, i * 5f) * Vector3.right * 9.9f);
            foreach (var _ in turrets) arcs.Add(ProtoGlow.Line("OverchargeArc", transform, 9, 0.4f, 3f, 5));
        }
        float left = until - Time.time;
        aura.enabled = left > 0f;
        if (aura.enabled) {
            aura.startColor = aura.endColor = ProtoGlow.Fade(Gold, Mathf.Clamp01(left * 3f));
            aura.widthMultiplier = 0.8f + 0.25f * Mathf.Sin(Time.time * 24f);
        }

        arcTime -= Time.deltaTime;
        for (int i = 0; i < arcs.Count; i++) {
            arcs[i].enabled = arcTime > 0f && turrets[i] != null;
            if (!arcs[i].enabled) continue;
            Vector2 a = transform.position, b = turrets[i].transform.position, side = new Vector2(-(b - a).y, (b - a).x).normalized;
            for (int k = 0; k < 9; k++) {
                float u = k / 8f;
                arcs[i].SetPosition(k, Vector2.Lerp(a, b, u) + side * (Random.Range(-0.8f, 0.8f) * Mathf.Sin(u * Mathf.PI)));
            }
            arcs[i].startColor = arcs[i].endColor = ProtoGlow.Fade(Gold, Mathf.Clamp01(arcTime * 3f));
        }
    }
}

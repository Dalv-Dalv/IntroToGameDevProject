using System.Collections.Generic;
using UnityEngine;

// Armor that only covers one side. An IDamageable that must sit ABOVE the Damageable on the same object: everything that deals damage
// asks for the first IDamageable, so it meets this one, which blocks hits from the front and passes the rest on. No core changes.
// Two ways around it, both for the shield: a Hydro-Pulse in range knocks the shell open for a while, and a shot that was reflected
// by the pulse goes straight through.
[RequireComponent(typeof(Damageable), typeof(Rigidbody2D))]
public class ShellbackArmor : MonoBehaviour, IDamageable {
    [SerializeField] float arcDegrees = 200f;
    [SerializeField] float stunTime = 2.6f;
    [Tooltip("How much harder a reflected shot hits")]
    [SerializeField] float reflectedMultiplier = 4f;

    static readonly HashSet<Projectile> reflected = new();
    static int listeners;

    Damageable health;
    Rigidbody2D body;
    float stunnedUntil = -1f;

    public Vector2 Facing { get; set; } = Vector2.right;
    public bool IsOpen => Time.time < stunnedUntil;
    public float LastBlock { get; private set; } = -10f;
    public Vector2 LastBlockPoint { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        reflected.Clear();
        listeners = 0;
    }

    void Awake() {
        health = GetComponent<Damageable>();
        body = GetComponent<Rigidbody2D>();
    }

    void OnEnable() {
        if (listeners++ == 0) ShieldModule.AnyReflected += Remember;
        ShieldModule.AnyPulsed += HandlePulse;
        Projectile.AnyImpact += HandleImpact;
    }

    void OnDisable() {
        if (--listeners == 0) {
            ShieldModule.AnyReflected -= Remember;
            reflected.Clear();
        }
        ShieldModule.AnyPulsed -= HandlePulse;
        Projectile.AnyImpact -= HandleImpact;
    }

    static void Remember(ShieldModule shield, Projectile shot, Vector2 point) {
        reflected.RemoveWhere(p => p == null);
        reflected.Add(shot);
    }

    public void DealDamage(DamageInfo hit) {
        bool front = hit.sourcePos is { } from && Vector2.Angle(Facing, from - body.position) < arcDegrees * 0.5f;
        if (!front || IsOpen) {
            health.DealDamage(hit);
            return;
        }
        LastBlock = Time.time;
        LastBlockPoint = hit.sourcePos.Value;
        Vector2 n = (LastBlockPoint - body.position).normalized;
        JuiceVfx.Burst(LastBlockPoint, n, 110f, 7, 30f, Color.Lerp(JuiceVfx.Amber, Color.white, 0.5f), 0.32f, 0.28f);
        JuiceVfx.Flash(LastBlockPoint, 1.8f, JuiceVfx.Hdr(Color.white, 3f), 0.08f);
        JuiceAudio.Play(Sfx.ShieldBlock, LastBlockPoint, 0.4f, Random.Range(1.6f, 1.9f));
    }

    // The impact event comes right after DealDamage, and it's the only place that knows which shot it was
    void HandleImpact(Projectile shot, Collider2D other) {
        if (!reflected.Contains(shot) || other == null || other.attachedRigidbody != body || IsOpen) return;
        reflected.Remove(shot);
        Stun();
        health.DealDamage(new DamageInfo(shot.Damage * reflectedMultiplier, DamageType.Projectile, shot.transform.position, shot.Owner));
    }

    void HandlePulse(ShieldModule shield) {
        foreach (var hit in shield.PulseHits) {
            if (Vector2.Distance(hit, body.position) > 3.5f) continue;
            Stun();
            return;
        }
    }

    void Stun() {
        if (!IsOpen) {
            JuiceVfx.Ring(body.position, 1f, 5f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 3f), 0.35f, 0.25f);
            JuiceAudio.Play(Sfx.ShieldScrape, body.position, 0.7f, 1.4f);
        }
        stunnedUntil = Time.time + stunTime;
    }
}

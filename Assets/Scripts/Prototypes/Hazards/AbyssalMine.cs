using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// A mine on a chain. Blinks slowly, speeds up when a hull comes near, and goes off on touch, when the crew lingers, or when shot.
// The blast hurts enemies much more than the ship and sets off other mines one after another, so one good shot can clear a room.
// The shield takes the whole blast for the side it covers.
// On the Enemy layer with a Damageable (destroyOnDeath off): turret bolts, reflected shots and hit effects work without extra code.
[RequireComponent(typeof(Damageable), typeof(Rigidbody2D))]
public class AbyssalMine : MonoBehaviour {
    [SerializeField] float chainLength = 9f;
    [SerializeField] Vector2 sway = new(1.1f, 0.5f);

    [Header("Trigger (distance to the hull)")]
    [SerializeField] float warnDistance = 10f;
    [SerializeField] float armDistance = 5f;
    [SerializeField] float armTime = 1.1f;

    [Header("Blast")]
    [SerializeField] float radius = 10f;
    [SerializeField] float shipDamage = 18f;
    [SerializeField] float enemyDamage = 70f;
    [SerializeField] float shipPush = 11f;
    [SerializeField] float chainDelay = 0.16f;
    [Tooltip("Other mines this close go off too (they are more sensitive than anything else)")]
    [SerializeField] float chainRadius = 14f;

    const int Horns = 8, PerHorn = 8;
    const float Shell = 1.5f;
    static readonly Color Steel = new(0.12f, 0.16f, 0.23f), Edge = new(0.45f, 0.62f, 0.74f);

    static readonly List<AbyssalMine> all = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    Damageable health;
    Rigidbody2D body;
    Vector2 home;
    float armed, phase, blink;
    bool spent, chained;
    SoftShape shell;
    SpriteRenderer lamp, halo;
    LineRenderer chain;
    readonly Vector2[] outline = new Vector2[Horns * PerHorn];

    void Awake() {
        health = GetComponent<Damageable>();
        body = GetComponent<Rigidbody2D>();
        home = transform.position;
        phase = Random.value * 10f;
        health.OnDied += HandleShot;
    }

    void Start() {
        ProtoGlow.Identity(gameObject, JuiceVfx.Danger, 1.2f);
        shell = new SoftShape("Shell", transform, outline.Length, 1);
        for (int i = 0; i < outline.Length; i++) {
            // A round shell with blunt contact horns: 4 of every 8 points draw one horn
            int k = i % PerHorn;
            float across = k switch { 0 => -0.2f, 1 => -0.14f, 2 => 0.14f, 3 => 0.2f, _ => 0.2f + (k - 3) / 5f * (Mathf.PI * 2f / Horns * Shell - 0.4f) };
            float a = i / PerHorn * Mathf.PI * 2f / Horns + across / Shell;
            outline[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (k is 1 or 2 ? 2.05f : Shell);
        }
        halo = ProtoGlow.Halo("Halo", transform, 0);
        lamp = ProtoGlow.Halo("Lamp", transform, 2);
        chain = ProtoGlow.Line("Chain", transform, 12, 0.28f, 1f, 0);
        chain.startColor = chain.endColor = new Color(0.3f, 0.42f, 0.5f, 0.8f);
    }

    void OnDestroy() => shell?.Release();

    void FixedUpdate() {
        if (spent || !LevelGate.IsPlaying) return;
        float t = Time.time + phase;
        body.MovePosition(home + new Vector2(Mathf.Sin(t * 0.7f) * sway.x, Mathf.Sin(t * 1.1f) * sway.y));
        armed = Mathf.Clamp01(armed + (Gap < armDistance ? 1f : -0.8f) * Time.fixedDeltaTime / armTime);
        if (armed >= 1f) Explode();
    }

    float Gap {
        get {
            var ship = LevelGate.Ship;
            return ship != null ? Vector2.Distance(transform.position, ship.ClosestPoint(transform.position)) : 99f;
        }
    }

    void OnCollisionEnter2D(Collision2D c) {
        if (c.gameObject.layer == 8) Explode();
    }

    // Shot down, or caught in another blast: the fuse makes a chain of them ripple
    void HandleShot() {
        if (spent) return;
        spent = true;
        StartCoroutine(Fuse());
    }

    IEnumerator Fuse() {
        JuiceVfx.Flash(transform.position, 5f, JuiceVfx.Hdr(Color.white, 3f), 0.12f);
        yield return new WaitForSeconds(chainDelay);
        Blast();
    }

    void Explode() {
        if (spent) return;
        spent = true;
        Blast();
    }

    void Blast() {
        Vector2 at = transform.position;
        GetComponent<Collider2D>().enabled = false;
        // No big soft glows: five mines in a row would white out the screen. A thin ring shows the real reach
        JuiceVfx.Flash(at, 7f, JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Amber, Color.white, 0.5f), 3f), 0.14f);
        JuiceVfx.Ring(at, 1.5f, radius, JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Danger, Color.white, 0.3f), 2.6f), 0.35f, 0.3f);
        JuiceVfx.Burst(at, Vector2.zero, 360f, chained ? 18 : 30, 46f, JuiceVfx.Danger, 0.55f, 0.6f);
        JuiceVfx.Burst(at, Vector2.zero, 360f, 12, 60f, Color.Lerp(JuiceVfx.Amber, Color.white, 0.5f), 0.4f, 0.35f);
        JuiceVfx.Debris(at, Vector2.zero, 360f, 10, 26f, Steel * 2.2f + Color.black * 0.1f, 0.6f, 1f);
        JuiceVfx.Bubbles(at, chained ? 8 : 16, 2.5f, 1.1f);
        JuiceVfx.Smoke(at, 4, new Color(0.1f, 0.07f, 0.08f, 0.6f), 5f, 1.6f, 4f);
        JuiceVfx.Blast(at, 1.1f);
        JuiceAudio.Play(Sfx.ShipExplode, at, chained ? 0.5f : 0.8f, 1.25f);
        JuiceCamera.Shake(chained ? 0.4f : 0.6f);
        JuiceRumble.All(0.5f, 0.5f, 0.3f);

        for (int i = all.Count - 1; i >= 0; i--) {
            if (all[i] == this || all[i].spent || Vector2.Distance(at, all[i].transform.position) > chainRadius) continue;
            all[i].chained = true;
            all[i].health.Kill();
        }

        var hits = new List<Collider2D>();
        Physics2D.OverlapCircle(at, radius, new ContactFilter2D { useTriggers = true, useLayerMask = true, layerMask = (1 << 8) | (1 << 13) }, hits);
        var done = new HashSet<IDamageable>();
        foreach (var col in hits) {
            if (!DamageUtil.TryGetDamageable(col, out var target) || ReferenceEquals(target, health) || !done.Add(target)) continue;
            var rb = col.attachedRigidbody;
            Vector2 point = col.ClosestPoint(at);
            float near = 1f - Mathf.Clamp01(Vector2.Distance(at, point) / radius);
            if (rb == null || rb.gameObject.layer != 8) {
                target.DealDamage(new DamageInfo(enemyDamage * Mathf.Lerp(0.5f, 1f, near), DamageType.Explosion, at, gameObject));
                continue;
            }
            Vector2 away = (rb.position - at).normalized;
            rb.AddForce(away * (shipPush * Mathf.Lerp(0.4f, 1f, near) * rb.mass), ForceMode2D.Impulse);
            if (ShieldModule.Covering(rb, at) == null) {
                target.DealDamage(new DamageInfo(shipDamage * Mathf.Lerp(0.5f, 1f, near), DamageType.Explosion, at, gameObject));
            } else { // the arc swallows it
                JuiceVfx.Impact(point, -away, JuiceVfx.Turquoise, 1.8f);
                JuiceAudio.Play(Sfx.ShieldBump, point, 1f, 0.8f);
            }
        }
        Destroy(gameObject);
    }

    void Update() {
        if (shell == null) return;
        float alarm = Mathf.Max(Mathf.Clamp01(1f - (Gap - armDistance) / (warnDistance - armDistance)) * 0.5f, spent ? 1f : armed);
        blink += Time.deltaTime * Mathf.Lerp(0.7f, 7f, alarm * alarm);
        float on = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(blink * Mathf.PI * 2f) * 0.5f + 0.5f), 3f);
        shell.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin((Time.time + phase) * 0.7f) * 9f);
        shell.Draw(outline, Vector2.zero, Color.Lerp(new Color(0.28f, 0.34f, 0.45f), JuiceVfx.Danger, 0.1f + 0.5f * on * alarm), Steel, Color.Lerp(Edge, JuiceVfx.Danger, alarm * (0.4f + 0.6f * on)), 0.14f);
        Color c = Color.Lerp(JuiceVfx.Amber, JuiceVfx.Danger, Mathf.Clamp01(alarm * 2f));
        lamp.transform.localScale = Vector3.one * (1.1f + 0.7f * on);
        lamp.color = JuiceVfx.Hdr(Color.Lerp(c, Color.white, 0.35f * on), 1f + 3.4f * on);
        halo.transform.localScale = Vector3.one * Mathf.Lerp(5f, 10f, on * (0.4f + alarm));
        halo.color = JuiceVfx.Hdr(c, 1.3f) * new Color(1f, 1f, 1f, (0.12f + 0.5f * alarm) * on);

        Vector2 top = (Vector2)transform.position + Vector2.down * 1.2f, foot = home + Vector2.down * chainLength;
        for (int i = 0; i < chain.positionCount; i++) {
            float u = i / (chain.positionCount - 1f);
            chain.SetPosition(i, Vector2.Lerp(top, foot, u) + Vector2.right * (Mathf.Sin(u * Mathf.PI) * Mathf.Sin(Time.time * 0.9f + phase) * 0.5f));
        }
    }

    void OnDrawGizmosSelected() {
        Gizmos.color = new Color(1f, 0.3f, 0.1f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawLine(transform.position, transform.position + Vector3.down * chainLength);
    }
}

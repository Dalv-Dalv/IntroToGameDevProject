using System.Collections.Generic;
using UnityEngine;

// A crack in the sea floor that erupts in a cycle: calm, then rumble (glow, thickening bubbles, shake), then a jet of hot water along
// the local up axis. The jet carries the ship without hurting it (a free lift) and throws and cooks enemies.
// Neutral on purpose: the crew can lure things into it.
public class ThermalVent : MonoBehaviour {
    enum Phase { Calm, Rumble, Erupt }

    [Header("Cycle (seconds)")]
    [SerializeField] float calmTime = 3.4f;
    [SerializeField] float rumbleTime = 1.4f;
    [SerializeField] float eruptTime = 2.2f;
    [SerializeField] float startOffset = 0f;

    [Header("Jet")]
    [SerializeField] float length = 34f;
    [SerializeField] float width = 9f;
    [Tooltip("Units per second the jet tries to carry the ship at")]
    [SerializeField] float shipSpeed = 17f;
    [SerializeField] float shipPull = 5f;
    [SerializeField] float enemySpeed = 24f;
    [SerializeField] float damage = 6f; // per tick, enemies only
    [SerializeField] float damageInterval = 0.2f;

    static readonly Color Hot = new(1f, 0.45f, 0.12f), Steam = new(0.75f, 0.95f, 1f);

    Phase phase = Phase.Calm;
    float timer, tick, power, bubbleDue;
    readonly List<Collider2D> hits = new();
    readonly HashSet<Rigidbody2D> done = new();
    SoftShape mound;
    SpriteRenderer crack, plume, column;
    readonly Vector2[] outline = new Vector2[22];

    public bool IsErupting => phase == Phase.Erupt;
    public Vector2 Direction => transform.up;

    void Start() {
        timer = calmTime * 0.5f + startOffset;
        mound = new SoftShape("Mound", transform, outline.Length, -8);
        crack = ProtoGlow.Halo("Crack", transform, -7);
        column = ProtoGlow.Sprite("Column", transform, JuiceVfx.JetSprite, -4);
        plume = ProtoGlow.Sprite("Plume", transform, JuiceVfx.JetSprite, -3);
        column.transform.localPosition = plume.transform.localPosition = new Vector3(0f, 0.8f, 0f);
        DrawMound();
    }

    void OnDestroy() => mound?.Release();

    void FixedUpdate() {
        if (!LevelGate.IsPlaying) return;
        timer -= Time.fixedDeltaTime;
        if (timer <= 0f) Next();
        power = Mathf.MoveTowards(power, phase == Phase.Erupt ? 1f : 0f, Time.fixedDeltaTime / (phase == Phase.Erupt ? 0.18f : 0.5f));
        if (power > 0.15f) Push();
    }

    void Next() {
        switch (phase) {
            case Phase.Calm:
                phase = Phase.Rumble;
                timer = rumbleTime;
                if (ProtoGlow.OnScreen(transform.position)) JuiceAudio.Play(Sfx.Charge, transform.position, 0.9f, 0.35f);
                break;
            case Phase.Rumble:
                phase = Phase.Erupt;
                timer = eruptTime;
                Burst();
                break;
            default:
                phase = Phase.Calm;
                timer = calmTime * Random.Range(0.85f, 1.15f);
                break;
        }
    }

    void Burst() {
        Vector2 at = (Vector2)transform.position + Direction * 1.5f;
        if (!ProtoGlow.OnScreen(at, 20f)) return;
        JuiceAudio.Play(Sfx.Boost, at, 1f, 0.6f);
        JuiceVfx.Flash(at, 9f, JuiceVfx.Hdr(Hot, 2.6f), 0.25f);
        JuiceVfx.Ring(at, 1f, 9f, JuiceVfx.Hdr(Color.Lerp(Hot, Color.white, 0.4f), 2.4f), 0.4f, 0.3f);
        JuiceVfx.Debris(at, Direction, 50f, 10, 26f, new Color(0.16f, 0.14f, 0.18f), 0.5f, 1f);
        JuiceVfx.Blast(at, 0.9f);
        if (ProtoGlow.OnScreen(at)) JuiceCamera.Shake(0.34f);
    }

    void Push() {
        Vector2 up = Direction, mid = (Vector2)transform.position + up * (length * 0.5f);
        var filter = new ContactFilter2D { useTriggers = true, useLayerMask = true, layerMask = (1 << 8) | (1 << 13) };
        Physics2D.OverlapBox(mid, new Vector2(width, length), transform.eulerAngles.z, filter, hits);
        tick -= Time.fixedDeltaTime;
        bool hurt = tick <= 0f;
        if (hurt) tick = damageInterval;
        done.Clear();
        foreach (var col in hits) {
            var rb = col.attachedRigidbody;
            if (rb == null || !done.Add(rb)) continue;
            float along = Vector2.Dot(rb.position - (Vector2)transform.position, up);
            float strength = power * Mathf.Clamp01(1.25f - along / length);
            if (rb.gameObject.layer == 8) {
                // Pull the ship's speed along the jet up to shipSpeed; steering sideways stays free
                float lack = shipSpeed * strength - Vector2.Dot(rb.linearVelocity, up);
                if (lack > 0f) rb.AddForce(up * (lack * shipPull * rb.mass));
                continue;
            }
            if (rb.bodyType == RigidbodyType2D.Dynamic) {
                if (rb.TryGetComponent(out EnemyMover mover)) mover.PauseSteering(0.15f);
                Vector2 side = new Vector2(-up.y, up.x) * ((Mathf.PerlinNoise(Time.time * 3f, rb.position.x) - 0.5f) * 10f);
                rb.linearVelocity = Vector2.Lerp(rb.linearVelocity, up * (enemySpeed * strength) + side, 0.3f);
            }
            if (hurt && DamageUtil.TryGetDamageable(col, out var target)) target.DealDamage(new DamageInfo(damage, DamageType.Explosion, null, gameObject));
        }
    }

    // ---------- Looks ----------

    void Update() {
        Vector2 at = transform.position, up = Direction;
        bool near = ProtoGlow.OnScreen(at + up * length * 0.4f, length * 0.6f);
        float warm = phase switch {
            Phase.Calm => 0.12f + 0.06f * Mathf.Sin(Time.time * 1.6f + at.x),
            Phase.Rumble => Mathf.Lerp(0.25f, 1f, 1f - timer / rumbleTime),
            _ => 1f,
        };
        float shiver = phase == Phase.Rumble ? Mathf.Sin(Time.time * 55f) * 0.05f * warm : 0f;
        crack.transform.localScale = new Vector3(4.5f + 3f * warm, 2.4f + 2f * warm, 1f);
        crack.transform.localPosition = new Vector3(shiver, 0.9f, 0f);
        crack.color = JuiceVfx.Hdr(Hot, 0.8f + 3f * warm) * new Color(1f, 1f, 1f, 0.35f + 0.6f * warm);

        // Two stacked plumes: a wide pale column of water and a hot core that gives out sooner
        bool jet = power > 0.01f && near;
        column.enabled = plume.enabled = jet;
        if (jet) {
            float flutter = 1f + 0.06f * Mathf.Sin(Time.time * 23f) + 0.04f * Mathf.Sin(Time.time * 41f);
            column.transform.localScale = new Vector3(width * 3.2f * flutter, length * 1.05f * power, 1f);
            column.color = JuiceVfx.Hdr(Color.Lerp(Steam, JuiceVfx.Aqua, 0.5f), 1.1f) * new Color(1f, 1f, 1f, 0.5f * power);
            plume.transform.localScale = new Vector3(width * 1.1f / flutter, length * 0.62f * power, 1f);
            plume.color = JuiceVfx.Hdr(Hot, 2.1f) * new Color(1f, 1f, 1f, 0.6f * power);
        }
        if (!near || Time.deltaTime <= 0f) return;

        Vector2 side = new(up.y, -up.x);
        bubbleDue += Time.deltaTime * (phase == Phase.Calm ? 3f : phase == Phase.Rumble ? 45f * warm : 95f);
        while (bubbleDue >= 1f) {
            bubbleDue -= 1f;
            bool erupt = phase == Phase.Erupt;
            Vector2 p = at + up * (erupt ? Random.Range(0.5f, length * 0.35f) : 0.8f) + side * (Random.Range(-0.5f, 0.5f) * (erupt ? width * 0.75f : 1.6f));
            float speed = erupt ? Random.Range(22f, 38f) : Random.Range(3f, 9f);
            JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, up, erupt ? 14f : 30f, 1, speed, Steam, Random.Range(0.3f, erupt ? 1.1f : 0.7f), Random.Range(0.7f, 1.5f));
            if (erupt && Random.value < 0.35f) JuiceVfx.Emit(JuiceVfx.Layer.Motes, p, up, 18f, 1, speed, Hot, Random.Range(0.4f, 0.8f), 0.8f);
        }
        if (phase == Phase.Rumble && ProtoGlow.OnScreen(at, 0f)) JuiceCamera.Shake(0.1f * warm);
    }

    void DrawMound() {
        for (int i = 0; i < outline.Length; i++) {
            float x = Mathf.Lerp(3.6f, -3.6f, i / (outline.Length - 1f));
            float lip = Mathf.Exp(-Mathf.Pow((Mathf.Abs(x) - 0.95f) / 0.8f, 2f)) * 1.5f;
            float y = Mathf.Max(0f, 1f - Mathf.Abs(x) / 3.6f) * 0.9f + lip + (Mathf.PerlinNoise(x * 1.7f + transform.position.x, 4.2f) - 0.5f) * 0.45f;
            outline[i] = new Vector2(x, i == 0 || i == outline.Length - 1 ? -0.8f : y);
        }
        mound.Draw(outline, new Vector2(0f, 0.1f), new Color(0.62f, 0.28f, 0.16f), new Color(0.15f, 0.17f, 0.23f), new Color(0.65f, 0.4f, 0.34f), 0.16f);
    }

    void OnDrawGizmos() {
        Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.6f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(new Vector3(0f, length * 0.5f, 0f), new Vector3(width, length, 0f));
    }
}

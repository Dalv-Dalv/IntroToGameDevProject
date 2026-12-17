using System.Collections.Generic;
using UnityEngine;

// A wall of crystal that closes a passage. Solid for the ship (layer Default, so it's a wall like any other), but turrets can
// shatter it: the more it is hurt, the brighter its cracks. Opens a shortcut or a side chamber.
// Setup: this object = BoxCollider2D on Default. Child "HitZone" = slightly bigger trigger on the Enemy layer with the
// Damageable, because ship shots only hurt that layer (a shot reaches the trigger just before the wall).
[RequireComponent(typeof(BoxCollider2D))]
public class BrittleCrystal : MonoBehaviour {
    [SerializeField] Damageable health;
    [SerializeField] Color color = new(0.25f, 0.85f, 1f);
    [SerializeField] Color crackColor = new(1f, 0.8f, 0.4f);

    class Shard { public SoftShape shape; public Vector2[] points; public Vector2 center; public float tone, phase; }

    readonly List<Shard> shards = new();
    readonly List<SpriteRenderer> cracks = new();
    SpriteRenderer glow;
    Vector2 size;
    float flash;

    void Start() {
        size = GetComponent<BoxCollider2D>().size;
        ProtoGlow.Identity(health.gameObject, color, 1.3f);
        health.OnDamaged += HandleDamaged;
        health.OnDied += HandleDied;
        glow = ProtoGlow.Halo("Glow", transform, -8);
        glow.transform.localScale = new Vector3(size.x * 5f, size.y * 1.5f, 1f);

        // Three rows of long crystals, dense enough to look like a wall. The front one is brighter and smaller
        var rng = new System.Random(Mathf.RoundToInt(transform.position.x * 31f + transform.position.y * 17f));
        float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        int rows = Mathf.CeilToInt(size.y / 2.1f);
        for (int layer = 0; layer < 3; layer++) {
            for (int i = 0; i < rows; i++) {
                float length = size.x * R(1.1f, 1.9f) * (1f - 0.16f * layer), half = R(1.2f, 2f) * (1f - 0.22f * layer);
                Vector2 dir = Quaternion.Euler(0f, 0f, R(-52f, 52f) + (i % 2 == 0 ? 0f : 180f)) * Vector2.right, side = new(-dir.y, dir.x);
                Vector2 c = new(R(-0.2f, 0.2f) * size.x, ((i + R(0.1f, 0.9f)) / rows - 0.5f) * size.y);
                var points = new[] {
                    c - dir * length * 0.6f, c - dir * length * 0.35f + side * half, c + dir * length * 0.3f + side * half * 0.9f,
                    c + dir * length * 0.68f, c + dir * length * 0.35f - side * half, c - dir * length * 0.4f - side * half * 0.8f,
                };
                shards.Add(new Shard { shape = new SoftShape("Shard", transform, points.Length, -7 + layer), points = points, center = c + side * half * R(0.2f, 0.6f) + dir * length * R(-0.15f, 0.25f), tone = R(0.25f, 0.6f) + 0.2f * layer, phase = R(0f, 6f) });
            }
        }
        for (int i = 0; i < 7; i++) {
            var s = ProtoGlow.Halo("Crack", transform, -4);
            s.transform.localPosition = new Vector3(R(-0.4f, 0.4f) * size.x, ((i + R(0f, 1f)) / 7f - 0.5f) * size.y, 0f);
            s.transform.localRotation = Quaternion.Euler(0f, 0f, R(0f, 180f));
            cracks.Add(s);
        }
    }

    void OnDestroy() {
        foreach (var s in shards) s.shape.Release();
    }

    void HandleDamaged(DamageInfo hit) {
        flash = 1f;
        if (Random.value < 0.3f) JuiceAudio.Play(Sfx.ShieldBlock, transform.position, 0.45f, Random.Range(1.5f, 1.9f));
        Vector2 at = hit.sourcePos ?? transform.position;
        JuiceVfx.Debris(at, (at - (Vector2)transform.position).normalized, 120f, 2, 12f, Color.Lerp(color, Color.white, 0.4f), 0.3f, 0.7f);
    }

    void HandleDied() {
        JuiceAudio.Play(Sfx.ShieldScrape, transform.position, 1f, 1.2f);
        JuiceAudio.Play(Sfx.ShieldBlock, transform.position, 1f, 0.7f);
        JuiceTime.SlowMo(0.35f, 0.4f, 0.25f);
        JuiceCamera.Shake(0.55f);
        for (int i = 0; i < 14; i++) {
            Vector2 p = transform.TransformPoint(new Vector2(Random.Range(-0.5f, 0.5f) * size.x, Random.Range(-0.5f, 0.5f) * size.y));
            JuiceVfx.Debris(p, Vector2.zero, 360f, 4, 20f, Color.Lerp(color, Color.white, Random.Range(0.1f, 0.6f)), Random.Range(0.4f, 0.9f), 1.3f);
            JuiceVfx.Burst(p, Vector2.zero, 360f, 5, 26f, color, 0.45f, 0.6f);
            JuiceVfx.Motes(p, 3, i % 3 == 0 ? crackColor : color, 1.5f);
        }
        JuiceVfx.Ring(transform.position, 2f, size.y * 0.7f, JuiceVfx.Hdr(Color.Lerp(color, Color.white, 0.4f), 2.4f), 0.5f, 0.3f);
        JuiceVfx.Blast(transform.position, 1.1f);
        Destroy(gameObject);
    }

    void Update() {
        if (!ProtoGlow.OnScreen(transform.position, size.y)) return;
        float hurt = 1f - health.Health / health.MaxHealth, t = Time.time;
        flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 6f);
        foreach (var s in shards) {
            float shimmer = 0.82f + 0.18f * Mathf.Sin(t * 1.3f + s.phase);
            Color body = Color.Lerp(new Color(0.06f, 0.18f, 0.36f), color * 0.7f, s.tone * shimmer);
            body = Color.Lerp(body, Color.white, flash * 0.35f);
            body.a = 0.9f;
            Color rim = Color.Lerp(Color.Lerp(color, Color.white, 0.35f), crackColor, hurt * 0.7f) * shimmer;
            rim.a = 1f;
            s.shape.Draw(s.points, s.center, ProtoGlow.Fade(Color.Lerp(body, Color.Lerp(color, Color.white, 0.25f), 0.18f + 0.45f * s.tone), 0.92f), body, rim, 0.11f + 0.1f * hurt, 0.04f);
        }
        for (int i = 0; i < cracks.Count; i++) {
            // One crack after another lights up as it weakens
            float k = Mathf.Clamp01(hurt * cracks.Count - i * 0.75f), flicker = 0.75f + 0.25f * Mathf.Sin(t * 9f + i * 2f);
            cracks[i].transform.localScale = new Vector3(size.x * (0.6f + 0.9f * k), 0.35f + 0.25f * k, 1f);
            cracks[i].color = JuiceVfx.Hdr(Color.Lerp(crackColor, Color.white, 0.3f * flash), 3.2f * flicker) * new Color(1f, 1f, 1f, k);
        }
        glow.color = JuiceVfx.Hdr(Color.Lerp(color, crackColor, hurt * 0.6f), 0.9f) * new Color(1f, 1f, 1f, 0.2f + 0.14f * hurt + 0.25f * flash);
    }
}

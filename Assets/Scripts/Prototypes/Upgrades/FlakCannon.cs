using UnityEngine;

// Flak: slow shells that burst by themselves next to the first enemy. Forgives bad aim, cleans up groups, and since the burst can go off
// behind a shellback, it gets around armor. Weak against one big target.
public class FlakCannon : TurretVariant {
    [SerializeField] float cooldown = 0.55f;
    [SerializeField] float damage = 30f, edgeDamage = 0.5f, radius = 4.2f;
    [SerializeField] float shellSpeed = 27f, range = 24f, fuse = 2.2f; // fuse: bursts this close to an enemy

    float readyAt;

    void Update() {
        if (!LevelGate.IsPlaying || !Weapon.TriggerHeld || Time.time < readyAt) return;
        readyAt = Time.time + cooldown;
        var shell = new GameObject("FlakShell") { layer = 15 }.AddComponent<FlakShell>();
        shell.Launch(Tip, Weapon.AimDirection, shellSpeed, range, fuse, at => Burst(at));
        Recoil();
        JuiceAudio.Play(Sfx.Shoot, Tip, 1f, 0.55f);
        JuiceCamera.Kick(-Weapon.AimDirection, 0.3f);
        JuiceVfx.Bubbles(Tip, 4, 0.6f, 0.5f);
    }

    void Burst(Vector2 at) {
        if (!LevelGate.IsPlaying) return;
        int hit = Blast(at, radius, damage, edgeDamage, ShipObject);
        Color c = FlakShell.Glow;
        JuiceVfx.Flash(at, 6f, JuiceVfx.Hdr(Color.Lerp(c, Color.white, 0.4f), 3f), 0.16f);
        JuiceVfx.Ring(at, 0.6f, radius, JuiceVfx.Hdr(c, 2.6f), 0.28f, 0.28f); // exactly the area that hurts
        JuiceVfx.Burst(at, Vector2.zero, 360f, 16, 26f, Color.Lerp(c, Color.white, 0.3f), 0.45f, 0.3f);
        JuiceVfx.Bubbles(at, 9, 2f, 0.7f);
        JuiceAudio.Play(Sfx.EnemyDie, at, 0.55f, Random.Range(1.35f, 1.6f));
        JuiceCamera.Shake(hit > 1 ? 0.3f : 0.2f);
    }
}

// Flies straight, bursts near an enemy, on a wall or at the end of its range
public class FlakShell : MonoBehaviour {
    public static readonly Color Glow = new(0.72f, 1f, 0.5f); // ship fire stays on the green-blue side, red is the enemy's

    Vector2 direction;
    float speed, left, fuse;
    System.Action<Vector2> burst;
    SpriteRenderer halo, core;
    LineRenderer trail;

    public void Launch(Vector2 from, Vector2 dir, float speed, float range, float fuse, System.Action<Vector2> burst) {
        transform.position = from;
        direction = dir;
        (this.speed, left, this.fuse, this.burst) = (speed, range, fuse, burst);
        halo = ProtoGlow.Halo("Halo", transform, 4);
        halo.transform.localScale = Vector3.one * 2.6f;
        halo.color = JuiceVfx.Hdr(Glow, 1.5f) * new Color(1f, 1f, 1f, 0.6f);
        core = ProtoGlow.Halo("Core", transform, 5);
        core.color = JuiceVfx.Hdr(Color.Lerp(Glow, Color.white, 0.5f), 4f);
        trail = ProtoGlow.Line("Trail", transform, 2, 0.55f, 1.8f, 3);
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
        trail.startColor = ProtoGlow.Fade(Glow, 0.8f);
        trail.endColor = ProtoGlow.Fade(Glow, 0f);
        Move(0f);
    }

    void FixedUpdate() {
        if (!LevelGate.IsPlaying) return;
        float step = speed * Time.fixedDeltaTime;
        Vector2 at = transform.position;
        bool end = false;
        foreach (var h in Physics2D.CircleCastAll(at, 0.3f, direction, step, (1 << 0) | (1 << 6))) {
            if (h.collider.isTrigger) continue;
            step = Mathf.Min(step, h.distance);
            end = true;
        }
        Move(step);
        left -= step;
        if (!end && left > 0f && Physics2D.OverlapCircle(transform.position, fuse, 1 << 13) == null) return;
        burst?.Invoke(transform.position);
        Destroy(gameObject);
    }

    void Move(float step) {
        transform.position += (Vector3)(direction * step);
        trail.SetPosition(0, transform.position);
        trail.SetPosition(1, transform.position - (Vector3)(direction * 2.6f));
    }

    void Update() => core.transform.localScale = Vector3.one * (0.9f + 0.35f * Mathf.Sin(Time.time * 40f)); // a fuse that fizzes
}

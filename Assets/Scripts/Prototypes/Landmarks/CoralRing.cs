using UnityEngine;

// A hoop of glowing coral the ship just fits through. Every ring throws it forward, and rings taken in a row play a rising scale.
// The flow is the object's right axis, but it works both ways. Half of the hoop is drawn in front of the ship, half behind it.
public class CoralRing : MonoBehaviour {
    [SerializeField] float radius = 12.5f;
    [SerializeField] float speed = 27f;      // the ship leaves at least this fast
    [SerializeField] float regrow = 5f;
    [SerializeField] Color color = new(1f, 0.42f, 0.78f);

    const int Points = 25, Buds = 14;
    const float Lean = 0.24f, ChainTime = 3.5f; // Lean: how wide the hoop looks from the side
    static readonly float[] Scale = { 1f, 1.125f, 1.25f, 1.5f, 1.6667f, 2f };

    static int chain;
    static float lastTaken = -10f;
    public static int Chain => chain;

    LineRenderer front, back;
    readonly SpriteRenderer[] buds = new SpriteRenderer[Buds];
    readonly float[] size = new float[Buds];
    float before, takenAt = -10f;
    bool tracking;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        chain = 0;
        lastTaken = -10f;
    }

    void Start() {
        front = ProtoGlow.Line("Front", transform, Points, 0.75f, 1.8f, 9);
        back = ProtoGlow.Line("Back", transform, Points, 0.5f, 1.1f, -9);
        for (int i = 0; i < Buds; i++) {
            buds[i] = ProtoGlow.Halo("Bud", transform, i < Buds / 2 ? 10 : -8);
            size[i] = Random.Range(1.1f, 2.1f);
        }
    }

    void FixedUpdate() {
        var ship = LevelGate.Ship;
        if (ship == null) { tracking = false; return; }
        Vector2 local = transform.InverseTransformPoint(ship.position);
        bool crossed = tracking && Mathf.Abs(local.y) < radius - 6f && before * local.x <= 0f && Mathf.Abs(before - local.x) < 5f && before != local.x;
        float way = local.x - before;
        before = local.x;
        tracking = true;
        if (!crossed || Time.time < takenAt + regrow) return;
        Take(ship, (Vector2)transform.right * Mathf.Sign(way));
    }

    void Take(Rigidbody2D ship, Vector2 way) {
        chain = Time.time < lastTaken + ChainTime ? chain + 1 : 0;
        lastTaken = takenAt = Time.time;
        float along = Vector2.Dot(ship.linearVelocity, way);
        ship.linearVelocity += way * Mathf.Max(0f, speed - along);
        Vector2 at = transform.position;
        for (int i = 0; i < Buds; i++) JuiceVfx.Burst(buds[i].transform.position, way, 70f, 3, 20f, Color.Lerp(color, Color.white, 0.35f), 0.4f, 0.5f);
        JuiceVfx.GlowRing(at, radius * 0.7f, radius * 1.3f, JuiceVfx.Hdr(color, 1.5f), 0.45f);
        JuiceVfx.Bubbles(at, 14, 6f, 0.8f);
        JuiceAudio.PlaySteady(Sfx.Chime, at, 1f, Scale[Mathf.Min(chain, Scale.Length - 1)]);
        JuiceAudio.PlaySteady(Sfx.Boost, at, 0.6f, 1.15f);
        JuiceCamera.Surge(way);
    }

    void Update() {
        if (!ProtoGlow.OnScreen(transform.position, 14f)) return;
        float t = Time.time, grown = Mathf.Clamp01((t - takenAt) / regrow);
        grown = takenAt < 0f ? 1f : grown * grown;
        float glow = Mathf.Lerp(0.12f, 1f, grown), breathe = 1f + 0.015f * Mathf.Sin(t * 1.7f);
        for (int i = 0; i < Points; i++) {
            float a = Mathf.PI * (i / (Points - 1f) - 0.5f); // bottom to top
            front.SetPosition(i, On(a, -1f, breathe));
            back.SetPosition(i, On(a, 1f, breathe));
        }
        Color c = Color.Lerp(color, Color.white, 0.12f);
        front.startColor = front.endColor = ProtoGlow.Fade(c, 0.9f * glow);
        back.startColor = back.endColor = ProtoGlow.Fade(c, 0.45f * glow);
        for (int i = 0; i < Buds; i++) {
            bool near = i < Buds / 2;
            float u = (i % (Buds / 2) + 0.5f) / (Buds / 2), wave = 0.75f + 0.25f * Mathf.Sin(t * 4f - u * 6f); // light runs around it
            buds[i].transform.position = On(Mathf.PI * (u - 0.5f), near ? -1f : 1f, breathe);
            buds[i].transform.localScale = Vector3.one * (size[i] * (near ? 1.25f : 0.8f) * Mathf.Lerp(0.4f, 1f, grown));
            buds[i].color = JuiceVfx.Hdr(Color.Lerp(color, Color.white, 0.25f), (near ? 2.4f : 1.2f) * wave * glow) * new Color(1f, 1f, 1f, 0.9f * glow);
        }
    }

    Vector3 On(float angle, float side, float scale) => transform.TransformPoint(new Vector3(side * Mathf.Cos(angle) * radius * Lean, Mathf.Sin(angle) * radius, 0f) * scale);
}

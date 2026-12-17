using UnityEngine;

// A floating repair kit: touch it with the ship and the hull gets welded. Trigger collider on the Pickup layer.
// Not a Pickup: that one carries resources for the Light system's IResourceReceiver, this only heals.
[RequireComponent(typeof(Collider2D), typeof(Rigidbody2D))]
public class WeldCanister : MonoBehaviour {
    [SerializeField] float heal = 40f;
    [SerializeField] float magnetRadius = 5f;   // to the hull
    [SerializeField] float magnetSpeed = 12f;

    static readonly Color Mint = new(0.45f, 1f, 0.72f);

    Rigidbody2D body;
    Vector2 home;
    float phase, pull;
    bool used;
    SoftShape can, cross;
    SpriteRenderer halo;
    readonly Vector2[] canLine = new Vector2[16];
    static readonly Vector2[] Cross = {
        new(-0.2f, 0.62f), new(0.2f, 0.62f), new(0.2f, 0.2f), new(0.62f, 0.2f), new(0.62f, -0.2f), new(0.2f, -0.2f),
        new(0.2f, -0.62f), new(-0.2f, -0.62f), new(-0.2f, -0.2f), new(-0.62f, -0.2f), new(-0.62f, 0.2f), new(-0.2f, 0.2f),
    };

    void Start() {
        body = GetComponent<Rigidbody2D>();
        home = body.position;
        phase = Random.value * 10f;
        halo = ProtoGlow.Halo("Halo", transform, 4);
        can = new SoftShape("Can", transform, canLine.Length, 5);
        cross = new SoftShape("Cross", transform, Cross.Length, 6, SoftShape.Cut(Cross));
        for (int i = 0; i < canLine.Length; i++) { // rounded box
            float a = (i + 0.5f) * Mathf.PI * 2f / canLine.Length, c = Mathf.Cos(a), s = Mathf.Sin(a);
            canLine[i] = new Vector2(Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.45f) * 1.05f, Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.45f) * 1.25f);
        }
    }

    void OnDestroy() {
        can?.Release();
        cross?.Release();
    }

    void FixedUpdate() {
        var ship = LevelGate.Ship;
        if (ship == null || used) return;
        Vector2 at = body.position, hull = ship.ClosestPoint(at);
        if (Vector2.Distance(at, hull) < magnetRadius) {
            pull = Mathf.MoveTowards(pull, magnetSpeed, 30f * Time.fixedDeltaTime);
            body.MovePosition(Vector2.MoveTowards(at, ship.position, pull * Time.fixedDeltaTime));
        } else {
            body.MovePosition(home + Vector2.up * (Mathf.Sin(Time.time * 1.3f + phase) * 0.5f));
        }
    }

    void OnTriggerEnter2D(Collider2D other) {
        if (used || other.attachedRigidbody != LevelGate.Ship || LevelGate.Ship == null) return;
        used = true;
        JuiceVfx.Burst(transform.position, Vector2.zero, 360f, 22, 24f, Mint, 0.45f, 0.5f);
        JuiceVfx.GlowRing(transform.position, 0.5f, 4f, JuiceVfx.Hdr(Mint, 2f), 0.4f);
        HullWeld.Begin(LevelGate.Ship, heal);
        Destroy(gameObject);
    }

    void LateUpdate() {
        float t = Time.time + phase, beat = 0.85f + 0.15f * Mathf.Sin(t * 3f);
        can.transform.localRotation = cross.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.9f) * 12f);
        can.Draw(canLine, Vector2.zero, new Color(0.35f, 0.42f, 0.5f), new Color(0.14f, 0.18f, 0.26f), Color.Lerp(Mint, Color.white, 0.3f), 0.14f);
        cross.Draw(Cross, Vector2.zero, Color.Lerp(Mint, Color.white, 0.5f), Mint, Color.white, 0.05f, 0.04f);
        halo.transform.localScale = Vector3.one * (6.5f * beat);
        halo.color = JuiceVfx.Hdr(Mint, 1.1f) * new Color(1f, 1f, 1f, 0.4f * beat);
    }
}

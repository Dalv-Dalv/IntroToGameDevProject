using UnityEngine;

// Base for the procedurally drawn creatures: hit flash, a private clock, and the hidden sprite that tells JuiceCoordinator their
// color and size. Looks only: behaviors never read these. Replace a whole creature's art by swapping this one component.
public abstract class CreatureVisual : MonoBehaviour {
    [SerializeField] protected Color glow = new(0.3f, 0.9f, 1f);
    [Tooltip("Size of the hit and death effects")]
    [SerializeField] protected float effectRadius = 1.4f;

    protected Rigidbody2D Body { get; private set; }
    protected Damageable Health { get; private set; }
    protected EnemyBrain Brain { get; private set; }
    protected float Clock { get; private set; } // own phase, so a group never moves in step
    protected float Flash { get; private set; }  // 1 right after a hit
    protected float Hurt => Health != null ? 1f - Health.Health / Health.MaxHealth : 0f;

    protected virtual void Start() {
        Body = GetComponent<Rigidbody2D>();
        Health = GetComponent<Damageable>();
        Brain = GetComponent<EnemyBrain>();
        Clock = Random.value * 20f;
        ProtoGlow.Identity(gameObject, glow, effectRadius);
        if (Health != null) Health.OnDamaged += HandleDamaged;
        Build();
    }

    void HandleDamaged(DamageInfo hit) => Flash = 1f;

    void LateUpdate() {
        float dt = Time.deltaTime; // holds still during hitstop
        Clock += dt;
        Flash = Mathf.MoveTowards(Flash, 0f, dt * 7f);
        Draw(dt);
    }

    protected abstract void Build();
    protected abstract void Draw(float dt);

    protected Color Lit(Color c, float strength = 0.75f) {
        Color r = Color.Lerp(c, Color.white, Flash * strength);
        r.a = c.a;
        return r;
    }

    protected static Vector2 Dir(float degrees) => new(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
}

// A soft trailing strand (tentacle): every joint eases toward where the one before it points, later the further down the chain, so
// the strand lags, curls and settles. Drawn as one glowing line.
public class SoftRope {
    readonly Vector2[] at;
    readonly float segment;
    public readonly LineRenderer Line;
    bool placed;

    public SoftRope(string name, Transform parent, int points, float length, float width, float glow, int order) {
        at = new Vector2[points];
        segment = length / (points - 1);
        Line = ProtoGlow.Line(name, parent, points, width, glow, order);
        Line.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.6f, 0.6f), new Keyframe(1f, 0.15f));
    }

    // dir = where it streams; sway = degrees of waving at the tip; stiff = how fast the root half obeys (per second)
    public void Update(Vector2 root, Vector2 dir, float stiff, float sway, float clock, float dt, float stretch = 1f) {
        float seg = segment * stretch;
        if (!placed || (at[0] - root).sqrMagnitude > 400f) { // first frame or a teleport
            for (int i = 0; i < at.Length; i++) at[i] = root + dir * (seg * i);
            placed = true;
        }
        at[0] = root;
        Vector2 heading = dir;
        for (int i = 1; i < at.Length; i++) {
            float u = i / (at.Length - 1f);
            Vector2 wave = Quaternion.Euler(0f, 0f, Mathf.Sin(clock * 2.1f - u * 4.5f) * sway * (0.35f + 0.65f * u)) * heading;
            at[i] = Vector2.Lerp(at[i], at[i - 1] + wave * seg, 1f - Mathf.Exp(-stiff * Mathf.Lerp(1f, 0.35f, u) * dt));
            Vector2 d = at[i] - at[i - 1];
            d = d.sqrMagnitude > 1e-8f ? d.normalized : heading;
            at[i] = at[i - 1] + d * seg;
            heading = Vector2.Lerp(d, dir, 0.25f).normalized;
        }
        for (int i = 0; i < at.Length; i++) Line.SetPosition(i, at[i]);
    }
}

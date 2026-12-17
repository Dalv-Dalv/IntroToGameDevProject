using UnityEngine;

// One link of the Leviathan: a kinematic trigger on the Enemy layer that follows the body.
// - Armor (no Damageable): stops bolts with sparks.
// - Node (Damageable + ProjectileLauncher): a weak spot that also spits orbs. Once destroyed, shots pass through the link.
// - Head (Damageable): only takes damage while its core is exposed, otherwise it's armor too.
// An IDamageable that sits above the Damageable, like ShellbackArmor.
[DefaultExecutionOrder(-20)] // ready before Leviathan looks at its links
[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
public class LeviathanPart : MonoBehaviour, IDamageable {
    public enum Kind { Armor, Node, Head }

    public Kind kind;

    [SerializeField] float reflectedBonus = 35f;

    public Rigidbody2D Body { get; private set; }
    public CircleCollider2D Shape { get; private set; }
    public Damageable Health { get; private set; }      // null on armor
    public ProjectileLauncher Launcher { get; private set; }
    public bool Open { get; set; }                       // head only
    public bool Alive => Health != null && !Health.IsDead;
    public float Flash { get; private set; }
    public float Radius => Shape.radius;

    void Awake() {
        Body = GetComponent<Rigidbody2D>();
        Shape = GetComponent<CircleCollider2D>();
        Health = GetComponent<Damageable>();
        Launcher = GetComponent<ProjectileLauncher>();
        Open = kind != Kind.Head;
        if (Health == null) return;
        ProtoGlow.Identity(gameObject, JuiceVfx.Jelly, kind == Kind.Head ? 2f : 0.85f);
        Health.OnDamaged += _ => Flash = 1f;
        Health.OnDied += () => Shape.enabled = false;
    }

    void OnEnable() => ReflectedShots.Listen(HandleReflected);
    void OnDisable() => ReflectedShots.Ignore(HandleReflected);

    void Update() => Flash = Mathf.MoveTowards(Flash, 0f, Time.deltaTime * 7f);

    public void DealDamage(DamageInfo hit) {
        if (kind != Kind.Armor && Open) {
            Health.DealDamage(hit);
            return;
        }
        if ((hit.type & DamageType.Projectile) == 0) return;
        Vector2 at = hit.sourcePos ?? Body.position;
        ShellbackArmor.Clang(at, (at - Body.position).normalized);
    }

    // Its own orbs, thrown back, hurt much more than a bolt
    void HandleReflected(Projectile shot, Collider2D other) {
        if (other != Shape || kind == Kind.Armor || !Open || !Alive) return;
        Health.DealDamage(new DamageInfo(reflectedBonus, DamageType.Projectile, shot.transform.position, shot.Owner));
        JuiceVfx.Impact(Body.position, Vector2.zero, JuiceVfx.Turquoise, 1.5f);
    }
}

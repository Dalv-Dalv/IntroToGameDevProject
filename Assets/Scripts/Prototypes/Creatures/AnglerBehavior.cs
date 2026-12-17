using UnityEngine;

// Angler Stalker, engaged: hangs in the dark behind a lure that looks like a Light orb. When the hull comes close enough (the brain's
// detect radius) it lights up, rears back, and lunges. Then it's spent and slow for a moment, the time to shoot it, and slips away to
// wait somewhere else.
public class AnglerBehavior : EnemyBehavior {
    public enum Phase { Lurk, RearUp, Lunge, Spent, Slip }

    [SerializeField] float triggerDistance = 8.5f;  // hull to body
    [SerializeField] float rearTime = 0.65f;
    [SerializeField] float lungeSpeed = 27f;
    [SerializeField] float lungeTime = 0.75f;
    [SerializeField] float spentTime = 1.7f;
    [SerializeField] float slipDistance = 17f;      // where it lies in wait again
    [SerializeField] float slipSpeed = 7f;
    [SerializeField] float slipTime = 3.5f;

    ContactDamage bite;
    float timer;
    Vector2 lungeDir = Vector2.right, slipDir;

    public Phase State { get; private set; } = Phase.Lurk;
    public float Progress { get; private set; } // of RearUp and Lunge, 0 to 1
    public Vector2 Facing { get; private set; } = Vector2.right;

    public override bool HoldAggro => State != Phase.Lurk;

    protected override void Awake() {
        base.Awake();
        bite = GetComponent<ContactDamage>();
        if (bite != null) {
            bite.enabled = false;
            bite.OnHit += (_, _) => { if (State == Phase.Lunge) Go(Phase.Spent); };
        }
        Facing = Random.value < 0.5f ? Vector2.left : Vector2.right;
    }

    void Go(Phase next) {
        State = next;
        timer = 0f;
        Progress = 0f;
        if (bite != null) bite.enabled = next == Phase.Lunge;
    }

    public override void OnDisengage() => Go(Phase.Lurk);

    public override void TickEngaged() {
        timer += Time.fixedDeltaTime;
        Vector2 toShip = (Brain.Ship.position - Body.position).normalized;
        switch (State) {
            case Phase.Lurk:
                Mover.SetDesiredVelocity(new Vector2(0f, Mathf.Sin(Time.time * 0.8f) * 0.5f), 4f);
                Look(toShip, 1.5f);
                if (Brain.HullDistance < triggerDistance) Go(Phase.RearUp);
                break;
            case Phase.RearUp:
                Progress = Mathf.Clamp01(timer / rearTime);
                Look(toShip, 12f);
                Mover.SetDesiredVelocity(-Facing * 4f * (1f - Progress), 30f);
                if (Progress < 1f) break;
                // Aims where the ship will be, but only half the way: a boost still gets out
                Vector2 ahead = Brain.Ship.position + Brain.Ship.linearVelocity * 0.25f;
                lungeDir = (ahead - Body.position).normalized;
                Go(Phase.Lunge);
                break;
            case Phase.Lunge:
                Progress = Mathf.Clamp01(timer / lungeTime);
                Facing = lungeDir;
                Mover.SetDesiredVelocity(lungeDir * (lungeSpeed * (1f - 0.6f * Progress)), 160f);
                if (Progress >= 1f) Go(Phase.Spent);
                break;
            case Phase.Spent:
                Mover.SetDesiredVelocity(-Facing * 1.5f, 18f);
                if (timer < spentTime) break;
                slipDir = Quaternion.Euler(0f, 0f, Random.Range(-70f, 70f)) * -toShip;
                Go(Phase.Slip);
                break;
            case Phase.Slip:
                Look(slipDir, 4f);
                Mover.SetDesiredVelocity(slipDir * slipSpeed, 9f);
                if (Brain.HullDistance > slipDistance || timer > slipTime) Go(Phase.Lurk);
                break;
        }
    }

    void Look(Vector2 dir, float speed) {
        Vector2 f = Vector2.Lerp(Facing, dir, 1f - Mathf.Exp(-speed * Time.fixedDeltaTime));
        if (f.sqrMagnitude > 1e-4f) Facing = f.normalized;
    }
}

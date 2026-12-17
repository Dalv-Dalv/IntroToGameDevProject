using UnityEngine;

// Armored Shellback, engaged: turns its shell toward the ship and grinds forward. The turn is slow on purpose: that's what makes
// flanking work. Stunned, it tumbles with its soft side open.
[RequireComponent(typeof(ShellbackArmor))]
public class ShellbackBehavior : EnemyBehavior {
    [SerializeField] float speed = 4.2f;
    [SerializeField] float turnSpeed = 48f;        // degrees per second
    [SerializeField] float stunSpin = 150f;

    ShellbackArmor armor;
    float angle;

    public float Angle => angle;

    protected override void Awake() {
        base.Awake();
        armor = GetComponent<ShellbackArmor>();
        angle = Random.Range(0f, 360f);
    }

    public override void OnEngage() {
        Vector2 d = Brain.Ship.position - Body.position;
        angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; // meets the crew shell first
    }

    void FixedUpdate() {
        if (armor.IsOpen) angle += stunSpin * Time.fixedDeltaTime;
        armor.Facing = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
    }

    public override void TickEngaged() {
        if (armor.IsOpen) {
            Mover.SetDesiredVelocity(Vector2.zero, 5f);
            return;
        }
        Vector2 d = Brain.Ship.position - Body.position;
        angle = Mathf.MoveTowardsAngle(angle, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, turnSpeed * Time.fixedDeltaTime);
        // Jets forward in slow heaves, only the way it faces
        float heave = 0.55f + 0.45f * Mathf.Sin(Time.time * 2.4f);
        Mover.SetDesiredVelocity(armor.Facing * (speed * heave), 7f);
    }
}

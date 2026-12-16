using UnityEngine;

public class ChaseAvoidBehavior : ApproachBehavior {
    [Header("Avoidance")]
    [SerializeField] private LayerMask obstacleLayers = 1 << 0;
    [SerializeField] private float lookAhead = 4f;
    [SerializeField] private float[] probeAngles = { 25f, 50f, 75f, 100f, 125f, 150f };
    [SerializeField] private float probeRadiusScale = 0.8f;
    [SerializeField] private float sideHoldTime = 0.4f;
    [SerializeField] private float turnRate = 540f;
    [SerializeField] private float stuckSwitchTime = 1f;

    // Clear probes score above the maximum blocked-probe score.
    private const float ClearBonus = 10f;

    private readonly RaycastHit2D[] hits = new RaycastHit2D[4];
    private ContactFilter2D filter;
    private float probeRadius = 0.4f;
    private Vector2 heading;
    private int side;
    private float sideReleaseTime;
    private float slowTime;
    private int preferredSide;

    protected override void OnValidate() {
        base.OnValidate();
        lookAhead = Mathf.Max(0.1f, lookAhead);
        probeRadiusScale = Mathf.Clamp(probeRadiusScale, 0.05f, 1f);
        sideHoldTime = Mathf.Max(0f, sideHoldTime);
        turnRate = Mathf.Max(1f, turnRate);
        stuckSwitchTime = Mathf.Max(0.1f, stuckSwitchTime);
    }

    protected override void Awake() {
        base.Awake();
        preferredSide = Random.value < 0.5f ? -1 : 1;
        filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(obstacleLayers);

        // A smaller probe avoids starting inside a wall the enemy is touching.
        var circle = GetComponent<CircleCollider2D>();
        if (circle != null) {
            float scale = Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y));
            probeRadius = circle.radius * scale * probeRadiusScale;
        }
    }

    public override void OnEngage() {
        heading = Vector2.zero;
        side = 0;
        slowTime = 0f;
    }

    protected override Vector2 Steer(Vector2 direct) {
        // Obstacles beyond the ship cannot block the approach.
        Vector2 desired = ChooseDirection(direct, Mathf.Min(lookAhead, Brain.HullDistance));
        heading = heading == Vector2.zero
            ? desired
            : ((Vector2)Vector3.RotateTowards(heading, desired, turnRate * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f)).normalized;
        return heading;
    }

    private Vector2 ChooseDirection(Vector2 direct, float range) {
        if (range <= 0.01f || Clearance(direct, range) >= 1f) {
            if (side != 0 && Time.time >= sideReleaseTime) side = 0;
            slowTime = 0f;
            return direct;
        }
        sideReleaseTime = Time.time + sideHoldTime;

        // Keep one side around wide walls to avoid oscillation.
        if (side == 0) {
            Vector2 right = BestOnSide(direct, range, 1, out float rightScore);
            Vector2 left = BestOnSide(direct, range, -1, out float leftScore);
            // Per-enemy preferences spread groups across both sides on ties.
            if (leftScore != rightScore) side = leftScore > rightScore ? -1 : 1;
            else side = preferredSide;
            return side > 0 ? right : left;
        }

        // Try the other side if the enemy makes too little progress.
        slowTime = Body.linearVelocity.magnitude < Speed * 0.25f ? slowTime + Time.fixedDeltaTime : 0f;
        if (slowTime >= stuckSwitchTime) {
            side = -side;
            slowTime = 0f;
        }
        return BestOnSide(direct, range, side, out _);
    }

    // Include the direct heading when scoring directions on one side.
    private Vector2 BestOnSide(Vector2 direct, float range, int dirSide, out float bestScore) {
        Vector2 best = direct;
        bestScore = Score(direct, direct, range);
        foreach (float angle in probeAngles) {
            Vector2 dir = Rotate(direct, angle * dirSide);
            float score = Score(dir, direct, range);
            if (score > bestScore) {
                bestScore = score;
                best = dir;
            }
        }
        return best;
    }

    // Reward clear paths before alignment, then favor the path with the most clearance.
    private float Score(Vector2 dir, Vector2 direct, float range) {
        float clearance = Clearance(dir, range);
        float alignment = Vector2.Dot(dir, direct);
        return clearance >= 1f ? ClearBonus + alignment : clearance * 2f + alignment;
    }

    private float Clearance(Vector2 dir, float range) {
        int count = Physics2D.CircleCast(Body.position, probeRadius, dir, filter, hits, range);
        float nearest = range;
        for (int i = 0; i < count; i++) {
            if (hits[i].distance < nearest) nearest = hits[i].distance;
        }
        return nearest / range;
    }

    private static Vector2 Rotate(Vector2 v, float degrees) {
        float rad = degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
    }

    void OnDrawGizmosSelected() {
        if (!Application.isPlaying || heading == Vector2.zero) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(transform.position, (Vector2)transform.position + heading * lookAhead);
    }
}

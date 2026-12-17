using UnityEngine;

public class WeaponFire : SpaceshipModule {
    [SerializeField] float cooldown = 2.0f;
    [SerializeField] float force;
    [SerializeField] float rotationSpeed = 10.0f;
    [SerializeField] Transform centerPoint;

    [SerializeField] float minRotation = -50.0f;
    [SerializeField] float maxRotation = 50.0f;
    [SerializeField] float gizmoRadius = 2.0f;
    [SerializeField] GameObject bullet;

    float currentRotation;
    float currentTime;

    void Start() {
        float initialZ = transform.localEulerAngles.z;
        if (initialZ > 180f) initialZ -= 360f;
        currentRotation = Mathf.Clamp(initialZ, minRotation, maxRotation);
        transform.localRotation = Quaternion.Euler(0f, 0f, currentRotation);
    }

    void Update() {
        currentTime += Time.deltaTime;
        if (currentTime > cooldown && currentInteractInput && !HoldFire) {
            if (bullet != null && bullet.TryGetComponent(out Projectile shotPrefab)) {
                FireProjectile(shotPrefab);
            } else {
                GameObject spawnedBullet = Object.Instantiate(bullet, centerPoint.position, Quaternion.identity);
                Rigidbody2D rb = spawnedBullet.GetComponent<Rigidbody2D>();
                rb.AddForce(-centerPoint.transform.right * force, ForceMode2D.Impulse);
            }
            currentTime = 0;
        }

        if (currentMoveInput == Vector2.zero) {
            turnSpeed = 0f;
            return;
        }
        Vector2 localInput = transform.parent ? transform.parent.InverseTransformDirection(currentMoveInput) : currentMoveInput;

        float rawAngle = Mathf.Atan2(-localInput.y, -localInput.x) * Mathf.Rad2Deg;
        float midAngle = (minRotation + maxRotation) * 0.5f;
        float targetAngle = midAngle + Mathf.DeltaAngle(midAngle, rawAngle);
        targetAngle = Mathf.Clamp(targetAngle, minRotation, maxRotation);
        currentRotation = Mathf.MoveTowards(currentRotation, targetAngle, TurnSpeed(targetAngle) * Time.deltaTime);
        transform.localRotation = Quaternion.Euler(0f, 0f, currentRotation);
    }

    void OnDrawGizmosSelected() {
        Vector3 origin = centerPoint != null ? centerPoint.position : transform.position;

        Quaternion parentRotation = transform.parent != null ? transform.parent.rotation : Quaternion.identity;

        Vector3 baseDir = parentRotation * Vector3.left;

        Vector3 minDir = Quaternion.Euler(0f, 0f, minRotation) * baseDir;
        Vector3 maxDir = Quaternion.Euler(0f, 0f, maxRotation) * baseDir;

        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(origin, origin + minDir * gizmoRadius);
        Gizmos.DrawLine(origin, origin + maxDir * gizmoRadius);

        Gizmos.color = new Color(1f, 0.92f, 0.016f, 0.35f);
        int segments = 24;
        Vector3 prevPoint = origin + minDir * gizmoRadius;

        for (int i = 1; i <= segments; i++) {
            float t = (float)i / segments;
            float angle = Mathf.Lerp(minRotation, maxRotation, t);
            Vector3 dir = Quaternion.Euler(0f, 0f, angle) * baseDir;
            Vector3 nextPoint = origin + dir * gizmoRadius;

            Gizmos.DrawLine(prevPoint, nextPoint);
            prevPoint = nextPoint;
        }

        if (centerPoint != null) {
            Gizmos.color = Color.red;
            Gizmos.DrawLine(origin, origin + -centerPoint.right * (gizmoRadius * 1.15f));
        }
    }

    // --- Soft start: the turret gets up to rotationSpeed over this long, and starts over when it changes direction ---
    [SerializeField] float turnRampTime = 0.14f;
    float turnSpeed, turnSign;

    float TurnSpeed(float targetAngle) {
        float sign = Mathf.Abs(targetAngle - currentRotation) < 0.01f ? 0f : Mathf.Sign(targetAngle - currentRotation);
        if (sign != turnSign) turnSpeed = 0f;
        turnSign = sign;
        turnSpeed = turnRampTime > 0f ? Mathf.MoveTowards(turnSpeed, rotationSpeed, rotationSpeed / turnRampTime * Time.deltaTime) : rotationSpeed;
        return turnSpeed;
    }

    // --- Projectile firing + juice hooks ---
    [Tooltip("Projectile bullets spawn this far along the barrel (clear of the hull)")]
    [SerializeField] float muzzleDistance = 2.8f;

    public static event System.Action<WeaponFire, Projectile> AnyFired;

    // For another weapon on the same turret (TurretVariant): the normal gun stays silent, aiming still works
    public bool HoldFire { get; set; }
    public bool TriggerHeld => currentInteractInput;

    public Transform Muzzle => centerPoint;
    public Vector2 AimDirection => -(Vector2)centerPoint.right;
    public Vector2 MuzzlePosition => (Vector2)centerPoint.position + AimDirection * muzzleDistance;

    void FireProjectile(Projectile shotPrefab) {
        Projectile shot = Object.Instantiate(shotPrefab, MuzzlePosition, Quaternion.identity);
        Rigidbody2D shipBody = GetComponentInParent<Rigidbody2D>();
        shot.Launch(AimDirection, shipBody != null ? shipBody.gameObject : gameObject);
        AnyFired?.Invoke(this, shot);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetJuiceHooks() {
        AnyFired = null;
    }
}

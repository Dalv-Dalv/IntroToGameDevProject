using UnityEngine;

// Added at runtime to each WeaponFire by JuiceCoordinator (ShipTurret.prefab is never edited).
// - Spring recoil of the barrel sprite along the barrel axis, plus a tiny squash of the turret body.
// - Muzzle flash: a halo parented to the barrel tip (so it rides the moving ship), plus sparks and a bubble puff.
// - A soft glowing accent along the dark barrel and a pilot light at its tip, so turrets read against the abyss.
//   The accent heats up with each shot and cools down.
// - The operator's rumble.
public class TurretJuice : MonoBehaviour {
    [SerializeField] float recoilDistance = 0.55f;   // world units at the barrel
    [SerializeField] float springFrequency = 7f;
    [SerializeField, Range(0f, 1f)] float springDamping = 0.3f;
    [SerializeField] float bodySquash = 0.08f;
    [SerializeField] float accentGlow = 1.3f;         // idle HDR multiplier (around the bloom threshold: a soft neon line)
    [SerializeField] float heatGlow = 3.2f;           // extra multiplier right after a shot
    [SerializeField] float heatDecay = 6f;
    [SerializeField] float flashDuration = 0.07f;

    WeaponFire weapon;
    SpaceshipController console;
    Transform barrel, body, muzzle;
    Vector3 barrelRest, bodyScaleRest;
    SpriteRenderer barrelSprite, accent, tipLight, flash, flashCore;
    float recoil, recoilVelocity; // 0..1 (fraction of recoilDistance)
    float heat, flashT = 1f;
    float phase; // desyncs the idle breathing between turrets

    static Color BoltColor => JuiceVfx.Aqua;

    void Awake() {
        weapon = GetComponent<WeaponFire>();
        phase = Random.Range(0f, 10f);
        FindVisuals();
        if (barrel != null) BuildGlow();
    }

    void Start() {
        // The console that drives this module (for the operator's rumble)
        var ship = GetComponentInParent<Rigidbody2D>();
        if (ship == null) return;
        foreach (var c in ship.GetComponentsInChildren<SpaceshipController>(true)) {
            if (c.Module == weapon) { console = c; break; }
        }
    }

    // The barrel is the most elongated child sprite; the turret body is the round one (the hierarchy differs
    // between ShipTurret.prefab and the ship's nested copies, so nothing assumes a parent/child layout)
    void FindVisuals() {
        float best = 0f;
        Transform round = null;
        foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true)) {
            if (sr.transform == transform) continue;
            Vector3 s = sr.transform.lossyScale;
            float aspect = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y)) / Mathf.Max(0.001f, Mathf.Min(Mathf.Abs(s.x), Mathf.Abs(s.y)));
            if (aspect > best) { best = aspect; barrel = sr.transform; }
            if (aspect < 1.5f && round == null) round = sr.transform;
        }
        if (barrel == null || best < 2f) { barrel = null; return; }
        barrelRest = barrel.localPosition;
        if (round != null && round != barrel) {
            body = round;
            bodyScaleRest = body.localScale;
        }
    }

    SpriteRenderer Child(Transform parent, string name, Sprite sprite, Vector3 localPos, Vector3 localScale, int order) {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingOrder = order;
        return sr;
    }

    void BuildGlow() {
        var halo = JuiceVfx.HaloSprite;
        if (halo == null) return;
        barrelSprite = barrel.GetComponent<SpriteRenderer>();
        int order = barrelSprite.sortingOrder + 2; // above the hull art (order 1)
        TintBarrel();

        // The barrel sprite is a unit square stretched by its scale: local x in [-0.5, 0.5], the muzzle is at -0.5
        // (WeaponFire shoots along -right). The accent inherits that stretch, so its sizes are fractions of the barrel.
        accent = Child(barrel, "JuiceBarrelGlow", halo, new Vector3(-0.08f, 0f, 0f), new Vector3(1.35f, 3.6f, 1f), order);
        // Tip light + muzzle flash live on an unscaled anchor that follows the tip (a rotated child of the
        // non-uniformly scaled barrel would be sheared)
        muzzle = new GameObject("JuiceMuzzle").transform;
        muzzle.SetParent(transform, false);
        tipLight = Child(muzzle, "JuiceTipLight", halo, Vector3.zero, Vector3.one * 1.1f, order + 1);
        flash = Child(muzzle, "JuiceMuzzleFlash", halo, new Vector3(0.45f, 0f, 0f), new Vector3(3.8f, 2.1f, 1f), order + 2);
        flashCore = Child(muzzle, "JuiceMuzzleCore", halo, new Vector3(0.25f, 0f, 0f), new Vector3(1.6f, 1.2f, 1f), order + 3);
        flash.enabled = flashCore.enabled = false;
        UpdateMuzzle();
    }

    // A pure-black barrel vanishes against the abyss: lift it to a dark steel (runtime only, prefab untouched).
    // Re-applied every frame because DamageFlash restores the colors it cached in Awake after each hit flash.
    void TintBarrel() {
        if (barrelSprite == null) return;
        Color c = barrelSprite.color;
        if (c.maxColorComponent < 0.1f) barrelSprite.color = new Color(0.13f, 0.2f, 0.27f, c.a);
    }

    // Anchor at the barrel tip, local +x along the aim
    void UpdateMuzzle() {
        if (muzzle == null) return;
        Vector2 aim = weapon.AimDirection;
        muzzle.SetPositionAndRotation(Tip, Quaternion.Euler(0f, 0f, Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg));
        muzzle.localScale = Vector3.one;
        Vector3 ls = transform.lossyScale;
        if (Mathf.Abs(ls.x - 1f) > 0.01f || Mathf.Abs(ls.y - 1f) > 0.01f) {
            muzzle.localScale = new Vector3(1f / Mathf.Max(0.001f, Mathf.Abs(ls.x)), 1f / Mathf.Max(0.001f, Mathf.Abs(ls.y)), 1f);
        }
    }

    // World position of the barrel tip (falls back to the WeaponFire muzzle)
    public Vector2 Tip => barrel != null ? (Vector2)barrel.TransformPoint(new Vector3(-0.5f, 0f, 0f)) : weapon.MuzzlePosition;

    public void Fire() {
        Vector2 aim = weapon.AimDirection;
        Vector2 tip = Tip;

        recoilVelocity += 2f * Mathf.PI * springFrequency * 0.9f; // impulse: peaks near 1 with this damping
        heat = 1f;
        flashT = 0f;
        if (flash != null) flash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-12f, 12f));

        JuiceVfx.Emit(JuiceVfx.Layer.Sparks, tip, aim, 28f, 5, 26f, Color.Lerp(BoltColor, Color.white, 0.4f), 0.32f, 0.22f);
        // Kept light: 4 turrets x 10 shots/s add up fast
        if (Random.value < 0.5f) JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, tip, aim, 70f, 1, 7f, new Color(0.75f, 0.95f, 1f), 0.5f, 0.8f);
        JuiceVfx.Emit(JuiceVfx.Layer.Motes, tip, aim, 90f, 1, 6f, BoltColor, 0.45f, 0.5f);
        JuiceRumble.Operator(console, 0.1f, 0.2f, 0.06f);
    }

    void LateUpdate() {
        float dt = Time.deltaTime;
        if (dt <= 0f || barrel == null) return; // hold the pose during hitstop

        // Recoil spring (sub-stepped)
        float w = 2f * Mathf.PI * springFrequency;
        int steps = Mathf.CeilToInt(dt / (1f / 240f));
        float h = dt / steps;
        for (int i = 0; i < steps; i++) {
            recoilVelocity += (-w * w * recoil - 2f * springDamping * w * recoilVelocity) * h;
            recoil += recoilVelocity * h;
        }
        if (Mathf.Abs(recoil) < 1e-4f && Mathf.Abs(recoilVelocity) < 1e-3f) recoil = recoilVelocity = 0f;

        // Slide back along the barrel axis (away from the aim), converted into the barrel's parent space
        Vector3 back = -(Vector3)weapon.AimDirection * (recoil * recoilDistance);
        Transform parent = barrel.parent;
        barrel.localPosition = barrelRest + (parent != null ? parent.InverseTransformVector(back) : back);
        if (body != null) {
            float k = Mathf.Clamp(recoil, -1f, 1f) * bodySquash;
            body.localScale = new Vector3(bodyScaleRest.x * (1f + k), bodyScaleRest.y * (1f - k * 0.6f), bodyScaleRest.z);
        }

        UpdateMuzzle();
        TintBarrel();

        heat = Mathf.Max(0f, heat - heatDecay * dt * Mathf.Max(0.35f, heat));
        if (accent != null) {
            float g = accentGlow + heat * heatGlow;
            float breathe = 0.9f + 0.1f * Mathf.Sin(Time.time * 2.2f + phase);
            accent.color = JuiceVfx.Hdr(Color.Lerp(BoltColor, Color.white, heat * 0.35f), g * breathe) * new Color(1f, 1f, 1f, 0.7f);
            tipLight.color = JuiceVfx.Hdr(BoltColor, (1.6f + heat * 3f) * breathe);
        }

        if (flash != null) {
            flashT += dt / flashDuration;
            bool on = flashT < 1f;
            flash.enabled = flashCore.enabled = on;
            if (on) {
                float e = Mathf.Exp(-3.5f * flashT) * (1f - flashT * flashT);
                flash.color = JuiceVfx.Hdr(BoltColor, 4.5f * e);
                flashCore.color = JuiceVfx.Hdr(Color.white, 6f * e);
            }
        }
    }

    void OnDestroy() {
        if (barrel != null) barrel.localPosition = barrelRest;
        if (muzzle != null) Destroy(muzzle.gameObject);
        if (body != null) body.localScale = bodyScaleRest;
    }
}

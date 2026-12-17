using UnityEngine;

// Added at runtime to each WeaponFire by JuiceCoordinator (ShipTurret.prefab is never edited).
// - Visible turret (JuiceSprites): a bracket on the hull, an armoured head that follows the aim with a little lag, and a barrel
//   with a sleeve and a muzzle brake. They replace the plain circle and bar, which are only hidden.
// - Spring recoil of the barrel sprite along the barrel axis, plus a tiny squash of the turret body.
// - Muzzle flash: a halo parented to the barrel tip (so it rides the moving ship), plus sparks and a bubble puff.
// - A soft glowing accent along the dark barrel and a pilot light at its tip, so turrets read against the abyss.
//   The accent heats up with each shot and cools down.
// - The operator's rumble.
// - While manned: the accent + tip light shift to the operator's player color, and a thin fading aim line runs from
//   the barrel to the first enemy or wall (up to sightRange).
public class TurretJuice : MonoBehaviour {
    [SerializeField] float recoilDistance = 0.85f;   // world units at the barrel
    [SerializeField] float springFrequency = 7f;
    [SerializeField, Range(0f, 1f)] float springDamping = 0.3f;
    [SerializeField] float bodySquash = 0.12f;
    [SerializeField] float accentGlow = 1.3f;         // idle HDR multiplier (around the bloom threshold: a soft neon line)
    [SerializeField] float heatGlow = 3.2f;           // extra multiplier right after a shot
    [SerializeField] float heatDecay = 6f;
    [SerializeField] float flashDuration = 0.085f;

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
        headAngle = transform.eulerAngles.z;
    }

    // --- Visible turret ---

    [Header("Turret model (world units)")]
    [SerializeField] float headSize = 1.06f;
    [SerializeField] float headLag = 0.07f;          // seconds the head trails behind the barrel
    [SerializeField] float heatPerShot = 0.07f;
    [SerializeField] float heatCooling = 0.3f;       // per second
    const float BarrelLength = 2.82f;                // the bar it replaces

    Transform head, mount;
    SpriteRenderer model, bodySprite;
    float headAngle, headVelocity, barrelHeat;
    bool modelOn;

    // Builds up while firing, for the ring on the turret's console (0..1)
    public float Heat01 => barrelHeat;

    void BuildModel() {
        Material lit = barrelSprite.sharedMaterial; // masked and lit like the hull
        Transform ship = transform.parent != null ? transform.parent : transform;
        Vector2 outward = ship.InverseTransformPoint(transform.position);
        bodySprite = body != null ? body.GetComponent<SpriteRenderer>() : null;

        mount = Child(ship, "JuiceTurretMount", JuiceSprites.Get(JuiceSprites.Shape.TurretMount), (Vector3)outward + Vector3.back * 0.06f, Vector3.one * 1.2f, 1).transform;
        mount.localRotation = Quaternion.Euler(0f, 0f, Vector2.SignedAngle(Vector2.up, outward));
        mount.GetComponent<SpriteRenderer>().sharedMaterial = lit;

        head = Child(transform, "JuiceTurretHead", JuiceSprites.Get(JuiceSprites.Shape.TurretHead), Vector3.back * 0.08f, Vector3.one * headSize, 2).transform;
        head.GetComponent<SpriteRenderer>().sharedMaterial = lit;

        // Child of the bar, so it inherits the recoil; its scale undoes the bar's stretch. The sprite spans 3 units, muzzle on the left
        Vector3 s = barrel.localScale;
        float k = BarrelLength / 2.7f;
        model = Child(barrel, "JuiceBarrel", JuiceSprites.Get(JuiceSprites.Shape.TurretBarrel), Vector3.back * 0.07f,
            new Vector3(k / Mathf.Max(0.01f, Mathf.Abs(s.x)), 1.35f * k / Mathf.Max(0.01f, Mathf.Abs(s.y)), 1f), 2); // a third thicker, so it reads from afar
        model.sharedMaterial = lit;
    }

    void UpdateModel(float dt) {
        if (modelOn != JuiceCoordinator.TurretModelsOn) {
            modelOn = !modelOn;
            if (modelOn && head == null) BuildModel();
            barrelSprite.enabled = !modelOn;
            if (bodySprite != null) bodySprite.enabled = !modelOn;
            head.gameObject.SetActive(modelOn);
            mount.gameObject.SetActive(modelOn);
            model.enabled = modelOn;
            // The long soft glow was standing in for a barrel: now only the vents glow
            accent.transform.localPosition = modelOn ? new Vector3(-0.03f, 0f, -0.09f) : new Vector3(-0.08f, 0f, 0f);
            accent.transform.localScale = modelOn ? new Vector3(0.62f, 1.7f, 1f) : new Vector3(1.35f, 3.6f, 1f);
            tipLight.transform.localScale = Vector3.one * (modelOn ? 0.8f : 1.1f);
        }
        barrelHeat = Mathf.Max(0f, barrelHeat - heatCooling * dt);
        if (!modelOn) return;
        headAngle = Mathf.SmoothDampAngle(headAngle, transform.eulerAngles.z, ref headVelocity, headLag, Mathf.Infinity, dt);
        float kick = Mathf.Clamp(recoil, -1f, 1f);
        head.SetPositionAndRotation(transform.position - (Vector3)weapon.AimDirection * (kick * 0.26f) + Vector3.back * 0.08f, Quaternion.Euler(0f, 0f, headAngle));
        head.localScale = new Vector3(headSize * (1f - 0.09f * kick), headSize * (1f + 0.08f * kick), 1f);
        // The steel warms up with sustained fire
        model.color = Color.Lerp(Color.white, new Color(1f, 0.62f, 0.42f), barrelHeat * 0.8f);
    }

    void Start() {
        // The console that drives this module (for the operator's rumble)
        var ship = GetComponentInParent<Rigidbody2D>();
        if (ship == null) return;
        shipBody = ship;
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
        flash = Child(muzzle, "JuiceMuzzleFlash", halo, new Vector3(0.8f, 0f, 0f), new Vector3(5f, 2.3f, 1f), order + 2);
        flashCore = Child(muzzle, "JuiceMuzzleCore", halo, new Vector3(0.35f, 0f, 0f), new Vector3(2.2f, 1.4f, 1f), order + 3);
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
        barrelHeat = Mathf.Min(1f, barrelHeat + heatPerShot);
        flashT = 0f;
        if (flash != null) flash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-12f, 12f));

        JuiceVfx.Emit(JuiceVfx.Layer.Sparks, tip, aim, 24f, 6, 34f, Color.Lerp(BoltColor, Color.white, 0.4f), 0.32f, 0.22f);
        // Kept light: 4 turrets x 10 shots/s add up fast
        if (Random.value < 0.5f) JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, tip, aim, 70f, 1, 7f, new Color(0.75f, 0.95f, 1f), 0.5f, 0.8f);
        JuiceVfx.Emit(JuiceVfx.Layer.Motes, tip, aim, 90f, 1, 6f, BoltColor, 0.45f, 0.5f);
        JuiceRumble.Operator(console, 0.1f, 0.2f, 0.06f);
    }

    // --- Operator color + aim sight ---

    [Header("While manned")]
    [SerializeField, Range(0f, 1f)] float operatorTint = 0.85f;
    [SerializeField] float sightRange = 18f;
    [SerializeField] float sightWidth = 0.3f;
    [SerializeField, Range(0f, 1f)] float sightAlpha = 0.5f;

    const int EnemyLayer = 13;
    readonly RaycastHit2D[] sightHits = new RaycastHit2D[16];

    Color operatorColor = JuiceVfx.Aqua;
    float tint;     // 0 = default color, 1 = the operator's
    float sight;    // 0..1 fade
    LineRenderer sightLine;
    SpriteRenderer sightDot;
    Rigidbody2D shipBody;

    PlayerInteract Operator => console != null ? console.CurrentOperator : null;
    Color AccentColor => Color.Lerp(BoltColor, operatorColor, tint * operatorTint);

    void UpdateOperatorColor(float dt) {
        var op = JuiceCoordinator.PlayerColoredModulesOn ? Operator : null;
        if (op != null) operatorColor = CrewJuice.ColorOf(op);
        tint = Mathf.MoveTowards(tint, op != null ? 1f : 0f, dt * 5f);
    }

    void UpdateSight(float dt) {
        bool on = JuiceCoordinator.TurretAimSightOn && Operator != null && LevelGate.IsPlaying;
        sight = Mathf.MoveTowards(sight, on ? 1f : 0f, dt * (on ? 6f : 8f));
        if (sightLine == null) {
            if (!on || JuiceVfx.LineMaterial(1f) == null) return;
            BuildSight();
        }
        bool visible = sight > 0.001f;
        sightLine.enabled = visible;
        if (!visible) { sightDot.enabled = false; return; }

        Vector2 from = Tip, dir = weapon.AimDirection;
        float length = sightRange;
        bool hit = false, enemy = false;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask((1 << EnemyLayer) | (1 << 0) | (1 << 6)); // Enemy, Default, Ground
        int n = Physics2D.Raycast(from, dir, filter, sightHits, sightRange);
        for (int i = 0; i < n; i++) {
            var col = sightHits[i].collider;
            bool isEnemy = col.gameObject.layer == EnemyLayer; // latched enemies are triggers, so they count too
            if (!isEnemy && (col.isTrigger || shipBody != null && (col.attachedRigidbody == shipBody || col.transform.IsChildOf(shipBody.transform)))) continue;
            if (sightHits[i].distance >= length) continue;
            length = sightHits[i].distance;
            hit = true;
            enemy = isEnemy;
        }

        Vector2 start = from + dir * 0.35f, end = from + dir * Mathf.Max(0.4f, length);
        sightLine.SetPosition(0, start);
        sightLine.SetPosition(1, end);
        // Fades out with distance: full range ends at zero, a clipped line still reads where it lands
        Color c = Color.Lerp(AccentColor, Color.white, 0.15f);
        float a = sightAlpha * sight * (enemy ? 1.4f : 1f);
        sightLine.startColor = new Color(c.r, c.g, c.b, Mathf.Clamp01(a));
        sightLine.endColor = new Color(c.r, c.g, c.b, Mathf.Clamp01(a * (1f - length / sightRange)));

        sightDot.enabled = hit;
        if (!hit) return;
        sightDot.transform.position = end;
        sightDot.transform.localScale = Vector3.one * (enemy ? 1.3f : 0.8f);
        sightDot.color = JuiceVfx.Hdr(c, enemy ? 2.4f : 1.3f) * new Color(1f, 1f, 1f, sight * (enemy ? 0.9f : 0.5f));
    }

    // World-space objects of their own (not children: the turret's scale would distort them)
    void BuildSight() {
        sightLine = new GameObject("JuiceAimSight").AddComponent<LineRenderer>();
        sightLine.sharedMaterial = JuiceVfx.LineMaterial(1.5f);
        sightLine.useWorldSpace = true;
        sightLine.positionCount = 2;
        sightLine.widthMultiplier = sightWidth;
        sightLine.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.6f);
        sightLine.textureMode = LineTextureMode.Stretch;
        sightLine.sortingOrder = 7; // over the hull and enemies, under the shield and effects
        sightLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sightDot = new GameObject("JuiceAimDot").AddComponent<SpriteRenderer>();
        sightDot.sprite = JuiceVfx.HaloSprite;
        if (JuiceVfx.SpriteMaterial != null) sightDot.sharedMaterial = JuiceVfx.SpriteMaterial;
        sightDot.sortingOrder = 8;
        sightDot.enabled = false;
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

        if (accent != null) UpdateModel(dt);
        UpdateMuzzle();
        TintBarrel();
        UpdateOperatorColor(dt);
        UpdateSight(dt);

        heat = Mathf.Max(0f, heat - heatDecay * dt * Mathf.Max(0.35f, heat));
        if (accent != null) {
            float g = accentGlow + heat * heatGlow;
            float breathe = 0.9f + 0.1f * Mathf.Sin(Time.time * 2.2f + phase);
            Color glowColor = AccentColor;
            if (modelOn) accent.color = JuiceVfx.Hdr(glowColor, (accentGlow + heat * 0.9f) * breathe) * new Color(1f, 1f, 1f, 0.5f + 0.25f * heat); // the barrel has to stay readable
            else accent.color = JuiceVfx.Hdr(Color.Lerp(glowColor, Color.white, heat * 0.35f), g * breathe) * new Color(1f, 1f, 1f, 0.7f);
            tipLight.color = JuiceVfx.Hdr(glowColor, (1.6f + heat * 3f) * breathe);
        }

        if (flash != null) {
            flashT += dt / flashDuration;
            bool on = flashT < 1f;
            flash.enabled = flashCore.enabled = on;
            if (on) {
                float e = Mathf.Exp(-3.5f * flashT) * (1f - flashT * flashT) * Mathf.Lerp(0.2f, 1f, JuiceSettings.Flashes);
                // Alpha fades too: these are alpha blended, so a dark colour alone would leave a black smudge
                var fade = new Color(1f, 1f, 1f, Mathf.Clamp01(e * 2f));
                flash.color = JuiceVfx.Hdr(BoltColor, 4.5f * e) * fade;
                flashCore.color = JuiceVfx.Hdr(Color.white, 6f * e) * fade;
            }
        }
    }

    void OnDestroy() {
        if (barrel != null) barrel.localPosition = barrelRest;
        if (mount != null) Destroy(mount.gameObject);
        if (head != null) Destroy(head.gameObject);
        if (model != null) Destroy(model.gameObject);
        if (barrelSprite != null) barrelSprite.enabled = true;
        if (bodySprite != null) bodySprite.enabled = true;
        if (muzzle != null) Destroy(muzzle.gameObject);
        if (sightLine != null) Destroy(sightLine.gameObject);
        if (sightDot != null) Destroy(sightDot.gameObject);
        if (body != null) body.localScale = bodyScaleRest;
    }
}

using UnityEngine;

// Added at runtime to each ShieldModule by JuiceCoordinator. Replaces the plain placeholder line with a
// bioluminescent arc: a wide faint membrane, a soft outer glow and a bright core (additive, soft line profile),
// with glowing end-caps at the tips. Brightness rises with spin speed and dims when nobody mans the console;
// shimmer bands travel along the arc while it spins and crackle at high speed. Above ~60 % of max spin the
// trailing tip sheds plankton sparkles and tiny bubbles. Flash() gives an impact ripple (brightness + width bump).
// While manned, the outer glow's edges and the end-caps take the operator's player color. Pulse() fires the Hydro-Pulse wave.
// The ShieldHum loop's pitch follows the spin. Purely visual: the collider and ShieldModule logic are untouched.
[DefaultExecutionOrder(100)]
public class ShieldJuice : MonoBehaviour {
    [SerializeField] float coreGlow = 2.5f;
    [SerializeField] float spinGlow = 1.6f;          // extra at max spin
    [SerializeField, Range(0f, 1f)] float unmannedDim = 0.45f;
    [SerializeField] float flashDecay = 5f;
    [SerializeField] float shedThreshold = 0.6f;     // fraction of max spin speed
    [SerializeField] float shedRate = 40f;           // particles/s at max spin

    ShieldModule shield;
    LineRenderer source, membrane, glow, core;
    SpriteRenderer[] caps = new SpriteRenderer[2], capCores = new SpriteRenderer[2];
    Vector3[] points = new Vector3[0];
    float flash, flashWhite, widthBump, speed01, shedAcc, crackle;
    float thickness;
    readonly Gradient scratch = new();
    readonly GradientColorKey[] colorKeys = new GradientColorKey[2];
    readonly GradientColorKey[] edgeKeys = new GradientColorKey[4]; // operator color at both ends, the shield's own in the middle
    SpaceshipController console;
    Color operatorColor = JuiceVfx.Turquoise;
    float operatorTint;
    readonly GradientAlphaKey[] alphaKeys = new GradientAlphaKey[8];
    readonly GradientAlphaKey[] scaledKeys = new GradientAlphaKey[8];

    static Color Glow => JuiceVfx.Turquoise;

    void Awake() {
        shield = GetComponent<ShieldModule>();
        source = GetComponent<LineRenderer>();
    }

    void Start() {
        if (source == null || JuiceVfx.LineMaterial(1f) == null) { enabled = false; return; }
        thickness = source.widthMultiplier;
        int order = Mathf.Max(source.sortingOrder, 8);
        membrane = Line("JuiceShieldMembrane", JuiceVfx.LineMaterial(1f), order);
        glow = Line("JuiceShieldGlow", JuiceVfx.LineMaterial(1.6f), order + 1);
        core = Line("JuiceShieldCore", JuiceVfx.LineMaterial(coreGlow), order + 2);
        for (int i = 0; i < 2; i++) {
            caps[i] = Cap($"JuiceShieldCap{i}", order + 3);
            capCores[i] = Cap($"JuiceShieldCapCore{i}", order + 4);
        }
        if (shield.Ship != null) {
            foreach (var c in shield.Ship.GetComponentsInChildren<SpaceshipController>(true)) if (c.Module == shield) { console = c; break; }
        }
        source.enabled = false; // the placeholder stays on the object (ShieldModule rebuilds it), just hidden
        SyncPoints();
    }

    void OnDestroy() {
        if (source != null) source.enabled = true;
    }

    LineRenderer Line(string name, Material mat, int order) {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = mat;
        line.useWorldSpace = false;
        line.textureMode = LineTextureMode.Stretch;
        line.numCapVertices = 8;
        line.numCornerVertices = 2;
        line.sortingOrder = order;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return line;
    }

    SpriteRenderer Cap(string name, int order) {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = JuiceVfx.HaloSprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingOrder = order;
        return sr;
    }

    // ShieldModule owns the arc shape (it rebuilds the placeholder line on OnValidate); mirror it
    void SyncPoints() {
        int n = source.positionCount;
        if (n < 2) return;
        if (points.Length != n) points = new Vector3[n];
        source.GetPositions(points);
        foreach (var l in new[] { membrane, glow, core }) {
            l.positionCount = n;
            l.SetPositions(points);
        }
        thickness = source.widthMultiplier;
    }

    // Impact ripple. white = how much the arc flashes toward white (scrapes flash fully white)
    public void Flash(float strength = 1f, float white = 0f) {
        flash = Mathf.Max(flash, strength);
        flashWhite = Mathf.Max(flashWhite, white);
        widthBump = Mathf.Max(widthBump, strength);
    }

    // Wall bounce: a flash plus two bulges that race along the arc from the contact point to the tips
    public void Ripple(Vector2 worldPoint, float strength = 1f) {
        Flash(strength, 0.6f);
        float half = Mathf.Max(1f, shield.ArcDegrees) * 0.5f;
        float a = Vector2.SignedAngle(transform.right, worldPoint - (Vector2)transform.position);
        rippleU = Mathf.InverseLerp(-half, half, a);
        rippleT = 0f;
    }

    // --- Hydro-Pulse: arc-shaped waves that expand outward from the band, riding along with it ---

    const float WaveTime = 0.42f;
    const int WaveCount = 3; // a hot thin front, a soft wide body, a trailing echo
    LineRenderer[] waves;
    float waveT = -1f;

    public void Pulse() {
        Flash(1.1f, 0.8f);
        if (points.Length < 2 || JuiceVfx.LineMaterial(1f) == null) return;
        if (waves == null) {
            waves = new LineRenderer[WaveCount];
            for (int i = 0; i < WaveCount; i++) {
                waves[i] = Line("JuicePulseWave" + i, JuiceVfx.LineMaterial(i == 0 ? 4f : i == 1 ? 1.6f : 2.2f), JuiceVfx.EffectSortingOrder + 2 - i);
            }
        }
        foreach (var w in waves) {
            w.positionCount = points.Length;
            w.enabled = true;
        }
        waveT = 0f;
        UpdateWaves(0f);
    }

    void UpdateWaves(float dt) {
        if (waveT < 0f) return;
        waveT += dt;
        if (waveT >= WaveTime) {
            waveT = -1f;
            foreach (var w in waves) w.enabled = false;
            return;
        }
        float mid = Mathf.Max(0.01f, points[0].magnitude);
        float reach = shield.PulseRange + 1.5f;
        for (int i = 0; i < WaveCount; i++) {
            float k = Mathf.Clamp01(waveT / WaveTime - i * 0.07f);
            float ease = 1f - Mathf.Pow(1f - k, 3f);
            waves[i].transform.localScale = Vector3.one * ((mid + reach * ease * (i == 2 ? 0.7f : 1f)) / mid);
            waves[i].SetPositions(points);
            float fade = (1f - k) * (1f - k);
            waves[i].widthMultiplier = thickness * (i == 1 ? Mathf.Lerp(2f, 6f, ease) : Mathf.Lerp(1.6f, 0.5f, ease));
            Color c = Color.Lerp(JuiceVfx.Aqua, i == 0 ? Color.white : JuiceVfx.Turquoise, i == 0 ? 0.6f : 0.5f);
            for (int j = 0; j < scaledKeys.Length; j++) {
                float u = j / (float)(scaledKeys.Length - 1);
                float ends = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 5f); // tapered tips
                scaledKeys[j] = new GradientAlphaKey(fade * ends * (i == 1 ? 0.5f : 0.95f), u);
            }
            colorKeys[0] = new GradientColorKey(c, 0f);
            colorKeys[1] = new GradientColorKey(c, 1f);
            scratch.SetKeys(colorKeys, scaledKeys);
            waves[i].colorGradient = scratch;
        }
    }

    const float RippleTime = 0.45f;
    float rippleU, rippleT = -1f; // 0..1 along the arc; seconds (< 0 = none)
    readonly Keyframe[] rippleKeys = new Keyframe[25];

    void UpdateRipple(float dt) {
        if (rippleT < 0f) return;
        rippleT += dt;
        if (rippleT >= RippleTime) {
            rippleT = -1f;
            glow.widthCurve = core.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
            return;
        }
        float k = rippleT / RippleTime;
        float travel = 1f - (1f - k) * (1f - k); // ease out
        float amp = 1.1f * (1f - k);
        for (int i = 0; i < rippleKeys.Length; i++) {
            float u = i / (float)(rippleKeys.Length - 1);
            float l = (u - rippleU + travel) / 0.12f, r = (u - rippleU - travel) / 0.12f;
            rippleKeys[i] = new Keyframe(u, 1f + amp * Mathf.Max(Mathf.Exp(-l * l), Mathf.Exp(-r * r)));
        }
        glow.widthCurve = core.widthCurve = new AnimationCurve(rippleKeys);
    }

    void LateUpdate() {
        if (shield == null) { Destroy(this); return; }
        float dt = Time.deltaTime;
        if (source.positionCount != points.Length || !Mathf.Approximately(source.widthMultiplier, thickness)) SyncPoints();
        if (points.Length < 2) return;

        float max = Mathf.Max(1f, shield.MaxAngularSpeed);
        float target01 = Mathf.Clamp01(Mathf.Abs(shield.AngularSpeed) / max);
        speed01 = Mathf.Lerp(speed01, target01, 1f - Mathf.Exp(-10f * Mathf.Max(dt, 0f)));
        if (dt > 0f) {
            flash = Mathf.Max(0f, flash - flashDecay * dt);
            flashWhite = Mathf.Max(0f, flashWhite - dt / 0.08f);
            widthBump = Mathf.Max(0f, widthBump - 6f * dt);
        }

        bool manned = shield.IsManned;
        UpdateWaves(dt);

        var op = console != null && JuiceCoordinator.PlayerColoredModulesOn ? console.CurrentOperator : null;
        if (op != null) operatorColor = CrewJuice.ColorOf(op);
        operatorTint = Mathf.MoveTowards(operatorTint, op != null ? 1f : 0f, dt * 5f);

        float dim = manned ? 1f : unmannedDim;
        float bright = dim * (1f + speed01 * spinGlow / coreGlow) + flash * 1.6f;
        float t = Time.time;

        // Crackle: random flicker once the spin is fast
        if (speed01 > 0.5f && Random.value < dt * 18f * speed01) crackle = Random.Range(0.25f, 0.6f);
        crackle = Mathf.Max(0f, crackle - dt * 6f);

        Color tint = Color.Lerp(Glow, Color.white, Mathf.Clamp01(flashWhite + flash * 0.25f + crackle * 0.3f));
        float w = thickness * (1f + widthBump * 0.45f);

        // Shimmer bands that travel along the arc in the spin direction (the gradient is along the line, 0..1)
        float phase = t * 0.6f + shield.Angle / Mathf.Max(1f, shield.ArcDegrees) * 1.2f;
        float shimmerAmount = 0.12f + 0.35f * speed01;
        for (int i = 0; i < alphaKeys.Length; i++) {
            float u = i / (float)(alphaKeys.Length - 1);
            float s = 0.5f + 0.5f * Mathf.Sin((u * 2.4f - phase) * Mathf.PI * 2f);
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 6f); // ends taper into the caps
            alphaKeys[i] = new GradientAlphaKey(Mathf.Clamp01((1f - shimmerAmount + shimmerAmount * s) * Mathf.Lerp(0.55f, 1f, edge)), u);
        }
        colorKeys[0] = new GradientColorKey(tint, 0f);
        colorKeys[1] = new GradientColorKey(tint, 1f);
        Color edgeTint = Color.Lerp(tint, Color.Lerp(operatorColor, Color.white, Mathf.Clamp01(flashWhite)), operatorTint * 0.9f);
        edgeKeys[0] = new GradientColorKey(edgeTint, 0f);
        edgeKeys[1] = new GradientColorKey(tint, 0.3f);
        edgeKeys[2] = new GradientColorKey(tint, 0.7f);
        edgeKeys[3] = new GradientColorKey(edgeTint, 1f);

        ApplyLine(membrane, w * 4.2f, 0.10f * Mathf.Min(bright, 2f), edgeKeys);
        ApplyLine(glow, w * 2.2f, 0.42f * Mathf.Min(bright, 2.2f), edgeKeys);
        ApplyLine(core, w * 0.6f, Mathf.Min(1f, 0.55f * bright + 0.25f));
        core.widthMultiplier = w * (0.6f + 0.15f * speed01);
        UpdateRipple(dt);

        // End-caps at the arc tips (they pulse; a scrape or block makes them pop). Small while the Hydro-Pulse recharges
        float pulse = (1f + 0.12f * Mathf.Sin(t * 5f) + 0.3f * flash) * (1f - 0.45f * shield.PulseCooldown01);
        for (int i = 0; i < 2; i++) {
            Vector3 p = i == 0 ? points[0] : points[points.Length - 1];
            caps[i].transform.localPosition = p;
            caps[i].transform.localScale = Vector3.one * (w * 4.2f * pulse);
            caps[i].color = JuiceVfx.Hdr(edgeTint, 4f * Mathf.Min(bright, 2f) * 0.6f) * new Color(1f, 1f, 1f, 0.9f);
            capCores[i].transform.localPosition = p;
            capCores[i].transform.localScale = Vector3.one * (w * 1.5f * pulse);
            capCores[i].color = JuiceVfx.Hdr(Color.Lerp(edgeTint, Color.white, 0.6f), 4f * Mathf.Min(bright, 1.6f));
        }

        Shed(dt);

        if (LevelGate.IsPlaying) {
            float hum = manned ? 0.7f + 0.3f * speed01 : 0.3f;
            JuiceAudio.Loop(Sfx.ShieldHum, this, hum, 0.85f + 0.55f * speed01);
        }
    }

    void ApplyLine(LineRenderer line, float width, float alpha, GradientColorKey[] colors = null) {
        line.widthMultiplier = width;
        for (int i = 0; i < alphaKeys.Length; i++) scaledKeys[i] = new GradientAlphaKey(alphaKeys[i].alpha * alpha, alphaKeys[i].time);
        scratch.SetKeys(colors ?? colorKeys, scaledKeys);
        line.colorGradient = scratch; // copied by the renderer, so one scratch gradient serves every line
    }

    // The trailing tip sheds plankton sparkles + tiny bubbles when the spin is fast
    void Shed(float dt) {
        if (dt <= 0f || speed01 < shedThreshold) { shedAcc = 0f; return; }
        float k = (speed01 - shedThreshold) / (1f - shedThreshold);
        shedAcc += shedRate * Mathf.Lerp(0.25f, 1f, k) * dt;
        if (shedAcc < 1f) return;
        int n = Mathf.FloorToInt(shedAcc);
        shedAcc -= n;

        // Positive angular speed = counter-clockwise, so the trailing tip is the start of the arc (-half)
        bool ccw = shield.AngularSpeed > 0f;
        Vector3 local = ccw ? points[0] : points[points.Length - 1];
        Vector2 tip = transform.TransformPoint(local);
        Vector2 radial = ((Vector2)transform.TransformDirection(local)).normalized;
        Vector2 tangent = new Vector2(-radial.y, radial.x) * (ccw ? -1f : 1f); // pointing away, behind the arc
        for (int i = 0; i < n; i++) {
            Vector2 p = tip + Random.insideUnitCircle * 0.5f;
            if (Random.value < 0.7f) {
                Color c = Random.value < 0.75f ? Glow : Color.Lerp(Glow, JuiceVfx.Violet, 0.7f);
                JuiceVfx.Emit(JuiceVfx.Layer.Motes, p, tangent + radial * 0.3f, 50f, 1, 9f, c, Random.Range(0.35f, 0.7f), Random.Range(0.6f, 1.1f));
            } else {
                JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, tangent, 60f, 1, 5f, new Color(0.75f, 0.95f, 1f), Random.Range(0.25f, 0.5f), Random.Range(0.7f, 1.2f));
            }
        }
    }
}

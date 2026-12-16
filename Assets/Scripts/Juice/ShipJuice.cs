using UnityEngine;

// Added at runtime to the ship (LevelManager.Instance.Ship) by JuiceCoordinator.
// - Hydro-jet exhaust: 4 nozzles on the hull (ship-local ±x, ±y). The nozzles opposite MovementModule.Thrust
//   glow and blow glowing cavitation bubbles plus a turquoise wake of soft motes that drag and drift (world-space
//   particles, so they stay behind as a wake). Thruster loop + a light rumble for the pilot.
// - Low HP (< 30 %): Alarm loop, pulsing red screen-edge glow, dark murk, bubbles and sparks leaking from the hull.
// - Hydro-Boost burst + recharge glow, and the electrical sparks inside the cabin when the hull is hit.
public class ShipJuice : MonoBehaviour {
    [SerializeField] float jetSpeed = 16f;
    [SerializeField] float bubbleRate = 55f;   // per second per nozzle at full thrust
    [SerializeField] float wakeRate = 45f;
    [SerializeField] float lowHealth = 0.3f;

    static readonly Vector2[] NozzleDirs = { Vector2.right, Vector2.up, Vector2.left, Vector2.down };

    Rigidbody2D body;
    MovementModule movement;
    SpaceshipController pilotConsole;
    Damageable health;
    float hullRadius = 9.65f;
    SpriteRenderer[] nozzles = new SpriteRenderer[4];
    float[] glow = new float[4], bubbleAcc = new float[4], wakeAcc = new float[4];
    float rumbleTimer, leakTimer, sparkTimer, pulseTimer;

    public bool IsLowHealth => health != null && !health.IsDead && health.Health / health.MaxHealth < lowHealth;

    void Awake() {
        body = GetComponent<Rigidbody2D>();
        movement = GetComponentInChildren<MovementModule>(true);
        health = GetComponent<Damageable>();
        if (TryGetComponent(out CircleCollider2D hull)) {
            Vector3 s = transform.lossyScale;
            hullRadius = hull.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
        }
        foreach (var c in GetComponentsInChildren<SpaceshipController>(true)) {
            if (movement != null && c.Module == movement) { pilotConsole = c; break; }
        }
        for (int i = 0; i < 4; i++) {
            var go = new GameObject("JuiceNozzleGlow" + i);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = NozzleDirs[i] * (hullRadius + 0.2f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = JuiceVfx.HaloSprite;
            if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
            sr.sortingOrder = 3;
            sr.enabled = false;
            nozzles[i] = sr;
        }
    }

    // Plants (CaveFlora.shader) bend away from the hull. z = 0 switches it off
    static readonly int ShipWakeId = Shader.PropertyToID("_ShipWake");

    void OnDisable() => Shader.SetGlobalVector(ShipWakeId, Vector4.zero);

    void Update() {
        float dt = Time.deltaTime;
        Vector2 at = transform.position;
        Shader.SetGlobalVector(ShipWakeId, new Vector4(at.x, at.y, hullRadius, body != null ? Mathf.Clamp01(body.linearVelocity.magnitude / 20f) : 0f));
        bool playing = LevelGate.IsPlaying;
        Vector2 thrust = movement != null && playing ? movement.Thrust : Vector2.zero;
        float amount = Mathf.Clamp01(thrust.magnitude);

        UpdateJets(thrust, amount, dt);
        UpdateBoost(dt);

        if (amount > 0.05f) {
            JuiceAudio.Loop(Sfx.Thruster, this, 0.55f + 0.45f * amount, 0.9f + 0.2f * amount);
            rumbleTimer -= Time.unscaledDeltaTime;
            if (rumbleTimer <= 0f) {
                rumbleTimer = 0.1f;
                JuiceRumble.Operator(pilotConsole, 0.07f * amount, 0.03f * amount, 0.14f);
            }
        }

        if (playing && IsLowHealth) LowHealth(dt);
    }

    // --- Hydro-Boost ---

    const float BoostWakeTime = 0.4f;
    float boostWake, boostAcc, readyT = 1f;
    Vector2 boostDir;
    LineRenderer readyRing;

    public void Boosted(Vector2 dir) {
        boostDir = dir;
        boostWake = BoostWakeTime;
        boostAcc = 0f;
        Vector2 center = transform.position, side = new Vector2(-dir.y, dir.x);
        Vector2 rear = center - dir * (hullRadius + 0.5f);

        // Cavitation shockwave behind the ship (kept off the hull, so the crew stays readable)
        Vector2 wake = rear - dir * 3.5f;
        JuiceVfx.Flash(rear - dir, 4.5f, JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Turquoise, Color.white, 0.4f), 2.5f), 0.18f);
        JuiceVfx.Ring(wake, 1f, 8f, JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Turquoise, Color.white, 0.4f), 3.5f), 0.45f, 0.4f);
        JuiceVfx.Ring(wake - dir * 2f, 0.5f, 5f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 2.5f), 0.55f, 0.3f);
        JuiceVfx.GlowRing(wake, 1f, 6f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 1.2f) * new Color(1f, 1f, 1f, 0.5f), 0.6f);
        JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, rear, -dir, 80f, 34, 26f, new Color(0.7f, 1f, 0.95f), 1f, 1.7f);
        JuiceVfx.Emit(JuiceVfx.Layer.Motes, rear, -dir, 60f, 22, 34f, JuiceVfx.Turquoise, 1f, 1.2f);
        // Speed streaks sliding back along the flanks
        for (int i = 0; i < 26; i++) {
            float flank = (i % 2 == 0 ? 1f : -1f) * hullRadius * Random.Range(1.05f, 1.6f); // past the hull, not across the cabin
            Vector2 p = center + side * flank + dir * Random.Range(-4f, 14f);
            JuiceVfx.Emit(JuiceVfx.Layer.Sparks, p, -dir, 4f, 1, Random.Range(60f, 110f), Color.Lerp(JuiceVfx.Aqua, Color.white, 0.4f), Random.Range(0.3f, 0.5f), 0.5f);
        }
        for (int i = 0; i < 4; i++) {
            float w = Mathf.Max(0f, Vector2.Dot(-dir, transform.TransformDirection(NozzleDirs[i])));
            glow[i] = Mathf.Max(glow[i], 1.2f * w);
        }

        JuiceAudio.Play(Sfx.Boost, center);
        JuiceCamera.ZoomPunch(0.09f);
        JuiceCamera.Kick(-dir, 1.3f);
        JuiceCamera.Shake(0.2f);
        JuiceRumble.Operator(pilotConsole, 0.7f, 0.5f, 0.3f);
    }

    // Someone took the helm: every nozzle lights up for a moment
    public void EnginePulse() {
        for (int i = 0; i < 4; i++) glow[i] = Mathf.Max(glow[i], 0.8f);
    }

    public void BoostReady() {
        readyT = 0f;
        for (int i = 0; i < 4; i++) glow[i] = Mathf.Max(glow[i], 0.55f);
        JuiceAudio.Play(Sfx.BoostReady, transform.position);
        JuiceRumble.Operator(pilotConsole, 0f, 0.15f, 0.08f);
    }

    void UpdateBoost(float dt) {
        // The rest of the wash, streaming out behind while the surge lasts
        if (boostWake > 0f && dt > 0f) {
            boostWake -= dt;
            boostAcc += 110f * Mathf.Clamp01(boostWake / BoostWakeTime) * dt;
            int n = Mathf.FloorToInt(boostAcc);
            boostAcc -= n;
            Vector2 side = new Vector2(-boostDir.y, boostDir.x);
            for (int i = 0; i < n; i++) {
                Vector2 p = (Vector2)transform.position - boostDir * (hullRadius + 0.5f) + side * Random.Range(-3.5f, 3.5f);
                if (Random.value < 0.5f) JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, -boostDir, 40f, 1, 14f, new Color(0.7f, 1f, 0.95f), Random.Range(0.4f, 1f), 1.5f);
                else JuiceVfx.Emit(JuiceVfx.Layer.Motes, p, -boostDir, 30f, 1, 22f, JuiceVfx.Turquoise, Random.Range(0.6f, 1.2f), 1f);
            }
        }

        // Recharged: a soft ring breathes out of the hull once (a child, so it rides along)
        if (readyT >= 1f) return;
        readyT += dt / 0.5f;
        if (readyRing == null) {
            var mat = JuiceVfx.LineMaterial(1.6f);
            if (mat == null) { readyT = 1f; return; }
            var go = new GameObject("JuiceBoostReady");
            go.transform.SetParent(transform, false);
            readyRing = go.AddComponent<LineRenderer>();
            readyRing.sharedMaterial = mat;
            readyRing.useWorldSpace = false;
            readyRing.loop = true;
            readyRing.textureMode = LineTextureMode.Stretch;
            readyRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            readyRing.sortingOrder = 4;
            const int n = 72;
            float r = hullRadius / Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.x));
            readyRing.positionCount = n;
            for (int i = 0; i < n; i++) {
                float a = i * Mathf.PI * 2f / n;
                readyRing.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
            }
        }
        readyRing.enabled = readyT < 1f;
        float k = Mathf.Clamp01(readyT);
        readyRing.transform.localScale = Vector3.one * Mathf.Lerp(1.01f, 1.06f, k);
        readyRing.widthMultiplier = 0.9f;
        Color c = JuiceVfx.Turquoise;
        readyRing.startColor = readyRing.endColor = new Color(c.r, c.g, c.b, 0.7f * Mathf.Sin(k * Mathf.PI));
    }

    // --- Cabin sparks: short electrical crackles just inside the hull, on the side that was hit (ship space) ---

    public void InteriorSparks(Vector2 worldPoint, float strength) {
        Vector2 toward = worldPoint - (Vector2)transform.position;
        toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector2.up;
        Color hot = new Color(1f, 0.85f, 0.45f), electric = new Color(0.6f, 0.95f, 1f);
        int spots = strength > 0.6f ? 3 : 2;
        for (int i = 0; i < spots; i++) {
            Vector2 dir = Quaternion.Euler(0f, 0f, Random.Range(-32f, 32f)) * toward;
            Vector2 p = (Vector2)transform.position + dir * (hullRadius * Random.Range(0.52f, 0.7f));
            JuiceVfx.ShipBurst(p, -dir, 120f, Mathf.RoundToInt(Mathf.Lerp(4f, 9f, strength)), 14f, i % 2 == 0 ? electric : hot, 0.28f, 0.4f, transform, true);
            JuiceVfx.ShipBurst(p, -dir, 60f, 2, 1f, electric, 0.9f, 0.14f, transform, true); // the short circuit's own flash
        }
    }

    void UpdateJets(Vector2 thrust, float amount, float dt) {
        Vector2 exhaust = thrust.sqrMagnitude > 1e-4f ? -thrust.normalized : Vector2.zero;
        for (int i = 0; i < 4; i++) {
            Vector2 dir = transform.TransformDirection(NozzleDirs[i]);
            float w = Mathf.Max(0f, Vector2.Dot(exhaust, dir));
            w = w * w * amount;
            glow[i] = Mathf.MoveTowards(glow[i], w, (w > glow[i] ? 8f : 3f) * Mathf.Max(dt, 0f));

            var sr = nozzles[i];
            sr.enabled = glow[i] > 0.01f && sr.sprite != null;
            if (sr.enabled) {
                float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 18f, i * 3.1f);
                sr.transform.localScale = new Vector3(4f + 3f * glow[i], 4f + 3f * glow[i], 1f) * flicker;
                sr.color = JuiceVfx.Hdr(JuiceVfx.Turquoise, 2f * glow[i] * flicker) * new Color(1f, 1f, 1f, Mathf.Clamp01(glow[i] * 1.4f));
            }

            if (w <= 0.01f || dt <= 0f) { bubbleAcc[i] = wakeAcc[i] = 0f; continue; }
            Vector2 nozzle = (Vector2)transform.position + dir * (hullRadius + 0.4f);
            Vector2 side = new Vector2(-dir.y, dir.x);

            bubbleAcc[i] += bubbleRate * w * dt;
            int nb = Mathf.FloorToInt(bubbleAcc[i]);
            bubbleAcc[i] -= nb;
            for (int k = 0; k < nb; k++) {
                Vector2 p = nozzle + side * Random.Range(-1.2f, 1.2f);
                JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, dir, 26f, 1, jetSpeed * Random.Range(0.6f, 1.1f), new Color(0.7f, 1f, 0.95f), Random.Range(0.3f, 0.85f), Random.Range(0.8f, 1.6f));
            }

            wakeAcc[i] += wakeRate * w * dt;
            int nw = Mathf.FloorToInt(wakeAcc[i]);
            wakeAcc[i] -= nw;
            for (int k = 0; k < nw; k++) {
                Vector2 p = nozzle + side * Random.Range(-0.9f, 0.9f);
                Color c = Random.value < 0.8f ? JuiceVfx.Turquoise : JuiceVfx.Aqua;
                JuiceVfx.Emit(JuiceVfx.Layer.Motes, p, dir, 18f, 1, jetSpeed * Random.Range(1f, 1.6f), c, Random.Range(0.5f, 1.1f), Random.Range(0.7f, 1.3f));
            }
        }
    }

    void LowHealth(float dt) {
        JuiceAudio.Loop(Sfx.Alarm, this, 1f, 1f);

        pulseTimer -= Time.unscaledDeltaTime;
        if (pulseTimer <= 0f) {
            pulseTimer = 1.05f;
            JuiceCamera.Vignette(0.32f, new Color(1f, 0.08f, 0.12f));
        }
        if (dt <= 0f) return;

        leakTimer -= dt;
        if (leakTimer <= 0f) {
            leakTimer = Random.Range(0.08f, 0.16f);
            Vector2 dir = Random.insideUnitCircle.normalized;
            Vector2 p = (Vector2)transform.position + dir * (hullRadius * Random.Range(0.85f, 1.02f));
            JuiceVfx.Emit(JuiceVfx.Layer.Murk, p, dir, 60f, 1, 4f, new Color(0.01f, 0.012f, 0.02f, 0.95f), Random.Range(3.5f, 5.5f), 1.8f);
            JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, dir, 70f, 2, 6f, new Color(0.75f, 0.95f, 1f), 0.6f, 1.4f);
        }

        sparkTimer -= dt;
        if (sparkTimer <= 0f) {
            sparkTimer = Random.Range(0.3f, 0.8f);
            Vector2 dir = Random.insideUnitCircle.normalized;
            Vector2 p = (Vector2)transform.position + dir * hullRadius;
            JuiceVfx.Burst(p, dir, 70f, Random.Range(5, 10), 22f, JuiceVfx.Amber, 0.3f, 0.35f);
            JuiceVfx.Flash(p, 2.2f, JuiceVfx.Hdr(JuiceVfx.Amber, 3f), 0.12f);
        }
    }

    void OnDestroy() {
        foreach (var n in nozzles) if (n != null) Destroy(n.gameObject);
        if (readyRing != null) Destroy(readyRing.gameObject);
    }
}

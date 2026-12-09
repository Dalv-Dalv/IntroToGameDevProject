using UnityEngine;

// Added at runtime to the ship (LevelManager.Instance.Ship) by JuiceCoordinator.
// - Hydro-jet exhaust: 4 nozzles on the hull (ship-local ±x, ±y). The nozzles opposite MovementModule.Thrust
//   glow and blow glowing cavitation bubbles plus a turquoise wake of soft motes that drag and drift (world-space
//   particles, so they stay behind as a wake). Thruster loop + a light rumble for the pilot.
// - Low HP (< 30 %): Alarm loop, pulsing red screen-edge glow, dark murk, bubbles and sparks leaking from the hull.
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

    void Update() {
        float dt = Time.deltaTime;
        bool playing = LevelGate.IsPlaying;
        Vector2 thrust = movement != null && playing ? movement.Thrust : Vector2.zero;
        float amount = Mathf.Clamp01(thrust.magnitude);

        UpdateJets(thrust, amount, dt);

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
    }
}

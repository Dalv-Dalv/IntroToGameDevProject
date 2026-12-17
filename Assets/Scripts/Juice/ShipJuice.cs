using UnityEngine;

// Added at runtime to the ship (LevelManager.Instance.Ship) by JuiceCoordinator.
// - Hydro-jet exhaust: 4 nozzle pairs on the hull (ship-local ±x, ±y). The ones opposite MovementModule.Thrust ramp up
//   smoothly: glowing plumes fixed to the nozzles (longer, wider and brighter while boosting), and soft streaks of water
//   plus fine cavitation bubbles that stay behind in the world. Thruster loop + a light rumble for the pilot.
// - Hull art: the PNG layers in Art/Ship (plates, rim light, lamps, cabin wall, glass), on the ship root. Never under
//   Interior, which PlayerAndSpaceshipSync copies.
// - Progressive damage: cracks near the last hit below 75 / 50 / 25 % HP, with leaking bubbles and cabin sparks from 50 %
//   and glowing cracks from 25 %. They fade when the ship is healed; every level starts with a fresh ShipJuice.
// - Low HP (< 30 %): Alarm loop, muffled sound, pulsing red screen-edge glow, dark murk, bubbles and sparks leaking from the hull.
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
    float[] glow = new float[4], bubbleAcc = new float[4], wakeAcc = new float[4], mistAcc = new float[4];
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
        art = JuiceCoordinator.HullArt;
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

        UpdateHull();
        UpdateCabinLight(dt);
        UpdateJets(thrust, dt);
        UpdatePlumes(dt);
        UpdateBoost(dt);
        UpdateDamage(dt, playing);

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
        JuiceVfx.Ring(wake, 1f, 8f, JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Turquoise, Color.white, 0.4f), WakeOn ? 1.6f : 3.5f), 0.45f, WakeOn ? 0.22f : 0.4f);
        if (!WakeOn) JuiceVfx.Ring(wake - dir * 2f, 0.5f, 5f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 2.5f), 0.55f, 0.3f);
        JuiceVfx.GlowRing(wake, 1f, 6f, JuiceVfx.Hdr(JuiceVfx.Turquoise, 1.2f) * new Color(1f, 1f, 1f, 0.5f), 0.6f);
        JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, rear, -dir, 80f, 34, 26f, new Color(0.7f, 1f, 0.95f), BubbleSize, 1.7f);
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

        JuiceVfx.Blast(rear - dir * 2f, 0.9f);
        if (JuiceCoordinator.MicroReactionsOn) CrewJuice.BraceAll(dir);
        JuiceAudio.Play(Sfx.Boost, center);
        JuiceCamera.Surge(dir);
        JuiceCamera.ZoomPunch(JuiceCoordinator.SpeedCameraOn ? 0.04f : 0.09f);
        JuiceCamera.Kick(-dir, 1f);
        JuiceCamera.Shake(0.35f);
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
                if (Random.value < 0.5f) JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, -boostDir, 40f, 1, 14f, new Color(0.7f, 1f, 0.95f), Random.Range(0.4f, 1f) * BubbleSize, 1.5f);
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

    // --- The warm cabin light stutters when the hull is hit ---

    const float FlickerTime = 0.6f;
    UnityEngine.Rendering.Universal.Light2D cabinLight;
    float cabinIntensity, flicker, flickerPower;

    public void FlickerLights(float strength) {
        if (!JuiceCoordinator.MicroReactionsOn) return;
        if (cabinLight == null) {
            var lamp = transform.Find("CabinLight");
            if (lamp == null || !lamp.TryGetComponent(out cabinLight)) return;
            cabinIntensity = cabinLight.intensity;
        }
        flicker = FlickerTime;
        flickerPower = Mathf.Clamp01(0.45f + 0.5f * strength) * JuiceSettings.Flashes;
    }

    void UpdateCabinLight(float dt) {
        if (flicker <= 0f || cabinLight == null) return;
        flicker = Mathf.Max(0f, flicker - dt);
        // Out at once, then a few uneven stutters that settle. 1 again exactly when it ends
        float k = flicker / FlickerTime;
        float dark = k > 0.85f ? 1f : Mathf.PerlinNoise(flicker * 26f, 7.7f) > 0.5f ? 1f : 0.2f;
        cabinLight.intensity = cabinIntensity * (1f - dark * flickerPower * Mathf.Sqrt(k));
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

    // --- Hydro-jets ---

    [Header("Hydro-jets")]
    [SerializeField] float fineBubbleRate = 38f;
    [SerializeField] float mistRate = 85f;
    [SerializeField] float jetRamp = 0.08f;          // SmoothDamp time: about 0.15 s from one steering direction to the next
    [SerializeField] float plumeLength = 6.2f, plumeWidth = 3f; // at full thrust
    const float JetOffset = 1.95f;                   // the two jets of a side, left and right of the turret
    const float BoostJet = 1.6f;                     // jet power during a Hydro-Boost, 1 = full thrust

    readonly float[] jet = new float[4], jetVelocity = new float[4]; // smoothed power of each side, 0 to BoostJet
    readonly SpriteRenderer[] bells = new SpriteRenderer[8], plumes = new SpriteRenderer[8], cores = new SpriteRenderer[8];
    float plumeTilt, plumeTiltUp;                    // degrees, the plumes trail behind sideways motion
    Vector2 lastPosition;

    static bool WakeOn => JuiceCoordinator.HydroWakeOn;
    static float BubbleSize => WakeOn ? 0.45f : 1f;

    void UpdateJets(Vector2 thrust, float dt) {
        bool boosting = boostWake > 0f;
        Vector2 exhaust = boosting ? -boostDir : thrust.sqrMagnitude > 1e-4f ? -thrust.normalized : Vector2.zero;
        float amount = boosting ? BoostJet : Mathf.Clamp01(thrust.magnitude);
        Vector2 at = transform.position, moved = at - lastPosition;
        lastPosition = at;
        if (moved.sqrMagnitude > 25f) moved = Vector2.zero; // first frame or a teleport

        for (int i = 0; i < 4; i++) {
            Vector2 dir = transform.TransformDirection(NozzleDirs[i]);
            float target = Mathf.Max(0f, Vector2.Dot(exhaust, dir)) * amount;
            if (dt > 0f) jet[i] = Mathf.Max(0f, Mathf.SmoothDamp(jet[i], target, ref jetVelocity[i], jetRamp, Mathf.Infinity, dt));
            if (target <= 0f && jet[i] < 0.004f) jet[i] = jetVelocity[i] = 0f;
            float w = jet[i];
            glow[i] = Mathf.Max(Mathf.Min(w, 1.2f), Mathf.MoveTowards(glow[i], 0f, 3f * Mathf.Max(dt, 0f))); // pulses (EnginePulse, boost) fade on their own

            var sr = nozzles[i];
            sr.enabled = glow[i] > 0.01f && sr.sprite != null;
            sr.sortingOrder = WakeOn ? -1 : 3; // behind the turret and the hull, so only its light spills out
            if (sr.enabled) {
                float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(Time.time * 18f, i * 3.1f);
                sr.transform.localScale = new Vector3(4f + 3f * glow[i], 4f + 3f * glow[i], 1f) * flicker;
                if (WakeOn) sr.transform.localScale = (i % 2 == 0 ? new Vector3(3f, 7f, 1f) : new Vector3(7f, 3f, 1f)) * ((0.8f + 0.3f * glow[i]) * flicker);
                sr.color = JuiceVfx.Hdr(JuiceVfx.Turquoise, 2f * glow[i] * flicker) * new Color(1f, 1f, 1f, Mathf.Clamp01(glow[i] * 1.4f));
            }

            if (w <= 0.03f || dt <= 0f) { bubbleAcc[i] = wakeAcc[i] = mistAcc[i] = 0f; continue; }
            Vector2 nozzle = at + dir * (hullRadius + 0.4f);
            Vector2 side = new Vector2(-dir.y, dir.x);

            int bubbles = Due(ref bubbleAcc[i], (WakeOn ? fineBubbleRate : bubbleRate) * w * dt);
            for (int k = 0; k < bubbles; k++) {
                if (WakeOn) {
                    // Tiny cavitation bubbles shed from the two jets, not a cloud of rings
                    JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, JetPoint(0.4f), dir, 16f, 1, jetSpeed * Random.Range(0.5f, 1.2f), new Color(0.6f, 0.95f, 1f), Random.Range(0.14f, 0.34f), Random.Range(0.5f, 1.1f));
                    continue;
                }
                Vector2 p = nozzle + side * Random.Range(-1.2f, 1.2f);
                JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, dir, 26f, 1, jetSpeed * Random.Range(0.6f, 1.1f), new Color(0.7f, 1f, 0.95f), Random.Range(0.3f, 0.85f), Random.Range(0.8f, 1.6f));
            }

            int motes = Due(ref wakeAcc[i], (WakeOn ? wakeRate * 0.2f : wakeRate) * w * dt);
            for (int k = 0; k < motes; k++) {
                Vector2 p = nozzle + side * Random.Range(-0.9f, 0.9f);
                Color c = Random.value < 0.8f ? JuiceVfx.Turquoise : JuiceVfx.Aqua;
                JuiceVfx.Emit(JuiceVfx.Layer.Motes, p, dir, 18f, 1, jetSpeed * Random.Range(1f, 1.6f), c, Random.Range(0.5f, 1.1f) * (WakeOn ? 0.7f : 1f), Random.Range(0.7f, 1.3f));
            }

            // Separate soft streaks that overlap into a wake: nothing connects them, so nothing can fold when the ship turns
            int mist = WakeOn ? Due(ref mistAcc[i], mistRate * w * dt) : 0;
            float strength = Mathf.Min(w, 1f);
            for (int k = 0; k < mist; k++) {
                bool fine = Random.value < 0.3f;
                Color c = Color.Lerp(JuiceVfx.Turquoise, JuiceVfx.Aqua, Random.value);
                c.a = (fine ? 0.4f : 0.15f) * strength;
                JuiceVfx.Emit(JuiceVfx.Layer.Wake, JetPoint(0.5f) + dir * Random.Range(0.2f, 1.6f), dir, 14f, 1, jetSpeed * Random.Range(1f, 1.5f), c,
                              (fine ? Random.Range(0.3f, 0.5f) : Random.Range(1.9f, 3.1f)) * (0.8f + 0.3f * w), Random.Range(0.8f, 1.4f));
            }

            // A spot at one of the two nozzles, anywhere along this frame's motion, so low frame rates leave no gaps
            Vector2 JetPoint(float spread) => nozzle - moved * Random.value + side * ((Random.value < 0.5f ? -1f : 1f) * JetOffset + Random.Range(-spread, spread));
        }
    }

    static int Due(ref float acc, float add) {
        acc += add;
        int n = Mathf.FloorToInt(acc);
        acc -= n;
        return n;
    }

    // Two glowing sprites on every nozzle: a soft plume and a short hot core. They only stretch and brighten with jet[]
    void UpdatePlumes(float dt) {
        bool on = WakeOn && JuiceVfx.JetSprite != null;
        if (bells[0] == null) {
            if (!on) return;
            float edge = Mathf.Sqrt(hullRadius * hullRadius - JetOffset * JetOffset) + 0.28f;
            for (int i = 0; i < bells.Length; i++) {
                Vector2 d = NozzleDirs[i / 2], s = new Vector2(-d.y, d.x) * (i % 2 == 0 ? -JetOffset : JetOffset);
                bells[i] = HullSprite("JuiceJetBell", JuiceSprites.Get(JuiceSprites.Shape.Nozzle), -1, -0.01f, litMaterial);
                plumes[i] = HullSprite("JuiceJetPlume", JuiceVfx.JetSprite, -2, 0f, JuiceVfx.SpriteMaterial);
                cores[i] = HullSprite("JuiceJetCore", JuiceVfx.JetSprite, -2, -0.01f, JuiceVfx.SpriteMaterial);
                bells[i].transform.localPosition = (Vector3)(d * edge + s) + Vector3.back * 0.01f;
                plumes[i].transform.localPosition = d * (edge + 0.2f) + s;
                cores[i].transform.localPosition = (Vector3)(d * (edge + 0.2f) + s) + Vector3.back * 0.01f;
                bells[i].transform.localRotation = Quaternion.Euler(0f, 0f, Vector2.SignedAngle(Vector2.up, d));
                bells[i].transform.localScale = Vector3.one * 1.1f;
            }
        }

        // The water drags the plumes back a little when the ship slides sideways
        Vector2 slide = body != null ? (Vector2)transform.InverseTransformDirection(body.linearVelocity) : Vector2.zero;
        float ease = 1f - Mathf.Exp(-7f * dt);
        plumeTilt = Mathf.Lerp(plumeTilt, Mathf.Clamp(slide.x / 12f, -1f, 1f) * 14f, ease);
        plumeTiltUp = Mathf.Lerp(plumeTiltUp, Mathf.Clamp(slide.y / 12f, -1f, 1f) * 14f, ease);

        for (int i = 0; i < bells.Length; i++) {
            float w = jet[i / 2];
            bells[i].enabled = on;
            plumes[i].enabled = cores[i].enabled = on && w > 0.01f;
            if (!on || w <= 0.01f) continue;

            Vector2 d = NozzleDirs[i / 2];
            float breathe = 0.93f + 0.14f * Mathf.PerlinNoise(Time.time * 7f, i * 5.3f), hot = Mathf.Clamp01((w - 1f) / (BoostJet - 1f));
            float length = plumeLength * Mathf.Pow(w, 0.8f) * (1f + 0.25f * hot) * breathe, width = plumeWidth * (0.55f + 0.45f * Mathf.Min(w, 1f) + 0.45f * hot);
            plumes[i].transform.localRotation = cores[i].transform.localRotation = Quaternion.Euler(0f, 0f, Vector2.SignedAngle(Vector2.up, d) + d.y * plumeTilt - d.x * plumeTiltUp);
            plumes[i].transform.localScale = new Vector3(width, length, 1f);
            cores[i].transform.localScale = new Vector3(width * 0.5f, length * 0.55f, 1f);

            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Min(w * 1.3f, 1f));
            Color outer = JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Turquoise, JuiceVfx.Aqua, 0.3f), 1.15f + 0.5f * hot), inner = JuiceVfx.Hdr(Color.Lerp(JuiceVfx.Turquoise, Color.white, 0.3f + 0.3f * hot), 1.6f + 0.8f * hot);
            outer.a = alpha * (0.65f + 0.25f * hot);
            inner.a = alpha * (0.75f + 0.25f * hot);
            plumes[i].color = outer;
            cores[i].color = inner;
        }
    }

    // --- Hull art layers ---

    JuiceCoordinator.HullSprites art;
    Material litMaterial;
    SpriteRenderer plating, rim, lamps, cabin, glass;

    SpriteRenderer HullSprite(string spriteName, Sprite sprite, int order, float z, Material material) {
        var go = new GameObject(spriteName) { layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (material != null) sr.sharedMaterial = material;
        sr.sortingOrder = order;
        return sr;
    }

    void UpdateHull() {
        bool on = JuiceCoordinator.HullDetailOn && art != null && art.plating != null;
        if (litMaterial == null) {
            // The same masked, lit material the hull sprite uses
            foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true)) if (sr.gameObject.name == "ShipSprite") litMaterial = sr.sharedMaterial;
            if (litMaterial == null) litMaterial = JuiceVfx.SpriteMaterial;
        }
        if (on && plating == null) {
            // Same order as the hull sprite (its rooms are a dark film over the wall); the z steps stack them in front of it
            cabin = HullSprite("JuiceHullCabin", art.cabin, 1, -0.005f, litMaterial);
            plating = HullSprite("JuiceHullPlating", art.plating, 1, -0.01f, litMaterial);
            lamps = HullSprite("JuiceHullLights", art.lights, 1, -0.02f, JuiceVfx.SpriteMaterial);
            rim = HullSprite("JuiceHullRim", art.rim, 1, -0.03f, JuiceVfx.SpriteMaterial);
            glass = HullSprite("JuiceHullGlass", art.glass, 4, 0f, JuiceVfx.SpriteMaterial); // over the crew, but almost invisible
        }
        if (plating == null) return;
        cabin.enabled = plating.enabled = lamps.enabled = rim.enabled = glass.enabled = on;
        if (!on) return;

        // Lamps breathe; they stutter when the ship is about to go down
        float lamp = 1.1f + 0.1f * Mathf.Sin(Time.time * 1.7f);
        if (flicker > 0f && cabinLight != null) lamp *= Mathf.Lerp(0.25f, 1f, cabinLight.intensity / Mathf.Max(0.01f, cabinIntensity));
        if (stage >= 3 && Mathf.PerlinNoise(Time.time * 9f, 0.3f) < 0.42f) lamp *= 0.3f;
        lamps.color = JuiceVfx.Hdr(Color.white, lamp);
    }

    // --- Progressive hull damage ---

    static readonly float[] StageHealth = { 0.75f, 0.5f, 0.25f };
    static readonly int[] StageCracks = { 0, 2, 4, 7 };
    const float CrackRadius = 8.35f; // on the armour, between the cabin and the outer edge

    class Scar { public float angle, radius, alpha, bubble, spark; public bool open; public SpriteRenderer crack, ember; }

    readonly System.Collections.Generic.List<Scar> scars = new();
    float lastHitAngle, lastHitTime = -10f; // ship-local degrees
    int stage;

    // Where a crack is open right now (world space), for repairs. Null = none
    public Vector2? OpenCrack {
        get {
            for (int i = scars.Count - 1; i >= 0; i--) if (scars[i].open && scars[i].crack != null) return scars[i].crack.transform.position;
            return null;
        }
    }

    // Where the hull was last hit (world space): the next cracks open there
    public void HullHit(Vector2 worldPoint) {
        Vector2 local = transform.InverseTransformPoint(worldPoint);
        if (local.sqrMagnitude < 0.01f) return;
        lastHitAngle = Mathf.Atan2(local.y, local.x) * Mathf.Rad2Deg;
        lastHitTime = Time.time;
    }

    void UpdateDamage(float dt, bool playing) {
        float hp = health != null ? health.Health / Mathf.Max(0.01f, health.MaxHealth) : 1f;
        stage = 0;
        if (JuiceCoordinator.HullDamageOn) foreach (float limit in StageHealth) if (hp < limit) stage++;

        int open = 0;
        foreach (var s in scars) if (s.open) open++;
        while (open < StageCracks[stage] && art != null && art.cracks != null && art.cracks.Length > 0) { OpenScar(); open++; }
        for (int i = scars.Count - 1; i >= 0 && open > StageCracks[stage]; i--) if (scars[i].open) { scars[i].open = false; open--; } // newest heals first

        for (int i = scars.Count - 1; i >= 0; i--) {
            var s = scars[i];
            s.alpha = Mathf.MoveTowards(s.alpha, s.open ? 1f : 0f, dt * (s.open ? 7f : 0.9f));
            if (!s.open && s.alpha <= 0f) {
                Destroy(s.crack.gameObject);
                Destroy(s.ember.gameObject);
                scars.RemoveAt(i);
                continue;
            }
            s.crack.color = new Color(1f, 1f, 1f, s.alpha);
            float hot = stage >= 3 ? 1f : stage == 2 ? 0.45f : 0f;
            s.ember.enabled = hot > 0f;
            if (hot > 0f) {
                float flicker = 0.55f + 0.45f * Mathf.PerlinNoise(Time.time * 4f, s.angle);
                s.ember.color = JuiceVfx.Hdr(new Color(1f, 0.34f, 0.12f), 1.7f * hot * flicker) * new Color(1f, 1f, 1f, 0.75f * hot * s.alpha);
            }
            if (s.open && playing && dt > 0f && stage >= 2) Leak(s, dt);
        }
    }

    void OpenScar() {
        // Around a fresh hit, alternating sides and never on top of another crack
        bool fresh = Time.time < lastHitTime + 1f;
        float start = fresh ? lastHitAngle : Random.Range(0f, 360f), angle = start;
        for (int k = 0; k < 16; k++) {
            angle = start + (k % 2 == 0 ? 1f : -1f) * ((k + 1) / 2) * 13f;
            bool free = true;
            foreach (var other in scars) if (Mathf.Abs(Mathf.DeltaAngle(other.angle, angle)) < 22f) { free = false; break; }
            if (free) break;
        }
        var dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
        var s = new Scar { angle = angle, radius = CrackRadius + Random.Range(-0.15f, 0.25f), open = true, spark = Random.Range(0.2f, 1.5f) };
        s.crack = HullSprite("JuiceHullCrack", art.cracks[scars.Count % art.cracks.Length], 1, -0.04f, JuiceVfx.SpriteMaterial);
        s.crack.transform.localPosition = (Vector3)(dir * s.radius) + Vector3.back * 0.04f;
        // Longer along the hull than across it, so it stays on the armour
        s.crack.transform.localRotation = Quaternion.Euler(0f, 0f, angle + (Random.value < 0.5f ? 0f : 180f));
        s.crack.transform.localScale = new Vector3(Random.Range(1.1f, 1.2f), Random.Range(1.6f, 1.9f), 1f);
        s.ember = HullSprite("JuiceHullEmber", JuiceVfx.HaloSprite, 1, -0.035f, JuiceVfx.SpriteMaterial); // behind the crack, which stays dark against it
        s.ember.transform.localPosition = (Vector3)(dir * s.radius) + Vector3.back * 0.035f;
        s.ember.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        s.ember.transform.localScale = new Vector3(2f, 3.6f, 1f);
        scars.Add(s);
        if (fresh) JuiceVfx.Debris(transform.TransformPoint(dir * hullRadius), transform.TransformDirection(dir), 80f, 3, 9f, new Color(0.25f, 0.35f, 0.45f), 0.35f, 0.8f);
    }

    void Leak(Scar s, float dt) {
        Vector2 dir = transform.TransformDirection(new Vector2(Mathf.Cos(s.angle * Mathf.Deg2Rad), Mathf.Sin(s.angle * Mathf.Deg2Rad)));
        s.bubble -= dt;
        if (s.bubble <= 0f) {
            s.bubble = Random.Range(0.12f, 0.35f) * (stage >= 3 ? 0.6f : 1f);
            Vector2 p = (Vector2)transform.position + dir * (hullRadius * Random.Range(0.96f, 1.02f));
            JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, dir, 40f, 1, 6f, new Color(0.65f, 0.92f, 1f), Random.Range(0.2f, 0.45f), 1.3f);
        }
        s.spark -= dt;
        if (s.spark <= 0f) {
            s.spark = stage >= 3 ? Random.Range(0.9f, 2.4f) : Random.Range(2.2f, 4.5f);
            if (!JuiceCoordinator.InteriorReactionsOn) return;
            Vector2 p = (Vector2)transform.position + dir * (hullRadius * 0.74f);
            JuiceVfx.ShipBurst(p, -dir, 110f, 5, 11f, new Color(1f, 0.85f, 0.45f), 0.22f, 0.4f, transform, true);
            JuiceVfx.ShipBurst(p, -dir, 60f, 1, 1f, new Color(0.6f, 0.95f, 1f), 0.7f, 0.12f, transform, true);
        }
    }

    void LowHealth(float dt) {
        JuiceAudio.Loop(Sfx.Alarm, this, 1f, 1f);
        JuiceAudio.Muffle();

        pulseTimer -= Time.unscaledDeltaTime;
        if (pulseTimer <= 0f) {
            pulseTimer = 1.05f;
            JuiceCamera.Vignette(0.32f, new Color(1f, 0.08f, 0.12f));
        }
        if (dt <= 0f) return;

        leakTimer -= dt;
        if (leakTimer <= 0f) {
            leakTimer = Random.Range(0.08f, 0.16f);
            Vector2 dir = DamagedSide();
            Vector2 p = (Vector2)transform.position + dir * (hullRadius * Random.Range(0.85f, 1.02f));
            JuiceVfx.Emit(JuiceVfx.Layer.Murk, p, dir, 60f, 1, 4f, new Color(0.01f, 0.012f, 0.02f, 0.95f), Random.Range(3.5f, 5.5f), 1.8f);
            JuiceVfx.Emit(JuiceVfx.Layer.Bubbles, p, dir, 70f, 2, 6f, new Color(0.75f, 0.95f, 1f), 0.6f * BubbleSize, 1.4f);
        }

        sparkTimer -= dt;
        if (sparkTimer <= 0f) {
            sparkTimer = Random.Range(0.3f, 0.8f);
            Vector2 dir = DamagedSide();
            Vector2 p = (Vector2)transform.position + dir * hullRadius;
            JuiceVfx.Burst(p, dir, 70f, Random.Range(5, 10), 22f, JuiceVfx.Amber, 0.3f, 0.35f);
            JuiceVfx.Flash(p, 2.2f, JuiceVfx.Hdr(JuiceVfx.Amber, 3f), 0.12f);
        }
    }

    // Smoke and sparks come out of a crack when there is one
    Vector2 DamagedSide() {
        if (scars.Count == 0) return Random.insideUnitCircle.normalized;
        float a = (scars[Random.Range(0, scars.Count)].angle + Random.Range(-6f, 6f)) * Mathf.Deg2Rad;
        return transform.TransformDirection(new Vector2(Mathf.Cos(a), Mathf.Sin(a)));
    }

    void OnDestroy() {
        foreach (var set in new[] { nozzles, bells, plumes, cores }) foreach (var sr in set) if (sr != null) Destroy(sr.gameObject);
        if (readyRing != null) Destroy(readyRing.gameObject);
    }
}

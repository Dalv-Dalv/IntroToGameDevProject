using UnityEngine;

// Added by JuiceCoordinator to every SpaceshipController (turret, pilot and shield consoles).
// Swaps the plain square for a terminal with a floating hologram that says what the station does, without any text:
//   ship's wheel = steering, crest under an arc = shield, crosshair + arrow = the turret on that side of the hull.
// - Idle: pale hologram. Focused by a free player (CrewJuice.SetFocus each frame): breathing, in that player's color.
//   Occupied: steady, in the operator's color, so you can see who is on which station.
// - Ring around the wheel and the crest: refills while the Hydro-Boost / Hydro-Pulse recharges and pops when it's ready.
//   Around a crosshair it shows the turret's heat instead.
// - Pulse(): a punchy flash + scale bump on grab/release.
// - Tether(): a quick energy pulse that races from the console to the module it controls, in the operator's color.
// The console's own sprite is only hidden, never recolored (DamageFlash caches and restores its color).
public class ConsoleJuice : MonoBehaviour {
    [SerializeField] float focusIntensity = 1.6f;
    [SerializeField] float occupiedIntensity = 0.8f;
    [Header("Hologram (world units)")]
    [SerializeField] float iconSize = 1.65f;
    [SerializeField] float iconHeight = 2.42f;   // above the floor; clears a diver's helmet
    [SerializeField] float lowDeckIconHeight = 2.3f; // the top and bottom decks have a lower ceiling
    [SerializeField] float ringRadius = 0.86f;
    [SerializeField] float ringWidth = 0.17f;

    static readonly Color IdleTint = new(0.62f, 0.86f, 1f), HeatTint = new(1f, 0.36f, 0.12f), ChargeTint = new(1f, 0.74f, 0.26f);
    const int RingPoints = 49;

    SpaceshipController console;
    SpriteRenderer source, rim, halo;
    SpriteRenderer terminal, screens, beamLight, disc, icon, track;
    LineRenderer ring;
    Transform hologram;
    TurretJuice turret;
    bool hasCooldown, stationOn;
    float floorY, lastCooldown, ready = 1f, phase;
    Color sourceColor;
    Color focusColor, glowColor = Color.white, pulseColor = Color.white;
    int focusFrame = -10;
    float glow, pulse, breatheTime;

    // The interact prompt goes above this point (clear of the hologram)
    public Vector3 PromptPoint {
        get {
            if (source == null) return transform.position + Vector3.up * 1.2f;
            if (!stationOn) return new Vector3(source.bounds.center.x, source.bounds.max.y + 0.7f, 0f);
            return hologram.position + Vector3.up * (iconSize * 0.5f + 0.35f);
        }
    }

    void Awake() {
        console = GetComponent<SpaceshipController>();
        source = GetComponent<SpriteRenderer>();
        if (source == null) source = GetComponentInChildren<SpriteRenderer>();
        if (source == null) return;
        sourceColor = source.color;
        floorY = source.sprite != null ? source.sprite.bounds.min.y : -0.5f;
        if (Mathf.Abs(transform.localPosition.y) > 4f) iconHeight = lowDeckIconHeight;
        phase = transform.localPosition.x * 1.7f + transform.localPosition.y;

        rim = MakeChild("JuiceConsoleRim", source.sprite, source.sortingOrder - 1);
        halo = MakeChild("JuiceConsoleHalo", JuiceVfx.HaloSprite, source.sortingOrder - 1);
        halo.transform.localPosition = new Vector3(0f, 0f, -0.05f); // in front of the cabin wall (same order)
    }

    SpriteRenderer MakeChild(string name, Sprite sprite, int order, Transform parent = null) {
        var go = new GameObject(name) { layer = source.gameObject.layer };
        go.transform.SetParent(parent != null ? parent : source.transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingLayerID = source.sortingLayerID;
        sr.sortingOrder = order;
        sr.enabled = false;
        return sr;
    }

    // Everything keeps the console's sorting order; a small z step puts one part in front of the other
    SpriteRenderer Part(string name, JuiceSprites.Shape shape, Transform parent, Vector2 at, float scale, float z) {
        var sr = MakeChild(name, JuiceSprites.Get(shape), source.sortingOrder, parent);
        sr.transform.localPosition = new Vector3(at.x, at.y, z);
        sr.transform.localScale = Vector3.one * scale;
        sr.enabled = true;
        return sr;
    }

    void BuildStation() {
        // The terminal's feet sit 0.86 half cells under its centre
        terminal = Part("JuiceTerminal", JuiceSprites.Shape.Terminal, source.transform, new Vector2(0f, floorY + 0.43f), 1f, -0.02f);
        terminal.sharedMaterial = source.sharedMaterial; // lit by the cabin like the rest of the ship
        screens = Part("JuiceTerminalScreens", JuiceSprites.Shape.TerminalScreen, source.transform, new Vector2(0f, floorY + 0.43f), 1f, -0.03f);

        hologram = new GameObject("JuiceHologram").transform;
        hologram.SetParent(source.transform, false);
        hologram.localPosition = new Vector3(0f, floorY + iconHeight, 0f);
        beamLight = Part("Beam", JuiceSprites.Shape.Beam, source.transform, new Vector2(0f, floorY + 0.82f), 1f, -0.04f);
        beamLight.transform.localScale = new Vector3(1.5f, iconHeight - 0.82f, 1f);
        disc = Part("Disc", JuiceSprites.Shape.Disc, hologram, Vector2.zero, iconSize * 1.12f, -0.05f);
        icon = Part("Icon", IconFor(out float turn, out Vector2 nudge), hologram, nudge, iconSize, -0.07f);
        icon.transform.localRotation = Quaternion.Euler(0f, 0f, turn);
        track = Part("Track", JuiceSprites.Shape.Track, hologram, Vector2.zero, ringRadius * 2f / 0.88f, -0.06f);

        var go = new GameObject("Ring") { layer = source.gameObject.layer };
        go.transform.SetParent(hologram, false);
        go.transform.localPosition = new Vector3(0f, 0f, -0.08f);
        ring = go.AddComponent<LineRenderer>();
        ring.sharedMaterial = JuiceVfx.LineMaterial(1.9f);
        ring.useWorldSpace = false;
        ring.textureMode = LineTextureMode.Stretch;
        ring.numCapVertices = 3;
        ring.sortingLayerID = source.sortingLayerID;
        ring.sortingOrder = source.sortingOrder;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.widthMultiplier = ringWidth;
        ring.enabled = false;
    }

    JuiceSprites.Shape IconFor(out float turn, out Vector2 nudge) {
        turn = 0f;
        nudge = Vector2.zero;
        hasCooldown = true;
        switch (console != null ? console.Module : null) {
            case ShieldModule:
                return JuiceSprites.Shape.Shield;
            case WeaponFire w:
                hasCooldown = false;
                // The arrow points at the side of the hull the turret sits on
                Vector2 side = transform.parent != null ? transform.parent.InverseTransformPoint(w.transform.position) : w.transform.localPosition;
                turn = Mathf.Round(Mathf.Atan2(side.y, side.x) * Mathf.Rad2Deg / 90f) * 90f;
                return JuiceSprites.Shape.Aim;
            default:
                return JuiceSprites.Shape.Helm;
        }
    }

    void ShowStation(bool on) {
        if (on && terminal == null) BuildStation();
        stationOn = on;
        source.enabled = !on;
        if (terminal == null) return;
        terminal.enabled = screens.enabled = beamLight.enabled = on;
        hologram.gameObject.SetActive(on);
        rim.sprite = on ? JuiceSprites.Get(JuiceSprites.Shape.TerminalGlow) : source.sprite;
        rim.transform.localPosition = on ? new Vector3(0f, floorY + 0.43f, -0.01f) : Vector3.zero;
        rim.sortingOrder = source.sortingOrder - (on ? 0 : 1); // over the hull overlays, under the terminal
    }

    // Called every frame by the crew member looking at this console
    public void SetFocus(Color color) {
        focusColor = color;
        focusFrame = Time.frameCount;
    }

    public void Pulse(Color color, float strength = 1f) {
        pulseColor = color;
        pulse = Mathf.Max(pulse, strength);
        if (source != null) {
            Vector2 p = ConsoleCenter;
            JuiceVfx.Flash(p, 3.2f, JuiceVfx.Hdr(Color.Lerp(color, Color.white, 0.35f), 3.5f), 0.18f);
            JuiceVfx.Ring(p, 0.3f, 2.4f, JuiceVfx.Hdr(color, 3f), 0.3f, 0.12f);
        }
    }

    void LateUpdate() {
        if (source == null || rim == null) return;
        if (stationOn != JuiceCoordinator.StationHologramsOn) ShowStation(!stationOn);

        float dt = Time.unscaledDeltaTime;
        breatheTime += dt;
        UpdateTether(Mathf.Min(dt, 0.05f));

        bool focused = focusFrame >= Time.frameCount - 1;
        var op = console != null ? console.CurrentOperator : null;
        float target = 0f;
        if (focused) { target = 1f; glowColor = focusColor; }
        else if (op != null) { target = occupiedIntensity / focusIntensity; glowColor = CrewJuice.ColorOf(op); }
        glow = Mathf.MoveTowards(glow, target, dt * (target > glow ? 9f : 4f));
        pulse = Mathf.MoveTowards(pulse, 0f, dt * 3.5f);

        float breathe = focused ? 0.82f + 0.18f * Mathf.Sin(breatheTime * 6f) : 1f;
        float p = pulse * pulse;
        if (stationOn) UpdateStation(Mathf.Min(dt, 0.05f), breathe, p, op != null);

        bool on = glow > 0.01f || pulse > 0.01f;
        rim.enabled = on && rim.sprite != null;
        halo.enabled = on && halo.sprite != null;
        if (!on) return;

        Color c = Color.Lerp(glowColor, Color.Lerp(pulseColor, Color.white, 0.4f), p);
        float intensity = focusIntensity * (glow * breathe + p * 1.4f);

        // A rim ~0.12 u wide around the sprite (scaled in the sprite's local space)
        Vector3 size = source.sprite != null ? source.sprite.bounds.size : Vector3.one;
        rim.transform.localScale = stationOn
            ? new Vector3(1f + 0.12f * p, 1f + 0.12f * p, 1f)
            : new Vector3(1f + 0.24f / Mathf.Max(0.05f, size.x) + 0.25f * p, 1f + 0.24f / Mathf.Max(0.05f, size.y) + 0.25f * p, 1f);
        rim.color = JuiceVfx.Hdr(c, intensity) * new Color(1f, 1f, 1f, Mathf.Clamp01(glow + p));

        float h = Mathf.Max(size.x, size.y) * (3f + 0.8f * p);
        halo.transform.localScale = new Vector3(h, h, 1f);
        halo.color = JuiceVfx.Hdr(c, intensity * 0.8f) * new Color(1f, 1f, 1f, 0.55f * Mathf.Clamp01(glow + p));
    }

    void UpdateStation(float dt, float breathe, float p, bool occupied) {
        // Keep the ship's hit flash: DamageFlash only knows the hidden square
        terminal.color = source.color == sourceColor ? Color.white : source.color;

        float cooldown = 0f, heat = 0f;
        bool ringOn = hasCooldown;
        switch (console != null ? console.Module : null) {
            case MovementModule m:
                cooldown = m.BoostCooldown01;
                ringOn = MovementModule.BoostEnabled;
                break;
            case ShieldModule s:
                cooldown = s.PulseCooldown01;
                ringOn = ShieldModule.PulseEnabled;
                break;
            case WeaponFire w:
                if (turret == null) w.TryGetComponent(out turret);
                if (turret != null) heat = turret.Heat01;
                break;
        }
        if (lastCooldown > 0f && cooldown <= 0f && ringOn) ReadyPop();
        lastCooldown = cooldown;
        ready = Mathf.MoveTowards(ready, 1f, dt / 0.45f);
        float pop = (1f - ready) * (1f - ready);

        Color tint = Color.Lerp(IdleTint, glowColor, Mathf.Clamp01(glow * 2.2f));
        tint = Color.Lerp(tint, Color.Lerp(pulseColor, Color.white, 0.5f), p);
        float bright = Mathf.Lerp(1.05f, occupied ? 1.15f : 1.35f, glow) * breathe + p * 1.2f + pop * 1.8f;
        float charging = cooldown > 0f ? 0.75f : 1f;

        float bob = Mathf.Sin(Time.time * 1.8f + phase) * 0.035f;
        hologram.localPosition = new Vector3(0f, floorY + iconHeight + bob, 0f);
        hologram.localScale = Vector3.one * (1f + 0.10f * glow + 0.22f * p + 0.38f * pop);

        Color iconTint = Color.Lerp(tint, HeatTint, heat * 0.3f);
        icon.color = JuiceVfx.Hdr(iconTint, bright * charging + heat * 0.35f);
        screens.color = JuiceVfx.Hdr(iconTint, bright * 0.85f);
        disc.color = new Color(0.015f, 0.05f, 0.09f, 0.62f);
        beamLight.color = JuiceVfx.Hdr(tint, 1f) * new Color(1f, 1f, 1f, 0.26f + 0.2f * glow);

        track.enabled = ringOn;
        track.color = JuiceVfx.Hdr(tint, 0.8f) * new Color(1f, 1f, 1f, cooldown > 0f ? 0.22f : 0.55f);
        if (cooldown > 0f) DrawRing(1f - cooldown, Color.Lerp(ChargeTint, tint, Mathf.Pow(1f - cooldown, 3f)), 1f);
        else if (pop > 0.01f) DrawRing(1f, Color.Lerp(tint, Color.white, pop), pop);
        else if (heat > 0.03f) DrawRing(heat, Color.Lerp(ChargeTint, HeatTint, heat), Mathf.Clamp01(heat * 5f));
        else ring.enabled = false;
    }

    // Clockwise from the top
    void DrawRing(float fill, Color color, float alpha) {
        int n = Mathf.Clamp(Mathf.CeilToInt(fill * (RingPoints - 1)) + 1, 2, RingPoints);
        ring.enabled = true;
        ring.positionCount = n;
        for (int i = 0; i < n; i++) {
            float a = Mathf.Min(i / (float)(RingPoints - 1), fill) * Mathf.PI * 2f;
            ring.SetPosition(i, new Vector3(Mathf.Sin(a) * ringRadius, Mathf.Cos(a) * ringRadius, 0f));
        }
        color.a = alpha;
        ring.startColor = ring.endColor = color;
    }

    void ReadyPop() {
        ready = 0f;
        Color c = Color.Lerp(glow > 0.2f ? glowColor : IdleTint, Color.white, 0.35f);
        JuiceVfx.Flash(hologram.position, 2.6f, JuiceVfx.Hdr(c, 2.4f), 0.2f);
        JuiceVfx.Ring(hologram.position, ringRadius, ringRadius * 1.9f, JuiceVfx.Hdr(c, 2.6f), 0.35f, 0.12f);
    }

    void OnDisable() {
        if (rim != null) rim.enabled = false;
        if (halo != null) halo.enabled = false;
        if (source != null && stationOn) ShowStation(false);
        EndTether();
    }

    void OnDestroy() {
        if (beam != null) Destroy(beam.gameObject);
    }

    // --- Energy tether ---

    const int TetherPoints = 14;
    [SerializeField] float tetherDuration = 0.4f;

    LineRenderer beam, beamGlow;
    SpriteRenderer beamHead;
    System.Func<Vector2> tetherTarget;
    Color tetherColor;
    float tetherT = -1f;
    bool tetherLanded;
    readonly Vector3[] tetherPoints = new Vector3[TetherPoints];

    Vector2 ConsoleCenter => source != null ? source.transform.position : transform.position;

    // target is read every frame, so the beam stays glued to the moving ship
    public void Tether(System.Func<Vector2> target, Color color) {
        if (target == null || JuiceVfx.LineMaterial(1f) == null) return;
        if (beam == null) BuildBeam();
        tetherTarget = target;
        tetherColor = color;
        tetherT = 0f;
        tetherLanded = false;
        beam.enabled = beamGlow.enabled = beamHead.enabled = true;
        UpdateTether(0f);
    }

    void BuildBeam() {
        var go = new GameObject("JuiceTether");
        beam = BeamLine(go, 3.2f, JuiceVfx.EffectSortingOrder + 2);
        var g = new GameObject("Glow");
        g.transform.SetParent(go.transform, false);
        beamGlow = BeamLine(g, 1.1f, JuiceVfx.EffectSortingOrder + 1);
        var h = new GameObject("Head");
        h.transform.SetParent(go.transform, false);
        beamHead = h.AddComponent<SpriteRenderer>();
        beamHead.sprite = JuiceVfx.HaloSprite;
        if (JuiceVfx.SpriteMaterial != null) beamHead.sharedMaterial = JuiceVfx.SpriteMaterial;
        beamHead.sortingOrder = JuiceVfx.EffectSortingOrder + 3;
    }

    static LineRenderer BeamLine(GameObject go, float intensity, int order) {
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = JuiceVfx.LineMaterial(intensity);
        line.useWorldSpace = true;
        line.positionCount = TetherPoints;
        line.numCapVertices = 4;
        line.textureMode = LineTextureMode.Stretch;
        line.sortingOrder = order;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return line;
    }

    void UpdateTether(float dt) {
        if (tetherT < 0f) return;
        tetherT += dt;
        float k = tetherT / tetherDuration;
        if (k >= 1f || !JuiceCoordinator.ConsoleTetherOn) { EndTether(); return; }

        Vector2 from = ConsoleCenter, to = tetherTarget();
        Vector2 d = to - from;
        Vector2 bend = new Vector2(-d.y, d.x) * 0.08f; // a gentle arc, so it reads as energy rather than a ruler line
        // The head races out, the tail catches up
        float head = 1f - Mathf.Pow(1f - Mathf.Clamp01(k / 0.55f), 3f);
        float tail = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, k));
        for (int i = 0; i < TetherPoints; i++) {
            float u = Mathf.Lerp(tail, head, i / (float)(TetherPoints - 1));
            tetherPoints[i] = from + d * u + bend * (4f * u * (1f - u));
        }
        beam.SetPositions(tetherPoints);
        beamGlow.SetPositions(tetherPoints);

        float fade = 1f - Mathf.InverseLerp(0.7f, 1f, k);
        Color hot = Color.Lerp(tetherColor, Color.white, 0.45f);
        beam.startColor = new Color(hot.r, hot.g, hot.b, 0.25f * fade);
        beam.endColor = new Color(hot.r, hot.g, hot.b, fade);
        beam.startWidth = 0.15f;
        beam.endWidth = 0.4f;
        beamGlow.startColor = new Color(tetherColor.r, tetherColor.g, tetherColor.b, 0.1f * fade);
        beamGlow.endColor = new Color(tetherColor.r, tetherColor.g, tetherColor.b, 0.6f * fade);
        beamGlow.startWidth = 0.5f;
        beamGlow.endWidth = 1.4f;
        beamHead.transform.position = tetherPoints[TetherPoints - 1];
        beamHead.transform.localScale = Vector3.one * Mathf.Lerp(1.3f, 2.4f, head);
        beamHead.color = JuiceVfx.Hdr(hot, 3f) * new Color(1f, 1f, 1f, fade);

        if (!tetherLanded && k >= 0.5f) {
            tetherLanded = true;
            JuiceVfx.Flash(to, 3.4f, JuiceVfx.Hdr(hot, 3.5f), 0.2f);
            JuiceVfx.Ring(to, 0.4f, 2.6f, JuiceVfx.Hdr(tetherColor, 3f), 0.3f, 0.14f);
        }
    }

    void EndTether() {
        tetherT = -1f;
        if (beam != null) beam.enabled = beamGlow.enabled = beamHead.enabled = false;
    }
}

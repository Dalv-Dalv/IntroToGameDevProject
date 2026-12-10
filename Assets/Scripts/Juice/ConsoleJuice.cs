using UnityEngine;

// Added by JuiceCoordinator to every SpaceshipController (turret, pilot and shield consoles).
// The console's own sprite is never recolored (DamageFlash caches and restores it). Instead two runtime children:
//   a rim (the same sprite, slightly bigger, behind it, HDR tint) and a soft halo, both in a crew member's color.
// - Focused by a free player (CrewJuice.SetFocus each frame): bright, breathing glow in that player's color.
// - Occupied: a dimmer steady glow in the operator's color, so you can see who is on which station.
// - Pulse(): a punchy flash + scale bump on grab/release.
// - Tether(): a quick energy pulse that races from the console to the module it controls, in the operator's color.
public class ConsoleJuice : MonoBehaviour {
    [SerializeField] float focusIntensity = 1.6f;
    [SerializeField] float occupiedIntensity = 0.8f;

    SpaceshipController console;
    SpriteRenderer source, rim, halo;
    Color focusColor, glowColor = Color.white, pulseColor = Color.white;
    int focusFrame = -10;
    float glow, pulse, breatheTime;

    public SpriteRenderer Sprite => source;

    void Awake() {
        console = GetComponent<SpaceshipController>();
        source = GetComponent<SpriteRenderer>();
        if (source == null) source = GetComponentInChildren<SpriteRenderer>();
        if (source == null) return;

        rim = MakeChild("JuiceConsoleRim", source.sprite, source.sortingOrder - 1);
        halo = MakeChild("JuiceConsoleHalo", JuiceVfx.HaloSprite, source.sortingOrder - 2);
    }

    SpriteRenderer MakeChild(string name, Sprite sprite, int order) {
        var go = new GameObject(name) { layer = source.gameObject.layer };
        go.transform.SetParent(source.transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingLayerID = source.sortingLayerID;
        sr.sortingOrder = order;
        sr.enabled = false;
        return sr;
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
            Vector2 p = source.bounds.center;
            JuiceVfx.Flash(p, Mathf.Max(source.bounds.size.x, source.bounds.size.y) * 3.2f, JuiceVfx.Hdr(Color.Lerp(color, Color.white, 0.35f), 3.5f), 0.18f);
            JuiceVfx.Ring(p, 0.3f, 2.4f, JuiceVfx.Hdr(color, 3f), 0.3f, 0.12f);
        }
    }

    void LateUpdate() {
        if (source == null || rim == null) return;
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

        bool on = (glow > 0.01f || pulse > 0.01f) && source.enabled && source.gameObject.activeInHierarchy;
        rim.enabled = on && rim.sprite != null;
        halo.enabled = on && halo.sprite != null;
        if (!on) return;

        if (rim.sprite != source.sprite) rim.sprite = source.sprite;
        float breathe = focused ? 0.82f + 0.18f * Mathf.Sin(breatheTime * 6f) : 1f;
        float p = pulse * pulse;
        Color c = Color.Lerp(glowColor, Color.Lerp(pulseColor, Color.white, 0.4f), p);
        float intensity = focusIntensity * (glow * breathe + p * 1.4f);

        // A rim ~0.12 u wide around the sprite (scaled in the sprite's local space)
        Vector3 size = source.sprite != null ? source.sprite.bounds.size : Vector3.one;
        float sx = 1f + 0.24f / Mathf.Max(0.05f, size.x) + 0.25f * p;
        float sy = 1f + 0.24f / Mathf.Max(0.05f, size.y) + 0.25f * p;
        rim.transform.localScale = new Vector3(sx, sy, 1f);
        rim.color = JuiceVfx.Hdr(c, intensity) * new Color(1f, 1f, 1f, Mathf.Clamp01(glow + p));

        float h = Mathf.Max(size.x, size.y) * (3f + 0.8f * p);
        halo.transform.localScale = new Vector3(h, h, 1f);
        halo.color = JuiceVfx.Hdr(c, intensity * 0.8f) * new Color(1f, 1f, 1f, 0.55f * Mathf.Clamp01(glow + p));
    }

    void OnDisable() {
        if (rim != null) rim.enabled = false;
        if (halo != null) halo.enabled = false;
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

    Vector2 ConsoleCenter => source != null ? source.bounds.center : transform.position;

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

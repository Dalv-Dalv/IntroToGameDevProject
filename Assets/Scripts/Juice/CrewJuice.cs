using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Added by JuiceCoordinator to each VISUAL player (the one parented to the ship), never the physics proxy at Y = -500·n.
// - A bioluminescent color per PlayerInput.playerIndex on the sprite, plus a soft halo in that color.
// - Inserts a runtime-only "JuiceBob" transform between the player root and its "Visuals" child (Player.prefab is
//   untouched, and SquashAndStretch keeps owning Visuals.localScale). CrewJuice owns Bob's pose:
//   a walk hop (|sin|) + tilt toward the move direction, and squash/stretch impulses (console grab/release,
//   jump, land) on one 2-D spring. Everything pivots around the feet, so the player never sinks or floats.
// - The diver (JuiceDiver, under Bob) replaces the plain circle: helmet, visor with eyes, suit in the player's color, arms,
//   boots and an air tank, all from JuiceSprites. It looks where it moves (or where its station aims), blinks, swings its
//   arms while walking, climbs hand over hand, and raises both arms to the controls at a console.
// - Jump/land dust + tiny bubbles in ship space at the visual feet (they ride along with the ship).
// - BraceAll(): crouches and leans into a Hydro-Boost. Idle crew look at the nearest threat (ThreatPings.Nearest).
// - Jolt(): a visual-only stagger when the hull takes a hit (moves Bob, never the physics body).
// - Tells the console it is looking at to glow in this player's color (ConsoleJuice), and exposes Focus for the
//   HUD's interact prompt.
[DefaultExecutionOrder(100)] // after JuiceSandbox's showcase puppeting
public class CrewJuice : MonoBehaviour {
    // Turquoise / jelly pink / amber / violet: vivid, and distinct even for color-blind players by brightness
    public static readonly Color[] Palette = {
        new(0.15f, 1f, 0.82f), new(1f, 0.32f, 0.72f), new(1f, 0.74f, 0.2f), new(0.66f, 0.42f, 1f),
    };

    const int SortingOrder = 3; // always in front of the consoles (2)

    static readonly List<CrewJuice> all = new();
    public static IReadOnlyList<CrewJuice> All => all;

    [Header("Walk")]
    [SerializeField] float hopHeight = 0.12f;
    [SerializeField] float hopsPerSecond = 9f;
    [SerializeField] float tilt = 6f;
    [Header("Squash spring (f, z)")]
    [SerializeField] float springF = 4f;
    [SerializeField] float springZ = 0.35f;
    [Header("Glow")]
    [SerializeField] float haloIntensity = 1.3f;

    PlayerInput input;
    PlayerMovement movement;
    PlayerInteract interact;
    SpriteRenderer body;
    SpriteRenderer halo;
    Transform visuals, bob;
    V2SecondOrderDynamics squash;
    Vector2 squashValue = Vector2.one;
    float walk, phase, lean, lastLand = -10f;
    ConsoleJuice focusConsole;

    public Color Color { get; private set; } = Palette[0];
    public PlayerInput Input => input;
    public PlayerInteract Interact => interact;
    public SpaceshipController Focus { get; private set; }
    // This player's own keys or buttons, as printed on their device ("E", "RT", "CROSS"). Cached: the HUD reads them every frame
    public string MoveLabel { get; private set; } = "";
    public string InteractLabel { get; private set; } = "";
    public string BackLabel { get; private set; } = "";
    bool labelsDirty = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    public static Color ColorOf(PlayerInteract player) {
        if (player != null && player.TryGetComponent(out CrewJuice crew)) return crew.Color;
        return player != null && player.Input != null ? Palette[Mathf.Abs(player.Input.playerIndex) % Palette.Length] : Palette[0];
    }

    void Awake() {
        input = GetComponent<PlayerInput>();
        movement = GetComponent<PlayerMovement>();
        interact = GetComponent<PlayerInteract>();
        if (input != null) Color = Palette[Mathf.Abs(input.playerIndex) % Palette.Length];
        squash = new V2SecondOrderDynamics(springF, springZ, 0f, Vector2.one);
    }

    void OnEnable() {
        if (!all.Contains(this)) all.Add(this);
        InputSystem.onActionChange += HandleActionChange;
        labelsDirty = true;
    }

    void OnDisable() {
        all.Remove(this);
        InputSystem.onActionChange -= HandleActionChange;
    }

    // Sent after a rebind and when a pad is plugged in or out
    void HandleActionChange(object action, InputActionChange change) {
        if (change == InputActionChange.BoundControlsChanged) labelsDirty = true;
    }

    void RefreshLabels() {
        labelsDirty = false;
        if (input == null || input.actions == null || input.devices.Count == 0) return; // no device = unplugged pad: keep its names
        MoveLabel = ControlsHint.MoveKeys(input);
        InteractLabel = ControlsHint.KeyLabel(input, "Interact");
        BackLabel = ControlsHint.KeyLabel(input, "Back");
    }

    // Start runs after OnPlayerJoined finished, so PlayerAndSpaceshipSync has already parented the player to the ship
    void Start() {
        visuals = transform.Find("Visuals");
        if (visuals == null) {
            var sr = GetComponentInChildren<SpriteRenderer>();
            if (sr != null && sr.transform != transform) visuals = sr.transform;
        }
        if (visuals != null) {
            body = visuals.GetComponent<SpriteRenderer>();
            var go = new GameObject("JuiceBob") { layer = visuals.gameObject.layer };
            bob = go.transform;
            bob.SetParent(visuals.parent, false);
            bob.SetSiblingIndex(visuals.GetSiblingIndex());
            visuals.SetParent(bob, false); // Bob is identity, so Visuals keeps its local pose
        }

        if (body != null) {
            body.color = Color;
            body.sortingOrder = SortingOrder;
            if (JuiceVfx.HaloSprite != null) {
                var h = new GameObject("JuiceCrewGlow") { layer = body.gameObject.layer };
                h.transform.SetParent(bob, false);
                halo = h.AddComponent<SpriteRenderer>();
                halo.sprite = JuiceVfx.HaloSprite;
                if (JuiceVfx.SpriteMaterial != null) halo.sharedMaterial = JuiceVfx.SpriteMaterial;
                halo.sortingLayerID = body.sortingLayerID;
                halo.sortingOrder = SortingOrder - 2; // behind the console, so it doesn't wash it out
                halo.transform.localPosition = new Vector3(0f, 0f, -0.05f);
            }
        }
    }

    // Foot height below the player root (local units), from the live sprite size
    float FootOffset {
        get {
            if (diver != null && diver.gameObject.activeSelf) return DiverFeet;
            if (body == null || body.sprite == null || visuals == null) return 0.75f;
            return body.sprite.bounds.extents.y * Mathf.Abs(visuals.localScale.y);
        }
    }

    Vector2 FeetWorld => transform.TransformPoint(new Vector3(0f, -FootOffset, 0f));

    void LateUpdate() {
        float dt = Time.deltaTime;
        if (labelsDirty) RefreshLabels();
        UpdateFocus();
        if (bob == null) return;

        // Walk hop + lean while running on the ground
        bool operating = interact != null && interact.CurrentModule != null;
        float moveX = movement != null ? movement.MoveInputX : 0f;
        bool walking = movement != null && movement.IsGrounded && !movement.IsClimbing && !operating && Mathf.Abs(moveX) > 0.1f;
        if (dt > 0f) {
            walk = Mathf.MoveTowards(walk, walking ? 1f : 0f, dt * (walking ? 8f : 5f));
            if (walking) phase += dt * Mathf.PI * hopsPerSecond;
            else if (walk <= 0f) phase = 0f;
            float targetLean = walking ? -Mathf.Sign(moveX) * tilt : 0f;
            lean = Mathf.Lerp(lean, targetLean, 1f - Mathf.Exp(-14f * dt));
        }

        float hop = Mathf.Abs(Mathf.Sin(phase)) * hopHeight * walk;
        if (dt > 0f) brace = Mathf.MoveTowards(brace, 0f, dt / 0.6f);
        float angle = lean + Mathf.Sin(phase * 2f) * 2f * walk - jolt.x * 30f - braceX * 15f * Mathf.SmoothStep(0f, 1f, brace * 1.6f);
        // A little squash at the bottom of every hop
        float hopSquash = (1f - Mathf.Abs(Mathf.Sin(phase))) * 0.06f * walk;

        if (dt > 0f) squashValue = squash.Update(dt, Vector2.one, Vector2.zero); // holds during hitstop
        Vector2 s = squashValue;
        s.x = Mathf.Clamp(s.x + hopSquash, 0.5f, 1.6f);
        s.y = Mathf.Clamp(s.y - hopSquash, 0.5f, 1.6f);

        // Pivot around the feet: feet stay planted while Bob scales and tilts
        float f = FootOffset;
        float rad = angle * Mathf.Deg2Rad;
        bob.localRotation = Quaternion.Euler(0f, 0f, angle);
        bob.localScale = new Vector3(s.x, s.y, 1f);
        if (dt > 0f) UpdateJolt(dt);
        bob.localPosition = new Vector3(-f * s.y * Mathf.Sin(rad) + jolt.x, -f + f * s.y * Mathf.Cos(rad) + hop + jolt.y, 0f);

        if (halo != null) {
            float breathe = 0.85f + 0.15f * Mathf.Sin(Time.time * 2.4f + Color.r * 7f);
            float size = Mathf.Max(1f, f * 2f) * 2.4f;
            halo.transform.localScale = new Vector3(size, size, 1f) * breathe;
            halo.color = JuiceVfx.Hdr(Color, haloIntensity) * new Color(1f, 1f, 1f, 0.45f * breathe);
        }
        if (body != null && body.color != Color) body.color = Color;
        UpdateDiver(dt, operating, moveX);
    }

    // --- Diver ---

    const float DiverFeet = 0.5f;     // the collider's bottom
    const float ShoulderY = 0.60f, HeadY = 0.93f, EyeSize = 0.36f;
    const float DiverScale = 1.2f;            // ~1.6 units tall; the collider stays 1 unit

    Transform diver, head;
    SpriteRenderer visor, tank;
    readonly Transform[] arms = new Transform[2], boots = new Transform[2], eyes = new Transform[2];
    Vector2 lookAt, lastLocal;
    float blink = 2f, startle, glance, glanceTimer, climb, armLift, facing = 1f;

    void BuildDiver() {
        diver = new GameObject("JuiceDiver") { layer = body.gameObject.layer }.transform;
        diver.SetParent(bob, false);
        // One sorting group, so overlapping divers and consoles never cut through each other's parts
        var group = diver.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
        group.sortingLayerID = body.sortingLayerID;
        group.sortingOrder = SortingOrder;

        // Barely over full brightness: any more clips and drags violet toward pink
        Color suit = JuiceVfx.Hdr(Color, 1.1f), dark = Color.Lerp(Color, new Color(0.10f, 0.14f, 0.20f), 0.45f);
        tank = Part("Tank", JuiceSprites.Shape.Tank, diver, new Vector2(-0.34f, 0.60f), 0.52f, 0, Color.Lerp(Color.white, Color, 0.25f));
        for (int i = 0; i < 2; i++) {
            float side = i == 0 ? -1f : 1f;
            boots[i] = Part("Boot", JuiceSprites.Shape.Boot, diver, new Vector2(side * 0.17f, 0.14f), 0.36f, 1, dark).transform;
        }
        Part("Suit", JuiceSprites.Shape.Body, diver, new Vector2(0f, 0.43f), 0.70f, 2, suit);
        head = new GameObject("Head").transform;
        head.SetParent(diver, false);
        head.localPosition = new Vector3(0f, HeadY, 0f);
        Part("Helmet", JuiceSprites.Shape.Helmet, head, Vector2.zero, 1.0f, 3, suit);
        visor = Part("Visor", JuiceSprites.Shape.Visor, head, Vector2.zero, 0.74f, 4, Color.white);
        for (int i = 0; i < 2; i++) {
            eyes[i] = Part("Eye", JuiceSprites.Shape.Eye, visor.transform, Vector2.zero, EyeSize, 5, JuiceVfx.Hdr(Color.Lerp(Color, Color.white, 0.8f), 1.15f)).transform;
            float side = i == 0 ? -1f : 1f;
            arms[i] = Part("Arm", JuiceSprites.Shape.Arm, diver, new Vector2(side * 0.29f, ShoulderY), 0.50f, 6, suit).transform;
        }
        lastLocal = transform.localPosition;
    }

    SpriteRenderer Part(string partName, JuiceSprites.Shape shape, Transform parent, Vector2 at, float scale, int order, Color color) {
        var go = new GameObject(partName) { layer = body.gameObject.layer };
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = Vector3.one * scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = JuiceSprites.Get(shape);
        // Unlit: the warm cabin light would wash out the player's color
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingOrder = order; // inside the group
        sr.color = color;
        return sr;
    }

    void UpdateDiver(float dt, bool operating, float moveX) {
        bool on = JuiceCoordinator.DiverCrewOn && body != null;
        if (on && diver == null) BuildDiver();
        if (diver == null) return;
        if (diver.gameObject.activeSelf != on) diver.gameObject.SetActive(on);
        if (body.enabled == on) body.enabled = !on;
        if (!on || dt <= 0f) return; // holds its pose during hitstop

        // Movement seen from the ship, so flying around doesn't count as walking
        Vector2 local = transform.localPosition, velocity = Vector2.ClampMagnitude((local - lastLocal) / dt, 12f);
        lastLocal = local;
        bool climbing = movement != null && movement.IsClimbing && !operating;
        bool airborne = movement != null && !movement.IsGrounded && !climbing && !operating;

        // Where to look: the station's aim, then the way it moves, then threats and an idle glance now and then
        Vector2 want, threat = Vector2.zero;
        if (JuiceCoordinator.MicroReactionsOn && ThreatPings.Nearest is { } danger) threat = (danger - (Vector2)transform.position).normalized;
        if (operating) {
            want = StationLook();
            if (want.sqrMagnitude < 0.01f) want = threat;
        }
        else if (Mathf.Abs(moveX) > 0.1f || velocity.sqrMagnitude > 0.6f) want = new Vector2(Mathf.Abs(moveX) > 0.1f ? moveX : velocity.x * 0.2f, velocity.y * 0.15f);
        else {
            glanceTimer -= dt;
            if (glanceTimer <= 0f || threat != Vector2.zero && !sawThreat) { // a new threat turns heads at once
                glanceTimer = Random.Range(1.2f, 3.2f);
                glance = Random.value < 0.45f ? 0f : Random.Range(-1f, 1f);
                watching = threat != Vector2.zero && (!sawThreat || Random.value < 0.75f);
            }
            want = watching && threat != Vector2.zero ? threat : new Vector2(glance * 0.7f, 0f);
        }
        sawThreat = threat != Vector2.zero;
        lookAt = Vector2.Lerp(lookAt, Vector2.ClampMagnitude(want, 1f), 1f - Mathf.Exp(-12f * dt));
        if (Mathf.Abs(lookAt.x) > 0.25f) facing = Mathf.MoveTowards(facing, Mathf.Sign(lookAt.x), dt * 10f);

        // Feet on the deck; Visuals keeps its own squash (SquashAndStretch), mirrored here
        Vector3 squashScale = visuals.localScale;
        diver.localPosition = new Vector3(0f, -DiverFeet, 0f);
        float breath = Mathf.Sin(Time.time * 2.6f + Color.b * 5f) * 0.012f;
        diver.localScale = new Vector3(squashScale.x * (1f - breath), squashScale.y * (1f + breath), 1f) * DiverScale;

        head.localPosition = new Vector3(lookAt.x * 0.03f, HeadY + lookAt.y * 0.02f + (operating ? Mathf.Sin(Time.time * 5f + Color.g * 4f) * 0.012f : 0f), 0f);
        head.localRotation = Quaternion.Euler(0f, 0f, -lookAt.x * 4f);
        visor.transform.localPosition = new Vector3(lookAt.x * 0.09f, lookAt.y * 0.06f - 0.02f, 0f);
        tank.transform.localPosition = new Vector3(-0.34f * facing, 0.60f, 0f);

        // Eyes: blink, go wide when the hull is hit, narrow a little while operating
        blink -= dt;
        if (blink < -0.12f) blink = Random.value < 0.2f ? 0.14f : Random.Range(1.8f, 4.8f); // sometimes twice in a row
        startle = Mathf.MoveTowards(startle, 0f, dt * 1.8f);
        float open = (blink < 0f ? 0.12f : 1f) * (operating ? 0.82f : 1f) * (1f + 0.35f * startle);
        for (int i = 0; i < 2; i++) {
            float side = i == 0 ? -1f : 1f;
            eyes[i].localPosition = new Vector3(side * 0.16f + lookAt.x * 0.09f, lookAt.y * 0.10f, 0f);
            eyes[i].localScale = new Vector3(EyeSize * (1f + 0.2f * startle), EyeSize * open, 1f);
        }

        // Boots and arms. 0 degrees = hanging down; positive raises an arm outward
        climb += velocity.y * dt * 5f;
        armLift = Mathf.MoveTowards(armLift, operating ? 1f : 0f, dt * 7f);
        float stride = Mathf.Sin(phase) * walk;
        for (int i = 0; i < 2; i++) {
            float side = i == 0 ? -1f : 1f;
            float step = airborne ? 0.05f : climbing ? Mathf.Max(0f, Mathf.Sin(climb) * side) * 0.12f : Mathf.Max(0f, stride * side) * 0.11f;
            boots[i].localPosition = new Vector3(side * 0.17f + stride * side * 0.07f, 0.14f + step, 0f);

            float raise;
            if (climbing) raise = 148f + Mathf.Sin(climb) * side * 26f;
            else if (airborne) raise = velocity.y > 0f ? 60f : 118f;
            else raise = 14f + stride * 38f * side + Mathf.Sin(Time.time * 2.6f + i) * 3f;
            // At the controls: both hands up on the panel, the one on the side it steers toward reaches further
            float work = 112f + Mathf.Sin(Time.time * 7f + i * 2.1f) * 7f + lookAt.x * side * 16f + lookAt.y * 10f;
            arms[i].localRotation = Quaternion.Euler(0f, 0f, side * Mathf.Lerp(raise, work, armLift));
        }
    }

    Vector2 StationLook() {
        switch (interact.CurrentModule.Module) {
            case WeaponFire w: return w.AimDirection;
            case ShieldModule s: return s.CenterDirection;
            case MovementModule m: return m.Thrust;
            default: return Vector2.zero;
        }
    }

    void UpdateFocus() {
        Focus = interact != null && interact.isActiveAndEnabled && LevelGate.IsPlaying ? interact.Focus : null;
        focusConsole = null;
        if (Focus != null && Focus.TryGetComponent(out ConsoleJuice cj)) {
            focusConsole = cj;
            cj.SetFocus(Color);
        }
    }

    // Spring impulse: start the spring at `scale` and let it overshoot back to 1
    void Impulse(Vector2 scale) {
        squash = new V2SecondOrderDynamics(springF, springZ, 0f, scale);
    }

    // --- Hull jolt: the crew is thrown toward worldDir and hops. Visual only. ---
    const float JoltF = 4f, JoltZ = 0.3f;
    Vector2 jolt, joltVelocity; // Bob offset, player-local units

    public static void JoltAll(Vector2 worldDir, float strength) {
        foreach (var crew in all) if (crew != null) crew.Jolt(worldDir, strength);
    }

    public void Jolt(Vector2 worldDir, float strength) {
        if (bob == null || worldDir.sqrMagnitude < 1e-6f) return;
        float k = Mathf.Clamp(strength, 0f, 1.5f);
        Vector2 d = transform.InverseTransformDirection(worldDir.normalized);
        // Always some hop, so even a hit from below reads as a stagger
        joltVelocity += new Vector2(d.x * 11f, 7f + 5f * Mathf.Abs(d.y)) * (k * Random.Range(0.85f, 1.15f));
        Impulse(new Vector2(1f - 0.2f * k, 1f + 0.22f * k));
        startle = 1f;
    }

    void UpdateJolt(float dt) {
        float w = 2f * Mathf.PI * JoltF;
        int steps = Mathf.CeilToInt(dt / (1f / 120f));
        float h = dt / Mathf.Max(1, steps);
        for (int i = 0; i < steps; i++) {
            joltVelocity += (-w * w * jolt - 2f * JoltZ * w * joltVelocity) * h;
            jolt += joltVelocity * h;
        }
        jolt.x = Mathf.Clamp(jolt.x, -0.45f, 0.45f);
        if (jolt.y < 0f) { // feet stay on the deck: bounce instead of sinking through it
            jolt.y = 0f;
            joltVelocity.y = Mathf.Abs(joltVelocity.y) * 0.35f;
        }
        if (jolt.sqrMagnitude < 1e-6f && joltVelocity.sqrMagnitude < 1e-3f) jolt = joltVelocity = Vector2.zero;
    }

    // --- Boost: knees bent, leaning into it ---
    float brace, braceX;
    bool sawThreat, watching;

    public static void BraceAll(Vector2 worldDir) {
        foreach (var crew in all) {
            if (crew == null || crew.bob == null) continue;
            crew.brace = 1f;
            crew.braceX = ((Vector2)crew.transform.InverseTransformDirection(worldDir.normalized)).x;
            crew.Impulse(new Vector2(1.14f, 0.84f));
            crew.startle = 0.6f;
        }
    }

    public void Grabbed() => Impulse(new Vector2(1.25f, 0.8f));
    public void Released() => Impulse(new Vector2(0.85f, 1.2f));

    public void Jumped() {
        Impulse(new Vector2(0.8f, 1.25f));
        Vector2 up = transform.up, feet = FeetWorld;
        Transform ship = transform.parent;
        JuiceVfx.ShipBurst(feet, -up, 150f, 6, 3.5f, new Color(0.72f, 0.86f, 0.92f, 0.65f), 0.42f, 0.4f, ship);
        JuiceVfx.ShipBurst(feet, up, 70f, 3, 2.5f, Color.Lerp(Color, Color.white, 0.6f), 0.16f, 0.6f, ship);
        JuiceAudio.Play(Sfx.Jump, feet, 0.55f);
    }

    public void Landed(float fallSpeed) {
        if (Time.unscaledTime < lastLand + 0.12f || fallSpeed < 1.5f) return;
        lastLand = Time.unscaledTime;
        float k = Mathf.Clamp01(fallSpeed / 16f);
        Impulse(new Vector2(1f + 0.32f * k, 1f - 0.28f * k));
        Vector2 up = transform.up, right = transform.right, feet = FeetWorld;
        Transform ship = transform.parent;
        int n = Mathf.RoundToInt(Mathf.Lerp(3f, 8f, k));
        var dust = new Color(0.72f, 0.86f, 0.92f, 0.7f);
        JuiceVfx.ShipBurst(feet, right + up * 0.25f, 30f, n, Mathf.Lerp(2.5f, 6f, k), dust, Mathf.Lerp(0.35f, 0.6f, k), 0.45f, ship);
        JuiceVfx.ShipBurst(feet, -right + up * 0.25f, 30f, n, Mathf.Lerp(2.5f, 6f, k), dust, Mathf.Lerp(0.35f, 0.6f, k), 0.45f, ship);
        if (k > 0.3f) JuiceVfx.ShipBurst(feet, up, 60f, 3, 2.5f, Color.Lerp(Color, Color.white, 0.6f), 0.16f, 0.7f, ship);
        JuiceAudio.Play(Sfx.Land, feet, Mathf.Lerp(0.25f, 0.9f, k), Mathf.Lerp(1.1f, 0.92f, k));
    }
}

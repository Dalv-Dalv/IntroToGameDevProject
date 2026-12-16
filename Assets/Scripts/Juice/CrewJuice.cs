using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Added by JuiceCoordinator to each VISUAL player (the one parented to the ship), never the physics proxy at Y = -500·n.
// - A bioluminescent color per PlayerInput.playerIndex on the sprite, plus a soft halo in that color.
// - Inserts a runtime-only "JuiceBob" transform between the player root and its "Visuals" child (Player.prefab is
//   untouched, and SquashAndStretch keeps owning Visuals.localScale). CrewJuice owns Bob's pose:
//   a walk hop (|sin|) + tilt toward the move direction, and squash/stretch impulses (console grab/release,
//   jump, land) on one 2-D spring. Everything pivots around the feet, so the player never sinks or floats.
// - Jump/land dust + tiny bubbles in ship space at the visual feet (they ride along with the ship).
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
    // Interact key/button for this player's control scheme ("E", "/", "RT", ...)
    public string InteractLabel { get; private set; } = "E";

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
    }

    void OnDisable() => all.Remove(this);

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
            }
        }
        InteractLabel = ResolveInteractLabel();
    }

    string ResolveInteractLabel() {
        if (input == null || input.actions == null) return "E";
        var action = input.actions.FindAction("Interact");
        if (action == null) return "E";
        string scheme = input.currentControlScheme;
        if (!string.IsNullOrEmpty(scheme) && scheme.Contains("Gamepad")) return "RT";
        string label = string.IsNullOrEmpty(scheme)
            ? action.GetBindingDisplayString()
            : action.GetBindingDisplayString(InputBinding.MaskByGroup(scheme));
        if (string.IsNullOrEmpty(label)) return "E";
        int sep = label.IndexOf('|'); // several bindings: keep the first
        return (sep > 0 ? label.Substring(0, sep) : label).Trim().ToUpperInvariant();
    }

    // Foot height below the player root (local units), from the live sprite size
    float FootOffset {
        get {
            if (body == null || body.sprite == null || visuals == null) return 0.75f;
            return body.sprite.bounds.extents.y * Mathf.Abs(visuals.localScale.y);
        }
    }

    Vector2 FeetWorld => transform.TransformPoint(new Vector3(0f, -FootOffset, 0f));

    void LateUpdate() {
        float dt = Time.deltaTime;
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
        float angle = lean + Mathf.Sin(phase * 2f) * 2f * walk - jolt.x * 30f;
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
            halo.transform.localPosition = Vector3.zero;
            halo.transform.localScale = new Vector3(size, size, 1f) * breathe;
            halo.color = JuiceVfx.Hdr(Color, haloIntensity) * new Color(1f, 1f, 1f, 0.45f * breathe);
        }
        if (body != null && body.color != Color) body.color = Color;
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

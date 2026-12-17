using UnityEngine;
using UnityEngine.Rendering.Universal;

// The exit. Locked and dormant until every objective of the level is done; without objectives it is simply open
[RequireComponent(typeof(Collider2D))]
public class GoalZone : MonoBehaviour {
    [SerializeField] private bool requiresObjectives = true;

    [Header("Locked look (the prefab itself is the open look)")]
    [SerializeField] private Color lockedColor = new Color(0.3f, 0.42f, 0.5f, 0.5f);
    [SerializeField] private Color lockedGlow = new Color(0.3f, 0.5f, 0.6f);
    [SerializeField, Range(0f, 1f)] private float lockedLight = 0.3f;   // share of the open brightness
    [SerializeField, Range(0f, 1f)] private float lockedRadius = 0.6f;  // share of the open light radius
    [SerializeField] private float openTime = 0.9f;
    [SerializeField] private float flare = 1.2f;                        // extra brightness at the moment it opens

    public bool IsLocked {
        get {
            var level = LevelManager.Instance;
            return requiresObjectives && level != null && !level.ObjectivesComplete;
        }
    }

    public float LastLockedTouch { get; private set; } = float.NegativeInfinity; // unscaled time, for the HUD's message

    private Collider2D zone;
    private LevelManager level;
    private SpriteRenderer ring;
    private ParticleSystem[] particles;
    private Light2D[] lights;
    private float[] intensities, radii;
    private Color[] colors;
    private Color openColor = Color.white;
    private MaterialPropertyBlock block; // the additive material ignores SpriteRenderer.color
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private float open01 = 1f, flare01, nextBump;

    void Awake() {
        zone = GetComponent<Collider2D>();
        zone.isTrigger = true;

        ring = GetComponent<SpriteRenderer>();
        if (ring != null && ring.sharedMaterial.HasColor(BaseColorId)) {
            openColor = ring.sharedMaterial.GetColor(BaseColorId);
            block = new MaterialPropertyBlock();
        }
        particles = GetComponentsInChildren<ParticleSystem>();
        lights = GetComponentsInChildren<Light2D>();
        intensities = System.Array.ConvertAll(lights, l => l.intensity);
        radii = System.Array.ConvertAll(lights, l => l.pointLightOuterRadius);
        colors = System.Array.ConvertAll(lights, l => l.color);
    }

    void Start() {
        // The layout exists before LevelManager.Awake, so subscribe here
        level = LevelManager.Instance;
        if (level != null) level.OnObjectivesChanged += Refresh;
        Refresh();
    }

    void OnDestroy() {
        if (level != null) level.OnObjectivesChanged -= Refresh;
    }

    private void Refresh() {
        if (IsLocked) {
            open01 = flare01 = 0f;
            foreach (var p in particles) p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ApplyLook();
            return;
        }
        if (open01 >= 1f) return; // it never was locked
        foreach (var p in particles) if (!p.isPlaying) p.Play();

        // The ship can already be inside when the exit opens
        var ship = LevelGate.Ship;
        if (ship != null && ship.IsTouching(zone)) level.Complete();
    }

    void Update() {
        if (IsLocked || open01 >= 1f && flare01 <= 0f) return;
        if (open01 < 1f) {
            open01 = Mathf.MoveTowards(open01, 1f, Time.deltaTime / openTime);
            flare01 = open01;
        } else {
            flare01 = Mathf.MoveTowards(flare01, 0f, Time.deltaTime / 1.5f);
        }
        ApplyLook();
    }

    private void ApplyLook() {
        float k = Mathf.SmoothStep(0f, 1f, open01), boost = 1f + flare * flare01 * flare01;
        if (block != null) {
            Color c = Color.Lerp(lockedColor, openColor, k);
            ring.GetPropertyBlock(block); // keeps the sprite's own texture
            block.SetColor(BaseColorId, new Color(c.r * boost, c.g * boost, c.b * boost, c.a));
            ring.SetPropertyBlock(block);
        }
        for (int i = 0; i < lights.Length; i++) {
            lights[i].intensity = intensities[i] * Mathf.Lerp(lockedLight, 1f, k) * boost;
            lights[i].pointLightOuterRadius = radii[i] * Mathf.Lerp(lockedRadius, 1f, k);
            if (lights[i].blendStyleIndex == 0) lights[i].color = Color.Lerp(lockedGlow, colors[i], k); // style 1 is vision, not color
        }
    }

    void OnTriggerEnter2D(Collider2D other) {
        TryEnter(other);
    }

    void OnTriggerStay2D(Collider2D other) {
        TryEnter(other);
    }

    private void TryEnter(Collider2D other) {
        var ship = LevelGate.Ship;
        if (ship == null || other.attachedRigidbody != ship) return;

        if (!IsLocked) {
            LevelManager.Instance.Complete();
            return;
        }
        float now = Time.unscaledTime;
        if (now > nextBump) AnyLockedBump?.Invoke(this, zone.ClosestPoint(ship.position));
        nextBump = now + 1f; // one bump per visit, not one per physics step
        LastLockedTouch = now;
    }

    // --- Juice hooks ---
    public static event System.Action<GoalZone, Vector2> AnyLockedBump; // the ship touched the locked exit, at this point

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetJuiceHooks() {
        AnyLockedBump = null;
    }
}

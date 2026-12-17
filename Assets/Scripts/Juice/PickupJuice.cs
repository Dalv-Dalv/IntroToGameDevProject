using UnityEngine;

// Added by JuiceCoordinator to every Pickup (Pickup_Light.prefab is never edited): a pulsing bioluminescent pearl with a
// glint, a soft halo and a short trail, about twice the size of the plain dot. The collider stays the same.
// Grows and brightens while the ship's magnet pulls it in, and calms down inside the hull so it never hides the crew.
public class PickupJuice : MonoBehaviour {
    [SerializeField] float coreSize = 1.2f;      // world units; the pearl fills 3/4 of it
    [SerializeField] float haloSize = 3f;
    [SerializeField] float pulseSpeed = 3.2f;
    [SerializeField] float pullSpeed = 4.5f;     // faster than any scatter launch, so only the magnet counts
    [SerializeField] float pullGrow = 0.35f;
    [SerializeField] float trailTime = 0.4f;

    static readonly Color Glow = new(1f, 0.80f, 0.32f), Hot = new(1f, 0.95f, 0.72f);

    Pickup pickup;
    SpriteRenderer source, core, glint, halo;
    TrailRenderer trail;
    Color sourceColor;
    float phase, pull, inside, born;

    void Awake() {
        pickup = GetComponent<Pickup>();
        source = GetComponentInChildren<SpriteRenderer>();
        phase = Random.value * 10f;
        born = Time.time;
        if (source == null || JuiceVfx.HaloSprite == null) { enabled = false; return; }
        sourceColor = source.color;

        halo = Child("JuiceOrbHalo", JuiceVfx.HaloSprite, 0.02f);
        core = Child("JuiceOrbCore", JuiceSprites.Get(JuiceSprites.Shape.Orb), 0f);
        glint = Child("JuiceOrbGlint", JuiceSprites.Get(JuiceSprites.Shape.Sparkle), -0.01f);

        trail = new GameObject("JuiceOrbTrail").AddComponent<TrailRenderer>();
        trail.transform.SetParent(transform, false);
        trail.sharedMaterial = JuiceVfx.LineMaterial(1.5f);
        trail.time = trailTime;
        trail.minVertexDistance = 0.12f;
        trail.numCapVertices = 3;
        trail.textureMode = LineTextureMode.Stretch;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.sortingLayerID = source.sortingLayerID;
        trail.sortingOrder = source.sortingOrder - 1;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
        trail.startColor = new Color(Glow.r, Glow.g, Glow.b, 0.55f);
        trail.endColor = new Color(Glow.r, Glow.g, Glow.b, 0f);
    }

    SpriteRenderer Child(string childName, Sprite sprite, float z) {
        var go = new GameObject(childName) { layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (JuiceVfx.SpriteMaterial != null) sr.sharedMaterial = JuiceVfx.SpriteMaterial;
        sr.sortingLayerID = source.sortingLayerID;
        sr.sortingOrder = source.sortingOrder;
        return sr;
    }

    void LateUpdate() {
        bool on = JuiceCoordinator.PickupGlowOn;
        source.color = on ? Color.clear : sourceColor;
        // Pickup blinks its own sprite near the end of its life: follow it
        core.enabled = glint.enabled = halo.enabled = on && source.enabled;
        trail.emitting = trail.enabled = on;
        if (!on) return;

        float dt = Time.deltaTime, t = Time.time + phase;
        var ship = LevelGate.Ship;
        Vector2 v = pickup.Velocity;
        bool pulled = false, aboard = false;
        if (ship != null) {
            Vector2 toShip = ship.position - (Vector2)transform.position;
            pulled = v.magnitude > pullSpeed && Vector2.Dot(v, toShip) > 0f;
            aboard = ship.OverlapPoint(transform.position);
        }
        pull = Mathf.MoveTowards(pull, pulled && !aboard ? 1f : 0f, dt * 5f);
        inside = Mathf.MoveTowards(inside, aboard ? 1f : 0f, dt * 5f);

        float pulse = 0.5f + 0.5f * Mathf.Sin(t * pulseSpeed * (1f + pull));
        float pop = Mathf.SmoothStep(0f, 1f, (Time.time - born) / 0.25f);
        float parent = Mathf.Max(0.001f, Mathf.Abs(transform.lossyScale.x));
        float size = pop * (1f + pullGrow * pull) * Mathf.Lerp(1f, 0.6f, inside) / parent;
        core.transform.localScale = Vector3.one * (coreSize * size * (0.94f + 0.1f * pulse));
        halo.transform.localScale = Vector3.one * (haloSize * size * (0.85f + 0.25f * pulse));
        glint.transform.localScale = Vector3.one * (coreSize * 1.7f * size * (0.75f + 0.35f * pulse));
        glint.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.7f) * 20f);

        float bright = Mathf.Lerp(1f, 0.55f, inside);
        core.color = JuiceVfx.Hdr(Color.Lerp(Glow, Hot, 0.35f + 0.35f * pulse), (1.35f + 0.35f * pulse + 0.6f * pull) * bright);
        halo.color = JuiceVfx.Hdr(Glow, 1.2f + 0.5f * pull) * new Color(1f, 1f, 1f, (0.34f + 0.16f * pulse + 0.2f * pull) * bright);
        glint.color = JuiceVfx.Hdr(Hot, 1.5f + pull) * new Color(1f, 1f, 1f, (0.45f + 0.4f * pulse) * bright);
        trail.widthMultiplier = 0.45f * pop * (1f + 0.6f * pull) * (1f - inside);
    }

    public static void CollectBurst(Vector2 pos) {
        JuiceVfx.Flash(pos, 3.4f, JuiceVfx.Hdr(Hot, 3f), 0.16f);
        JuiceVfx.GlowRing(pos, 0.3f, 1.6f, JuiceVfx.Hdr(Glow, 1.5f), 0.35f);
        JuiceVfx.Burst(pos, Vector2.zero, 360f, 10, 16f, Glow, 0.3f, 0.4f);
        JuiceVfx.Motes(pos, 4, Glow, 0.8f);
    }
}

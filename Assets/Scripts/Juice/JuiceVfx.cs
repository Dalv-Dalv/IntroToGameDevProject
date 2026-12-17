using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Pooled deep-sea / bioluminescent visual effects, all built in code on JuiceRoot (no Light2D anywhere:
// glow comes from HDR colors + additive layers + URP Bloom).
// - Soft procedural textures: glow halo, bubble (bright rim, clear center, highlight), soft ring, wispy murk,
//   capsule, soft line profile.
// - Persistent ParticleSystems fired with Emit (no Instantiate per burst): water-dragged sparks, drifting
//   plankton motes, rising wobbling bubbles, debris chunks, murk puffs, soft jet wake; plus a ship-space emitter for
//   dust inside the moving hull.
// - Pooled rings (thin LineRenderer + soft glow sprite), flashes, and "!" alerts.
// - Composites layer everything automatically: Impact, Explosion (the hull), Death (enemies, in 3 beats).
// Particle/line vertex colors are LDR, so their glow comes from the material intensity; sprite tints can be HDR.
public class JuiceVfx : MonoBehaviour {
    // Bioluminescent palette
    public static readonly Color Turquoise = new(0.15f, 1f, 0.85f);
    public static readonly Color Aqua = new(0.3f, 0.8f, 1f);
    public static readonly Color Violet = new(0.7f, 0.35f, 1f);
    public static readonly Color Jelly = new(1f, 0.35f, 0.75f);
    public static readonly Color Amber = new(1f, 0.75f, 0.25f);
    public static readonly Color Danger = new(1f, 0.25f, 0.06f); // enemy shots and their charge-up, nothing else
    public static readonly Color Abyss = new(0.03f, 0.07f, 0.13f);

    [SerializeField] Material glowMaterial;   // Art/Juice/Glow_Additive (Particles/Unlit, additive, HDR base x4)
    [SerializeField] Material alphaMaterial;  // Art/Juice/Particle_Alpha (Particles/Unlit, alpha blended)
    [SerializeField] Material spriteMaterial; // URP Sprite-Unlit-Default (HDR tints bloom)
    [SerializeField] Sprite circleSprite;     // kept as slots; the soft generated sprites are used for effects
    [SerializeField] Sprite squareSprite;
    [SerializeField] int sortingOrder = 50;
    [SerializeField] int shipSortingOrder = 5;

    [Header("Glow intensity per layer (bloom threshold is 1.24)")]
    [SerializeField] float sparkGlow = 2.6f;
    [SerializeField] float moteGlow = 2f;
    [SerializeField] float bubbleGlow = 1.8f;

    class RingFx { public LineRenderer line; public Vector3 pos; public float r0, r1, width, t, dur; public Color color; }
    class SpriteFx { public SpriteRenderer sprite; public float s0, s1, t, dur, fadePow, aspect; public Color color; public bool expoFade; }
    class AlertFx { public Transform root; public SpriteRenderer halo, bar, dot; public Transform target; public float height, t, dur; public Color color; }

    static JuiceVfx instance;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    const int RingSegments = 64;

    readonly List<Object> owned = new();
    readonly Dictionary<int, Material> lineMats = new();
    Sprite haloSprite, bubbleSprite, softRingSprite, capsuleSprite, jetSprite;
    Texture2D haloTex, bubbleTex, murkTex, lineTex;
    Material lineMat, shipDustMat;
    ParticleSystem sparks, motes, bubbles, debris, murk, wake;
    ParticleSystem shipDust, shipSparks;
    Transform shipDustOwner, shipSparksOwner;
    Material shipSparkMat;

    readonly List<RingFx> rings = new();
    readonly List<SpriteFx> sprites = new();
    readonly List<AlertFx> alerts = new();
    readonly Vector3[] ringPoints = new Vector3[RingSegments];
    MaterialPropertyBlock block;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    public static Color Hdr(Color c, float intensity) => new(c.r * intensity, c.g * intensity, c.b * intensity, c.a);

    // Shared with other juice scripts (null without JuiceRoot)
    public static Material SpriteMaterial => instance != null ? instance.spriteMaterial : null;
    public static Sprite HaloSprite => instance != null ? instance.haloSprite : null;
    public static Sprite BubbleSprite => instance != null ? instance.bubbleSprite : null;
    public static Sprite SoftRingSprite => instance != null ? instance.softRingSprite : null;
    public static Sprite CapsuleSprite => instance != null ? instance.capsuleSprite : null;
    public static Sprite JetSprite => instance != null ? instance.jetSprite : null; // plume, 1 unit long, pivot at the nozzle, points up
    public static Texture2D HaloTexture => instance != null ? instance.haloTex : null;
    public static Texture2D BubbleTexture => instance != null ? instance.bubbleTex : null;
    public static int EffectSortingOrder => instance != null ? instance.sortingOrder : 50;

    public enum Layer { Sparks, Motes, Bubbles, Debris, Murk, Wake }

    // Additive glow material with the soft line profile (for LineRenderers / TrailRenderers). Vertex colors are LDR,
    // so `intensity` (the HDR multiplier) lives in the material; one shared instance per intensity.
    public static Material LineMaterial(float intensity) {
        if (instance == null) return null;
        int key = Mathf.RoundToInt(intensity * 100f);
        if (!instance.lineMats.TryGetValue(key, out var m) || m == null) {
            m = instance.Mat(instance.glowMaterial, instance.lineTex, intensity);
            instance.lineMats[key] = m;
        }
        return m;
    }

    readonly Dictionary<(Texture, int), Material> glowMats = new();

    // Additive glow material with any of the soft textures, for juice particle systems built elsewhere (abyss). Shared per texture and
    // intensity, so reloading a level doesn't add new ones
    public static Material GlowMaterial(Texture tex, float intensity) {
        if (instance == null || tex == null) return null;
        var key = (tex, Mathf.RoundToInt(intensity * 100f));
        if (!instance.glowMats.TryGetValue(key, out var m) || m == null) instance.glowMats[key] = m = instance.Mat(instance.glowMaterial, tex, intensity);
        return m;
    }

    static bool On => instance != null && JuiceCoordinator.Enabled;

    // ------------------------------------------------------------------------------------------------
    // Composites
    // ------------------------------------------------------------------------------------------------

    // The big one, for the hull and other huge things (enemies use Death): hot core + colored bloom, fast thin pressure ring + slow soft glow ring,
    // water-dragged sparks, drifting plankton motes, rising bubbles, murk, and optional debris chunks.
    public static void Explosion(Vector2 pos, Color color, float scale = 1f, Color? debrisColor = null) {
        if (!On) return;
        float s = Mathf.Max(0.1f, scale);
        Flash(pos, 3.4f * s, Hdr(Color.white, 6f), 0.2f);
        Flash(pos, 8f * s, Hdr(color, 2.6f), 0.45f);
        Ring(pos, 0.4f * s, 6f * s, Hdr(Color.Lerp(color, Color.white, 0.6f), 4f), 0.28f, 0.22f * s);
        GlowRing(pos, 1f * s, 10f * s, Hdr(color, 2.2f), 0.75f);
        Burst(pos, Vector2.zero, 360f, Mathf.RoundToInt(34 * s), 42f * s, color, 0.5f * s, 0.6f);
        Burst(pos, Vector2.zero, 360f, Mathf.RoundToInt(12 * s), 55f * s, Color.Lerp(color, Color.white, 0.75f), 0.35f * s, 0.32f);
        Motes(pos, Mathf.RoundToInt(10 * s), color, 2.5f * s);
        Bubbles(pos, Mathf.RoundToInt(18 * s), 2.5f * s, 1.15f * s);
        Smoke(pos, Mathf.RoundToInt(4 * s), new Color(Abyss.r * 2f, Abyss.g * 2f, Abyss.b * 2.5f, 0.7f), 4.5f * s, 1.6f, 4f * s);
        if (debrisColor.HasValue) Debris(pos, Vector2.zero, 360f, Mathf.RoundToInt(10 * s), 26f * s, debrisColor.Value, 0.55f * s, 0.9f);
        Blast(pos, 1.1f * s);
    }

    struct DeathBeat { public float wait; public bool glow, heavy; public int style; public Vector2 pos, dir, extents; public Color color, body; }

    readonly List<DeathBeat> beats = new();
    int lastStyle;

    // An enemy dies in 3 beats: a white flash with two crossed slashes of light (held by the hitstop), a burst thrown along the killing
    // shot, then glow, plankton and murk that linger where it was. `extents` = half the size of its sprite: the burst starts
    // all over that shape and scales with it. 3 burst styles, never the same twice in a row. heavy adds the shockwave rings.
    public static void Death(Vector2 pos, Vector2 dir, Vector2 extents, Color color, Color body, bool heavy = false) {
        if (!On) return;
        dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Random.insideUnitCircle.normalized;
        float r = Mathf.Max(0.3f, Mathf.Max(extents.x, extents.y));
        float slash = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + Random.Range(-14f, 14f), aspect = Aspect(extents);
        float comfort = Mathf.Lerp(0.2f, 1f, JuiceSettings.Flashes);
        Color hot = Hdr(Color.Lerp(color, Color.white, 0.65f), 4f) * comfort;
        instance.SpawnSprite(instance.haloSprite, pos, 2f * r, 3.4f * r, Hdr(Color.white, 2.6f) * comfort, 0.1f, 0f, true, aspect);
        instance.SpawnSprite(instance.haloSprite, pos, 9f * r, 17f * r, hot, 0.15f, 0f, true, 0.075f, slash);
        instance.SpawnSprite(instance.haloSprite, pos, 5f * r, 10f * r, hot, 0.12f, 0f, true, 0.1f, slash + Random.Range(55f, 125f));

        instance.lastStyle = (instance.lastStyle + Random.Range(1, 3)) % 3;
        var beat = new DeathBeat { wait = 0.03f, style = instance.lastStyle, pos = pos, dir = dir, extents = extents, color = color, body = body, heavy = heavy };
        instance.beats.Add(beat);
        beat.wait = 0.12f;
        beat.glow = true;
        instance.beats.Add(beat);
    }

    void PlayBeat(in DeathBeat b) {
        float r = Mathf.Max(0.3f, Mathf.Max(b.extents.x, b.extents.y));
        float s = Mathf.Clamp(r / 0.6f, 0.7f, 3f), size = Mathf.Sqrt(s);
        Vector2 side = new(-b.dir.y, b.dir.x);
        Color hot = Color.Lerp(b.color, Color.white, 0.7f);
        if (b.glow) {
            // Beat 3: what is left of it hangs in the water
            SpawnSprite(haloSprite, b.pos + b.dir * (0.6f * r), 6f * r, 10f * r, Hdr(b.color, 1.5f) * new Color(1f, 1f, 1f, 0.75f), 1.9f, 1.5f, false, Aspect(b.extents));
            for (int i = 0; i < Mathf.RoundToInt(9 * size); i++) Motes(Within(b, 1.6f) + b.dir * (Random.value * 2.5f * r), 1, b.color, 0.3f);
            Bubbles(b.pos, Mathf.RoundToInt(6 * size), 1.4f * r, 0.6f * size);
            Smoke(b.pos, 2, new Color(Abyss.r * 2f, Abyss.g * 2f, Abyss.b * 2.5f, 0.4f), 3.2f * r, 1.5f, 1.5f);
            return;
        }

        // Beat 2
        Flash(b.pos, 7f * r, Hdr(b.color, 2.4f), 0.3f);
        switch (b.style) {
            case 0: // blown out of the far side
                Scatter(b, sparks, b.dir, 55f, 26, 50f, b.color, 0.5f, 0.55f);
                Scatter(b, sparks, b.dir, 26f, 9, 66f, hot, 0.4f, 0.4f);
                Scatter(b, debris, b.dir, 75f, 8, 26f, b.body, 0.5f, 0.95f);
                Scatter(b, bubbles, b.dir, 90f, 9, 14f, BubbleTint, 0.8f, 1.6f);
                break;
            case 1: // torn in two
                for (int i = -1; i <= 1; i += 2) {
                    Vector2 d = side * i + b.dir * 0.45f;
                    Scatter(b, sparks, d, 36f, 13, 48f, b.color, 0.5f, 0.55f);
                    Scatter(b, sparks, d, 18f, 4, 60f, hot, 0.4f, 0.4f);
                    Scatter(b, debris, d, 40f, 4, 24f, b.body, 0.6f, 1f);
                }
                Scatter(b, bubbles, Vector2.zero, 360f, 10, 9f, BubbleTint, 0.7f, 1.5f);
                break;
            default: // bursts like a pressurized bubble: a few uneven jets and a cloud of foam
                float turn = Random.Range(0f, 360f);
                for (int i = 0; i < 5; i++) {
                    Vector2 d = Quaternion.Euler(0f, 0f, turn + i * 72f + Random.Range(-22f, 22f)) * Vector2.right;
                    Scatter(b, sparks, d + b.dir * 0.3f, 13f, 7, Random.Range(30f, 64f), i % 2 == 0 ? b.color : hot, 0.48f, 0.5f);
                }
                Scatter(b, debris, b.dir, 260f, 5, 18f, b.body, 0.45f, 0.9f);
                Scatter(b, bubbles, Vector2.zero, 360f, 20, 12f, BubbleTint, 0.75f, 1.7f);
                break;
        }
        Blast(b.pos, Mathf.Clamp(0.45f * s, 0.4f, 1.2f));
        if (!b.heavy) return;
        Ring(b.pos, 0.5f * r, 7f * r, Hdr(hot, 4f), 0.32f, 0.2f * s);
        GlowRing(b.pos, r, 10f * r, Hdr(b.color, 2f), 0.8f);

        // Emits from all over the enemy's shape, scaled with its size
        void Scatter(in DeathBeat d, ParticleSystem ps, Vector2 dir, float spread, int count, float speed, Color color, float particle, float life) {
            int n = Mathf.RoundToInt(count * size);
            for (int i = 0; i < n; i++) EmitCone(ps, Within(d, 0.8f), dir, spread, 1, speed * size, color, particle * size, life, ps == debris);
        }
    }

    static float Aspect(Vector2 extents) => Mathf.Clamp(extents.y / Mathf.Max(0.01f, extents.x), 0.4f, 2.5f);

    static readonly Color BubbleTint = new(0.75f, 0.95f, 1f);

    static Vector2 Within(in DeathBeat b, float scale) => b.pos + Vector2.Scale(Random.insideUnitCircle, b.extents) * scale;

    // The pressure wave of something violent: plants swing back and drifting plankton is thrown outward
    public static void Blast(Vector2 pos, float strength) {
        if (!On || !JuiceCoordinator.MicroReactionsOn) return;
        CaveDressing.Blast(pos, strength);
        JuiceAbyss.Push(pos, 8f + 8f * strength, 13f * strength);
    }

    // Small directional hit: core flash, a quick thin ripple, sparks along the normal, a few bubbles
    public static void Impact(Vector2 pos, Vector2 normal, Color color, float scale = 1f) {
        if (!On) return;
        float s = Mathf.Max(0.1f, scale);
        Flash(pos, 1.8f * s, Hdr(Color.white, 5f), 0.12f);
        Flash(pos, 4f * s, Hdr(color, 2.2f), 0.25f);
        Ring(pos, 0.2f * s, 3f * s, Hdr(color, 3f), 0.22f, 0.15f * s);
        Burst(pos, normal, 80f, Mathf.RoundToInt(14 * s), 30f * s, color, 0.4f * s, 0.4f);
        Bubbles(pos, Mathf.RoundToInt(5 * s), 1f * s, 0.8f * s);
    }

    // ------------------------------------------------------------------------------------------------
    // Primitives
    // ------------------------------------------------------------------------------------------------

    // Glowing sparks that decelerate like they're moving through water. dir = zero means all around.
    public static void Burst(Vector2 pos, Vector2 dir, float spreadDeg, int count, float speed, Color color, float size = 0.4f, float life = 0.5f) {
        if (On) instance.EmitCone(instance.sparks, pos, dir, spreadDeg, count, speed, color, size, life, false);
    }

    // Slow drifting bioluminescent plankton that twinkle out
    public static void Motes(Vector2 pos, int count, Color color, float radius = 2f) {
        if (!On) return;
        for (int i = 0; i < count; i++) {
            Vector2 p = pos + Random.insideUnitCircle * radius;
            instance.EmitCone(instance.motes, p, Vector2.zero, 360f, 1, 3f, color, Random.Range(0.5f, 0.95f), Random.Range(1.2f, 2.2f), false);
        }
    }

    // Translucent bubbles that rise, wobble, grow a little and pop
    public static void Bubbles(Vector2 pos, int count, float radius = 1f, float size = 0.9f) {
        if (!On) return;
        var tint = new Color(0.75f, 0.95f, 1f, 1f);
        for (int i = 0; i < count; i++) {
            Vector2 p = pos + Random.insideUnitCircle * radius;
            instance.EmitCone(instance.bubbles, p, Vector2.up, 120f, 1, 5f, tint, size * Random.Range(0.4f, 1.1f), Random.Range(1.4f, 2.6f), false);
        }
    }

    // Tumbling chunks (alpha), e.g. in the enemy's sprite color
    public static void Debris(Vector2 pos, Vector2 dir, float spreadDeg, int count, float speed, Color color, float size = 0.5f, float life = 0.8f) {
        if (On) instance.EmitCone(instance.debris, pos, dir, spreadDeg, count, speed, color, size, life, true);
    }

    // Soft wispy murk that swells and fades
    public static void Smoke(Vector2 pos, int count, Color color, float size = 3f, float life = 1.4f, float speed = 2f) {
        if (On) instance.EmitCone(instance.murk, pos, Vector2.zero, 360f, count, speed, color, size, life, true);
    }

    // Directional emit on any layer (jets, wakes, leaks): pos/dir in world space, dir = zero means all around
    public static void Emit(Layer layer, Vector2 pos, Vector2 dir, float spreadDeg, int count, float speed, Color color, float size, float life) {
        if (!On) return;
        var ps = layer switch {
            Layer.Sparks => instance.sparks, Layer.Motes => instance.motes, Layer.Bubbles => instance.bubbles,
            Layer.Debris => instance.debris, Layer.Wake => instance.wake, _ => instance.murk,
        };
        instance.EmitCone(ps, pos, dir, spreadDeg, count, speed, color, size, life, layer == Layer.Debris || layer == Layer.Murk);
    }

    // Plankton sucked in toward `pos` from a ring of `radius` (charge-up telegraphs). Motes have water drag 3,
    // so the launch speed is chosen for the drag to bring them to rest near the center.
    public static void Implode(Vector2 pos, int count, Color color, float radius = 2.5f, float size = 0.5f) {
        if (!On) return;
        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        Color c = color.maxColorComponent > 1f ? color / color.maxColorComponent : color;
        c.a = color.a;
        for (int i = 0; i < count; i++) {
            Vector2 offset = Random.insideUnitCircle.normalized * radius * Random.Range(0.75f, 1.1f);
            ep.position = pos + offset;
            ep.velocity = -offset * (3f * 0.95f);
            ep.startSize = size * Random.Range(0.6f, 1f);
            ep.startLifetime = Random.Range(0.35f, 0.5f);
            ep.startColor = c;
            instance.motes.Emit(ep, 1);
        }
    }

    // Like Burst, but in the ship's local space, so dust inside the hull moves with it (pos/dir are world space).
    // sparks = crisp glowing streaks (electrical sparks) instead of soft dust.
    public static void ShipBurst(Vector2 pos, Vector2 dir, float spreadDeg, int count, float speed, Color color, float size = 0.35f, float life = 0.45f, Transform ship = null, bool sparks = false) {
        if (!On) return;
        if (ship == null && LevelManager.Instance != null && LevelManager.Instance.Ship != null) ship = LevelManager.Instance.Ship.transform;
        if (ship == null) return;
        var ps = sparks ? instance.ShipSparkEmitter(ship) : instance.ShipEmitter(ship);
        instance.EmitCone(ps, ship.InverseTransformPoint(pos), ship.InverseTransformDirection(dir), spreadDeg, count, speed, color, size, life, false);
    }

    // Thin expanding pressure ring, r0 -> r1 with an exponential ease-out. HDR color sets the glow.
    public static void Ring(Vector2 pos, float r0, float r1, Color hdr, float duration = 0.35f, float width = 0.3f) {
        if (!On) return;
        var ring = instance.GetRing();
        ring.pos = pos; ring.r0 = r0; ring.r1 = r1; ring.width = width; ring.t = 0f; ring.dur = Mathf.Max(0.01f, duration); ring.color = hdr;
        ring.line.enabled = true;
        instance.UpdateRing(ring);
    }

    // Wide soft glowing ripple (sprite), slower than Ring
    public static void GlowRing(Vector2 pos, float r0, float r1, Color hdr, float duration = 0.6f) {
        if (!On) return;
        hdr *= Mathf.Lerp(0.35f, 1f, JuiceSettings.Flashes); // never gone: it marks where things happen
        // The ring in the texture sits at 0.78 of its radius, so scale the diameter accordingly
        instance.SpawnSprite(instance.softRingSprite, pos, 2f * r0 / 0.78f, 2f * r1 / 0.78f, hdr, duration, 1.6f, false);
    }

    // Glowing blob: grows with an expo ease-out while its brightness decays exponentially
    public static void Flash(Vector2 pos, float size, Color hdr, float duration = 0.15f) {
        float comfort = JuiceSettings.Flashes;
        if (On && comfort > 0f) instance.SpawnSprite(instance.haloSprite, pos, size * 0.55f, size, hdr * comfort, duration, 0f, true);
    }

    // A glowing "!" that pops above `target`, bobs gently, and follows it
    public static void Alert(Transform target, float duration = 0.8f, Color? color = null) {
        if (!On || target == null) return;
        var a = instance.GetAlert();
        a.target = target; a.t = 0f; a.dur = Mathf.Max(0.2f, duration);
        a.color = color ?? Hdr(Amber, 2.5f);
        a.height = 1.2f;
        foreach (var r in target.GetComponentsInChildren<Renderer>()) {
            if (r is ParticleSystemRenderer || r is LineRenderer) continue;
            a.height = Mathf.Max(a.height, r.bounds.max.y - target.position.y + 1.6f);
        }
        a.root.gameObject.SetActive(true);
        instance.UpdateAlert(a);
    }

    public static void ClearAll() {
        if (instance != null) instance.Clear();
    }

    // ------------------------------------------------------------------------------------------------
    // Setup
    // ------------------------------------------------------------------------------------------------

    void Awake() {
        instance = this;
        block = new MaterialPropertyBlock();
        BuildTextures();

        if (glowMaterial == null) glowMaterial = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        if (alphaMaterial == null) alphaMaterial = glowMaterial;

        lineMat = Mat(glowMaterial, lineTex, 1f);
        sparks = BuildSystem("Sparks", Mat(glowMaterial, haloTex, sparkGlow), stretched: true, drag: 7f, noise: 0.6f, order: sortingOrder + 1,
            size: Curve((0f, 1f), (0.5f, 0.75f), (1f, 0f)), alpha: Fade((0f, 1f), (0.6f, 0.9f), (1f, 0f)));
        motes = BuildSystem("Motes", Mat(glowMaterial, haloTex, moteGlow), stretched: false, drag: 3f, noise: 1.2f, order: sortingOrder + 1,
            size: Curve((0f, 0.3f), (0.2f, 1f), (1f, 0.4f)), alpha: Fade((0f, 0f), (0.15f, 1f), (0.5f, 0.6f), (0.7f, 1f), (1f, 0f)), rise: 0.6f);
        bubbles = BuildSystem("Bubbles", Mat(glowMaterial, bubbleTex, bubbleGlow), stretched: false, drag: 2f, noise: 1.4f, order: sortingOrder - 1,
            size: Curve((0f, 0.6f), (0.85f, 1.1f), (1f, 0.1f)), alpha: Fade((0f, 0f), (0.08f, 1f), (0.85f, 0.9f), (1f, 0f)), rise: 6f);
        debris = BuildSystem("Debris", alphaMaterial, stretched: false, drag: 4f, noise: 0.3f, order: sortingOrder,
            size: Curve((0f, 1f), (1f, 0.3f)), alpha: Fade((0f, 1f), (0.7f, 1f), (1f, 0f)));
        murk = BuildSystem("Murk", Mat(alphaMaterial, murkTex, 1f), stretched: false, drag: 2f, noise: 0.8f, order: sortingOrder - 2,
            size: Curve((0f, 0.5f), (1f, 1.8f)), alpha: Fade((0f, 0f), (0.15f, 1f), (1f, 0f)));
        // Soft streaks of disturbed water behind the jets. Under the hull, and stretched along their own motion
        wake = BuildSystem("Wake", Mat(glowMaterial, haloTex, 1f), stretched: true, drag: 2.2f, noise: 0.9f, order: -3,
            size: Curve((0f, 0.45f), (0.4f, 1.1f), (1f, 1.9f)), alpha: Fade((0f, 0f), (0.12f, 1f), (0.45f, 0.5f), (1f, 0f)));
        shipDustMat = Mat(alphaMaterial, haloTex, 1f);
        shipSparkMat = Mat(glowMaterial, haloTex, sparkGlow);

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy() {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this) instance = null;
        foreach (var o in owned) if (o != null) Destroy(o);
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Clear();

    void Clear() {
        foreach (var ps in new[] { sparks, motes, bubbles, debris, murk, wake }) ps.Clear();
        foreach (var r in rings) r.line.enabled = false;
        foreach (var s in sprites) s.sprite.enabled = false;
        foreach (var a in alerts) a.root.gameObject.SetActive(false);
        beats.Clear();
    }

    Material Mat(Material source, Texture tex, float intensity) {
        var m = new Material(source) { name = source.name + " (runtime)" };
        m.SetTexture(BaseMapId, tex);
        m.SetColor(BaseColorId, new Color(intensity, intensity, intensity, 1f));
        owned.Add(m);
        return m;
    }

    // ------------------------------------------------------------------------------------------------
    // Procedural textures (white RGB, shape in alpha, so every effect is tinted per emit)
    // ------------------------------------------------------------------------------------------------

    void BuildTextures() {
        haloTex = Tex("JuiceHalo", 128, (u, v) => {
            float r2 = u * u + v * v;
            return Mathf.Clamp01(Mathf.Exp(-r2 * 9f) * 0.75f + Mathf.Exp(-r2 * 3.2f) * 0.3f) * Edge(r2);
        });
        bubbleTex = Tex("JuiceBubble", 128, (u, v) => {
            float r = Mathf.Sqrt(u * u + v * v);
            float rim = Mathf.Exp(-Sq((r - 0.8f) / 0.075f));
            float body = 0.12f * Mathf.SmoothStep(0.8f, 0.2f, r);
            float spec = 0.95f * Mathf.Exp(-(Sq(u + 0.32f) + Sq(v - 0.34f)) / 0.012f);
            float spec2 = 0.35f * Mathf.Exp(-(Sq(u - 0.3f) + Sq(v + 0.38f)) / 0.006f);
            return Mathf.Clamp01(rim + body + spec + spec2) * Edge(r * r);
        });
        var ringTex = Tex("JuiceSoftRing", 256, (u, v) => {
            float r = Mathf.Sqrt(u * u + v * v);
            return Mathf.Clamp01(Mathf.Exp(-Sq((r - 0.78f) / 0.05f)) * 0.85f + Mathf.Exp(-Sq((r - 0.74f) / 0.16f)) * 0.3f) * Edge(r * r);
        });
        murkTex = Tex("JuiceMurk", 128, (u, v) => {
            float r = Mathf.Sqrt(u * u + v * v);
            float n = Fbm(u * 2.2f + 7.3f, v * 2.2f + 1.9f);
            return Mathf.Clamp01(Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f) * (0.35f + 0.9f * n));
        });
        var capsuleTex = Tex("JuiceCapsule", 64, (u, v) => {
            // Rounded vertical bar with a soft edge (signed distance to a rounded box)
            float dx = Mathf.Abs(u) - 0.25f, dy = Mathf.Abs(v) - 0.7f;
            float d = Mathf.Sqrt(Sq(Mathf.Max(dx, 0f)) + Sq(Mathf.Max(dy, 0f))) + Mathf.Min(Mathf.Max(dx, dy), 0f) - 0.2f;
            return Mathf.Clamp01(0.5f - d * 12f);
        });
        // A water jet: narrow and bright at the nozzle (v = -1), widening and melting away toward the tip
        var jetTex = Tex("JuiceJet", 128, (u, v) => {
            float t = (v + 1f) * 0.5f, width = Mathf.Lerp(0.2f, 0.62f, Mathf.Pow(t, 0.7f));
            float along = Mathf.SmoothStep(0f, 1f, t * 14f) * Mathf.Pow(1f - t, 1.4f);
            return Mathf.Exp(-Sq(u / width) * 2.6f) * along * Mathf.Clamp01((1f - Mathf.Abs(u)) * 5f);
        });
        lineTex = new Texture2D(4, 64, TextureFormat.RGBA32, false) { name = "JuiceLineProfile", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[4 * 64];
        for (int y = 0; y < 64; y++) {
            float v = (y + 0.5f) / 64f * 2f - 1f;
            byte a = (byte)(Mathf.Clamp01(Mathf.Exp(-v * v * 6f) * 1.1f) * Edge(v * v) * 255f);
            for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color32(255, 255, 255, a);
        }
        lineTex.SetPixels32(px);
        lineTex.Apply(false, true);
        owned.Add(lineTex);

        haloSprite = MakeSprite(haloTex);
        bubbleSprite = MakeSprite(bubbleTex);
        softRingSprite = MakeSprite(ringTex);
        capsuleSprite = MakeSprite(capsuleTex);
        jetSprite = MakeSprite(jetTex, 0f);
    }

    static float Sq(float x) => x * x;
    static float Edge(float r2) => Mathf.Clamp01((1f - r2) * 8f); // guarantees fully transparent texture borders

    Texture2D Tex(string name, int n, System.Func<float, float, float> alpha) {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) {
            for (int x = 0; x < n; x++) {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(u, v)) * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(true, true);
        owned.Add(tex);
        return tex;
    }

    Sprite MakeSprite(Texture2D tex, float pivotY = 0.5f) {
        var s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, pivotY), tex.width, 0, SpriteMeshType.FullRect);
        s.name = tex.name;
        owned.Add(s);
        return s;
    }

    static float Fbm(float x, float y) {
        float sum = 0f, amp = 0.5f;
        for (int o = 0; o < 4; o++) {
            sum += amp * Mathf.PerlinNoise(x, y);
            x *= 2.03f; y *= 2.03f; amp *= 0.5f;
        }
        return sum;
    }

    // ------------------------------------------------------------------------------------------------
    // Particle systems
    // ------------------------------------------------------------------------------------------------

    static ParticleSystem.MinMaxCurve Curve(params (float t, float v)[] keys) {
        var c = new AnimationCurve();
        foreach (var k in keys) c.AddKey(new Keyframe(k.t, k.v));
        for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
        return new ParticleSystem.MinMaxCurve(1f, c);
    }

    static Gradient Fade(params (float t, float a)[] keys) {
        var g = new Gradient();
        var alphas = new GradientAlphaKey[keys.Length];
        for (int i = 0; i < keys.Length; i++) alphas[i] = new GradientAlphaKey(keys[i].a, keys[i].t);
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, alphas);
        return g;
    }

    ParticleSystem BuildSystem(string name, Material mat, bool stretched, float drag, float noise, int order,
                               ParticleSystem.MinMaxCurve size, Gradient alpha, float rise = 0f,
                               Transform parent = null, ParticleSystemSimulationSpace space = ParticleSystemSimulationSpace.World) {
        var go = new GameObject(name);
        go.transform.SetParent(parent != null ? parent : transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.duration = 1f;
        main.maxParticles = 2000;
        main.simulationSpace = space;
        main.startSpeed = 0f;
        main.gravityModifier = 0f;
        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;

        // Water drag: everything decelerates smoothly instead of flying at constant speed
        var limit = ps.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 1000f;
        limit.drag = drag;
        limit.multiplyDragByParticleSize = false;
        limit.multiplyDragByParticleVelocity = false;

        // Buoyancy for bubbles / plankton
        if (rise > 0f) {
            var force = ps.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.x = 0f;
            force.y = rise;
            force.z = 0f;
        }

        // Gentle current turbulence, so paths curve organically
        if (noise > 0f) {
            var n = ps.noise;
            n.enabled = true;
            n.separateAxes = true;
            n.strengthX = noise;
            n.strengthY = noise;
            n.strengthZ = 0f;
            n.frequency = 0.5f;
            n.scrollSpeed = 0.4f;
            n.damping = true;
            n.quality = ParticleSystemNoiseQuality.Medium;
        }

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = size;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = alpha;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.sortingOrder = order;
        r.renderMode = stretched ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        if (stretched) {
            r.velocityScale = 0.045f;
            r.lengthScale = 1.4f;
        }
        r.alignment = ParticleSystemRenderSpace.View;

        ps.Play();
        return ps;
    }

    ParticleSystem ShipEmitter(Transform ship) {
        if (shipDust == null || shipDustOwner != ship) {
            if (shipDust != null) Destroy(shipDust.gameObject);
            shipDust = BuildSystem("JuiceShipDust", shipDustMat, stretched: false, drag: 4f, noise: 0.4f, order: shipSortingOrder,
                size: Curve((0f, 0.6f), (1f, 1.4f)), alpha: Fade((0f, 0f), (0.1f, 1f), (1f, 0f)),
                parent: ship, space: ParticleSystemSimulationSpace.Local);
            shipDustOwner = ship;
        }
        return shipDust;
    }

    ParticleSystem ShipSparkEmitter(Transform ship) {
        if (shipSparks == null || shipSparksOwner != ship) {
            if (shipSparks != null) Destroy(shipSparks.gameObject);
            shipSparks = BuildSystem("JuiceShipSparks", shipSparkMat, stretched: true, drag: 5f, noise: 0.8f, order: shipSortingOrder + 1,
                size: Curve((0f, 1f), (0.6f, 0.8f), (1f, 0f)), alpha: Fade((0f, 1f), (0.7f, 0.9f), (1f, 0f)),
                parent: ship, space: ParticleSystemSimulationSpace.Local);
            shipSparksOwner = ship;
        }
        return shipSparks;
    }

    void EmitCone(ParticleSystem ps, Vector2 pos, Vector2 dir, float spreadDeg, int count, float speed, Color color, float size, float life, bool spin) {
        if (ps == null || count <= 0) return;
        bool omni = dir.sqrMagnitude < 1e-6f;
        float baseAngle = omni ? 0f : Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        float spread = omni ? 360f : spreadDeg;
        Color c = color.maxColorComponent > 1f ? color / color.maxColorComponent : color; // vertex colors are LDR
        c.a = color.a;

        var ep = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        for (int i = 0; i < count; i++) {
            float a = (baseAngle + Random.Range(-0.5f, 0.5f) * spread) * Mathf.Deg2Rad;
            float sp = speed * Random.Range(0.3f, 1f);
            ep.position = new Vector3(pos.x, pos.y, 0f);
            ep.velocity = new Vector3(Mathf.Cos(a) * sp, Mathf.Sin(a) * sp, 0f);
            ep.startSize = size * Random.Range(0.6f, 1f);
            ep.startLifetime = life * Random.Range(0.7f, 1f);
            ep.startColor = c;
            ep.rotation = spin ? Random.Range(0f, 360f) : 0f;
            ep.angularVelocity = spin ? Random.Range(-120f, 120f) : 0f;
            ps.Emit(ep, 1);
        }
    }

    // ------------------------------------------------------------------------------------------------
    // Pools
    // ------------------------------------------------------------------------------------------------

    // The pools switch renderers, not GameObjects: activating objects many times a second makes the editor rebuild its Hierarchy window
    RingFx GetRing() {
        foreach (var r in rings) if (!r.line.enabled) return r;
        var go = new GameObject("Ring");
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = lineMat;
        line.textureMode = LineTextureMode.Stretch;
        line.useWorldSpace = true;
        line.loop = true;
        line.positionCount = RingSegments;
        line.numCapVertices = 0;
        line.sortingOrder = sortingOrder + 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var ring = new RingFx { line = line };
        rings.Add(ring);
        return ring;
    }

    // aspect = height / width, angle in degrees
    void SpawnSprite(Sprite sprite, Vector2 pos, float s0, float s1, Color hdr, float duration, float fadePow, bool expoFade, float aspect = 1f, float angle = 0f) {
        SpriteFx fx = null;
        foreach (var s in sprites) if (!s.sprite.enabled) { fx = s; break; }
        if (fx == null) {
            var go = new GameObject("GlowSprite");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            if (spriteMaterial != null) sr.sharedMaterial = spriteMaterial;
            sr.sortingOrder = sortingOrder + 3;
            fx = new SpriteFx { sprite = sr };
            sprites.Add(fx);
        }
        fx.sprite.sprite = sprite;
        fx.s0 = s0; fx.s1 = s1; fx.t = 0f; fx.dur = Mathf.Max(0.01f, duration);
        fx.color = hdr; fx.fadePow = fadePow; fx.expoFade = expoFade; fx.aspect = aspect;
        fx.sprite.transform.SetPositionAndRotation(new Vector3(pos.x, pos.y, 0f), Quaternion.Euler(0f, 0f, angle));
        fx.sprite.enabled = true;
        UpdateSprite(fx);
    }

    AlertFx GetAlert() {
        foreach (var a in alerts) if (!a.root.gameObject.activeSelf) return a;
        var root = new GameObject("Alert").transform;
        root.SetParent(transform, false);
        SpriteRenderer Part(string n, Sprite s, Vector3 local, Vector3 scale, int order) {
            var go = new GameObject(n);
            go.transform.SetParent(root, false);
            go.transform.localPosition = local;
            go.transform.localScale = scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s;
            if (spriteMaterial != null) sr.sharedMaterial = spriteMaterial;
            sr.sortingOrder = sortingOrder + order;
            return sr;
        }
        var alert = new AlertFx {
            root = root,
            halo = Part("Halo", haloSprite, Vector3.zero, new Vector3(2.6f, 3.2f, 1f), 4),
            bar = Part("Bar", capsuleSprite, new Vector3(0f, 0.3f, 0f), new Vector3(0.75f, 1.25f, 1f), 5),
            dot = Part("Dot", haloSprite, new Vector3(0f, -0.72f, 0f), new Vector3(0.75f, 0.75f, 1f), 5),
        };
        alerts.Add(alert);
        return alert;
    }

    // ------------------------------------------------------------------------------------------------
    // Animation (scaled time: effects hold during hitstop, the classic freeze-frame look)
    // ------------------------------------------------------------------------------------------------

    void LateUpdate() {
        float dt = Time.deltaTime;
        for (int i = beats.Count - 1; i >= 0; i--) {
            var b = beats[i];
            b.wait -= dt;
            if (b.wait > 0f) { beats[i] = b; continue; }
            beats.RemoveAt(i);
            PlayBeat(b);
        }
        foreach (var r in rings) {
            if (!r.line.enabled) continue;
            r.t += dt;
            if (r.t >= r.dur) { r.line.enabled = false; continue; }
            UpdateRing(r);
        }
        foreach (var s in sprites) {
            if (!s.sprite.enabled) continue;
            s.t += dt;
            if (s.t >= s.dur) { s.sprite.enabled = false; continue; }
            UpdateSprite(s);
        }
        foreach (var a in alerts) {
            if (!a.root.gameObject.activeSelf) continue;
            a.t += dt;
            if (a.t >= a.dur || a.target == null) { a.root.gameObject.SetActive(false); continue; }
            UpdateAlert(a);
        }
    }

    static float ExpoOut(float k) => k >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * k);

    void UpdateRing(RingFx r) {
        float k = Mathf.Clamp01(r.t / r.dur);
        float radius = Mathf.Lerp(r.r0, r.r1, ExpoOut(k));
        for (int i = 0; i < RingSegments; i++) {
            float a = i / (float)RingSegments * Mathf.PI * 2f;
            ringPoints[i] = r.pos + new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f);
        }
        r.line.SetPositions(ringPoints);
        r.line.widthMultiplier = r.width * (1f - 0.6f * k);

        float intensity = Mathf.Max(1f, r.color.maxColorComponent);
        Color ldr = r.color / intensity;
        ldr.a = r.color.a * (1f - k) * (1f - k);
        r.line.startColor = r.line.endColor = ldr;
        block.Clear();
        block.SetColor(BaseColorId, new Color(intensity, intensity, intensity, 1f));
        r.line.SetPropertyBlock(block);
    }

    void UpdateSprite(SpriteFx s) {
        float k = Mathf.Clamp01(s.t / s.dur);
        float size = Mathf.Lerp(s.s0, s.s1, ExpoOut(k));
        s.sprite.transform.localScale = new Vector3(size, size * s.aspect, 1f);
        Color c = s.color;
        if (s.expoFade) {
            // Brightness decays exponentially (hot -> gone). Once it is no longer brighter than white only the alpha falls:
            // a dark colour is alpha blended, so it would punch a black hole into the middle of every explosion
            float e = Mathf.Exp(-4.5f * k), peak = Mathf.Max(0.001f, c.maxColorComponent * e), keep = e / Mathf.Min(1f, peak);
            c = new Color(c.r * keep, c.g * keep, c.b * keep, c.a * Mathf.Min(1f, peak) * (1f - k * k));
        } else {
            c.a *= Mathf.Pow(1f - k, s.fadePow);
        }
        s.sprite.color = c;
    }

    void UpdateAlert(AlertFx a) {
        float k = a.t / a.dur;
        // Pop in with an overshoot (easeOutBack over 0.18 s), bob gently, shrink + fade over the last 25 %
        float pop = Mathf.Clamp01(a.t / 0.18f);
        const float c1 = 2.4f, c3 = c1 + 1f;
        float back = 1f + c3 * Mathf.Pow(pop - 1f, 3f) + c1 * Mathf.Pow(pop - 1f, 2f);
        float fade = k > 0.75f ? 1f - (k - 0.75f) / 0.25f : 1f;
        float bob = Mathf.Sin(a.t * 7f) * 0.15f;
        a.root.position = a.target.position + Vector3.up * (a.height + bob);
        a.root.localScale = Vector3.one * (1.3f * Mathf.Lerp(0.3f, 1f, back) * Mathf.Lerp(0.6f, 1f, fade));
        Color c = a.color;
        c.a *= fade;
        a.bar.color = c;
        a.dot.color = c;
        a.halo.color = new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, c.a * 0.8f);
    }
}

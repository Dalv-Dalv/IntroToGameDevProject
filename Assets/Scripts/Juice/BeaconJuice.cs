using UnityEngine;
using UnityEngine.Rendering.Universal;

// The look of a Beacon, on Beacon.prefab: a dark buoy with a faint gold lens -> brighter while a ring around it fills up -> mint light
// that keeps its corner of the cave lit for good. Sounds and bursts are in JuiceCoordinator.
// The vision light is style 1, so it opens the dark around it like the goal's does. It must not get a VisionConeSource.
[RequireComponent(typeof(Beacon))]
public class BeaconJuice : MonoBehaviour {
    [SerializeField] Transform buoy;
    [SerializeField] SpriteRenderer lamps, halo;
    [SerializeField] Light2D visionLight, glowLight;
    [SerializeField] float unlitVision = 6.5f, chargedVision = 10f, litVision = 19f; // radius of the area the crew can see
    [SerializeField] float bloomTime = 0.9f;

    public static readonly Color Gold = new(1f, 0.72f, 0.2f), Mint = new(0.3f, 1f, 0.8f);

    const int Segments = 72, RingOrder = 48; // over the ship, or the hull would hide the ring while it charges

    Beacon beacon;
    readonly Vector3[] ring = new Vector3[Segments + 1];
    LineRenderer track, arc;
    float charge, lit, phase, sway;

    void Awake() {
        beacon = GetComponent<Beacon>();
        sway = transform.position.x * 0.7f + transform.position.y * 0.3f;
        for (int i = 0; i <= Segments; i++) ring[i] = RingPoint(i / (float)Segments);
        track = BuildRing("ChargeTrack", 0.1f);
        arc = BuildRing("ChargeRing", 0.42f);
        LateUpdate();
    }

    // Starts at the top and runs clockwise, at the distance the hull has to reach
    LineRenderer BuildRing(string ringName, float width) {
        var material = JuiceVfx.LineMaterial(2.2f);
        if (material == null) return null; // no JuiceRoot
        var line = new GameObject(ringName).AddComponent<LineRenderer>();
        line.transform.SetParent(transform, false);
        line.sharedMaterial = material;
        line.useWorldSpace = false;
        line.textureMode = LineTextureMode.Stretch;
        line.widthMultiplier = width;
        line.numCapVertices = 4;
        line.sortingOrder = RingOrder;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.positionCount = Segments + 1;
        line.SetPositions(ring);
        return line;
    }

    Vector3 RingPoint(float t) {
        float a = t * Mathf.PI * 2f;
        return new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * beacon.Range;
    }

    void LateUpdate() {
        float dt = Time.deltaTime;
        charge = beacon.IsLit ? 1f : Mathf.Lerp(charge, beacon.Charge01, 1f - Mathf.Exp(-14f * dt));
        if (beacon.IsLit) lit = Mathf.MoveTowards(lit, 1f, dt / bloomTime);
        float k = 1f - Mathf.Pow(1f - lit, 3f);
        float flare = beacon.IsLit ? (1f - lit) * (1f - lit) * Mathf.Lerp(0.25f, 1f, JuiceSettings.Flashes) : 0f;

        phase += dt * Mathf.Lerp(2.2f + 9f * charge, 1.3f, k);
        float pulse = 0.5f + 0.5f * Mathf.Sin(phase);
        Color color = Color.Lerp(Gold, Mint, k);

        lamps.color = JuiceVfx.Hdr(Color.Lerp(color, Color.white, 0.1f * charge + 0.2f * k), Mathf.Lerp(0.6f + 0.3f * pulse + 1.2f * charge, 1.7f + 0.2f * pulse, k) + 2.5f * flare);
        Color h = JuiceVfx.Hdr(color, Mathf.Lerp(0.8f + 0.5f * charge, 1.1f, k) + flare);
        h.a = Mathf.Lerp(0.2f + 0.1f * pulse + 0.3f * charge, 0.5f + 0.06f * pulse, k);
        halo.color = h;
        halo.transform.localScale = Vector3.one * (Mathf.Lerp(6f + 3f * charge, 13f, k) + 5f * flare);

        visionLight.intensity = Mathf.Lerp(0.45f + 0.1f * pulse + 0.25f * charge, 0.95f, k);
        SetRadius(visionLight, Mathf.Lerp(Mathf.Lerp(unlitVision, chargedVision, charge), litVision, k), 0.25f + 0.25f * k);
        glowLight.color = color;
        glowLight.intensity = Mathf.Lerp(0.55f + 0.2f * pulse + 0.7f * charge, 1.5f + 0.08f * pulse, k) + 1.2f * flare;
        SetRadius(glowLight, Mathf.Lerp(Mathf.Lerp(unlitVision, chargedVision, charge), litVision * 1.1f, k), 0.15f + 0.1f * k);

        float t = Time.time + sway;
        buoy.localPosition = new Vector3(0f, 0.18f * Mathf.Sin(t * 0.9f), 0f);
        buoy.localRotation = Quaternion.Euler(0f, 0f, 3.5f * Mathf.Sin(t * 0.6f));

        UpdateRing(color);
    }

    // Changing the radius rebuilds the light's mesh, so only when it moved
    static void SetRadius(Light2D light, float radius, float core) {
        if (Mathf.Abs(light.pointLightOuterRadius - radius) < 0.02f) return;
        light.pointLightOuterRadius = radius;
        light.pointLightInnerRadius = radius * core; // full brightness up to here
    }

    void UpdateRing(Color color) {
        if (track == null) return;
        float fade = 1f - lit; // the finished ring melts away as the light opens
        bool charging = charge > 0.004f;
        track.enabled = fade > 0f;
        arc.enabled = fade > 0f && charging;
        if (fade <= 0f) return;

        color.a = fade * (0.22f + 0.2f * Mathf.Clamp01(charge * 6f));
        track.startColor = track.endColor = color;
        if (!charging) return;

        arc.positionCount = Mathf.Min(Segments, Mathf.FloorToInt(charge * Segments) + 1) + 1;
        arc.SetPositions(ring);
        arc.SetPosition(arc.positionCount - 1, RingPoint(charge)); // the moving tip
        color.a = fade;
        arc.startColor = arc.endColor = color;
    }
}

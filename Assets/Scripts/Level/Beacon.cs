using System;
using System.Collections.Generic;
using UnityEngine;

public class Beacon : MonoBehaviour {
    [Header("Relighting")]
    [SerializeField] private float litTime = 2f;
    [SerializeField] private float decayRate = 1f;        // seconds of charge lost per second without light
    [SerializeField] private bool lightByProximity = true;
    [SerializeField] private float reach = 3f;            // distance from the ship hull that lights it

    [Header("Visuals")]
    [SerializeField] private float radius = 1f;
    [SerializeField] private SpriteRenderer spriteRenderer; // a white circle is generated when empty
    [SerializeField] private Color darkColor = new Color(0.25f, 0.25f, 0.35f);
    [SerializeField] private Color litColor = new Color(1f, 0.85f, 0.3f);
    [SerializeField] private float zoneAlpha = 0.12f;
    [SerializeField] private float pulseSpeed = 8f;

    private static readonly List<Beacon> all = new List<Beacon>();
    public static IReadOnlyList<Beacon> All => all;

    public bool IsLit { get; private set; }
    public float Charge01 => litTime > 0f ? charge / litTime : 1f;
    public float Radius => radius;
    public event Action<Beacon> OnLit;

    private float charge;
    private float lastIlluminated = float.NegativeInfinity;
    private SpriteRenderer zoneRenderer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() {
        all.Clear();
    }

    void OnValidate() {
        litTime = Mathf.Max(0f, litTime);
        decayRate = Mathf.Max(0f, decayRate);
        reach = Mathf.Max(0f, reach);
        radius = Mathf.Max(0.1f, radius);
    }

    void Awake() {
        if (spriteRenderer == null) spriteRenderer = CreateCircle("Lamp", radius, 2);
        if (spriteRenderer.sprite == null) spriteRenderer.sprite = MapSprites.Circle();

        if (lightByProximity) CreateZone();
        UpdateVisuals();
    }

    // The disc shows the hull's activation range.
    private void CreateZone() {
        zoneRenderer = CreateCircle("Zone", radius + reach, spriteRenderer.sortingOrder - 1);
    }

    private SpriteRenderer CreateCircle(string childName, float circleRadius, int sortingOrder) {
        var child = new GameObject(childName);
        child.transform.SetParent(transform, false);
        child.transform.localScale = Vector3.one * circleRadius * 2f; // MapSprites.Circle() has a one-unit diameter.

        var sr = child.AddComponent<SpriteRenderer>();
        sr.sprite = MapSprites.Circle();
        sr.sortingOrder = sortingOrder;
        return sr;
    }

    void OnEnable() {
        all.Add(this);
    }

    void OnDisable() {
        all.Remove(this);
    }

    // Adds charge while light reaches the beacon.
    public void Illuminate(float dt) {
        if (IsLit || !LevelGate.IsPlaying) return;

        lastIlluminated = Time.time;
        charge += dt;
        if (charge >= litTime) Relight();
    }

    // Lights the beacon without charging.
    public void ForceLight() {
        if (!IsLit) Relight();
    }

    private void Relight() {
        charge = litTime;
        IsLit = true;
        UpdateVisuals();
        OnLit?.Invoke(this);
    }

    void Update() {
        if (IsLit || !LevelGate.IsPlaying) return;

        if (lightByProximity) {
            var ship = LevelGate.Ship;
            Vector2 pos = transform.position;
            if (ship != null && Vector2.Distance(pos, ship.ClosestPoint(pos)) <= reach + radius) {
                Illuminate(Time.deltaTime);
            }
        }

        // Allow one physics step for calls from FixedUpdate.
        if (!IsLit && Time.time > lastIlluminated + Time.fixedDeltaTime + 0.01f) {
            charge = Mathf.Max(0f, charge - decayRate * Time.deltaTime);
        }

        UpdateVisuals();
    }

    private void UpdateVisuals() {
        float t = IsLit ? 1f : Charge01;
        float pulse = !IsLit && charge > 0f ? 0.15f * Mathf.Sin(Time.time * pulseSpeed) : 0f;

        if (spriteRenderer != null) {
            spriteRenderer.color = Color.Lerp(darkColor, litColor, Mathf.Clamp01(t + pulse));
        }
        if (zoneRenderer != null) {
            var c = IsLit ? litColor : Color.Lerp(Color.white, litColor, t);
            c.a = IsLit ? zoneAlpha * 0.5f : zoneAlpha * (1f + t);
            zoneRenderer.color = c;
        }
    }

    void OnDrawGizmos() {
        Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.9f);
        Gizmos.DrawWireSphere(transform.position, radius);
        if (lightByProximity) {
            Gizmos.color = new Color(1f, 0.85f, 0.3f, 0.3f);
            Gizmos.DrawWireSphere(transform.position, radius + reach);
        }
    }
}

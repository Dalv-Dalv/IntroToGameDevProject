using UnityEngine;

// Added by JuiceCoordinator to every SpaceshipController (turret, pilot and shield consoles).
// The console's own sprite is never recolored (DamageFlash caches and restores it). Instead two runtime children:
//   a rim (the same sprite, slightly bigger, behind it, HDR tint) and a soft halo, both in a crew member's color.
// - Focused by a free player (CrewJuice.SetFocus each frame): bright, breathing glow in that player's color.
// - Occupied: a dimmer steady glow in the operator's color, so you can see who is on which station.
// - Pulse(): a punchy flash + scale bump on grab/release.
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
    }
}

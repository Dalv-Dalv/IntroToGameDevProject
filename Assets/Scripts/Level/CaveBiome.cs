using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// The look of one depth zone: water, rock colours, what grows on the rocks, and the cave lights. Looks only, no gameplay.
// The defaults are the Twilight Kelp Trench, exactly what a level looks like with no biome.
// Assets: Data/Biomes (menu Run > Cave Biome). JuiceCoordinator picks one per level (JuiceRoot > Enable Depth Biomes / Preview Biome).
// Set Current before the rocks' Start, or call Switch to change a running level.
[CreateAssetMenu(menuName = "Run/Cave Biome")]
public class CaveBiome : ScriptableObject {
    public enum Growth { Kelp, Crystal, Ember }

    public string displayName = "Twilight Kelp Trench";

    [Header("Water (linear colors, like JuiceAbyss)")]
    public Color waterTop = new(0.016f, 0.115f, 0.135f);
    public Color waterMiddle = new(0.007f, 0.05f, 0.078f);
    public Color waterBottom = new(0.0015f, 0.009f, 0.024f);
    [Range(0f, 1f)] public float waterOpacity = 0.8f;
    public Color lightShafts = new(0.45f, 0.95f, 0.9f);
    [Range(0f, 2f)] public float shaftStrength = 1f;
    [Tooltip("Glow from below the screen (magma). Alpha = strength, 0 = none")]
    public Color underGlow = new(1f, 0.3f, 0.08f, 0f);
    [Tooltip("What the crew can't see")]
    public Color unseen = new(0.03f, 0.06f, 0.11f);

    [Header("Drifting particles")]
    public Color snow = new(0.7f, 0.85f, 0.95f);
    [Tooltip("Units per second, negative = sinks, positive = rises like embers")]
    public float snowRise = -0.3f;
    [Tooltip("Above about 1.3 they bloom")]
    public float snowGlow = 1f;
    public float snowSize = 1f;
    [Tooltip("Multiplies how opaque each flake is")]
    public float snowStrength = 1f;
    public Color planktonA = new(0.15f, 1f, 0.85f), planktonB = new(0.3f, 0.8f, 1f), planktonC = new(0.7f, 0.35f, 1f);
    [Range(0f, 1f)] public float planktonVivid = 0.55f;
    public Color bubbles = new(0.65f, 0.9f, 1f);

    [Header("Rock")]
    public Color rockTint = new(1.5f, 1.5f, 1.6f);
    [ColorUsage(false, true)] public Color rim = new(0.55f, 1f, 1.05f);
    public Color moss = new(0.2f, 0.62f, 0.42f);

    [Header("What grows on it")]
    public Growth growth = Growth.Kelp;
    public Color kelp = new(0.4f, 0.78f, 0.46f), grass = new(0.3f, 0.75f, 0.52f), vine = new(0.26f, 0.62f, 0.55f), stem = new(0.42f, 0.46f, 0.56f);
    public Color glowA = new(0.2f, 0.85f, 0.9f), glowB = new(0.55f, 0.35f, 1f);

    [Header("Lights")]
    [Tooltip("The layout's loose cave lights take these colors in turn. Empty = as placed")]
    public Color[] caveLights = Array.Empty<Color>();
    [Tooltip("The ship's cold light on the rocks")]
    public Color shipLight = new(0.17f, 0.4f, 0.66f);

    // ---------- The active one ----------

    static CaveBiome fallback;
    static CaveBiome current;
    static readonly Dictionary<Light2D, Color> placed = new(); // the colors the lights had

    public static event Action Changed;

    // Never null: without a biome these are the default values
    public static CaveBiome Look {
        get {
            if (current != null) return current;
            if (fallback == null) {
                fallback = CreateInstance<CaveBiome>();
                fallback.hideFlags = HideFlags.DontSave;
            }
            return fallback;
        }
    }

    public static CaveBiome Current => current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        if (fallback != null) DestroyImmediate(fallback);
        fallback = current = null;
        placed.Clear();
        Changed = null;
        VisionConeMaskFeature.ShadowOverride = null;
    }

    // null = back to the default look. Safe at any time; a running level rebuilds its rocks' dressing and its water
    public static void Switch(CaveBiome biome) {
        current = biome;
        VisionConeMaskFeature.ShadowOverride = biome != null ? biome.unseen : null;
        ApplyLights();
        Changed?.Invoke();
    }

    static void ApplyLights() {
        var gone = new List<Light2D>();
        foreach (var light in placed.Keys) if (light == null) gone.Add(light);
        foreach (var light in gone) placed.Remove(light);

        int index = 0;
        foreach (var light in FindObjectsByType<Light2D>()) {
            if (light.lightType != Light2D.LightType.Point || light.blendStyleIndex != 0 || light.GetComponentInParent<GoalZone>() != null
                || light.GetComponentInParent<Beacon>() != null) continue;
            bool ship = light.name == "Light" && light.GetComponentInParent<Rigidbody2D>() != null;
            if (!ship && light.GetComponentInParent<Rigidbody2D>() != null) continue; // cabin, searchlight
            if (!placed.ContainsKey(light)) placed[light] = light.color;
            if (current == null) light.color = placed[light];
            else if (ship) light.color = current.shipLight;
            else light.color = current.caveLights.Length > 0 ? current.caveLights[index++ % current.caveLights.Length] : placed[light];
        }
    }
}

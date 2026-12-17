using UnityEngine;

// The player's own settings (0-1 sliders): volumes, and how much the game shakes, flashes and rumbles. Saved in PlayerPrefs and
// shared by every scene.
// Volumes multiply the mix that is set up on JuiceRoot (JuiceAudio.masterVolume, JuiceCoordinator.musicVolume), so 1 = as designed.
public static class JuiceSettings {
    public enum Channel { Master, Effects, Music, Shake, Flashes, Rumble }

    const string KeyPrefix = "Juice.Volume.";
    static readonly float[] values = { 1f, 1f, 1f, 1f, 1f, 1f };
    static bool loaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => loaded = false;

    // Slider position
    public static float Get(Channel c) {
        Load();
        return values[(int)c];
    }

    // Comfort: 1 = as designed, 0 = none. Camera shake and kicks / light flashes and red screen edges / gamepad motors
    public static float Shake => Get(Channel.Shake);
    public static float Flashes => Get(Channel.Flashes);
    public static float Rumble => Get(Channel.Rumble);

    // What the sound is multiplied by. Squared: even slider steps sound like even steps
    public static float Gain(Channel c) {
        float v = Get(c);
        return v * v;
    }

    public static void Set(Channel c, float value) {
        Load();
        values[(int)c] = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(KeyPrefix + c, values[(int)c]);
    }

    public static void Save() => PlayerPrefs.Save();

    static void Load() {
        if (loaded) return;
        loaded = true;
        for (int i = 0; i < values.Length; i++) values[i] = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyPrefix + (Channel)i, 1f));
    }
}

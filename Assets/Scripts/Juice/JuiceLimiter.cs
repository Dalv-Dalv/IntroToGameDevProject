using UnityEngine;

// Keeps the final mix from clipping. Big moments (a chain of mines, a boss charge) add up to almost twice what the output can take,
// which Unity cuts off as harsh distortion. This turns the whole mix down for a few milliseconds instead, only as far as needed.
// JuiceAudio puts it on the active AudioListener. Runs on the audio thread: no Unity calls and no allocations in here.
[DisallowMultipleComponent]
public class JuiceLimiter : MonoBehaviour {
    const float Ceiling = 0.92f;       // loudest sample that leaves
    const float Knee = 0.8f;           // the last bit is rounded off softly, for peaks faster than the attack
    const float ReleaseSeconds = 0.22f;

    float gain = 1f, release;

    public static float LowestGain { get; private set; } = 1f; // for audits: 1 = never had to work

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => LowestGain = 1f;

    void Awake() => release = 1f - Mathf.Exp(-1f / (ReleaseSeconds * Mathf.Max(8000, AudioSettings.outputSampleRate)));

    void OnAudioFilterRead(float[] data, int channels) {
        if (channels <= 0) return;
        float g = gain, low = LowestGain;
        for (int i = 0; i < data.Length; i += channels) {
            float peak = 0f;
            for (int c = 0; c < channels; c++) {
                float a = data[i + c];
                if (a < 0f) a = -a;
                if (a > peak) peak = a;
            }
            float want = peak > Ceiling ? Ceiling / peak : 1f;
            // Down within about 10 samples, back up slowly
            g = want < g ? g + (want - g) * 0.35f : g + (1f - g) * release;
            if (g < low) low = g;
            for (int c = 0; c < channels; c++) data[i + c] = Soften(data[i + c] * g);
        }
        gain = g;
        LowestGain = low;
    }

    // Straight up to the knee, then bends toward the ceiling without ever reaching past it
    static float Soften(float x) {
        float a = x < 0f ? -x : x;
        if (a <= Knee) return x;
        float over = (a - Knee) / (1f - Knee);
        float y = Knee + (1f - Knee) * (over / (1f + over));
        return x < 0f ? -y : y;
    }
}

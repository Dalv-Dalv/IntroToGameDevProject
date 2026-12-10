using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Random = UnityEngine.Random;

public enum Sfx {
    Shoot, EnemyShoot, Hit, EnemyDie, ShipHit, ShipExplode, Latch, ConsoleIn, ConsoleOut, Win, Lose, Spawn,
    ShieldBlock, ShieldBump, ShieldScrape, ShieldHum, Thruster, Alarm, Aggro, Jump, Land, Charge,
    Boost, BoostReady, ShieldPulse, ShieldReflect, Ambience // append only: Inspector overrides store the index
}

// All game sound. A voice pool of 2D AudioSources (stereo pan from the screen x only, so the physics-proxy
// players far below the level never matter). Pitch follows JuiceTime slow motion; hitstop doesn't pause audio.
//
// Where each sound comes from, first match wins:
//   1. `overrides` in the Inspector
//   2. a file in Assets/Resources/Juice/Sfx/ named after the enum (Shoot.wav, ShipHit.ogg, ...): zero wiring
//   3. JuiceSynth, rendered on a worker thread at startup (sounds requested before it finishes are skipped)
public class JuiceAudio : MonoBehaviour {
    public const string SfxResourceFolder = "Juice/Sfx/";

    [Serializable]
    public struct ClipOverride {
        public Sfx sfx;
        public AudioClip clip;
    }

    [SerializeField, Range(0f, 1f)] float masterVolume = 0.8f;
    [SerializeField] int voiceCount = 16;
    [SerializeField] int maxVoicesPerSfx = 4;
    [SerializeField] float sfxCooldown = 0.03f;
    [SerializeField, Range(0f, 1f)] float stereoWidth = 0.6f;
    [SerializeField] ClipOverride[] overrides = Array.Empty<ClipOverride>();

    class Voice {
        public AudioSource source;
        public Sfx sfx;
        public float startTime, volume, pitch, gain;
        public float fadeIn, fadeOut; // loops
        public bool isLoop, steadyPitch;
        public object owner;
        public int lastKeepAliveFrame;
        public bool Busy => isLoop || source.isPlaying;
    }

    static JuiceAudio instance;
    static readonly int SfxCount = Enum.GetValues(typeof(Sfx)).Length;

    // Relative mix: every generated clip is normalized to the same peak, so balance lives here
    static readonly Dictionary<Sfx, float> Mix = new() {
        { Sfx.Shoot, 0.4f }, { Sfx.EnemyShoot, 0.45f }, { Sfx.Hit, 0.55f }, { Sfx.EnemyDie, 0.85f },
        { Sfx.ShipHit, 0.9f }, { Sfx.ShipExplode, 1f }, { Sfx.Latch, 0.7f }, { Sfx.ConsoleIn, 0.45f },
        { Sfx.ConsoleOut, 0.4f }, { Sfx.Win, 0.75f }, { Sfx.Lose, 0.8f }, { Sfx.Spawn, 0.45f },
        { Sfx.ShieldBlock, 0.6f }, { Sfx.ShieldBump, 0.65f }, { Sfx.ShieldScrape, 0.9f }, { Sfx.ShieldHum, 0.3f },
        { Sfx.Thruster, 0.35f }, { Sfx.Alarm, 0.35f }, { Sfx.Aggro, 0.5f }, { Sfx.Jump, 0.3f },
        { Sfx.Land, 0.4f }, { Sfx.Charge, 0.5f }, { Sfx.Boost, 0.85f }, { Sfx.BoostReady, 0.35f },
        { Sfx.ShieldPulse, 0.85f }, { Sfx.ShieldReflect, 0.75f }, { Sfx.Ambience, 1.6f },
    };

    readonly AudioClip[] clips = new AudioClip[SfxCount];
    readonly float[] lastPlayed = new float[SfxCount];
    readonly List<Voice> voices = new();
    AudioListener fallbackListener;
    Task rendering;
    readonly ConcurrentQueue<JuiceSynth.Rendered> rendered = new(); // filled by the workers, drained on the main thread
    float renderStart;

    public static int Count => SfxCount;
    public static bool IsLoop(Sfx s) => s == Sfx.ShieldHum || s == Sfx.Thruster || s == Sfx.Alarm || s == Sfx.Ambience;
    public static bool Ready => instance != null && instance.rendering == null;
    public static float LastRenderMs { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    // One-shot. pos (world) only sets the stereo pan. ±5 % random pitch, 30 ms cooldown per sfx, max 4 voices per sfx.
    public static void Play(Sfx sfx, Vector2? pos = null, float volume = 1f, float pitch = 1f) {
        if (instance == null || !JuiceCoordinator.Enabled) return;
        instance.PlayInternal(sfx, pos, volume, pitch);
    }

    // One-shot whose pitch ignores slow motion (win/lose stingers that play while the world is slowed)
    public static void PlaySteady(Sfx sfx, Vector2? pos = null, float volume = 1f, float pitch = 1f) {
        if (instance == null || !JuiceCoordinator.Enabled) return;
        instance.PlayInternal(sfx, pos, volume, pitch, true);
    }

    // Keep-alive loop: call every frame while the sound should play; it fades out ~0.1 s after calls stop.
    // One loop per (sfx, owner), so no handles are needed.
    public static void Loop(Sfx sfx, object owner, float volume = 1f, float pitch = 1f) {
        if (instance == null || !JuiceCoordinator.Enabled || owner == null) return;
        instance.LoopInternal(sfx, owner, volume, pitch, 0.06f, 0.1f, false);
    }

    // Background bed: same keep-alive rule, but slow fades, and slow motion doesn't bend its pitch
    public static void LoopAmbient(Sfx sfx, object owner, float volume = 1f, float fadeIn = 2.5f, float fadeOut = 0.8f) {
        if (instance == null || !JuiceCoordinator.Enabled || owner == null) return;
        instance.LoopInternal(sfx, owner, volume, 1f, fadeIn, fadeOut, true);
    }

    void Awake() {
        instance = this;
        for (int i = 0; i < voiceCount; i++) {
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            voices.Add(new Voice { source = src, lastKeepAliveFrame = -10 });
        }
        for (int i = 0; i < SfxCount; i++) lastPlayed[i] = -1f;

        foreach (var o in overrides) {
            if (o.clip != null) clips[(int)o.sfx] = o.clip;
        }
        var toRender = new List<Sfx>();
        for (int i = 0; i < SfxCount; i++) {
            var sfx = (Sfx)i;
            if (clips[i] == null) clips[i] = Resources.Load<AudioClip>(SfxResourceFolder + sfx);
            if (clips[i] == null) toRender.Add(sfx);
        }

        // Synthesis is pure C#, so it runs off the main thread; clips are created when it finishes
        if (toRender.Count > 0) {
            renderStart = Time.realtimeSinceStartup;
            rendering = Task.Run(() => Parallel.ForEach(Partitioner.Create(toRender, EnumerablePartitionerOptions.NoBuffering), sfx => rendered.Enqueue(JuiceSynth.Render(sfx))));
        }
    }

    void OnDestroy() {
        if (instance == this) instance = null;
    }

    void Start() => EnsureSingleListener();

    // Called by JuiceCoordinator on every scene load. Only one AudioListener may exist: ours is enabled only
    // when the scene has none.
    public static void OnSceneWired() {
        if (instance != null) instance.EnsureSingleListener();
    }

    void EnsureSingleListener() {
        bool sceneHasListener = false;
        foreach (var l in FindObjectsByType<AudioListener>()) {
            if (l != fallbackListener && l.enabled) { sceneHasListener = true; break; }
        }
        if (!sceneHasListener && fallbackListener == null) fallbackListener = gameObject.AddComponent<AudioListener>();
        if (fallbackListener != null) fallbackListener.enabled = !sceneHasListener;
    }

    void CollectRendered() {
        if (rendering == null) return;
        bool done = rendering.IsCompleted; // read before draining, so nothing is left behind
        // Each sound is usable as soon as it's rendered (the long ambience loop doesn't hold up the rest)
        while (rendered.TryDequeue(out var r)) {
            var clip = AudioClip.Create("sfx_" + r.sfx, r.stereo.Length / 2, 2, JuiceSynth.Rate, false);
            clip.SetData(r.stereo, 0);
            clips[(int)r.sfx] = clip;
        }
        if (!done) return;
        if (rendering.IsFaulted) {
            Debug.LogError($"[Juice] Sound synthesis failed: {rendering.Exception?.GetBaseException()}");
        } else {
            LastRenderMs = (Time.realtimeSinceStartup - renderStart) * 1000f;
        }
        rendering = null;
    }

    void PlayInternal(Sfx sfx, Vector2? pos, float volume, float pitch, bool steady = false) {
        int id = (int)sfx;
        AudioClip clip = clips[id];
        if (clip == null) return;
        float now = Time.unscaledTime;
        if (now - lastPlayed[id] < sfxCooldown) return;
        lastPlayed[id] = now;

        Voice v = Acquire(sfx);
        if (v == null) return;
        v.sfx = sfx;
        v.isLoop = false;
        v.steadyPitch = steady;
        v.owner = null;
        v.startTime = now;
        v.volume = volume * Mix[sfx];
        v.pitch = pitch * Random.Range(0.95f, 1.05f);
        v.gain = 1f;
        v.source.clip = clip;
        v.source.loop = false;
        v.source.panStereo = Pan(pos);
        Apply(v);
        v.source.Play();
    }

    void LoopInternal(Sfx sfx, object owner, float volume, float pitch, float fadeIn, float fadeOut, bool steady) {
        Voice v = null;
        foreach (var candidate in voices) {
            if (candidate.isLoop && candidate.sfx == sfx && Equals(candidate.owner, owner)) { v = candidate; break; }
        }
        if (v == null) {
            var clip = clips[(int)sfx];
            if (clip == null) return;
            v = Acquire(sfx);
            if (v == null) return;
            v.sfx = sfx;
            v.isLoop = true;
            v.steadyPitch = steady;
            v.fadeIn = fadeIn;
            v.fadeOut = fadeOut;
            v.owner = owner;
            v.startTime = Time.unscaledTime;
            v.gain = 0f; // fades in, so a loop never starts with a click
            v.source.clip = clip;
            v.source.loop = true;
            v.source.panStereo = 0f;
            v.source.time = Random.Range(0f, clip.length * 0.9f); // overlapping loops don't phase
            v.source.Play();
        }
        v.volume = volume * Mix[sfx];
        v.pitch = pitch;
        v.lastKeepAliveFrame = Time.frameCount;
    }

    // Free voice > oldest voice of the same sfx (if it hit its cap) > oldest one-shot
    Voice Acquire(Sfx sfx) {
        Voice free = null, oldestSame = null, oldestAny = null;
        int sameCount = 0;
        foreach (var v in voices) {
            if (!v.Busy) { free ??= v; continue; }
            if (v.isLoop) continue;
            if (v.sfx == sfx) {
                sameCount++;
                if (oldestSame == null || v.startTime < oldestSame.startTime) oldestSame = v;
            }
            if (oldestAny == null || v.startTime < oldestAny.startTime) oldestAny = v;
        }
        if (sameCount >= maxVoicesPerSfx) return oldestSame;
        return free ?? oldestAny;
    }

    static void Release(Voice v) {
        v.source.Stop();
        v.isLoop = false;
        v.owner = null;
    }

    float Pan(Vector2? pos) {
        if (pos == null) return 0f;
        var cam = Camera.main;
        if (cam == null) return 0f;
        float x = cam.WorldToViewportPoint(pos.Value).x;
        return Mathf.Clamp((x - 0.5f) * 2f, -1f, 1f) * stereoWidth;
    }

    static float SlowPitch => Mathf.Lerp(0.55f, 1f, JuiceTime.SlowMoFactor);

    void Apply(Voice v) {
        v.source.volume = Mathf.Clamp01(v.volume * v.gain * masterVolume);
        v.source.pitch = v.pitch * (v.steadyPitch ? 1f : SlowPitch);
    }

    void Update() {
        CollectRendered();
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f); // a scene-load hitch can't skip a fade
        foreach (var v in voices) {
            if (v.isLoop) {
                bool alive = Time.frameCount - v.lastKeepAliveFrame <= 1;
                v.gain = Mathf.MoveTowards(v.gain, alive ? 1f : 0f, dt / (alive ? v.fadeIn : v.fadeOut));
                if (!alive && v.gain <= 0f) {
                    Release(v);
                    continue;
                }
                Apply(v);
            } else if (v.source.isPlaying) {
                Apply(v);
            }
        }
    }
}

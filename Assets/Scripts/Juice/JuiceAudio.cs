using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Random = UnityEngine.Random;

public enum Sfx {
    Shoot, EnemyShoot, Hit, EnemyDie, ShipHit, ShipExplode, Latch, ConsoleIn, ConsoleOut, Win, Lose, Spawn,
    ShieldBlock, ShieldBump, ShieldScrape, ShieldHum, Thruster, Alarm, Aggro, Jump, Land, Charge,
    Boost, BoostReady, ShieldPulse, ShieldReflect, Ambience,
    BeaconCharge, BeaconLit, ExitOpen // append only: Inspector overrides store the index
}

// All game sound. A voice pool of 2D AudioSources (stereo pan from the screen x only, so the physics-proxy
// players far below the level never matter). Pitch follows JuiceTime slow motion; hitstop doesn't pause audio.
// Big impacts duck the loops and the music (DuckGain), and Muffle() low-passes everything while the hull is failing.
// Shots, hits and deaths have 3 variants each, and never play the same one twice in a row.
//
// Where each sound comes from, first match wins:
//   1. `overrides` in the Inspector
//   2. a file in Assets/Resources/Juice/Sfx/ named after the enum (Shoot.wav, ShipHit.ogg, ...): zero wiring.
//      Optional extra variants: Shoot2.wav, Shoot3.wav
//   3. JuiceSynth, rendered on a worker thread at startup (sounds requested before it finishes are skipped)
public class JuiceAudio : MonoBehaviour {
    public const string SfxResourceFolder = "Juice/Sfx/";

    [Serializable]
    public struct ClipOverride {
        public Sfx sfx;
        public AudioClip clip;
    }

    [SerializeField, Range(0f, 1f)] float masterVolume = 0.8f;
    [SerializeField] int voiceCount = 28; // Unity mixes 32 at once; 2 are left for the music
    [SerializeField] int maxVoicesPerSfx = 4; // except VoiceCaps
    [SerializeField] float sfxCooldown = 0.03f;
    [SerializeField, Range(0f, 1f)] float stereoWidth = 0.6f;
    [SerializeField] ClipOverride[] overrides = Array.Empty<ClipOverride>();

    const float ShotCooldown = 0.045f;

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

    const int VariantCount = 3;

    // Sounds that overlap a lot. 4 turrets play up to 20 shots/s of 0.55 s each: 11 voices, so no tail is ever cut
    static readonly Dictionary<Sfx, int> VoiceCaps = new() { { Sfx.Shoot, 12 }, { Sfx.Hit, 8 }, { Sfx.EnemyDie, 6 }, { Sfx.EnemyShoot, 6 } };

    static JuiceAudio instance;
    static readonly int SfxCount = Enum.GetValues(typeof(Sfx)).Length;

    // Relative mix: every generated clip is normalized to the same peak, so balance lives here
    static readonly Dictionary<Sfx, float> Mix = new() {
        { Sfx.Shoot, 0.4f }, { Sfx.EnemyShoot, 0.45f }, { Sfx.Hit, 0.55f }, { Sfx.EnemyDie, 0.85f },
        { Sfx.ShipHit, 1f }, { Sfx.ShipExplode, 1f }, { Sfx.Latch, 0.7f }, { Sfx.ConsoleIn, 0.45f },
        { Sfx.ConsoleOut, 0.4f }, { Sfx.Win, 0.75f }, { Sfx.Lose, 0.8f }, { Sfx.Spawn, 0.45f },
        { Sfx.ShieldBlock, 0.6f }, { Sfx.ShieldBump, 0.65f }, { Sfx.ShieldScrape, 0.9f }, { Sfx.ShieldHum, 0.3f },
        { Sfx.Thruster, 0.35f }, { Sfx.Alarm, 0.35f }, { Sfx.Aggro, 0.5f }, { Sfx.Jump, 0.3f },
        { Sfx.Land, 0.4f }, { Sfx.Charge, 0.5f }, { Sfx.Boost, 0.85f }, { Sfx.BoostReady, 0.35f },
        { Sfx.ShieldPulse, 0.85f }, { Sfx.ShieldReflect, 0.75f }, { Sfx.Ambience, 1.6f },
        { Sfx.BeaconCharge, 0.5f }, { Sfx.BeaconLit, 0.8f }, { Sfx.ExitOpen, 0.85f },
    };

    readonly AudioClip[][] clips = new AudioClip[SfxCount][]; // [sfx][variant]
    readonly int[] lastVariant = new int[SfxCount];
    readonly float[] lastPlayed = new float[SfxCount];
    readonly Voice[] lastVoice = new Voice[SfxCount];
    readonly List<Voice> voices = new();
    AudioListener fallbackListener;
    Task rendering;
    readonly ConcurrentQueue<JuiceSynth.Rendered> rendered = new(); // filled by the workers, drained on the main thread
    float renderStart;

    public static int Count => SfxCount;
    public static bool IsLoop(Sfx s) => s == Sfx.ShieldHum || s == Sfx.Thruster || s == Sfx.Alarm || s == Sfx.Ambience || s == Sfx.BeaconCharge;
    public static bool Ready => instance != null && instance.rendering == null;
    public static float LastRenderMs { get; private set; }
    public static float MasterVolume => instance != null ? instance.masterVolume * JuiceSettings.Gain(JuiceSettings.Channel.Master) : 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() {
        instance = null;
        muffledFrame = -10;
    }

    static bool HasVariants(Sfx s) => s == Sfx.Shoot || s == Sfx.EnemyShoot || s == Sfx.Hit || s == Sfx.EnemyDie || s == Sfx.ShipHit;

    // One-shot. pos (world) only sets the stereo pan. ±5 % random pitch, short cooldown and limited voices per sfx.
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
        var toRender = new List<(Sfx sfx, int variant)>();
        for (int i = 0; i < SfxCount; i++) {
            lastPlayed[i] = -1f;
            var sfx = (Sfx)i;
            var own = new List<AudioClip>();
            foreach (var o in overrides) if (o.sfx == sfx && o.clip != null) own.Add(o.clip);
            if (own.Count == 0) {
                for (int v = 1; v <= VariantCount; v++) {
                    var file = Resources.Load<AudioClip>(SfxResourceFolder + sfx + (v == 1 ? "" : v.ToString()));
                    if (file != null) own.Add(file);
                }
            }
            clips[i] = own.Count > 0 ? own.ToArray() : new AudioClip[HasVariants(sfx) ? VariantCount : 1];
            if (own.Count == 0) for (int v = 0; v < clips[i].Length; v++) toRender.Add((sfx, v));
        }

        // Synthesis is pure C#, so it runs off the main thread; clips are created when it finishes
        if (toRender.Count > 0) {
            renderStart = Time.realtimeSinceStartup;
            rendering = Task.Run(() => Parallel.ForEach(Partitioner.Create(toRender, EnumerablePartitionerOptions.NoBuffering), r => rendered.Enqueue(JuiceSynth.Render(r.sfx, r.variant))));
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
        listener = null;
        foreach (var l in FindObjectsByType<AudioListener>()) {
            if (l != fallbackListener && l.enabled) { sceneHasListener = true; listener = l; break; }
        }
        if (!sceneHasListener && fallbackListener == null) fallbackListener = gameObject.AddComponent<AudioListener>();
        if (fallbackListener != null) fallbackListener.enabled = !sceneHasListener;
        if (listener == null) listener = fallbackListener;
        muffler = null;
        // Not on our own object: it also holds the voices, and a filter can only serve one source or listener. Scenes without a camera
        // listener (the join screen) are quiet anyway
        if (listener != null && !listener.TryGetComponent(out AudioSource _) && !listener.TryGetComponent(out JuiceLimiter _)) listener.gameObject.AddComponent<JuiceLimiter>();
    }

    // ---------- Ducking: how far music and loops step back for a sound (amount, hold seconds) ----------

    static readonly Dictionary<Sfx, (float amount, float hold)> Ducks = new() {
        { Sfx.EnemyDie, (0.35f, 0.12f) }, { Sfx.ShipHit, (0.6f, 0.2f) }, { Sfx.ShipExplode, (0.85f, 0.9f) }, { Sfx.Boost, (0.3f, 0.15f) },
        { Sfx.ShieldPulse, (0.4f, 0.2f) }, { Sfx.ShieldScrape, (0.4f, 0.2f) }, { Sfx.BeaconLit, (0.4f, 0.5f) }, { Sfx.ExitOpen, (0.5f, 1f) }, { Sfx.Win, (0.75f, 1.6f) }, { Sfx.Lose, (0.75f, 1.6f) },
    };
    const float DuckAttack = 0.05f, DuckRelease = 0.7f; // seconds for the full range

    float duck, duckTarget, duckUntil;

    public static float DuckGain => instance != null ? 1f - instance.duck : 1f;

    void Duck(Sfx sfx, float volume) {
        if (!JuiceCoordinator.DuckingOn || !Ducks.TryGetValue(sfx, out var d)) return;
        float amount = d.amount * Mathf.Clamp01(volume);
        if (Time.unscaledTime < duckUntil && amount < duckTarget) return; // the deeper one wins
        duckTarget = amount;
        duckUntil = Time.unscaledTime + d.hold;
    }

    void UpdateDuck(float dt) {
        float target = Time.unscaledTime < duckUntil ? duckTarget : 0f;
        duck = Mathf.MoveTowards(duck, target, dt / (target > duck ? DuckAttack : DuckRelease));
    }

    // ---------- Muffling: a low-pass on the listener, so it covers effects, loops and music alike ----------

    const float OpenCutoff = 22000f, MuffledCutoff = 1300f;
    static int muffledFrame = -10;
    AudioListener listener;
    AudioLowPassFilter muffler;
    float muffle; // 0 = open, 1 = muffled
    float pauseFade; // 1 = paused, gameplay loops silent

    // Keep-alive: call every frame while everything should sound muffled
    public static void Muffle() => muffledFrame = Time.frameCount;

    void UpdateMuffle(float dt) {
        bool on = JuiceTime.Paused || JuiceCoordinator.LowHullMuffleOn && Time.frameCount - muffledFrame is >= 0 and <= 1;
        muffle = Mathf.MoveTowards(muffle, on ? 1f : 0f, dt / (JuiceTime.Paused ? 0.25f : 0.8f));
        if (muffler == null) {
            if (muffle <= 0f || listener == null) return;
            if (!listener.TryGetComponent(out muffler)) muffler = listener.gameObject.AddComponent<AudioLowPassFilter>();
        }
        muffler.enabled = muffle > 0f;
        muffler.cutoffFrequency = OpenCutoff * Mathf.Pow(MuffledCutoff / OpenCutoff, Mathf.SmoothStep(0f, 1f, muffle)); // even steps for the ear
    }

    AudioClip PickClip(Sfx sfx) {
        var set = clips[(int)sfx];
        int start = set.Length > 1 ? (lastVariant[(int)sfx] + Random.Range(1, set.Length)) % set.Length : 0;
        for (int i = 0; i < set.Length; i++) { // the others may still be rendering
            int v = (start + i) % set.Length;
            if (set[v] == null) continue;
            lastVariant[(int)sfx] = v;
            return set[v];
        }
        return null;
    }

    void CollectRendered() {
        if (rendering == null) return;
        bool done = rendering.IsCompleted; // read before draining, so nothing is left behind
        // Each sound is usable as soon as it's rendered (the long ambience loop doesn't hold up the rest)
        while (rendered.TryDequeue(out var r)) {
            var clip = AudioClip.Create("sfx_" + r.sfx, r.stereo.Length / 2, 2, JuiceSynth.Rate, false);
            clip.SetData(r.stereo, 0);
            clips[(int)r.sfx][r.variant] = clip;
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
        float now = Time.unscaledTime;
        if (now - lastPlayed[id] < (sfx == Sfx.Shoot ? ShotCooldown : sfxCooldown)) {
            // Several turrets in the same instant: one fuller shot instead of four copies
            if (sfx == Sfx.Shoot && lastVoice[id] is { isLoop: false } same && same.sfx == sfx) same.volume = Mathf.Min(same.volume * 1.12f, Mix[sfx] * 1.4f);
            return;
        }
        AudioClip clip = PickClip(sfx);
        if (clip == null) return;
        lastPlayed[id] = now;
        Duck(sfx, volume);

        Voice v = Acquire(sfx);
        if (v == null) return;
        lastVoice[id] = v;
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
            var clip = PickClip(sfx);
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
        if (sameCount >= (VoiceCaps.TryGetValue(sfx, out int cap) ? cap : maxVoicesPerSfx)) return oldestSame;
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
        // Engine, shield and alarm loops go quiet while paused; the ambience stays
        float loop = !v.isLoop ? 1f : v.steadyPitch ? DuckGain : DuckGain * (1f - pauseFade);
        v.source.volume = Mathf.Clamp01(v.volume * v.gain * loop * MasterVolume * JuiceSettings.Gain(JuiceSettings.Channel.Effects));
        v.source.pitch = v.pitch * (v.steadyPitch ? 1f : SlowPitch);
    }

    void Update() {
        CollectRendered();
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f); // a scene-load hitch can't skip a fade
        UpdateDuck(dt);
        UpdateMuffle(dt);
        pauseFade = Mathf.MoveTowards(pauseFade, JuiceTime.Paused ? 1f : 0f, dt / 0.15f);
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

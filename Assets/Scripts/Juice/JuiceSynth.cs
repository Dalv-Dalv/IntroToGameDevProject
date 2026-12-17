using System;

// Offline procedural sound design for JuiceAudio: a deep-sea / bioluminescent palette.
// Pure C# (System.MathF only, no Unity API), so every clip renders on a worker thread at startup.
// Building blocks: sine / FM / inharmonic-mode oscillators, warm band-limited saws through a resonant
// state-variable filter, white / pink / brown noise, physically-modelled bubbles (van den Doel), an underwater
// low-pass, and a stereo FDN reverb whose tail is baked into each clip. No dry square waves anywhere.
public static class JuiceSynth {
    public const int Rate = 44100;
    const float TwoPi = MathF.PI * 2f;

    public delegate float Curve(float t);

    public struct Rendered {
        public Sfx sfx;
        public int variant;
        public float[] stereo; // interleaved L/R
        public bool loop;
    }

    // Variants (JuiceAudio.HasVariants) are the same sound struck a little differently: other noise and bubbles, a slightly
    // different pitch and body. Variant 0 is the reference.
    public static Rendered Render(Sfx sfx, int variant = 0) {
        var r = new Rendered { sfx = sfx, variant = variant, loop = JuiceAudio.IsLoop(sfx) };
        r.stereo = sfx switch {
            Sfx.Shoot => Shoot(variant),
            Sfx.EnemyShoot => EnemyShoot(variant),
            Sfx.Hit => Hit(variant),
            Sfx.EnemyDie => EnemyDie(variant),
            Sfx.ShipHit => ShipHit(variant),
            Sfx.ShipExplode => ShipExplode(),
            Sfx.Latch => Latch(),
            Sfx.ConsoleIn => Switch(true),
            Sfx.ConsoleOut => Switch(false),
            Sfx.Win => Win(),
            Sfx.Lose => Lose(),
            Sfx.Spawn => Spawn(),
            Sfx.ShieldBlock => ShieldBlock(),
            Sfx.ShieldBump => ShieldBump(),
            Sfx.ShieldScrape => ShieldScrape(),
            Sfx.ShieldHum => ShieldHum(),
            Sfx.Thruster => Thruster(),
            Sfx.Alarm => Alarm(),
            Sfx.Aggro => Aggro(),
            Sfx.Jump => Jump(),
            Sfx.Land => Land(),
            Sfx.Charge => Charge(),
            Sfx.Boost => Boost(),
            Sfx.BoostReady => BoostReady(),
            Sfx.ShieldPulse => ShieldPulse(),
            Sfx.ShieldReflect => ShieldReflect(),
            Sfx.Ambience => Ambience(),
            Sfx.BeaconCharge => BeaconCharge(),
            Sfx.BeaconLit => BeaconLit(),
            Sfx.ExitOpen => ExitOpen(),
            _ => new float[2]
        };
        return r;
    }

    // ------------------------------------------------------------------------------------------------
    // Recipes. Track methods: Sine, Fm, Modes, Saw, Noise, Bubble, Bubbles, LowPass.
    // Then Finish(track, wet, rt60, dampHz, preDelayMs, underwaterLowPassHz).
    // ------------------------------------------------------------------------------------------------

    static readonly float[] VariantPitch = { 1f, 1.09f, 0.92f };

    static uint Seed(uint seed, int variant) => seed + (uint)variant * 100u;

    // Pressurized plasma / bubble-pulse: tight filtered transient, watery pop, sub thump, soft plasma tone.
    // Kept to 0.55 s: 20 of these can start every second
    static float[] Shoot(int v) {
        float p = VariantPitch[v];
        var t = new Track(0.17f, Seed(11, v));
        t.Noise(0f, 0.02f, NoiseColor.White, Filter.BandPass, C(3200f * p), 1.4f, Env(0.0003f, 0.004f), 0.7f);
        t.Sine(0f, 0.12f, f => 620f * p * (1f + (v == 1 ? 4f : 6f) * f), Env(0.001f, 0.025f), 0.8f);
        t.Noise(0f, 0.12f, NoiseColor.Pink, Filter.LowPass, Glide(2600f * p, 600f, 0.04f), 0.9f, Env(0.002f, 0.04f), v == 2 ? 0.5f : 0.35f);
        t.Sine(0f, 0.12f, Glide(125f * p, 55f, 0.015f), Env(0.001f, 0.035f), 0.9f);
        t.Fm(0f, 0.08f, Glide(1800f * p, 900f, 0.03f), 1.5f, Glide(2f, 0f, 0.015f), Env(0.001f, 0.03f), v == 1 ? 0.26f : 0.18f);
        return Finish(t, wet: 0.3f, rt60: 0.38f, damp: 2500f, preDelayMs: 8f, lowPass: 6500f);
    }

    // A darker, gloopy organic shot
    static float[] EnemyShoot(int v) {
        float p = VariantPitch[v];
        var t = new Track(0.22f, Seed(12, v));
        t.Sine(0f, 0.15f, f => 380f * p * (1f + (v == 2 ? 2.5f : 4f) * f), Env(0.001f, 0.035f), 0.8f);
        t.Saw(0f, 0.15f, Glide(140f * p, 90f, 0.05f), Glide(900f, 300f, 0.06f), 2.5f, Env(0.002f, 0.06f), 0.35f);
        t.Noise(0f, 0.1f, NoiseColor.Pink, Filter.BandPass, C(900f), 1.5f, Env(0.001f, 0.03f), 0.3f);
        t.Sine(0f, 0.15f, Glide(95f, 45f, 0.02f), Env(0.001f, 0.05f), 0.7f);
        return Finish(t, wet: 0.4f, rt60: 0.8f, damp: 1800f, preDelayMs: 10f, lowPass: 4000f);
    }

    // Muffled deep-sea impact with a small cavitation burst
    static float[] Hit(int v) {
        float p = VariantPitch[v];
        var t = new Track(0.25f, Seed(13, v));
        t.Noise(0f, 0.15f, NoiseColor.Brown, Filter.LowPass, Glide(1800f, 400f, 0.03f), 0.8f, Env(0.0005f, 0.03f), 0.9f);
        t.Noise(0f, 0.02f, NoiseColor.White, Filter.BandPass, C(1500f * p), 1f, Env(0.0003f, 0.004f), 0.5f);
        t.Sine(0f, 0.2f, Glide(110f * p, 50f * p, 0.012f), Env(0.001f, 0.06f), 0.9f);
        t.Bubbles(0.005f, 0.08f, 4 + v * 2, 400f * p, 1100f * p, 0.35f);
        return Finish(t, wet: 0.5f, rt60: 0.9f, damp: 1800f, preDelayMs: 12f, lowPass: 3000f);
    }

    // Deep impact + cavitation bubble-burst + warm sub boom, with a faint bioluminescent ping
    static float[] EnemyDie(int v) {
        float p = VariantPitch[v];
        var t = new Track(0.7f, Seed(14, v));
        t.Noise(0f, 0.6f, NoiseColor.Brown, Filter.LowPass, Glide(2500f, 150f, 0.12f), 0.9f, Env(0.0005f, 0.12f), 1f);
        t.Sine(0f, 0.65f, Glide(100f * p, 38f * p, 0.05f), Env(0.002f, v == 1 ? 0.25f : 0.35f), 1f);
        t.Bubbles(0.01f, v == 2 ? 0.6f : 0.45f, v == 1 ? 40 : 28, 250f * p, 1400f * p, 0.45f, decayScale: 1.4f);
        t.Noise(0f, 0.3f, NoiseColor.Pink, Filter.BandPass, Glide(1400f * p, 500f, 0.1f), 2f, Env(0.003f, 0.08f), 0.3f);
        t.Fm(0.02f, 0.6f, C(v == 0 ? 1046.5f : v == 1 ? 1174.66f : 880f), 2.01f, Glide(1.5f, 0f, 0.1f), Env(0.005f, 0.3f), 0.12f);
        return Finish(t, wet: 0.8f, rt60: 1.7f, damp: 1500f, preDelayMs: 15f, lowPass: 2800f);
    }

    static readonly float[] HullRatios = { 1f, 1.47f, 2.09f, 2.56f, 3.39f, 4.19f, 5.43f };
    static readonly float[] HullTaus = { 0.9f, 0.7f, 0.55f, 0.45f, 0.35f, 0.25f, 0.18f };
    static readonly float[] HullGains = { 1f, 0.7f, 0.55f, 0.5f, 0.35f, 0.25f, 0.18f };

    // The hull takes it: a pressurized sub-bass slam that shoves the whole cabin, then a short groan of bending metal on top.
    // Most of the energy sits below 120 Hz, so our own damage is always heavier than theirs; the clang keeps it audible on small speakers
    static float[] ShipHit(int v) {
        float p = VariantPitch[v];
        var t = new Track(1.1f, Seed(15, v));
        t.Sine(0f, 1.05f, Glide(104f * p, 52f * p, 0.07f), Env(0.002f, 0.3f), 1.5f);
        t.Sine(0f, 0.9f, Glide(64f * p, 36f, 0.12f), Env(0.004f, 0.36f), 0.6f);
        t.Noise(0f, 0.6f, NoiseColor.Brown, Filter.LowPass, Glide(520f, 110f, 0.07f), 0.9f, Env(0.0008f, 0.14f), 1.8f);
        t.Modes(0f, 1.0f, 118f * p, HullRatios, HullTaus, HullGains, f => 1f - 0.07f * (1f - MathF.Exp(-f / 0.35f)), 0.4f);
        t.Noise(0f, 0.12f, NoiseColor.Brown, Filter.LowPass, C(1400f), 0.8f, Env(0.0005f, 0.03f), 1.2f);
        t.Noise(0f, 0.02f, NoiseColor.White, Filter.BandPass, C(2200f * p), 1.2f, Env(0.0003f, 0.005f), 0.45f);
        t.Bubbles(0.03f, 0.35f, 7 + v * 2, 260f, 800f, 0.22f);
        return Finish(t, wet: 0.5f, rt60: 1.5f, damp: 900f, preDelayMs: 15f, lowPass: 3200f, drive: 2.2f);
    }

    // Massive underwater pressure boom with a long groan and a rising bubble cloud
    static float[] ShipExplode() {
        var t = new Track(2.3f, 16);
        t.Sine(0f, 2.3f, Glide(88f, 28f, 0.12f), Env(0.002f, 1.2f), 1f);
        t.Noise(0f, 2.3f, NoiseColor.Brown, Filter.LowPass, Glide(1500f, 60f, 0.35f), 0.9f, Env(0.001f, 0.7f), 1f);
        var slowTaus = Array.ConvertAll(HullTaus, x => x * 2f);
        t.Modes(0.02f, 2.2f, 90f, HullRatios, slowTaus, HullGains, f => 1f - 0.12f * (1f - MathF.Exp(-f / 0.8f)), 0.4f);
        t.Bubbles(0.05f, 1.8f, 70, 150f, 900f, 0.4f, decayScale: 1.6f);
        t.Noise(0.05f, 2.2f, NoiseColor.Pink, Filter.LowPass, C(300f), 0.8f, Env(0.05f, 1.0f), 0.5f);
        return Finish(t, wet: 1f, rt60: 3f, damp: 1000f, preDelayMs: 20f, lowPass: 2000f);
    }

    // A creature clamping onto the hull: short metal clank, thud, organic squelch, bubbles
    static float[] Latch() {
        var t = new Track(0.45f, 17);
        t.Modes(0f, 0.45f, 320f, new[] { 1f, 1.73f, 2.41f, 3.67f }, new[] { 0.25f, 0.18f, 0.12f, 0.08f }, new[] { 1f, 0.7f, 0.5f, 0.3f }, null, 0.45f);
        t.Noise(0f, 0.15f, NoiseColor.Brown, Filter.LowPass, C(800f), 0.8f, Env(0.0005f, 0.025f), 0.8f);
        t.Sine(0f, 0.3f, Glide(120f, 60f, 0.02f), Env(0.001f, 0.08f), 0.7f);
        t.Saw(0.01f, 0.25f, Glide(90f, 60f, 0.1f), C(600f), 4f, Env(0.01f, 0.08f), 0.25f);
        t.Bubbles(0.02f, 0.15f, 6, 350f, 1000f, 0.3f);
        return Finish(t, wet: 0.6f, rt60: 1.1f, damp: 2200f, preDelayMs: 10f, lowPass: 3000f);
    }

    // Tactile submarine switch: press click, metal tick, soft thunk, release click, faint confirm tone
    static float[] Switch(bool engage) {
        var t = new Track(0.22f, engage ? 18u : 19u);
        float k = engage ? 1f : 0.78f;
        t.Noise(0f, 0.015f, NoiseColor.White, Filter.BandPass, C(2500f * k), 2f, Env(0.0002f, 0.002f), 0.8f);
        t.Fm(0f, 0.04f, C(3100f * k), 1.41f, C(1f), Env(0.0002f, 0.006f), 0.3f);
        t.Sine(0f, 0.1f, Glide(140f * k, 110f * k, 0.02f), Env(0.001f, 0.025f), 0.6f);
        t.Noise(0.045f, 0.015f, NoiseColor.White, Filter.BandPass, C(3500f * k), 2f, Env(0.0002f, 0.0015f), 0.35f);
        t.Sine(0.01f, 0.15f, C(engage ? 880f : 660f), Env(0.003f, 0.06f), 0.12f);
        return Finish(t, wet: 0.25f, rt60: 0.35f, damp: 4000f, preDelayMs: 3f, lowPass: 7000f);
    }

    // Lush bioluminescent chord swell with glassy bell sparkles
    static float[] Win() {
        var t = new Track(2.2f, 20);
        float[] chord = { 130.81f, 196f, 293.66f, 329.63f, 493.88f };
        Curve pad = Ar(0.5f, 1.1f, 0.6f);
        Curve open = f => 300f + 2100f * (1f - MathF.Exp(-f / 0.5f)) - 600f * MathF.Max(0f, f - 1.4f);
        foreach (float n in chord) t.Saw(0f, 2.2f, C(n), open, 1.2f, pad, 0.16f, voices: 3, detuneCents: 7f);
        t.Sine(0f, 2.2f, C(65.41f), Ar(0.4f, 1.2f, 0.6f), 0.35f);
        float[] bells = { 659.25f, 783.99f, 987.77f, 1174.66f };
        for (int i = 0; i < bells.Length; i++) t.Fm(0.25f + i * 0.2f, 1.3f, C(bells[i]), 2f, Glide(2.5f, 0.3f, 0.08f), Env(0.002f, 0.8f), 0.18f);
        Curve shimmer = Ar(0.4f, 0.6f, 0.5f);
        t.Sine(0.6f, 1.5f, C(1567.98f), f => shimmer(f) * (0.6f + 0.4f * MathF.Sin(TwoPi * 6f * f)), 0.05f);
        return Finish(t, wet: 1f, rt60: 3.5f, damp: 3500f, preDelayMs: 25f, lowPass: 5000f);
    }

    // Deep submarine descent horn: resonant filtered saws gliding down, groaning hull, slow bubbles
    static float[] Lose() {
        var t = new Track(2.2f, 21);
        Curve glide = f => 98f * MathF.Pow(0.5f, MathF.Min(f / 1.6f, 1f)) * (1f + 0.006f * MathF.Sin(TwoPi * 4.5f * f));
        Curve horn = Ar(0.08f, 1.5f, 0.6f);
        t.Saw(0f, 2.2f, glide, f => 250f + 650f * MathF.Exp(-f / 0.8f), 3f, horn, 0.45f, voices: 2, detuneCents: 9f);
        t.Sine(0f, 2.2f, f => glide(f) * 0.5f, horn, 0.6f);
        t.Modes(0.1f, 2.1f, 70f, HullRatios, Array.ConvertAll(HullTaus, x => x * 2.5f), HullGains, f => 1f - 0.15f * MathF.Min(f / 2f, 1f), 0.3f, attack: 0.2f);
        t.Bubbles(0.1f, 2f, 30, 150f, 500f, 0.25f, decayScale: 1.5f, skew: 1f);
        t.Noise(0f, 2.2f, NoiseColor.Brown, Filter.LowPass, C(200f), 0.8f, Ar(0.3f, 1.2f, 0.7f), 0.4f);
        return Finish(t, wet: 1f, rt60: 3.5f, damp: 900f, preDelayMs: 25f, lowPass: 2200f);
    }

    // Warp-in "bloop": a big rising bubble, glass shimmer, swelling water rush
    static float[] Spawn() {
        var t = new Track(0.45f, 22);
        t.Sine(0f, 0.4f, f => 180f * MathF.Pow(4f, MathF.Min(f / 0.25f, 1f)), Env(0.005f, 0.12f), 0.7f);
        t.Fm(0f, 0.45f, C(1567.98f), 2f, Glide(2f, 0.2f, 0.1f), Env(0.03f, 0.4f), 0.15f);
        t.Noise(0f, 0.15f, NoiseColor.Pink, Filter.BandPass, Glide(600f, 2400f, 0.06f), 1.5f, Ar(0.12f, 0f, 0.03f), 0.2f);
        t.Bubbles(0.05f, 0.2f, 6, 900f, 1600f, 0.2f);
        return Finish(t, wet: 0.7f, rt60: 1.3f, damp: 3000f, preDelayMs: 15f, lowPass: 6000f);
    }

    // Crystalline ping + ripple shimmer + soft thump
    static float[] ShieldBlock() {
        var t = new Track(0.7f, 23);
        t.Fm(0f, 0.7f, C(1318.51f), 2f, Glide(2.5f, 0f, 0.05f), Env(0.001f, 0.5f), 0.5f);
        t.Sine(0f, 0.6f, C(1975.53f), Env(0.001f, 0.35f), 0.25f);
        t.Sine(0f, 0.3f, C(1318.51f * 3.01f), Env(0.001f, 0.15f), 0.08f);
        t.Sine(0.01f, 0.65f, C(2637f), Env(0.02f, 0.6f), 0.07f);
        t.Sine(0.01f, 0.65f, C(2649f), Env(0.02f, 0.6f), 0.07f);
        t.Sine(0f, 0.15f, Glide(180f, 120f, 0.02f), Env(0.001f, 0.04f), 0.35f);
        t.Noise(0f, 0.08f, NoiseColor.Pink, Filter.BandPass, C(3000f), 1f, Env(0.0005f, 0.025f), 0.2f);
        return Finish(t, wet: 0.8f, rt60: 1.6f, damp: 5000f, preDelayMs: 12f, lowPass: 9000f);
    }

    // Deep membrane "wub" with a low glass ping
    static float[] ShieldBump() {
        var t = new Track(0.5f, 24);
        t.Sine(0f, 0.45f, Glide(110f, 55f, 0.06f), Env(0.002f, 0.14f), 1f);
        t.Noise(0f, 0.2f, NoiseColor.Brown, Filter.LowPass, C(500f), 0.8f, Env(0.001f, 0.05f), 0.5f);
        t.Fm(0f, 0.45f, C(659.25f), 2f, Glide(1.5f, 0f, 0.05f), Env(0.002f, 0.3f), 0.15f);
        t.Bubbles(0.01f, 0.15f, 5, 300f, 900f, 0.2f);
        return Finish(t, wet: 0.6f, rt60: 1.1f, damp: 2000f, preDelayMs: 10f, lowPass: 3500f);
    }

    // Pressurized hydro-blast pop + crystalline chord + cavitation burst
    static float[] ShieldScrape() {
        var t = new Track(0.9f, 25);
        t.Sine(0f, 0.3f, f => 160f * MathF.Pow(3.25f, MathF.Min(f / 0.1f, 1f)), Env(0.001f, 0.07f), 0.8f);
        t.Noise(0f, 0.3f, NoiseColor.Pink, Filter.BandPass, Glide(400f, 2600f, 0.06f), 1.6f, Env(0.001f, 0.1f), 0.6f);
        t.Noise(0f, 0.25f, NoiseColor.Brown, Filter.LowPass, C(1200f), 0.8f, Env(0.0005f, 0.06f), 0.5f);
        t.Sine(0f, 0.5f, Glide(90f, 40f, 0.03f), Env(0.001f, 0.2f), 0.9f);
        float[] chord = { 659.25f, 987.77f, 1661.22f, 2637.02f };
        for (int i = 0; i < chord.Length; i++) t.Fm(0.02f + i * 0.02f, 0.85f, C(chord[i]), 2f, Glide(2f, 0.2f, 0.06f), Env(0.002f, 0.7f), 0.2f);
        t.Bubbles(0.01f, 0.5f, 22, 300f, 1500f, 0.35f);
        return Finish(t, wet: 0.9f, rt60: 2f, damp: 3500f, preDelayMs: 15f, lowPass: 7000f);
    }

    // Loop (2 s): warm deep aquatic hum. Every partial completes whole cycles in 2 s, so it loops seamlessly.
    static float[] ShieldHum() {
        var t = new Track(LoopLength + LoopCrossfade, 26);
        float d = t.Seconds;
        t.Sine(0f, d, C(55f), C(1f), 0.5f, edges: false);
        t.Sine(0f, d, C(55.5f), C(1f), 0.3f, edges: false); // 0.5 Hz beating
        t.Sine(0f, d, C(110f), C(1f), 0.35f, edges: false);
        t.Sine(0f, d, C(165f), C(1f), 0.12f, edges: false);
        t.Sine(0f, d, C(880f), f => 0.6f + 0.4f * MathF.Sin(TwoPi * 0.5f * f), 0.03f, edges: false);
        t.Sine(0f, d, C(1320.5f), f => 0.6f - 0.4f * MathF.Sin(TwoPi * 0.5f * f), 0.02f, edges: false);
        t.Noise(0f, d, NoiseColor.Pink, Filter.LowPass, C(400f), 0.7f, C(1f), 0.08f, edges: false);
        return FinishLoop(t, wet: 0.5f, rt60: 1.5f, damp: 2500f, lowPass: 3000f);
    }

    // Loop (2 s): muffled hydro-jet rumble + bubbling water
    static float[] Thruster() {
        var t = new Track(LoopLength + LoopCrossfade, 27);
        float d = t.Seconds;
        t.Noise(0f, d, NoiseColor.Brown, Filter.LowPass, C(350f), 0.9f, C(1f), 0.8f, edges: false);
        t.Noise(0f, d, NoiseColor.Pink, Filter.BandPass, C(120f), 3f, f => 0.7f + 0.3f * MathF.Sin(TwoPi * 0.5f * f), 0.35f, edges: false);
        t.Noise(0f, d, NoiseColor.Pink, Filter.BandPass, C(900f), 0.7f, C(1f), 0.1f, edges: false);
        t.Bubbles(0f, d, 60, 250f, 800f, 0.25f, decayScale: 1.3f, skew: 1f);
        return FinishLoop(t, wet: 0.35f, rt60: 0.8f, damp: 1500f, lowPass: 1500f);
    }

    // Loop (2 s): two resonant horn pulses with a sonar ping, rather than a harsh beep
    static float[] Alarm() {
        var t = new Track(LoopLength + LoopCrossfade, 28);
        for (int i = 0; i < 2; i++) {
            float s = i * 1f, f0 = i == 0 ? 220f : 185f;
            t.Saw(s, 0.6f, C(f0), Glide(1600f, 700f, 0.2f), 4f, Ar(0.03f, 0.35f, 0.15f), 0.4f, voices: 2, detuneCents: 6f);
            t.Sine(s, 0.6f, C(f0 * 0.5f), Ar(0.03f, 0.35f, 0.15f), 0.3f);
            t.Fm(s, 0.6f, C(f0 * 4f), 2f, Glide(1.2f, 0f, 0.05f), Env(0.002f, 0.3f), 0.2f);
        }
        return FinishLoop(t, wet: 0.6f, rt60: 1.2f, damp: 3000f, lowPass: 4000f);
    }

    // Sonar ping with a long echo
    static float[] Aggro() {
        var t = new Track(0.45f, 29);
        t.Sine(0f, 0.45f, C(1250f), Env(0.002f, 0.25f), 0.6f);
        t.Fm(0f, 0.2f, C(1250f), 2f, Glide(1f, 0f, 0.05f), Env(0.002f, 0.05f), 0.2f);
        t.Sine(0f, 0.3f, C(625f), Env(0.002f, 0.15f), 0.15f);
        return Finish(t, wet: 1f, rt60: 1.8f, damp: 4000f, preDelayMs: 30f, lowPass: 6000f);
    }

    // Soft push-off on a metal deck
    static float[] Jump() {
        var t = new Track(0.18f, 30);
        t.Noise(0f, 0.12f, NoiseColor.Brown, Filter.LowPass, C(700f), 0.8f, Env(0.003f, 0.025f), 0.6f);
        t.Noise(0f, 0.15f, NoiseColor.Pink, Filter.BandPass, Glide(1200f, 2000f, 0.05f), 0.8f, Env(0.015f, 0.05f), 0.25f);
        t.Noise(0f, 0.01f, NoiseColor.White, Filter.BandPass, C(3000f), 2f, Env(0.0002f, 0.002f), 0.15f);
        return Finish(t, wet: 0.2f, rt60: 0.3f, damp: 4000f, preDelayMs: 3f, lowPass: 5000f);
    }

    // Muffled interior footstep thud
    static float[] Land() {
        var t = new Track(0.2f, 31);
        t.Sine(0f, 0.15f, Glide(85f, 50f, 0.02f), Env(0.001f, 0.04f), 0.9f);
        t.Noise(0f, 0.12f, NoiseColor.Brown, Filter.LowPass, C(600f), 0.8f, Env(0.0005f, 0.03f), 0.7f);
        t.Modes(0f, 0.15f, 900f, new[] { 1f, 1.6f, 2.3f }, new[] { 0.03f, 0.02f, 0.015f }, new[] { 1f, 0.6f, 0.4f }, null, 0.12f);
        return Finish(t, wet: 0.25f, rt60: 0.35f, damp: 3500f, preDelayMs: 3f, lowPass: 4000f);
    }

    // Pressurized charge-up (0.35 s): rising tone, resonant filter sweep, accelerating bubbles
    static float[] Charge() {
        var t = new Track(0.4f, 32);
        Curve rise = Ar(0.3f, 0f, 0.05f);
        t.Sine(0f, 0.38f, f => 200f * MathF.Pow(4f, MathF.Min(f / 0.35f, 1f)), rise, 0.5f);
        t.Saw(0f, 0.38f, f => 100f * MathF.Pow(4f, MathF.Min(f / 0.35f, 1f)), f => 400f * MathF.Pow(5f, MathF.Min(f / 0.35f, 1f)), 5f, rise, 0.3f);
        t.Noise(0f, 0.38f, NoiseColor.Pink, Filter.BandPass, f => 500f * MathF.Pow(6f, MathF.Min(f / 0.35f, 1f)), 2f, rise, 0.25f);
        t.Bubbles(0f, 0.35f, 12, 500f, 1500f, 0.2f, skew: 0.5f);
        return Finish(t, wet: 0.45f, rt60: 0.9f, damp: 3000f, preDelayMs: 8f, lowPass: 5000f);
    }

    // Hydro-jet surge: a sub-bass shove, a rush of water that opens up and closes again, and a trail of cavitation bubbles
    static float[] Boost() {
        var t = new Track(1f, 33);
        Curve rush = f => 260f + 1900f * Smooth(MathF.Min(f / 0.09f, 1f)) * MathF.Exp(-MathF.Max(0f, f - 0.09f) / 0.22f);
        Curve body = f => Smooth(MathF.Min(f / 0.05f, 1f)) * MathF.Exp(-MathF.Max(0f, f - 0.05f) / 0.3f);
        t.Noise(0f, 1f, NoiseColor.Brown, Filter.LowPass, rush, 1.1f, body, 1f);
        t.Noise(0f, 0.9f, NoiseColor.Pink, Filter.BandPass, f => rush(f) * 0.8f, 1.6f, body, 0.5f);
        t.Sine(0f, 0.7f, Glide(120f, 40f, 0.09f), Env(0.004f, 0.22f), 1f);
        t.Saw(0f, 0.5f, Glide(95f, 48f, 0.12f), Glide(700f, 160f, 0.15f), 2f, Env(0.01f, 0.14f), 0.22f, voices: 2, detuneCents: 9f);
        t.Bubbles(0.04f, 0.75f, 34, 180f, 900f, 0.32f, decayScale: 1.2f);
        return Finish(t, wet: 0.6f, rt60: 1.5f, damp: 1700f, preDelayMs: 12f, lowPass: 2600f);
    }

    // Recharged: one round bubble and two soft glass notes (a rising fifth)
    static float[] BoostReady() {
        var t = new Track(0.7f, 34);
        t.Sine(0f, 0.2f, f => 300f * (1f + 2.2f * f), Env(0.006f, 0.05f), 0.45f);
        t.Fm(0.04f, 0.6f, C(587.33f), 2f, Glide(0.8f, 0f, 0.1f), Env(0.012f, 0.3f), 0.3f);
        t.Fm(0.13f, 0.55f, C(880f), 2f, Glide(0.7f, 0f, 0.1f), Env(0.012f, 0.32f), 0.26f);
        return Finish(t, wet: 0.9f, rt60: 1.4f, damp: 2600f, preDelayMs: 15f, lowPass: 3200f);
    }

    // Pressurized hydro-blast: a deep punch, a jet of water bursting open, and a low glass shimmer
    static float[] ShieldPulse() {
        var t = new Track(0.9f, 35);
        t.Sine(0f, 0.6f, Glide(150f, 42f, 0.05f), Env(0.002f, 0.2f), 1f);
        t.Noise(0f, 0.5f, NoiseColor.Brown, Filter.LowPass, Glide(2400f, 250f, 0.1f), 1f, Env(0.001f, 0.11f), 0.9f);
        t.Noise(0f, 0.4f, NoiseColor.Pink, Filter.BandPass, Glide(450f, 2400f, 0.07f), 1.5f, Env(0.002f, 0.1f), 0.6f);
        t.Sine(0f, 0.25f, f => 220f * MathF.Pow(2.6f, MathF.Min(f / 0.12f, 1f)), Env(0.002f, 0.07f), 0.45f);
        t.Fm(0.01f, 0.85f, C(523.25f), 2f, Glide(1.8f, 0.1f, 0.08f), Env(0.003f, 0.4f), 0.2f);
        t.Fm(0.02f, 0.8f, C(783.99f), 2f, Glide(1.4f, 0.1f, 0.08f), Env(0.003f, 0.35f), 0.15f);
        t.Bubbles(0.02f, 0.5f, 24, 250f, 1300f, 0.32f);
        return Finish(t, wet: 0.85f, rt60: 1.9f, damp: 2800f, preDelayMs: 14f, lowPass: 4500f);
    }

    // Bright crystalline ricochet: a struck glass rod with a quick watery zip away
    static float[] ShieldReflect() {
        var t = new Track(0.8f, 36);
        t.Fm(0f, 0.8f, C(1567.98f), 2f, Glide(3f, 0.1f, 0.05f), Env(0.001f, 0.4f), 0.5f);
        t.Sine(0f, 0.7f, C(2349.32f), Env(0.001f, 0.3f), 0.22f);
        t.Sine(0.02f, 0.7f, C(3135.96f), Env(0.004f, 0.35f), 0.1f);
        t.Sine(0.02f, 0.7f, C(3149f), Env(0.004f, 0.35f), 0.1f);
        t.Sine(0f, 0.22f, f => 500f * MathF.Pow(4f, MathF.Min(f / 0.12f, 1f)), Env(0.002f, 0.06f), 0.35f);
        t.Sine(0f, 0.15f, Glide(170f, 90f, 0.02f), Env(0.001f, 0.05f), 0.4f);
        t.Bubbles(0.01f, 0.2f, 6, 700f, 1600f, 0.18f);
        return Finish(t, wet: 0.8f, rt60: 1.7f, damp: 5500f, preDelayMs: 12f, lowPass: 8500f);
    }

    // Loop (12 s): the open deep. Slow currents of dark noise, a warm low pad that breathes, a few far-off bubbles; all < 500 Hz.
    // Every swell has a whole number of cycles per loop, and the pad and bubbles rest during the crossfade, so there is no seam.
    static float[] Ambience() {
        const float len = 12f, xf = 1.5f;
        var t = new Track(len + xf, 37);
        float Swell(float f, int cycles, float phase) => 0.5f + 0.5f * MathF.Sin(TwoPi * (cycles * f / len + phase));
        t.Noise(0f, len + xf, NoiseColor.Brown, Filter.LowPass, f => 130f + 110f * Swell(f, 2, 0f), 0.8f, f => 0.65f + 0.35f * Swell(f, 1, 0.2f), 1f, edges: false);
        t.Noise(0f, len + xf, NoiseColor.Pink, Filter.BandPass, f => 210f + 90f * Swell(f, 1, 0.6f), 0.8f, f => 0.35f + 0.65f * Swell(f, 3, 0.4f), 0.55f, edges: false);
        (float freq, float start, float dur, float gain)[] pad = {
            (55f, 1.6f, 10.2f, 0.1f), (82.5f, 2f, 7f, 0.07f), (110f, 3.5f, 8f, 0.06f), (165f, 5f, 6f, 0.03f), (220f, 1.8f, 5f, 0.018f),
        };
        foreach (var p in pad) {
            Curve breath = Ar(p.dur * 0.45f, 0f, p.dur * 0.55f);
            t.Sine(p.start, p.dur, C(p.freq), breath, p.gain);
            t.Sine(p.start, p.dur, C(p.freq * 1.004f), breath, p.gain * 0.7f); // slow beating
        }
        t.Bubbles(2.5f, 1.2f, 4, 160f, 340f, 0.05f, decayScale: 1.2f, skew: 1f);
        t.Bubbles(7.8f, 1.8f, 5, 140f, 300f, 0.045f, decayScale: 1.2f, skew: 1f);
        t.LowPass(450f);
        return FinishLoop(t, wet: 0.7f, rt60: 3f, damp: 500f, lowPass: 450f, crossfade: xf, equalPower: true, drive: 0.7f);
    }

    // Loop (2 s): an old transformer waking up underwater. A warm hum that throbs 3 times a second under a glassy shimmer; JuiceCoordinator
    // raises the pitch with the charge. Whole cycles per loop, so there is no seam
    static float[] BeaconCharge() {
        var t = new Track(LoopLength + LoopCrossfade, 38);
        float d = t.Seconds;
        Curve throb = f => 0.55f + 0.45f * MathF.Sin(TwoPi * 3f * f);
        t.Sine(0f, d, C(98f), throb, 0.6f, edges: false);
        t.Sine(0f, d, C(147f), throb, 0.4f, edges: false);
        t.Sine(0f, d, C(294f), f => 0.5f + 0.5f * MathF.Sin(TwoPi * 1.5f * f), 0.2f, edges: false);
        t.Sine(0f, d, C(588f), f => 0.5f - 0.5f * MathF.Sin(TwoPi * 1.5f * f), 0.08f, edges: false);
        t.Sine(0f, d, C(882.5f), throb, 0.035f, edges: false);
        t.Noise(0f, d, NoiseColor.Pink, Filter.BandPass, C(700f), 1.5f, throb, 0.12f, edges: false);
        return FinishLoop(t, wet: 0.5f, rt60: 1.3f, damp: 2500f, lowPass: 3200f);
    }

    // The lamp catches: a deep breath of water, then four glass bells climbing (D A D F#) over a warm bloom
    static float[] BeaconLit() {
        var t = new Track(1.6f, 39);
        t.Sine(0f, 0.8f, Glide(150f, 73.42f, 0.08f), Env(0.003f, 0.3f), 0.8f);
        t.Noise(0f, 0.5f, NoiseColor.Pink, Filter.BandPass, Glide(500f, 2600f, 0.1f), 1.4f, Env(0.02f, 0.12f), 0.35f);
        float[] bells = { 587.33f, 880f, 1174.66f, 1479.98f };
        for (int i = 0; i < bells.Length; i++) t.Fm(0.02f + i * 0.085f, 1.2f, C(bells[i]), 2f, Glide(1.8f, 0.15f, 0.08f), Env(0.002f, 0.55f), 0.3f - 0.03f * i);
        Curve bloom = Ar(0.15f, 0.4f, 0.9f);
        t.Saw(0f, 1.5f, C(146.83f), Glide(900f, 350f, 0.6f), 1.1f, bloom, 0.16f, voices: 3, detuneCents: 7f);
        t.Saw(0f, 1.5f, C(220f), Glide(900f, 350f, 0.6f), 1.1f, bloom, 0.12f, voices: 3, detuneCents: 7f);
        t.Bubbles(0.03f, 0.6f, 16, 400f, 1500f, 0.2f);
        return Finish(t, wet: 0.95f, rt60: 2.4f, damp: 3800f, preDelayMs: 18f, lowPass: 6500f);
    }

    // The way out: heavy bolts let go, then a wide fifth swells open with two high bells
    static float[] ExitOpen() {
        var t = new Track(2f, 40);
        t.Modes(0f, 0.9f, 82f, HullRatios, HullTaus, HullGains, null, 0.35f);
        t.Sine(0f, 0.6f, Glide(95f, 48f, 0.05f), Env(0.002f, 0.22f), 1f);
        t.Noise(0f, 0.2f, NoiseColor.Brown, Filter.LowPass, C(900f), 0.8f, Env(0.001f, 0.05f), 0.6f);
        Curve swell = Ar(0.35f, 0.7f, 0.9f);
        foreach (float n in new[] { 146.83f, 220f, 293.66f, 440f }) t.Saw(0.1f, 1.9f, C(n), f => 350f + 1900f * Smooth(MathF.Min(1f, f / 0.6f)), 1.1f, swell, 0.15f, voices: 3, detuneCents: 8f);
        t.Fm(0.3f, 1.5f, C(1174.66f), 2f, Glide(2f, 0.2f, 0.08f), Env(0.003f, 0.7f), 0.2f);
        t.Fm(0.46f, 1.4f, C(1760f), 2f, Glide(1.6f, 0.2f, 0.08f), Env(0.003f, 0.7f), 0.14f);
        t.Bubbles(0.05f, 1f, 22, 250f, 1100f, 0.22f, decayScale: 1.3f);
        return Finish(t, wet: 1f, rt60: 3.2f, damp: 3200f, preDelayMs: 22f, lowPass: 5200f);
    }

    // ------------------------------------------------------------------------------------------------
    // Music (JuiceMusic): two 24 s loops, 32 beats at 80 bpm over the same 4 chords, so the combat layer always fits the calm one.
    // Everything is dark and low-passed, so half the sample rate is enough (RenderMusic returns Rate / 2).
    // ------------------------------------------------------------------------------------------------

    const float MusicLength = 24f, ChordLength = 6f, Beat = 0.75f;

    // Am9, Fmaj7, Dm9, Em7: root, then the pad voicing
    static readonly float[][] Chords = {
        new[] { 55f, 110f, 164.81f, 246.94f, 261.63f }, new[] { 43.65f, 87.31f, 174.61f, 220f, 329.63f },
        new[] { 36.71f, 110f, 146.83f, 174.61f, 329.63f }, new[] { 41.2f, 98f, 164.81f, 246.94f, 293.66f },
    };

    public static float[] RenderMusic(bool combat) => combat ? CombatMusic() : CalmMusic();

    // A drowned cathedral: slow warm chords that melt into each other, a breathing sub, far glass bells and one distant call
    static float[] CalmMusic() {
        var t = new Track(MusicLength + 6f, 50);
        for (int c = 0; c < Chords.Length; c++) {
            float at = c * ChordLength;
            Curve swell = Ar(3f, 2.5f, 4.5f);
            for (int n = 1; n < Chords[c].Length; n++) {
                float open = 420f + 90f * n;
                t.Saw(at, 10f, C(Chords[c][n]), f => open + 420f * Smooth(MathF.Min(1f, f / 5f)) * (f < 5f ? 1f : MathF.Exp((5f - f) / 2.5f)), 0.9f, swell, n == 1 ? 0.12f : 0.17f, voices: 3, detuneCents: 8f);
            }
            t.Sine(at, 8f, C(Chords[c][0] < 50f ? Chords[c][0] * 2f : Chords[c][0]), Ar(2f, 3f, 3f), 0.1f);
        }
        (float beat, float freq, float gain)[] bells = {
            (2f, 659.25f, 1f), (3.5f, 493.88f, 0.7f), (6.5f, 523.25f, 0.6f), (10f, 440f, 0.9f), (11.5f, 659.25f, 0.6f), (17f, 587.33f, 1f),
            (18.5f, 440f, 0.7f), (21f, 523.25f, 0.5f), (25.5f, 493.88f, 0.9f), (28f, 392f, 0.7f), (29.5f, 329.63f, 0.6f),
        };
        foreach (var b in bells) t.Fm(b.beat * Beat, 3.2f, C(b.freq), 2f, Glide(0.9f, 0.05f, 0.25f), Env(0.02f, 0.9f), 0.075f * b.gain);
        t.Sine(13.2f, 4.5f, f => 196f * MathF.Pow(0.75f, Smooth(MathF.Min(1f, f / 3.2f))) * (1f + 0.008f * MathF.Sin(TwoPi * 4.2f * f)), Ar(1.4f, 0.8f, 2.2f), 0.07f);
        t.Bubbles(7f, 2.5f, 5, 180f, 420f, 0.05f, decayScale: 1.3f, skew: 1f);
        t.Bubbles(19.5f, 2f, 4, 160f, 380f, 0.05f, decayScale: 1.3f, skew: 1f);
        return FinishMusic(t, wet: 1.1f, rt60: 4f, damp: 1400f, lowPass: 1500f, drive: 0.8f);
    }

    // A pressurized heartbeat: deep thumps, a rolling muffled bass, water ticks and a low trembling chord that keeps it tense
    static float[] CombatMusic() {
        var t = new Track(MusicLength + 2f, 51);
        int[] roll = { 0, 0, 2, 0, 1, 0, 2, 1 }; // per half beat: root, fifth, octave
        for (int bar = 0; bar < 8; bar++) {
            float at = bar * 4 * Beat;
            float[] chord = Chords[bar / 2];
            float root = chord[0] < 50f ? chord[0] * 2f : chord[0]; // 55 to 87 Hz
            foreach (float b in bar % 2 == 0 ? new[] { 0f, 1.5f, 2.5f } : new[] { 0f, 1.5f, 2.5f, 3.25f, 3.5f }) {
                float accent = b == 0f ? 1f : b > 3f ? 0.6f : 0.8f;
                t.Sine(at + b * Beat, 0.5f, Glide(105f, 43f, 0.035f), Env(0.003f, 0.13f), 0.8f * accent);
                t.Noise(at + b * Beat, 0.12f, NoiseColor.Brown, Filter.LowPass, Glide(700f, 160f, 0.03f), 0.9f, Env(0.001f, 0.035f), 0.5f * accent);
            }
            for (int e = 0; e < 8; e++) {
                float f0 = root * (roll[e] == 0 ? 1f : roll[e] == 1 ? 1.5f : 2f), hit = e % 4 == 0 ? 1f : 0.7f;
                float bright = 620f + 110f * (bar % 4);
                t.Saw(at + e * 0.5f * Beat, 0.34f, C(f0), Glide(bright * (0.7f + 0.6f * hit), 190f, 0.1f), 1.8f, Env(0.008f, 0.13f), 0.42f * hit, voices: 2, detuneCents: 7f);
            }
            for (int s = 0; s < 16; s++) {
                if (s % 4 == 0) continue;
                t.Noise(at + s * 0.25f * Beat, 0.06f, NoiseColor.Pink, Filter.BandPass, C(s % 4 == 2 ? 950f : 1300f), 2.2f, Env(0.004f, 0.014f), s % 4 == 2 ? 0.5f : 0.24f);
            }
            t.Bubbles(at + 2.5f * Beat, 0.5f, 3, 320f, 760f, 0.1f, skew: 1f);
            if (bar % 2 == 1) t.Modes(at + 3f * Beat, 1.6f, 92f, HullRatios, HullTaus, HullGains, f => 1f - 0.05f * MathF.Min(1f, f), 0.06f, attack: 0.01f);
        }
        for (int c = 0; c < Chords.Length; c++) {
            Curve swell = Ar(1.2f, 3.8f, 1.8f);
            Curve tremble = f => swell(f) * (0.62f + 0.38f * MathF.Cos(TwoPi * f / (0.5f * Beat)));
            for (int n = 2; n < 5; n++) t.Saw(c * ChordLength, 6.8f, C(Chords[c][n]), f => 420f + 260f * Smooth(MathF.Min(1f, f / 5f)), 1.1f, tremble, 0.15f, voices: 2, detuneCents: 10f);
        }
        return FinishMusic(t, wet: 0.55f, rt60: 1.8f, damp: 1300f, lowPass: 1900f, drive: 1.1f);
    }

    // Seamless by construction: whatever rings on past the end is added to the start, and the reverb is taken from the second pass
    static float[] FinishMusic(Track t, float wet, float rt60, float damp, float lowPass, float drive) {
        t.LowPass(lowPass);
        DcBlock(t.b);
        int len = (int)(MusicLength * Rate);
        var twice = new float[len * 2];
        for (int i = 0; i < t.b.Length; i++) {
            twice[i % len] += t.b[i];
            twice[len + i % len] += t.b[i];
        }
        var l = new float[twice.Length];
        var r = new float[twice.Length];
        Reverb(twice, l, r, wet, rt60, damp, 25f);
        var hl = new float[len / 2];
        var hr = new float[len / 2];
        for (int i = 0; i < hl.Length; i++) {
            hl[i] = 0.5f * (l[len + 2 * i] + l[len + 2 * i + 1]);
            hr[i] = 0.5f * (r[len + 2 * i] + r[len + 2 * i + 1]);
        }
        return Master(hl, hr, drive);
    }

    // ------------------------------------------------------------------------------------------------
    // Envelope / curve helpers (t = seconds since the layer started)
    // ------------------------------------------------------------------------------------------------

    static Curve C(float v) => _ => v;

    // Smooth attack, then exponential decay with time constant tau
    static Curve Env(float attack, float tau) => t => {
        float a = attack > 0f && t < attack ? Smooth(t / attack) : 1f;
        return a * MathF.Exp(-MathF.Max(0f, t - attack) / tau);
    };

    // Attack / hold / release, all smooth
    static Curve Ar(float attack, float hold, float release) => t => {
        if (t < attack) return Smooth(t / attack);
        if (t < attack + hold) return 1f;
        return 1f - Smooth(MathF.Min(1f, (t - attack - hold) / MathF.Max(1e-4f, release)));
    };

    // Exponential glide from -> to with time constant tau (pitch drops, filter closes)
    static Curve Glide(float from, float to, float tau) => t => to + (from - to) * MathF.Exp(-t / tau);

    static float Smooth(float x) => x * x * (3f - 2f * x);

    // ------------------------------------------------------------------------------------------------
    // Track: one mono dry buffer and its layers
    // ------------------------------------------------------------------------------------------------

    enum NoiseColor { White, Pink, Brown }
    enum Filter { LowPass, BandPass, HighPass }

    sealed class Track {
        public readonly float[] b;
        uint rng;

        public Track(float seconds, uint seed) {
            b = new float[Math.Max(1, (int)(seconds * Rate))];
            rng = seed * 2654435761u | 1u;
        }

        public float Seconds => b.Length / (float)Rate;

        public float Rand() {
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            return (rng & 0xFFFFFF) / 16777216f;
        }

        float Range(float a, float c) => a + (c - a) * Rand();

        bool Span(float start, float dur, out int s0, out int n) {
            s0 = (int)(start * Rate);
            n = Math.Min((int)(dur * Rate), b.Length - s0);
            return n > 0;
        }

        // Every layer starts and ends at exactly zero: 0.5 ms in, 5 ms out
        static float Edges(int i, int n) {
            const float fadeIn = 0.0005f * Rate, fadeOut = 0.005f * Rate;
            return MathF.Min(1f, MathF.Min((i + 1) / fadeIn, (n - i) / fadeOut));
        }

        public void Sine(float start, float dur, Curve freq, Curve amp, float gain, bool edges = true) {
            if (!Span(start, dur, out int s0, out int n)) return;
            double ph = 0;
            for (int i = 0; i < n; i++) {
                float t = i / (float)Rate;
                ph += freq(t) / Rate;
                float y = MathF.Sin(TwoPi * (float)(ph - Math.Floor(ph))) * amp(t) * gain;
                b[s0 + i] += edges ? y * Edges(i, n) : y;
            }
        }

        // Two-operator FM: glassy bells with an integer ratio, metallic with a non-integer one
        public void Fm(float start, float dur, Curve freq, float ratio, Curve index, Curve amp, float gain) {
            if (!Span(start, dur, out int s0, out int n)) return;
            double pc = 0, pm = 0;
            for (int i = 0; i < n; i++) {
                float t = i / (float)Rate;
                float f = freq(t);
                pc += f / Rate;
                pm += f * ratio / Rate;
                float mod = index(t) * MathF.Sin(TwoPi * (float)(pm - Math.Floor(pm)));
                b[s0 + i] += MathF.Sin(TwoPi * (float)(pc - Math.Floor(pc)) + mod) * amp(t) * gain * Edges(i, n);
            }
        }

        // Sum of decaying inharmonic partials (struck metal). bend(t) multiplies every frequency (groan).
        public void Modes(float start, float dur, float f0, float[] ratios, float[] taus, float[] gains, Curve bend, float gain, float attack = 0.001f) {
            if (!Span(start, dur, out int s0, out int n)) return;
            var ph = new double[ratios.Length];
            for (int m = 0; m < ph.Length; m++) ph[m] = Rand();
            for (int i = 0; i < n; i++) {
                float t = i / (float)Rate;
                float bf = bend != null ? bend(t) : 1f;
                float y = 0f;
                for (int m = 0; m < ratios.Length; m++) {
                    ph[m] += f0 * ratios[m] * bf / Rate;
                    y += MathF.Sin(TwoPi * (float)(ph[m] - Math.Floor(ph[m]))) * gains[m] * MathF.Exp(-t / taus[m]);
                }
                float a = t < attack ? Smooth(t / attack) : 1f;
                b[s0 + i] += y * a * gain * Edges(i, n);
            }
        }

        // Warm oscillator: detuned band-limited saws through a resonant low-pass
        public void Saw(float start, float dur, Curve freq, Curve cutoff, float q, Curve amp, float gain, int voices = 1, float detuneCents = 0f) {
            if (!Span(start, dur, out int s0, out int n)) return;
            var ph = new double[voices];
            var det = new float[voices];
            for (int v = 0; v < voices; v++) {
                ph[v] = Rand();
                det[v] = voices == 1 ? 1f : MathF.Pow(2f, (v / (float)(voices - 1) * 2f - 1f) * detuneCents / 1200f);
            }
            var svf = new Svf();
            for (int i = 0; i < n; i++) {
                float t = i / (float)Rate;
                float f = freq(t), y = 0f;
                for (int v = 0; v < voices; v++) {
                    float dt = f * det[v] / Rate;
                    ph[v] += dt;
                    float p = (float)(ph[v] - Math.Floor(ph[v]));
                    y += 2f * p - 1f - PolyBlep(p, dt);
                }
                y = svf.Process(y / voices, cutoff(t), q, Filter.LowPass);
                b[s0 + i] += y * amp(t) * gain * Edges(i, n);
            }
        }

        public void Noise(float start, float dur, NoiseColor color, Filter mode, Curve cutoff, float q, Curve amp, float gain, bool edges = true) {
            if (!Span(start, dur, out int s0, out int n)) return;
            var svf = new Svf();
            float p0 = 0, p1 = 0, p2 = 0, brown = 0;
            for (int i = 0; i < n; i++) {
                float t = i / (float)Rate;
                float w = Rand() * 2f - 1f, x;
                switch (color) {
                    case NoiseColor.Pink:
                        p0 = 0.99765f * p0 + w * 0.0990460f;
                        p1 = 0.96300f * p1 + w * 0.2965164f;
                        p2 = 0.57000f * p2 + w * 1.0526913f;
                        x = (p0 + p1 + p2 + w * 0.1848f) * 0.25f;
                        break;
                    case NoiseColor.Brown:
                        brown = (brown + 0.02f * w) / 1.02f;
                        x = brown * 3.5f;
                        break;
                    default: x = w; break;
                }
                float y = svf.Process(x, cutoff(t), q, mode) * amp(t) * gain;
                b[s0 + i] += edges ? y * Edges(i, n) : y;
            }
        }

        // One physically-modelled bubble (van den Doel): a sine whose pitch rises as it decays
        public void Bubble(float start, float f0, float gain, float decayScale = 1f, float rise = 0.15f) {
            float d = (0.13f * f0 + 0.0072f * MathF.Pow(f0, 1.5f)) / decayScale;
            float dur = 5f / d;
            if (!Span(start, dur, out int s0, out int n)) return;
            double ph = 0;
            for (int i = 0; i < n; i++) {
                float t = i / (float)Rate;
                ph += f0 * (1f + rise * d * t) / Rate;
                float a = MathF.Min(1f, t / 0.0004f) * MathF.Exp(-d * t);
                b[s0 + i] += MathF.Sin(TwoPi * (float)(ph - Math.Floor(ph))) * a * gain * Edges(i, n);
            }
        }

        // A cloud of random bubbles. skew > 1 front-loads them (bursts), < 1 back-loads (charging).
        public void Bubbles(float start, float dur, int count, float fMin, float fMax, float gain, float decayScale = 1f, float skew = 2f) {
            for (int k = 0; k < count; k++) {
                float when = start + dur * MathF.Pow(Rand(), skew);
                float f = MathF.Exp(Range(MathF.Log(fMin), MathF.Log(fMax)));
                float g = gain * Range(0.4f, 1f) * MathF.Pow(fMin / f, 0.3f); // big bubbles are louder
                Bubble(when, f, g, decayScale * Range(0.8f, 1.3f), Range(0.08f, 0.25f));
            }
        }

        public void LowPass(float cutoff, float q = 0.8f) {
            var svf = new Svf();
            for (int i = 0; i < b.Length; i++) b[i] = svf.Process(b[i], cutoff, q, Filter.LowPass);
        }
    }

    // Topology-preserving-transform state-variable filter (stable for any cutoff / resonance)
    struct Svf {
        float ic1, ic2;

        public float Process(float x, float cutoff, float q, Filter mode) {
            float g = MathF.Tan(MathF.PI * Math.Clamp(cutoff, 20f, Rate * 0.45f) / Rate);
            float k = 1f / MathF.Max(0.3f, q);
            float a1 = 1f / (1f + g * (g + k)), a2 = g * a1, a3 = g * a2;
            float v3 = x - ic2;
            float v1 = a1 * ic1 + a2 * v3;
            float v2 = ic2 + a2 * ic1 + a3 * v3;
            ic1 = 2f * v1 - ic1;
            ic2 = 2f * v2 - ic2;
            return mode switch {
                Filter.LowPass => v2,
                Filter.BandPass => v1 * k, // unity gain at the center
                _ => x - k * v1 - v2
            };
        }
    }

    static float PolyBlep(float t, float dt) {
        if (dt <= 0f) return 0f;
        if (t < dt) { t /= dt; return t + t - t * t - 1f; }
        if (t > 1f - dt) { t = (t - 1f) / dt; return t * t + t + t + 1f; }
        return 0f;
    }

    // ------------------------------------------------------------------------------------------------
    // Mastering: underwater low-pass, DC block, stereo reverb with a baked tail, loudness, edge fades
    // ------------------------------------------------------------------------------------------------

    const float LoopLength = 2f, LoopCrossfade = 0.15f;

    static float[] Finish(Track t, float wet, float rt60, float damp, float preDelayMs, float lowPass, float drive = 1.6f) {
        t.LowPass(lowPass);
        DcBlock(t.b);
        int tail = (int)(MathF.Min(rt60, 3f) * Rate);
        int frames = t.b.Length + tail;
        var l = new float[frames];
        var r = new float[frames];
        Reverb(t.b, l, r, wet, rt60, damp, preDelayMs);
        var stereo = Master(l, r, drive);
        // Fades: 1 ms in, and the last 40 ms of the tail out, so nothing is ever truncated
        int fadeIn = (int)(0.001f * Rate), fadeOut = Math.Min(frames / 2, (int)(0.04f * Rate));
        for (int i = 0; i < frames; i++) {
            float g = MathF.Min(1f, MathF.Min(i / (float)fadeIn, (frames - 1 - i) / (float)fadeOut));
            if (g >= 1f) continue;
            stereo[2 * i] *= g;
            stereo[2 * i + 1] *= g;
        }
        return stereo;
    }

    // Seamless loop with reverb: crossfade the dry tail into its head, tile it, reverb the whole thing,
    // and keep the second period, where the reverb is already in its periodic steady state.
    // equalPower: for noise beds (uncorrelated, so a linear crossfade would dip); linear for steady tones.
    static float[] FinishLoop(Track t, float wet, float rt60, float damp, float lowPass, float crossfade = LoopCrossfade, bool equalPower = false, float drive = 1.6f) {
        t.LowPass(lowPass);
        DcBlock(t.b);
        int xf = (int)(crossfade * Rate), len = t.b.Length - xf;
        var loop = new float[len];
        for (int i = 0; i < len; i++) {
            if (i < xf) {
                float k = i / (float)xf;
                float a = equalPower ? MathF.Sin(k * MathF.PI * 0.5f) : k, b = equalPower ? MathF.Cos(k * MathF.PI * 0.5f) : 1f - k;
                loop[i] = t.b[i] * a + t.b[len + i] * b;
            } else {
                loop[i] = t.b[i];
            }
        }
        var tiled = new float[len * (len > rt60 * 2f * Rate ? 2 : 3)]; // a loop longer than its reverb settles after one pass
        for (int i = 0; i < tiled.Length; i++) tiled[i] = loop[i % len];
        var l = new float[tiled.Length];
        var r = new float[tiled.Length];
        Reverb(tiled, l, r, wet, rt60, damp, 10f);
        var ml = new float[len];
        var mr = new float[len];
        Array.Copy(l, len, ml, 0, len);
        Array.Copy(r, len, mr, 0, len);
        return Master(ml, mr, drive);
    }

    static void DcBlock(float[] b) {
        float x1 = 0f, y1 = 0f;
        for (int i = 0; i < b.Length; i++) {
            float y = b[i] - x1 + 0.9975f * y1;
            x1 = b[i];
            y1 = y;
            b[i] = y;
        }
    }

    // Normalize, then a gentle tanh saturation for density/punch (peak ends at 0.9)
    static float[] Master(float[] l, float[] r, float drive = 1.6f) {
        float peak = 1e-5f;
        for (int i = 0; i < l.Length; i++) peak = MathF.Max(peak, MathF.Max(MathF.Abs(l[i]), MathF.Abs(r[i])));
        float norm = 1f / peak, outScale = 0.9f / MathF.Tanh(drive);
        var s = new float[l.Length * 2];
        for (int i = 0; i < l.Length; i++) {
            s[2 * i] = MathF.Tanh(l[i] * norm * drive) * outScale;
            s[2 * i + 1] = MathF.Tanh(r[i] * norm * drive) * outScale;
        }
        return s;
    }

    // Stereo reverb: pre-delay -> 4 allpass diffusers -> 8-line feedback delay network (Householder matrix,
    // one-pole damping per line, decay set by rt60). Wet output is energy-normalized, so `wet` behaves the same
    // for every size: 1 = the tail carries as much energy as the dry sound.
    static void Reverb(float[] input, float[] outL, float[] outR, float wet, float rt60, float dampHz, float preDelayMs) {
        var fdn = new Fdn(rt60, dampHz);
        var probe = new Fdn(rt60, dampHz);
        double energy = 0;
        int irLen = (int)(MathF.Min(rt60, 4f) * Rate);
        for (int i = 0; i < irLen; i++) {
            probe.Process(i == 0 ? 1f : 0f, out float pl, out float pr);
            energy += 0.5 * (pl * pl + pr * pr);
        }
        float norm = wet / MathF.Sqrt((float)Math.Max(energy, 1e-9));

        int pre = (int)(preDelayMs * 0.001f * Rate);
        for (int i = 0; i < outL.Length; i++) {
            float dry = i < input.Length ? input[i] : 0f;
            int j = i - pre;
            float x = j >= 0 && j < input.Length ? input[j] : 0f;
            fdn.Process(x, out float wl, out float wr);
            outL[i] = dry + wl * norm;
            outR[i] = dry + wr * norm;
        }
    }

    sealed class Fdn {
        static readonly int[] DiffuserLengths = { 225, 341, 441, 556 };
        static readonly int[] LineLengths = { 1557, 1617, 1491, 1422, 1277, 1356, 1188, 1116 };
        const float Size = 1.45f; // a large, cavernous space

        readonly float[][] ap = new float[4][];
        readonly int[] apIdx = new int[4];
        readonly float[][] line = new float[8][];
        readonly int[] idx = new int[8];
        readonly float[] g = new float[8];
        readonly float[] lp = new float[8];
        readonly float damp;

        public Fdn(float rt60, float dampHz) {
            for (int a = 0; a < 4; a++) ap[a] = new float[DiffuserLengths[a]];
            for (int k = 0; k < 8; k++) {
                int len = (int)(LineLengths[k] * Size);
                line[k] = new float[len];
                g[k] = MathF.Pow(10f, -3f * len / (MathF.Max(0.05f, rt60) * Rate));
            }
            damp = 1f - MathF.Exp(-TwoPi * dampHz / Rate);
        }

        public void Process(float x, out float left, out float right) {
            for (int a = 0; a < 4; a++) {
                float buf = ap[a][apIdx[a]];
                float y = -0.6f * x + buf;
                ap[a][apIdx[a]] = x + 0.6f * y;
                if (++apIdx[a] >= ap[a].Length) apIdx[a] = 0;
                x = y;
            }

            float sum = 0f;
            for (int k = 0; k < 8; k++) {
                lp[k] += damp * (line[k][idx[k]] - lp[k]);
                sum += lp[k];
            }
            float h = sum * 0.25f; // Householder: 2/N
            for (int k = 0; k < 8; k++) {
                line[k][idx[k]] = ((k & 1) == 0 ? x : -x) + (lp[k] - h) * g[k];
                if (++idx[k] >= line[k].Length) idx[k] = 0;
            }
            left = lp[0] - lp[2] + lp[4] - lp[6];
            right = lp[1] - lp[3] + lp[5] - lp[7];
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

// A place worth stopping for. Stay close and a cable pulls the cargo out; the winch is loud, so enemies come in waves. Fly off and the
// cargo slowly sinks back. The crew decides together whether it's worth it, and for once everybody has a job at the same time.
// No collider and no core changes. Optional by itself; to make it required, let the goal check IsOpen.
public class SunkenWreck : MonoBehaviour {
    [SerializeField] float reach = 19f;        // ship center to hatch
    [SerializeField] float holdTime = 14f;
    [SerializeField] GameObject enemy;
    [SerializeField] int[] waves = { 2, 3, 4 }; // at 5 %, 40 % and 75 %
    [SerializeField] GameObject[] cargo;
    [SerializeField] Color color = new(1f, 0.78f, 0.32f);

    static readonly float[] WaveAt = { 0.05f, 0.4f, 0.75f };
    static readonly Color Steel = new(0.3f, 0.46f, 0.56f), Dark = new(0.06f, 0.11f, 0.16f), Open = new(0.45f, 1f, 0.72f);
    static readonly Vector2 Hatch = new(-1.2f, 3.4f);

    // Broken submarine: bow in the sand on the left, torn open on the right
    static readonly Vector2[] HullLine = {
        new(-11.5f, -0.6f), new(-10.6f, 1.2f), new(-8.4f, 2.6f), new(-5f, 3.3f), new(-3.4f, 3.4f), new(-3.2f, 5.6f), new(-2.6f, 6f), new(0.2f, 6f), new(0.7f, 5.4f), new(0.9f, 3.4f),
        new(4.6f, 3.2f), new(7.2f, 2.7f), new(6.3f, 1.7f), new(8.2f, 1.1f), new(6.7f, 0.1f), new(8.6f, -0.8f), new(6.5f, -1.5f), new(7.4f, -2.6f), new(3f, -3.3f), new(-4f, -3.4f), new(-9f, -2.4f),
    };
    static readonly Vector2[] TailLine = { new(10.2f, 1.9f), new(12.4f, 1.5f), new(15.2f, 0.2f), new(16.4f, 2.5f), new(17.3f, 2.2f), new(16.7f, -0.9f), new(17.4f, -3f), new(16.2f, -3.1f), new(14.4f, -2f), new(11f, -2.9f), new(9.7f, -1.7f), new(10.9f, -0.5f) };

    public float Progress { get; private set; }
    public bool IsOpen { get; private set; }
    public bool IsWinching { get; private set; }

    SoftShape hull, tail;
    LineRenderer cable, ring, ringBack, plates;
    readonly List<SpriteRenderer> portholes = new();
    readonly SpriteRenderer[] loads = new SpriteRenderer[4];
    SpriteRenderer beacon, inside;
    int wave;
    float tick;

    Vector2 HatchPoint => transform.TransformPoint(Hatch);

    void Start() {
        hull = new SoftShape("Hull", transform, HullLine.Length, -14, SoftShape.Cut(HullLine));
        tail = new SoftShape("Tail", transform, TailLine.Length, -15, SoftShape.Cut(TailLine));
        inside = ProtoGlow.Halo("Inside", transform, -13);
        inside.transform.localPosition = new Vector3(6f, -0.2f, 0f);
        for (int i = 0; i < 4; i++) {
            var p = ProtoGlow.Halo("Porthole", transform, -12);
            p.transform.localPosition = new Vector3(-8f + i * 3.4f, 0.4f, 0f);
            p.transform.localScale = Vector3.one * 1.9f;
            portholes.Add(p);
        }
        beacon = ProtoGlow.Halo("Beacon", transform, -12);
        beacon.transform.localPosition = new Vector3(-2.2f, 6.6f, 0f);
        plates = ProtoGlow.Line("Plates", transform, 2, 0.12f, 1f, -12);
        plates.useWorldSpace = false;
        plates.SetPosition(0, new Vector3(-9.6f, -1.2f));
        plates.SetPosition(1, new Vector3(5.8f, -1.2f));
        cable = ProtoGlow.Line("Cable", transform, 20, 0.2f, 1.6f, -3);
        ringBack = ProtoGlow.Line("RingBack", transform, 61, 0.22f, 1f, -4);
        ring = ProtoGlow.Line("Ring", transform, 61, 0.34f, 2.4f, -3);
        for (int i = 0; i < loads.Length; i++) loads[i] = ProtoGlow.Halo("Load", transform, -2);
    }

    void OnDestroy() {
        hull?.Release();
        tail?.Release();
    }

    void FixedUpdate() {
        var ship = LevelGate.Ship;
        IsWinching = ship != null && !IsOpen && Vector2.Distance(ship.position, HatchPoint) < reach;
        if (IsOpen) return;
        Progress = Mathf.Clamp01(Progress + (IsWinching ? 1f / holdTime : -0.5f / holdTime) * Time.fixedDeltaTime);
        if (!IsWinching) return;
        while (wave < WaveAt.Length && wave < waves.Length && Progress >= WaveAt[wave]) Call(Mathf.CeilToInt(waves[wave++] * CrewSize.Share), ship);
        tick += Time.fixedDeltaTime * (1.5f + 3f * Progress);
        if (tick >= 1f) { // the winch clacks faster and higher as the cargo comes up
            tick = 0f;
            JuiceAudio.Play(Sfx.ConsoleIn, HatchPoint, 0.6f, 0.6f + 0.7f * Progress);
        }
        if (Progress >= 1f) Finish();
    }

    // In open water around the ship, close enough to notice it at once
    void Call(int count, Rigidbody2D ship) {
        JuiceVfx.Ring(HatchPoint, 2f, 26f, JuiceVfx.Hdr(color, 1.6f), 0.9f, 0.3f); // the noise, spreading
        JuiceAudio.Play(Sfx.Alarm, HatchPoint, 0.8f, 0.8f);
        if (enemy == null) return;
        float start = Random.Range(0f, 360f);
        for (int i = 0; i < count; i++) {
            for (int tries = 0; tries < 20; tries++) {
                Vector2 at = ship.position + (Vector2)(Quaternion.Euler(0f, 0f, start + i * 360f / count + tries * 41f) * Vector2.right) * Random.Range(19f, 22.5f);
                if (Physics2D.OverlapCircle(at, 1.6f, (1 << 0) | (1 << 8) | (1 << 13)) != null || Physics2D.Linecast(at, ship.position, 1 << 0)) continue;
                JuiceCoordinator.WarpIn(Instantiate(enemy, at, Quaternion.identity));
                break;
            }
        }
    }

    void Finish() {
        IsOpen = true;
        IsWinching = false;
        Vector2 at = HatchPoint, drop = LevelGate.Ship.ClosestPoint(at), away = (at - drop).normalized, side = new(-away.y, away.x);
        for (int i = 0; i < cargo.Length; i++) {
            if (cargo[i] == null) continue;
            // The cable hands it over: just outside the hull, where the pickup magnets reach
            Instantiate(cargo[i], drop + away * 3f + side * ((i - (cargo.Length - 1) * 0.5f) * 1.8f), Quaternion.identity);
        }
        JuiceVfx.Flash(at, 9f, JuiceVfx.Hdr(color, 3f), 0.35f);
        JuiceVfx.GlowRing(at, 1f, 12f, JuiceVfx.Hdr(Open, 1.6f), 0.7f);
        JuiceVfx.Burst(at, Vector2.up, 110f, 26, 24f, Color.Lerp(color, Color.white, 0.4f), 0.45f, 0.7f);
        JuiceVfx.Bubbles(at, 26, 3f, 1f);
        JuiceAudio.PlaySteady(Sfx.BoostReady, at, 1f, 0.8f);
        JuiceAudio.PlaySteady(Sfx.Chime, at, 1f, 1.5f);
        JuiceCamera.Shake(0.35f);
    }

    void Update() {
        if (!ProtoGlow.OnScreen(transform.position, 24f)) return;
        float t = Time.time;
        Color lamp = IsOpen ? Open : color;
        float level = IsOpen ? 0.6f : IsWinching ? 1f : 0.45f;
        hull.Draw(HullLine, new Vector2(-1f, 0.3f), Color.Lerp(Dark, lamp, 0.14f * level), Dark, Steel, 0.24f, 0.12f);
        tail.Draw(TailLine, new Vector2(13.4f, -0.3f), Dark, Dark, Steel * 0.8f, 0.24f, 0.12f);
        plates.startColor = plates.endColor = ProtoGlow.Fade(Steel, 0.8f);
        for (int i = 0; i < portholes.Count; i++) {
            float bad = Mathf.PerlinNoise(t * (3f + i), i * 7.7f) > 0.35f ? 1f : 0.25f; // dying lamps
            portholes[i].color = JuiceVfx.Hdr(lamp, 1.6f * level) * new Color(1f, 1f, 1f, (IsOpen ? 1f : bad) * (0.35f + 0.5f * level));
        }
        inside.transform.localScale = new Vector3(5f, 6.5f, 1f);
        inside.color = JuiceVfx.Hdr(lamp, 0.9f) * new Color(1f, 1f, 1f, 0.16f + 0.16f * level);
        float blink = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(t * (IsWinching ? 7f : 2.2f))), 6f);
        beacon.transform.localScale = Vector3.one * (1.2f + 3.2f * blink);
        beacon.color = JuiceVfx.Hdr(lamp, 1f + 3.5f * blink) * new Color(1f, 1f, 1f, IsOpen ? 0.5f : 0.35f + 0.65f * blink);
        DrawWinch(t);
    }

    void DrawWinch(float t) {
        bool show = !IsOpen && (IsWinching || Progress > 0f);
        ring.enabled = ringBack.enabled = show;
        cable.enabled = IsWinching;
        foreach (var l in loads) l.enabled = IsWinching;
        if (!show) return;
        // Around the ship while winching, where everybody looks; the hull bar can't cover it there. Around the hatch when the crew has left
        Vector2 at = HatchPoint, center = IsWinching && LevelGate.Ship != null ? LevelGate.Ship.position : at;
        float R = IsWinching ? 13.2f : 4.6f;
        for (int i = 0; i <= 60; i++) {
            Vector2 Around(float k) => center + new Vector2(Mathf.Sin(k * Mathf.PI * 2f), Mathf.Cos(k * Mathf.PI * 2f)) * R; // clockwise from the top
            ringBack.SetPosition(i, Around(i / 60f));
            ring.SetPosition(i, Around(i / 60f * Progress));
        }
        ringBack.startColor = ringBack.endColor = ProtoGlow.Fade(color, 0.2f);
        float pulse = IsWinching ? 0.85f + 0.15f * Mathf.Sin(t * 12f) : 0.45f;
        ring.startColor = ring.endColor = ProtoGlow.Fade(Color.Lerp(color, Color.white, 0.25f * Progress), pulse);
        if (!IsWinching || LevelGate.Ship == null) return;
        Vector2 end = LevelGate.Ship.ClosestPoint(at), side = Vector2.down * (0.6f + 0.06f * Vector2.Distance(at, end));
        Vector2 On(float k) => Vector2.Lerp(at, end, k) + side * Mathf.Sin(k * Mathf.PI) + Vector2.right * (0.1f * Mathf.Sin(t * 40f) * Mathf.Sin(k * Mathf.PI));
        for (int i = 0; i < 20; i++) cable.SetPosition(i, On(i / 19f));
        cable.startColor = cable.endColor = ProtoGlow.Fade(Color.Lerp(color, Color.white, 0.3f), 0.8f);
        for (int i = 0; i < loads.Length; i++) {
            float k = Mathf.Repeat(t * 0.7f + i / (float)loads.Length, 1f);
            loads[i].transform.position = On(k);
            loads[i].transform.localScale = Vector3.one * 1.3f;
            loads[i].color = JuiceVfx.Hdr(color, 2.6f) * new Color(1f, 1f, 1f, Mathf.Sin(k * Mathf.PI));
        }
    }
}

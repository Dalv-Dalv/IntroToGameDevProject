using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// The juice combat HUD (UI/Juice/ShipHud.uxml + .uss). Spawned per gameplay scene by JuiceCoordinator, on its own
// UIDocument + JuicePanelSettings. Everything animates on unscaled time, so it keeps moving during slow-mo and hitstop.
// - Ship HP (bottom centre): fill + a trailing damage chunk that holds 0.4 s then catches up, a white hit flash,
//   a spring shake, and a pulsing red "HULL CRITICAL" state below 30 %.
// - Console prompts: a keycap with the player's interact key, in their color, above the console they're looking at.
// - Win/lose banners that slam in with a spring.
// - Damage vignette: colored screen edges under everything else in the HUD (JuiceCamera.Vignette pulses it). Drawn here
//   because the vision mask blacks out anything the camera renders outside the cone.
// - Goal arrow: a chevron that circles the ship while its target is off screen. Gold with a dot: the next unlit beacon (or whatever the
//   open objective points at). Mint: the exit, once it is open.
// - Objectives (top right): one line per LevelObjective, with a pip per step. Hidden when the level has none.
// - Locked exit: a short message above the hull bar while the ship touches it.
// The top-left corner is left empty on purpose (Teammate 4's Light counter).
[RequireComponent(typeof(UIDocument))]
public class ShipHud : MonoBehaviour {
    [SerializeField] float lowHealth = 0.3f;
    [SerializeField] float chunkHold = 0.4f;
    [SerializeField] float goalArrowRadius = 15f; // world units from the ship's center (outside the shield and the threat pings)

    [Header("Vignette pulse (screen edges)")]
    [SerializeField] float vignetteFadePerSecond = 2.5f;
    [SerializeField] float vignetteOpacity = 1.25f; // drawn after Bloom, so it needs a bit more opacity than its intensity

    static readonly Color Turquoise = new(0.15f, 1f, 0.85f);
    static readonly Color Amber = new(1f, 0.75f, 0.25f);
    static readonly Color Danger = new(1f, 0.2f, 0.33f);
    static readonly Color BeaconGold = new(1f, 0.78f, 0.25f); // .goal--beacon in the uss

    public static ShipHud Instance { get; private set; }

    class Tracker {
        public LevelObjective objective;
        public VisualElement root, frame;
        public Label title, count;
        public readonly List<VisualElement> pips = new(), fills = new();
        public int done = -1;
        public float scale = 1f, vel, flash;
    }

    class Prompt { public VisualElement root, caret; public Label key, verb; public float scale, vel; public bool seen; }

    Damageable hull;
    Rigidbody2D ship;
    GoalZone goal;
    Transform arrowTarget;
    float goalAlpha, lockedAlpha;
    VisualElement goalArrow, objectiveList, lockedNotice;
    Label lockedText;
    readonly List<Tracker> trackers = new();
    VisualElement vignette;
    Texture2D vignetteTexture;
    float vignetteAmount, vignettePeak;
    VisualElement root, prompts, hullBox, glowBox, frame, fill, chunk, flash, pip, banner, band, bannerContent;
    Label hullTitle, hullValue, bannerTitle, bannerSub;
    readonly Dictionary<CrewJuice, Prompt> promptMap = new();
    readonly List<CrewJuice> stalePrompts = new();
    readonly Dictionary<SpaceshipController, float> promptStack = new();

    float lastFrac = 1f, shown = 1f, chunkFrac = 1f, holdTimer, flashAmt, time;
    Vector2 shakePos, shakeVel;
    // Banner
    bool bannerOn, bannerWon;
    float bannerDelay, bannerT, bannerScale, bannerScaleVel, bannerAlpha;
    Vector2 bannerShake, bannerShakeVel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    public void Init(Damageable shipHealth) {
        hull = shipHealth;
        if (hull != null) lastFrac = shown = chunkFrac = Fraction;
        if (hullBox != null) hullBox.style.display = hull != null ? DisplayStyle.Flex : DisplayStyle.None;
    }

    // Never called in JuiceTestScene; without a goal the arrow stays hidden
    public void TrackGoal(Rigidbody2D shipBody, GoalZone goalZone) {
        ship = shipBody;
        goal = goalZone;
    }

    float Fraction => hull != null && hull.MaxHealth > 0f ? Mathf.Clamp01(hull.Health / hull.MaxHealth) : 0f;

    void OnEnable() {
        Instance = this;
        LevelManager.ShowResultText = false; // the HUD draws its own banners
        var doc = GetComponent<UIDocument>();
        root = doc.rootVisualElement;
        if (root == null) return;
        root.pickingMode = PickingMode.Ignore;
        prompts = root.Q("prompts");
        // The document root only sizes to its content by default; stretch it so bottom/centre anchors work
        root.style.position = Position.Absolute;
        root.style.left = root.style.top = root.style.right = root.style.bottom = 0f;
        hullBox = root.Q("hull");
        glowBox = root.Q("hull-glow");
        frame = root.Q("hull-frame");
        fill = root.Q("hull-fill");
        chunk = root.Q("hull-chunk");
        flash = root.Q("hull-flash");
        pip = root.Q(className: "hull__pip");
        hullTitle = root.Q<Label>("hull-title");
        hullValue = root.Q<Label>("hull-value");
        goalArrow = root.Q("goal-arrow");
        objectiveList = root.Q("objectives");
        lockedNotice = root.Q("locked");
        lockedText = root.Q<Label>("locked-text");
        trackers.Clear();
        vignette = root.Q("vignette");
        if (vignetteTexture == null) vignetteTexture = BuildVignetteTexture();
        if (vignette != null) vignette.style.backgroundImage = vignetteTexture;
        banner = root.Q("banner");
        band = root.Q("banner-band");
        bannerContent = root.Q("banner-content");
        bannerTitle = root.Q<Label>("banner-title");
        bannerSub = root.Q<Label>("banner-sub");
        if (hullBox != null) hullBox.style.display = hull != null ? DisplayStyle.Flex : DisplayStyle.None;
        promptMap.Clear();
    }

    void OnDisable() {
        if (Instance == this) Instance = null;
        LevelManager.ShowResultText = true;
    }

    void OnDestroy() {
        if (vignetteTexture != null) Destroy(vignetteTexture);
    }

    // --- Vignette -------------------------------------------------------------------------------------------

    // Stronger pulses override weaker ones
    public void PulseVignette(float intensity, Color color) {
        intensity *= JuiceSettings.Flashes;
        if (vignette == null || intensity <= 0f || intensity < vignettePeak * vignetteAmount) return;
        vignettePeak = Mathf.Clamp01(intensity);
        vignetteAmount = 1f;
        vignette.style.unityBackgroundImageTintColor = new Color(color.r, color.g, color.b, 1f);
    }

    void UpdateVignette(float dt) {
        if (vignette == null) return;
        vignetteAmount = Mathf.Max(0f, vignetteAmount - vignetteFadePerSecond * dt);
        float w = vignetteAmount * vignetteAmount * (3f - 2f * vignetteAmount) * vignettePeak; // smooth tail
        vignette.style.opacity = Mathf.Clamp01(w * vignetteOpacity);
        vignette.style.display = w > 0.001f ? DisplayStyle.Flex : DisplayStyle.None;
    }

    // Transparent center, soft white edges; tinted per pulse
    static Texture2D BuildVignetteTexture() {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "JuiceEdgeGlow", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++) {
            for (int x = 0; x < n; x++) {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                // Rounded-box distance: hugs the screen edges instead of making an oval
                float d = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 4f) + Mathf.Pow(Mathf.Abs(v), 4f), 0.25f);
                float a = Mathf.Clamp01((d - 0.7f) / 0.3f);
                a *= a; // ease-in: a thin rim that is strongest at the very edge
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    // --- Banner ---------------------------------------------------------------------------------------------

    public void ShowBanner(bool won, float delay = 0f) {
        if (banner == null) return;
        bannerOn = true;
        bannerWon = won;
        bannerDelay = delay;
        bannerT = 0f;
        bannerScale = won ? 1.4f : 1.75f;
        bannerScaleVel = 0f;
        bannerAlpha = 0f;
        bannerShake = bannerShakeVel = Vector2.zero;

        Color c = won ? Turquoise : Danger;
        bannerTitle.text = won ? "LEVEL COMPLETE" : "SHIP DESTROYED";
        bannerSub.text = won ? "THE CREW RISES FROM THE DEEP" : "THE ABYSS CLAIMS THE CREW";
        var glow = new Color(c.r, c.g, c.b, 1f);
        bannerTitle.style.textShadow = new TextShadow { offset = Vector2.zero, blurRadius = 26f, color = glow };
        bannerSub.style.textShadow = new TextShadow { offset = Vector2.zero, blurRadius = 10f, color = new Color(c.r, c.g, c.b, 0.8f) };
        bannerSub.style.color = Color.Lerp(c, Color.white, 0.65f);
        band.style.borderTopColor = band.style.borderBottomColor = c;
        banner.RemoveFromClassList("banner--hidden");
        banner.style.opacity = 0f;
    }

    void UpdateBanner(float dt) {
        if (!bannerOn) return;
        if (bannerDelay > 0f) { bannerDelay -= dt; return; }
        bannerT += dt;

        // Scale spring toward 1 (slams in, overshoots a touch). Loss is heavier: stiffer, less bounce + an impact shake
        float f = bannerWon ? 3.2f : 4.2f, z = bannerWon ? 0.4f : 0.55f;
        float w = 2f * Mathf.PI * f;
        bannerScaleVel += (w * w * (1f - bannerScale) - 2f * z * w * bannerScaleVel) * dt;
        bannerScale += bannerScaleVel * dt;
        if (!bannerWon && bannerT > 0.07f && bannerT - dt <= 0.07f) bannerShakeVel += new Vector2(Random.Range(-1f, 1f), 1f).normalized * 1400f;
        StepSpring(ref bannerShake, ref bannerShakeVel, 9f, 0.25f, dt);

        bannerAlpha = Mathf.MoveTowards(bannerAlpha, 1f, dt * 9f);
        banner.style.opacity = bannerAlpha;
        float bandOpen = 1f - Mathf.Pow(1f - Mathf.Clamp01(bannerT / 0.22f), 3f);
        band.style.scale = new Scale(new Vector3(1f, Mathf.Max(0.02f, bandOpen), 1f));
        bannerContent.style.scale = new Scale(new Vector3(bannerScale, bannerScale, 1f));
        bannerContent.style.translate = new Translate(bannerShake.x, bannerShake.y);

        // Breathing glow on the title
        Color c = bannerWon ? Turquoise : Danger;
        float breathe = 0.75f + 0.25f * Mathf.Sin(bannerT * (bannerWon ? 5f : 3f));
        if (bannerWon) c = Color.Lerp(c, CrewJuice.Palette[Mathf.FloorToInt(bannerT * 2.5f) % CrewJuice.Palette.Length], 0.35f);
        bannerTitle.style.textShadow = new TextShadow { offset = Vector2.zero, blurRadius = 20f + 14f * breathe, color = new Color(c.r, c.g, c.b, breathe) };
    }

    // --- Per frame ------------------------------------------------------------------------------------------

    void LateUpdate() {
        if (root == null) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        time += dt;
        UpdateVignette(dt);
        UpdateHull(dt);
        UpdateObjectives(dt);
        UpdateLockedNotice(dt);
        UpdateGoalArrow(dt);
        UpdatePrompts(dt);
        UpdateBanner(dt);
    }

    void UpdateHull(float dt) {
        if (hull == null || hullBox == null) return;
        float frac = Fraction;
        if (frac < lastFrac - 1e-4f) {
            float dmg = lastFrac - frac;
            holdTimer = chunkHold;
            flashAmt = 1f;
            float kick = Mathf.Lerp(380f, 1100f, Mathf.Clamp01(dmg * 4f));
            shakeVel += new Vector2(Random.Range(-1f, 1f), Random.Range(-0.4f, 0.6f)).normalized * kick;
        } else if (frac > lastFrac + 1e-4f) {
            chunkFrac = Mathf.Max(chunkFrac, frac); // heals never show a damage chunk
        }
        lastFrac = frac;

        shown = Mathf.Lerp(shown, frac, 1f - Mathf.Exp(-22f * dt));
        if (holdTimer > 0f) holdTimer -= dt;
        else chunkFrac = Mathf.Lerp(chunkFrac, shown, 1f - Mathf.Exp(-6f * dt));
        chunkFrac = Mathf.Max(chunkFrac, shown);
        flashAmt = Mathf.MoveTowards(flashAmt, 0f, dt * 6f);
        StepSpring(ref shakePos, ref shakeVel, 7f, 0.22f, dt);

        fill.style.width = Length.Percent(shown * 100f);
        chunk.style.width = Length.Percent(chunkFrac * 100f);
        flash.style.opacity = flashAmt * flashAmt * 0.9f;

        bool dead = hull.IsDead;
        bool danger = frac < lowHealth && !dead;
        float pulse = danger ? 0.5f + 0.5f * Mathf.Sin(time * Mathf.PI * 2f * 1.6f) : 0f;

        Color c = frac > 0.6f ? Turquoise : Color.Lerp(Amber, Turquoise, Mathf.InverseLerp(0.3f, 0.6f, frac));
        if (frac < lowHealth) c = Color.Lerp(Danger, new Color(1f, 0.55f, 0.6f), pulse * 0.6f);
        fill.style.backgroundColor = Color.Lerp(c, Color.white, flashAmt * 0.5f);
        pip.style.backgroundColor = c;
        var border = new Color(c.r, c.g, c.b, danger ? 0.6f + 0.4f * pulse : 0.85f);
        frame.style.borderTopColor = frame.style.borderBottomColor = frame.style.borderLeftColor = frame.style.borderRightColor = border;
        var halo = new Color(c.r, c.g, c.b, danger ? 0.15f + 0.45f * pulse : 0.18f);
        glowBox.style.borderTopColor = glowBox.style.borderBottomColor = glowBox.style.borderLeftColor = glowBox.style.borderRightColor = halo;
        glowBox.style.backgroundColor = new Color(c.r, c.g, c.b, danger ? 0.06f + 0.14f * pulse : 0.06f);

        hullTitle.text = dead ? "HULL BREACHED" : danger ? "HULL CRITICAL" : "HULL";
        hullTitle.style.color = danger || dead ? Color.Lerp(Danger, Color.white, 0.35f + 0.4f * pulse) : new Color(0.75f, 0.97f, 0.94f);
        hullTitle.style.textShadow = new TextShadow { blurRadius = 10f, color = new Color(c.r, c.g, c.b, 0.85f) };
        hullValue.text = Mathf.CeilToInt(frac * hull.MaxHealth).ToString();
        hullValue.style.textShadow = new TextShadow { blurRadius = 12f, color = new Color(c.r, c.g, c.b, 0.9f) };

        float s = 1f + (danger ? 0.025f * pulse : 0f) + flashAmt * 0.03f;
        hullBox.style.scale = new Scale(new Vector3(s, s, 1f));
        hullBox.style.translate = new Translate(shakePos.x, shakePos.y);
    }

    // --- Objectives -----------------------------------------------------------------------------------------

    void UpdateObjectives(float dt) {
        if (objectiveList == null) return;
        var level = LevelManager.Instance;
        int count = level != null ? level.Objectives.Count : 0;
        bool same = trackers.Count == count;
        for (int i = 0; same && i < count; i++) same = trackers[i].objective == level.Objectives[i];
        if (!same) {
            objectiveList.Clear();
            trackers.Clear();
            for (int i = 0; i < count; i++) trackers.Add(CreateTracker(level.Objectives[i]));
        }
        foreach (var t in trackers) if (t.objective != null) UpdateTracker(t, dt);
    }

    static VisualElement Box(VisualElement parent, string className) {
        var e = new VisualElement { pickingMode = PickingMode.Ignore };
        e.AddToClassList(className);
        parent.Add(e);
        return e;
    }

    static Label Text(VisualElement parent, string className) {
        var l = new Label { pickingMode = PickingMode.Ignore };
        l.AddToClassList(className);
        parent.Add(l);
        return l;
    }

    Tracker CreateTracker(LevelObjective objective) {
        var t = new Tracker { objective = objective, root = Box(objectiveList, "objective") };
        t.frame = Box(t.root, "objective__frame");
        t.title = Text(t.frame, "objective__title");
        t.count = Text(t.frame, "objective__count");
        for (int i = 0; i < objective.Required && i < 8; i++) {
            var pip = Box(t.frame, "objective__pip");
            t.pips.Add(pip);
            t.fills.Add(Box(pip, "objective__pip-fill"));
        }
        return t;
    }

    void UpdateTracker(Tracker t, float dt) {
        int done = t.objective.Done, required = t.objective.Required;
        bool complete = t.objective.IsComplete;
        if (done != t.done) {
            if (t.done >= 0) { t.vel = 4f; t.flash = 1f; }
            t.done = done;
            t.title.text = t.objective.Title;
            t.count.text = $"{done} / {required}";
        }
        t.flash = Mathf.MoveTowards(t.flash, 0f, dt * 1.6f);
        StepSpring1(ref t.scale, ref t.vel, 1f, 3.2f, 0.35f, dt);
        t.root.style.scale = new Scale(new Vector3(t.scale, t.scale, 1f));

        float next = complete ? 0f : t.objective.NextProgress01;
        float pulse = 0.5f + 0.5f * Mathf.Sin(time * Mathf.PI * 2f * 1.2f);
        Color c = Color.Lerp(complete ? Turquoise : BeaconGold, Color.white, t.flash * 0.6f);
        SetBorder(t.frame, new Color(c.r, c.g, c.b, 0.85f));
        SetBorder(t.root, new Color(c.r, c.g, c.b, 0.16f + 0.2f * next + 0.5f * t.flash));
        t.root.style.backgroundColor = new Color(c.r, c.g, c.b, 0.06f + 0.2f * t.flash);
        t.count.style.textShadow = new TextShadow { blurRadius = 12f, color = new Color(c.r, c.g, c.b, 0.9f) };

        for (int i = 0; i < t.pips.Count; i++) {
            bool on = i < done;
            // The step in progress fills up like the ring around the beacon
            float fill = on ? 1f : i == done ? Mathf.Sqrt(next) : 0f;
            Color p = on ? Turquoise : BeaconGold;
            SetBorder(t.pips[i], new Color(p.r, p.g, p.b, on ? 1f : i == done ? 0.6f + 0.4f * pulse * next : 0.45f));
            t.pips[i].style.backgroundColor = new Color(p.r, p.g, p.b, on ? 0.35f : 0.08f);
            t.fills[i].style.backgroundColor = on ? Color.Lerp(p, Color.white, 0.25f) : p;
            t.fills[i].style.scale = new Scale(new Vector3(fill, fill, 1f));
        }
    }

    static void SetBorder(VisualElement e, Color c) =>
        e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = c;

    // Stays up for a moment after the ship has left the closed exit
    void UpdateLockedNotice(float dt) {
        if (lockedNotice == null) return;
        bool show = goal != null && goal.IsLocked && LevelGate.IsPlaying && Time.unscaledTime < goal.LastLockedTouch + 1.8f;
        if (show && lockedAlpha <= 0f) {
            foreach (var o in LevelManager.Instance.Objectives) if (!o.IsComplete) { lockedText.text = o.LockedHint; break; }
        }
        lockedAlpha = Mathf.MoveTowards(lockedAlpha, show ? 1f : 0f, dt * (show ? 6f : 2.5f));
        float a = Mathf.SmoothStep(0f, 1f, lockedAlpha);
        lockedNotice.style.opacity = a;
        lockedNotice.style.translate = new Translate(0f, (1f - a) * -10f); // from above, never over the hull bar
        lockedNotice.style.display = lockedAlpha > 0f ? DisplayStyle.Flex : DisplayStyle.None;
    }

    // The exit if it is open, else whatever the first unfinished objective points at
    Transform ArrowTarget() {
        if (goal != null && !goal.IsLocked) return goal.transform;
        var level = LevelManager.Instance;
        if (level == null) return null;
        for (int i = 0; i < level.Objectives.Count; i++) {
            var o = level.Objectives[i];
            if (o.IsComplete) continue;
            var target = o.NextTarget(ship.position);
            if (target != null) return target;
        }
        return null;
    }

    const float LockedNoticeTop = 190f, ArrowReach = 50f; // from the bottom of the screen / from the arrow's pivot to just past its tip

    void UpdateGoalArrow(float dt) {
        if (goalArrow == null) return;
        var cam = Camera.main;
        bool show = false;
        if (ship != null && cam != null && root.panel != null && JuiceCoordinator.GoalArrowOn && LevelGate.IsPlaying) {
            var wanted = ArrowTarget();
            if (wanted != arrowTarget && goalAlpha <= 0f) { // the old one fades out first
                arrowTarget = wanted;
                goalArrow.EnableInClassList("goal--beacon", goal == null || wanted != goal.transform);
            }
            if (arrowTarget != null) {
                Vector3 view = cam.WorldToViewportPoint(arrowTarget.position);
                show = wanted == arrowTarget && (view.x < 0f || view.x > 1f || view.y < 0f || view.y > 1f);

                // Keep aiming while it fades out
                Vector2 center = ship.transform.position;
                Vector2 dir = ((Vector2)arrowTarget.position - center).normalized;
                float bob = Mathf.Sin(time * 5f) * 0.5f;
                Vector2 pos = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, center + dir * (goalArrowRadius + bob), cam);
                // Pointing straight down, it makes room for the locked message
                float lowest = root.resolvedStyle.height - LockedNoticeTop - ArrowReach;
                if (lockedAlpha > 0f && pos.y > lowest) pos.y = Mathf.Lerp(pos.y, lowest, Mathf.SmoothStep(0f, 1f, lockedAlpha));
                goalArrow.style.left = pos.x;
                goalArrow.style.top = pos.y;
                goalArrow.style.rotate = new Rotate(Angle.Degrees(-Vector2.SignedAngle(Vector2.right, dir))); // UI y points down
            }
        }
        goalAlpha = Mathf.MoveTowards(goalAlpha, show ? 1f : 0f, dt * 4f);
        goalArrow.style.opacity = goalAlpha;
        goalArrow.style.display = goalAlpha > 0f ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void UpdatePrompts(float dt) {
        if (prompts == null) return;
        var cam = Camera.main;
        bool playing = LevelGate.IsPlaying;
        foreach (var kv in promptMap) kv.Value.seen = false;
        promptStack.Clear();

        var crew = CrewJuice.All;
        for (int i = 0; i < crew.Count; i++) {
            var c = crew[i];
            if (c == null || cam == null || root.panel == null) continue;
            var console = playing ? c.Focus : null;
            if (!promptMap.TryGetValue(c, out var p)) {
                if (console == null) continue;
                p = CreatePrompt();
                promptMap[c] = p;
            }
            p.seen = true;
            bool show = console != null;
            if (!show) {
                p.scale = Mathf.MoveTowards(p.scale, 0f, dt * 8f);
                p.root.style.display = p.scale > 0.01f ? DisplayStyle.Flex : DisplayStyle.None;
                p.root.style.scale = new Scale(new Vector3(p.scale, p.scale, 1f));
                p.root.style.opacity = p.scale;
                continue;
            }

            if (p.root.style.display == DisplayStyle.None || p.scale <= 0.01f) { p.scale = 0.4f; p.vel = 0f; }
            p.root.style.display = DisplayStyle.Flex;
            StepSpring1(ref p.scale, ref p.vel, 1f, 4.5f, 0.42f, dt);
            p.root.style.scale = new Scale(new Vector3(p.scale, p.scale, 1f));
            p.root.style.opacity = Mathf.Clamp01(p.scale * 1.5f);

            // Several players on the same console: fan the prompts out sideways
            float half = float.IsNaN(p.key.resolvedStyle.width) ? 23f : p.key.resolvedStyle.width * 0.5f; // NaN before the first layout
            float x = promptStack.TryGetValue(console, out float taken) ? taken + half : 0f;
            promptStack[console] = x + half + 12f;

            Vector3 world = console.TryGetComponent(out ConsoleJuice cj) ? cj.PromptPoint : console.transform.position + Vector3.up * 1.2f;
            Vector2 pos = RuntimePanelUtils.CameraTransformWorldToPanel(root.panel, world, cam);
            float bobY = Mathf.Sin(time * 4f + i) * 3f;
            p.root.style.left = pos.x + x;
            p.root.style.top = pos.y + bobY;

            Color col = c.Color;
            p.key.text = c.InteractLabel;
            p.key.style.borderTopColor = p.key.style.borderBottomColor = p.key.style.borderLeftColor = p.key.style.borderRightColor = col;
            p.key.style.textShadow = new TextShadow { blurRadius = 8f, color = new Color(col.r, col.g, col.b, 0.9f) };
            p.caret.style.backgroundColor = col;
            p.verb.style.color = Color.Lerp(col, Color.white, 0.6f);
        }

        stalePrompts.Clear();
        foreach (var kv in promptMap) if (!kv.Value.seen) stalePrompts.Add(kv.Key);
        foreach (var c in stalePrompts) {
            promptMap[c].root.RemoveFromHierarchy();
            promptMap.Remove(c);
        }
    }

    Prompt CreatePrompt() {
        var p = new Prompt { root = new VisualElement(), key = new Label(), verb = new Label("USE"), caret = new VisualElement() };
        p.root.AddToClassList("prompt");
        p.key.AddToClassList("prompt__key");
        p.verb.AddToClassList("prompt__verb");
        p.caret.AddToClassList("prompt__caret");
        p.root.pickingMode = p.key.pickingMode = p.verb.pickingMode = p.caret.pickingMode = PickingMode.Ignore;
        // Top to bottom: small "USE" tag, the keycap, a caret pointing down at the console
        p.root.Add(p.verb);
        p.root.Add(p.key);
        p.root.Add(p.caret);
        prompts.Add(p.root);
        return p;
    }

    static void StepSpring(ref Vector2 x, ref Vector2 v, float f, float z, float dt) {
        float w = 2f * Mathf.PI * f;
        v += (-w * w * x - 2f * z * w * v) * dt;
        x += v * dt;
    }

    static void StepSpring1(ref float x, ref float v, float target, float f, float z, float dt) {
        float w = 2f * Mathf.PI * f;
        v += (w * w * (target - x) - 2f * z * w * v) * dt;
        x += v * dt;
    }
}

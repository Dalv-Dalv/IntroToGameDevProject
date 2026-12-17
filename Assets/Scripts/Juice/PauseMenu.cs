using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// The pause menu (UI/Juice/PauseMenu.uxml + .uss), a child of JuiceRoot created by JuiceCoordinator.
// Opens with Esc, or Start on a gamepad that has joined, in scenes with a LevelManager while the level is being played (not during
// the win / lose sequence: LevelManager counts that down in real time).
// Time goes through JuiceTime.SetPaused, so a hitstop or slow-mo that was running continues afterwards and timeScale always ends at 1.
// In a real run the only ways out are Abandon Run and Quit, and both lose the run: a dying crew can't leave to get its hull back.
// Restart Level is for sandboxes (LevelManager.IsSandbox).
// While it's open the crew's input and joining are off: otherwise Enter on "Resume" would also add player 2.
[DefaultExecutionOrder(-450)] // before PlayerJoinManager: the Start press that joins a new player must not pause as well
public class PauseMenu : MonoBehaviour {
    const float ToggleGap = 0.2f;    // one Esc press arrives twice: as a key and as UI "cancel"
    const float ConfirmTime = 3f;
    const float Step = 0.1f;         // volume per key press
    const int ResumeDelayFrames = 2; // the press that closed the menu must not reach the game

    static PauseMenu instance;
    public static bool IsOpen => instance != null && instance.open;

    UIDocument document;
    PanelSettings panel;
    VisualElement screen, card;
    Button armed;       // waits for its second press
    string armedText;   // what it says otherwise
    Label who;
    readonly List<PlayerInput> silenced = new();
    PlayerJoinManager joining;
    bool open, leaving;
    float lastToggle = -10f, confirmUntil = -10f;
    int restoreIn = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    public static void Create(Transform root, PanelSettings source, VisualTreeAsset layout) {
        if (instance != null || source == null || layout == null) return;
        var go = new GameObject("PauseMenu");
        go.transform.SetParent(root, false);
        instance = go.AddComponent<PauseMenu>();
        instance.Build(source, layout);
    }

    void Build(PanelSettings source, VisualTreeAsset layout) {
        panel = Instantiate(source);
        panel.name = "PauseMenuPanel (runtime)";
        panel.sortingOrder = 500f; // above the HUD, below JuiceFade
        var go = new GameObject("Document");
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        document = go.AddComponent<UIDocument>();
        document.panelSettings = panel;
        document.visualTreeAsset = layout;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy() {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this) instance = null;
        if (panel != null) Destroy(panel);
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) {
        if (mode == LoadSceneMode.Additive) return;
        open = leaving = false;
        restoreIn = -1;
        silenced.Clear(); // those players went away with their scene
        joining = null;
        document.gameObject.SetActive(false);
    }

    // ---------- Open / close ----------

    void Update() {
        if (restoreIn >= 0 && restoreIn-- == 0) RestoreInput();
        if (leaving) return;
        if (PausePressed(out int player)) {
            if (open) Resume();
            else if (JuiceCoordinator.PauseMenuOn && LevelGate.IsPlaying && JuiceFade.Alpha <= 0f) Open(player);
        }
        if (open && armed != null && Time.unscaledTime > confirmUntil) Disarm();
    }

    // player = index in the roster, -1 for the keyboard (Esc belongs to nobody)
    bool PausePressed(out int player) {
        player = -1;
        if (Time.unscaledTime < lastToggle + ToggleGap) return false;
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) return true;
        for (int i = 0; i < PlayerRoster.Count; i++) {
            if (PlayerRoster.Entries[i].device is Gamepad pad && pad.added && pad.startButton.wasPressedThisFrame) {
                player = i;
                return true;
            }
        }
        return false;
    }

    void Open(int player) {
        if (restoreIn >= 0) RestoreInput();
        open = true;
        lastToggle = Time.unscaledTime;
        JuiceTime.SetPaused(true);
        JuiceRumble.StopAll();

        silenced.Clear();
        foreach (var p in PlayerInput.all) {
            if (!p.inputIsActive) continue;
            p.DeactivateInput();
            silenced.Add(p);
        }
        joining = FindAnyObjectByType<PlayerJoinManager>();
        if (joining != null && joining.enabled) joining.enabled = false; else joining = null;

        document.gameObject.SetActive(true);
        Bind(player);
        JuiceAudio.PlaySteady(Sfx.ConsoleIn, null, 0.9f, 0.8f);
    }

    void Resume() {
        if (!open || leaving) return;
        open = false;
        lastToggle = Time.unscaledTime;
        JuiceSettings.Save();
        JuiceTime.SetPaused(false);
        document.gameObject.SetActive(false);
        restoreIn = ResumeDelayFrames;
        JuiceAudio.PlaySteady(Sfx.ConsoleOut, null, 0.9f, 0.9f);
    }

    void RestoreInput() {
        restoreIn = -1;
        foreach (var p in silenced) if (p != null && p.isActiveAndEnabled) p.ActivateInput();
        silenced.Clear();
        if (joining != null) joining.enabled = true;
        joining = null;
    }

    // ---------- Contents ----------

    void Bind(int player) {
        var root = document.rootVisualElement;
        if (root == null) return;
        root.style.position = Position.Absolute;
        root.style.left = root.style.top = root.style.right = root.style.bottom = 0f;
        screen = root.Q("pause");
        card = root.Q("card");
        who = root.Q<Label>("who");

        who.text = player < 0 ? "THE CREW HOLDS ITS BREATH" : $"DIVER {player + 1} CALLS A HALT";
        Color accent = player < 0 ? JuiceVfx.Turquoise : CrewJuice.Palette[player % CrewJuice.Palette.Length];
        who.style.color = Color.Lerp(accent, Color.white, 0.45f);

        BindButton(root, "resume", Resume);
        BindButton(root, "restart", () => Leave(ReloadScene));
        BindButton(root, "abandon", () => LeaveRun(root.Q<Button>("abandon"), RunManager.FailRun));
        BindButton(root, "quit", () => LeaveRun(root.Q<Button>("quit"), QuitToMenu));
        bool sandbox = LevelManager.Instance != null && LevelManager.Instance.IsSandbox;
        root.Q("restart").style.display = sandbox ? DisplayStyle.Flex : DisplayStyle.None;
        root.Q("abandon").style.display = sandbox ? DisplayStyle.None : DisplayStyle.Flex;
        armed = null; // the buttons are new

        BindSlider(root.Q("master"), JuiceSettings.Channel.Master);
        BindSlider(root.Q("effects"), JuiceSettings.Channel.Effects);
        BindSlider(root.Q("music"), JuiceSettings.Channel.Music);
        BindSlider(root.Q("shake"), JuiceSettings.Channel.Shake);
        BindSlider(root.Q("flashes"), JuiceSettings.Channel.Flashes);
        BindSlider(root.Q("rumble"), JuiceSettings.Channel.Rumble);

        root.RegisterCallback<NavigationCancelEvent>(e => {
            e.StopPropagation();
            if (Time.unscaledTime >= lastToggle + ToggleGap) Resume();
        }, TrickleDown.TrickleDown);

        // The document is rebuilt on every opening, so the entry transition starts from its closed look
        root.schedule.Execute(() => {
            screen.RemoveFromClassList("pause--closed");
            root.Q<Button>("resume").Focus();
        }).StartingIn(1);
    }

    static void BindButton(VisualElement root, string name, System.Action action) {
        var b = root.Q<Button>(name);
        b.clicked += action;
        b.RegisterCallback<PointerEnterEvent>(_ => b.Focus());
        b.RegisterCallback<FocusInEvent>(_ => Tick());
    }

    static void Tick() {
        if (instance != null && Time.unscaledTime > instance.lastToggle + 0.15f) JuiceAudio.PlaySteady(Sfx.Jump, null, 0.35f, 1.5f);
    }

    // Left / right (stick, d-pad or keys) or the mouse. A plain element: the built-in Slider can't be stepped evenly with a stick
    void BindSlider(VisualElement row, JuiceSettings.Channel channel) {
        var track = row.Q(className: "volume__track");
        var fill = row.Q(className: "volume__fill");
        var knob = row.Q(className: "volume__knob");
        var value = row.Q<Label>(className: "volume__value");
        row.focusable = true;

        void Show() {
            float v = JuiceSettings.Get(channel);
            fill.style.width = Length.Percent(v * 100f);
            knob.style.left = Length.Percent(v * 100f);
            value.text = v <= 0f ? "OFF" : Mathf.RoundToInt(v * 100f).ToString();
        }

        void Change(float v, bool sound) {
            v = Mathf.Round(Mathf.Clamp01(v) * 20f) / 20f;
            if (Mathf.Approximately(v, JuiceSettings.Get(channel))) return;
            JuiceSettings.Set(channel, v);
            Show();
            if (!sound) return;
            if (channel == JuiceSettings.Channel.Rumble) JuiceRumble.All(0.5f, 0.5f, 0.2f); // and felt
            JuiceAudio.PlaySteady(Sfx.ShieldBlock, null, 0.7f, 1.2f); // so the new level can be heard
        }

        void FromPointer(Vector2 position) => Change(track.WorldToLocal(position).x / Mathf.Max(1f, track.resolvedStyle.width), true);

        row.RegisterCallback<PointerEnterEvent>(_ => row.Focus());
        row.RegisterCallback<FocusInEvent>(_ => Tick());
        row.RegisterCallback<NavigationMoveEvent>(e => {
            if (e.direction != NavigationMoveEvent.Direction.Left && e.direction != NavigationMoveEvent.Direction.Right) return;
            Change(JuiceSettings.Get(channel) + (e.direction == NavigationMoveEvent.Direction.Left ? -Step : Step), true);
            e.StopPropagation();
            row.focusController.IgnoreEvent(e); // stay on this row
        });
        track.RegisterCallback<PointerDownEvent>(e => {
            track.CapturePointer(e.pointerId);
            FromPointer(e.position);
        });
        track.RegisterCallback<PointerMoveEvent>(e => {
            if (track.HasPointerCapture(e.pointerId)) FromPointer(e.position);
        });
        track.RegisterCallback<PointerUpEvent>(e => track.ReleasePointer(e.pointerId));
        Show();
    }

    // ---------- Leaving the level ----------

    // Loses the run, so it takes a second press
    void LeaveRun(Button button, System.Action load) {
        if (armed == button && Time.unscaledTime < confirmUntil) {
            Leave(load);
            return;
        }
        Disarm();
        armed = button;
        armedText = button.text;
        confirmUntil = Time.unscaledTime + ConfirmTime;
        button.text = "PRESS AGAIN - THE RUN IS LOST";
        button.AddToClassList("pause-item--danger");
    }

    void Disarm() {
        if (armed == null) return;
        armed.text = armedText;
        armed.RemoveFromClassList("pause-item--danger");
        armed = null;
    }

    // The world stays frozen behind the fade; OnSceneLoaded closes the menu and JuiceTime resets with the new scene
    void Leave(System.Action load) {
        if (leaving) return;
        leaving = true;
        JuiceSettings.Save();
        card.SetEnabled(false);
        JuiceFade.Out(() => {
            JuiceTime.ResetTime();
            load();
        });
    }

    static void ReloadScene() {
        var scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
        // Test scenes aren't in the build settings
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(scene.buildIndex);
#endif
    }

    static void QuitToMenu() => SceneManager.LoadScene(JuiceCoordinator.MenuSceneName);
}

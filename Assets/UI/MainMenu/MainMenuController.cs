using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Main menu + Controls page. The Controls page is per player: tabs Player 1-4, and for the selected player a table of
// actions with a "Keyboard N" column (key set KeyboardP<N>) and a "Gamepad N" column (layout of the Nth gamepad to join).
[RequireComponent(typeof(UIDocument))]
public sealed class MainMenuController : MonoBehaviour {
    [SerializeField] private InputActionAsset playerControls;

    // Ignore Esc/Enter/A/B briefly after a capture so the same press doesn't also navigate.
    private const float CaptureCooldown = 0.2f;
    // Gamepad captures cancel through Start; it is also the join button, so it is never bound.
    private const string GamepadCancelPath = "<Gamepad>/start";
    private const int PlayerCount = 4;
    private static readonly string[] Ordinals = { "1st", "2nd", "3rd", "4th" };
    // Buttons a gamepad action can be bound to: only the base Gamepad layout's buttons, so a saved layout works on
    // any pad the player joins with. Sticks and the d-pad drive Move; Start cancels a capture.
    private static readonly string[] BindableGamepadButtons = {
        "buttonSouth", "buttonEast", "buttonWest", "buttonNorth", "leftShoulder", "rightShoulder",
        "leftTrigger", "rightTrigger", "leftStickPress", "rightStickPress", "select",
    };

    // One editable binding: one cell of the table
    private sealed class Cell {
        public string Label;
        public bool IsGamepad;
        public InputAction Action;
        public int Index;
        public Button Button;
        public Label Key;                 // keyboard cells: light keycap
        public GamepadButtonBadge Badge;  // gamepad cells: looks like the pad's button
    }

    private readonly List<Cell> cells = new();
    private readonly Button[] playerTabs = new Button[PlayerCount];
    private InputActionAsset editableControls;
    private InputActionRebindingExtensions.RebindingOperation rebind;
    private IVisualElementScheduledItem animation;
    private IDisposable buttonListener;
    private VisualElement root, home, settings, bindings, hints, backdrop;
    private VisualElement lastFocused;
    private Label status;
    private Button play, controls;
    private int player;
    private bool usingGamepad;
    private Gamepad pressedPad;
    private float captureEndedAt = float.NegativeInfinity;

    private bool InSettings => !settings.ClassListContains("hidden");
    private bool CoolingDown => Time.unscaledTime - captureEndedAt < CaptureCooldown;
    // The pad pressed last. onAnyButtonPress fires before Gamepad.current changes, so that one is a press behind
    private Gamepad Pad => pressedPad != null && pressedPad.added ? pressedPad : Gamepad.current;
    // Pads and key sets are counted separately (PlayerRoster), so messages name the device, not the player
    private string DeviceName(Cell cell) => $"{(cell.IsGamepad ? "Gamepad" : "Keyboard")} {player + 1}";

    private void OnEnable() {
        editableControls = Instantiate(playerControls);

        root = GetComponent<UIDocument>().rootVisualElement;
        // The document root sizes to its content by default; stretch it so the menu covers the screen.
        root.style.flexGrow = 1;
        home = root.Q("home");
        settings = root.Q("settings");
        bindings = root.Q("bindings");
        hints = root.Q("hints");
        status = root.Q<Label>("status");
        backdrop = root.Q("backdrop");

        play = root.Q<Button>("play");
        controls = root.Q<Button>("controls");
        play.clicked += Play;
        controls.clicked += ShowSettings;
        root.Q<Button>("quit").clicked += Quit;
        root.Q<Button>("back").clicked += ShowHome;
        root.Q<Button>("reset").clicked += ResetPlayer;
        root.Query<Button>(className: "menu-item").ForEach(FocusOnHover);
        FocusOnHover(root.Q<Button>("back"));
        FocusOnHover(root.Q<Button>("reset"));

        var tabRow = root.Q("profiles");
        tabRow.Clear();
        for (int i = 0; i < PlayerCount; i++) {
            int index = i;
            var tab = new Button(() => SelectPlayer(index)) { text = $"Player {i + 1}" };
            tab.AddToClassList("tab");
            FocusOnHover(tab);
            tabRow.Add(tab);
            playerTabs[i] = tab;
        }

        // The deep sea is a real scene behind the UI (MenuStage). Without it, the drawn backdrop
        bool stage = JuiceCoordinator.MenuStageOn;
        root.Q("screen").EnableInClassList("screen--stage", stage);
        if (!stage) {
            backdrop.generateVisualContent += SpaceBackdrop.Draw;
            animation = backdrop.schedule.Execute(backdrop.MarkDirtyRepaint).Every(33);
        }
        root.RegisterCallback<NavigationCancelEvent>(OnNavigationCancel, TrickleDown.TrickleDown);
        root.RegisterCallback<NavigationSubmitEvent>(OnNavigationSubmit, TrickleDown.TrickleDown);
        root.RegisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
        root.RegisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);

        // Hints and labels follow whichever device was pressed last.
        usingGamepad = Pad != null && Keyboard.current == null;
        buttonListener = InputSystem.onAnyButtonPress.Call(OnAnyButtonPress);

        ShowHome();
        root.schedule.Execute(() => play.Focus());
    }

    private void OnDisable() {
        // Dispose directly: the UI document is being torn down, so don't update it.
        rebind?.Dispose();
        rebind = null;
        buttonListener?.Dispose();
        buttonListener = null;
        animation?.Pause();
        if (editableControls != null) Destroy(editableControls);
        cells.Clear();
        if (root == null) return;

        backdrop.generateVisualContent -= SpaceBackdrop.Draw;
        root.UnregisterCallback<NavigationCancelEvent>(OnNavigationCancel, TrickleDown.TrickleDown);
        root.UnregisterCallback<NavigationSubmitEvent>(OnNavigationSubmit, TrickleDown.TrickleDown);
        root.UnregisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
        root.UnregisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);
        play.clicked -= Play;
        controls.clicked -= ShowSettings;
        root.Q<Button>("quit").clicked -= Quit;
        root.Q<Button>("back").clicked -= ShowHome;
        root.Q<Button>("reset").clicked -= ResetPlayer;
    }

    private void Update() {
        // A mouse click on empty space drops focus, which strands gamepad and keyboard navigation.
        if (rebind == null && root.focusController?.focusedElement == null) {
            var target = IsShown(lastFocused) ? lastFocused : InSettings ? playerTabs[player] : play;
            target.Focus();
        }

        // Esc always cancels a capture, even a gamepad one (whose listener only sees the gamepad).
        if (rebind != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) {
            rebind.Cancel();
            return;
        }

        if (!InSettings || rebind != null || CoolingDown) return;

        // Gamepad shortcuts on the Controls page: bumpers switch player, Y resets the player.
        foreach (var pad in Gamepad.all) {
            if (pad.leftShoulder.wasPressedThisFrame) StepPlayer(-1);
            else if (pad.rightShoulder.wasPressedThisFrame) StepPlayer(1);
            else if (pad.buttonNorth.wasPressedThisFrame) ResetPlayer();
        }
    }

    private static bool IsShown(VisualElement element) {
        if (element?.panel == null) return false;
        for (var e = element; e != null; e = e.parent)
            if (e.ClassListContains("hidden")) return false;
        return true;
    }

    private static void FocusOnHover(Button button) => button.RegisterCallback<PointerEnterEvent>(_ => button.Focus());

    private void OnFocusIn(FocusInEvent evt) {
        if (evt.target is VisualElement element) lastFocused = element;
    }

    private void OnAnyButtonPress(InputControl control) {
        bool gamepad = control.device is Gamepad;
        if (gamepad) pressedPad = (Gamepad)control.device;
        if (gamepad == usingGamepad) {
            // Same kind of device, but maybe another brand: refresh A/Cross style names
            if (!gamepad || rebind != null) return;
            RefreshHints();
            if (InSettings) RefreshKeys();
            return;
        }
        usingGamepad = gamepad;
        RefreshHints();
        if (InSettings && rebind == null) RefreshKeys();
    }

    private void OnNavigationCancel(NavigationCancelEvent evt) {
        evt.StopImmediatePropagation();
        if (rebind != null || CoolingDown) return;
        if (InSettings) ShowHome();
    }

    private void OnNavigationSubmit(NavigationSubmitEvent evt) {
        if (rebind != null || CoolingDown) evt.StopImmediatePropagation();
    }

    // While listening, arrows/stick/d-pad are candidate bindings, not navigation.
    private void OnNavigationMove(NavigationMoveEvent evt) {
        if (rebind != null || CoolingDown) evt.StopImmediatePropagation();
    }

    private void Play() {
        play.SetEnabled(false);
        SceneManager.LoadScene(SceneNames.PlayerJoin);
    }

    private static void Quit() {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void ShowHome() {
        rebind?.Cancel();
        settings.AddToClassList("hidden");
        home.RemoveFromClassList("hidden");
        RefreshHints();
        controls.Focus();
    }

    private void ShowSettings() {
        home.AddToClassList("hidden");
        settings.RemoveFromClassList("hidden");
        SelectPlayer(player);
        // Start in the column of the device the menu is being driven with.
        var first = cells.Find(c => c.IsGamepad == usingGamepad);
        (first?.Button ?? (VisualElement)playerTabs[player]).Focus();
    }

    // ---- Hints ----

    private void RefreshHints() {
        // Gamepad hints use the same button badges as the table; keyboard hints use keycaps
        var pad = usingGamepad ? Pad : null;
        hints.Clear();
        if (rebind != null) {
            if (pad != null) Hint("Cancel", pad.startButton);
            else Hint("Cancel", "Esc");
        } else if (!InSettings) {
            if (pad != null) Hint("Select", pad.buttonSouth);
            else Hint("Select", "Enter");
        } else if (pad != null) {
            Hint("Change", pad.buttonSouth);
            Hint("Player", pad.leftShoulder, pad.rightShoulder);
            Hint("Reset", pad.buttonNorth);
            Hint("Back", pad.buttonEast);
        } else {
            Hint("Change", "Enter");
            Hint("Back", "Esc");
        }
    }

    private void Hint(string text, string key) {
        var cap = new Label(key);
        cap.AddToClassList("hint-key");
        hints.Add(cap);
        HintText(text);
    }

    private void Hint(string text, params ButtonControl[] buttons) {
        foreach (var button in buttons) {
            var badge = new GamepadButtonBadge();
            badge.AddToClassList("hint-badge");
            badge.SetControl(button);
            hints.Add(badge);
        }
        HintText(text);
    }

    private void HintText(string text) {
        var label = new Label(text);
        label.AddToClassList("hint-text");
        hints.Add(label);
    }

    // ---- Players and the bindings table ----

    private void StepPlayer(int step) {
        SelectPlayer((player + step + PlayerCount) % PlayerCount);
    }

    private void SelectPlayer(int index) {
        if (rebind != null) return;

        // The table is rebuilt below; keep focus on the same cell so switching players doesn't lose your place.
        int focusedCell = cells.FindIndex(c => c.Button == root.focusController?.focusedElement);

        player = index;
        for (int i = 0; i < PlayerCount; i++) playerTabs[i].EnableInClassList("selected", i == index);
        // Load this player's saved layouts (keyboard keys + their own gamepad layout)
        InputBindingPreferences.Apply(editableControls, player);
        // From here on the asset holds only this player's overrides

        bindings.Clear();
        cells.Clear();

        var head = new VisualElement();
        head.AddToClassList("table-head");
        head.Add(Spacer("col-label"));
        head.Add(ColumnHead($"KEYBOARD {player + 1}", $"{PlayerJoinManager.JoinKeyNames[player]} to join"));
        head.Add(ColumnHead($"GAMEPAD {player + 1}", $"{Ordinals[player]} pad to join"));
        bindings.Add(head);

        var card = AddCard("MOVEMENT");
        // Gamepad movement is fixed (stick + d-pad), shown as icons instead of an editable cell
        AddRow(card, "Up", "Move", "up", fixedDirection: Vector2.down);
        AddRow(card, "Down", "Move", "down", fixedDirection: Vector2.up);
        AddRow(card, "Left", "Move", "left", fixedDirection: Vector2.left);
        AddRow(card, "Right", "Move", "right", fixedDirection: Vector2.right);
        card = AddCard("ACTIONS");
        AddRow(card, "Jump", "Jump");
        AddRow(card, "Interact", "Interact");
        AddRow(card, "Leave console", "Back");

        RefreshKeys();
        RefreshHints();
        if (focusedCell >= 0 && focusedCell < cells.Count) cells[focusedCell].Button.Focus();
        status.text = "Keyboards and gamepads are numbered separately: a pad that joins first never changes anyone's keys. " +
                      "Changes save automatically.";
    }

    private static VisualElement Spacer(string cls) {
        var e = new VisualElement();
        e.AddToClassList(cls);
        return e;
    }

    // Which device the column is for, and how that device gets this number
    private static VisualElement ColumnHead(string text, string howToJoin) {
        var head = Spacer("col-head");
        var name = new Label(text);
        name.AddToClassList("col-name");
        var note = new Label(howToJoin);
        note.AddToClassList("col-note");
        head.Add(name);
        head.Add(note);
        return head;
    }

    private VisualElement AddCard(string title) {
        var card = Spacer("card");
        var label = new Label(title);
        label.AddToClassList("group-label");
        card.Add(label);
        bindings.Add(card);
        return card;
    }

    // One action: label, keyboard cell, and a gamepad cell (or, for movement, fixed stick/d-pad icons; the direction
    // is in UI space, y down)
    private void AddRow(VisualElement card, string label, string actionName, string partName = null, Vector2? fixedDirection = null) {
        var row = new VisualElement();
        row.AddToClassList("bind-row");
        var title = new Label(label);
        title.AddToClassList("bind-label");
        row.Add(title);
        row.Add(MakeCell(label, actionName, partName, isGamepad: false) ?? Spacer("col-cell"));
        row.Add(fixedDirection is Vector2 dir ? FixedGamepadCell(dir) : MakeCell(label, actionName, partName, isGamepad: true) ?? Spacer("col-cell"));
        card.Add(row);
    }

    private static VisualElement FixedGamepadCell(Vector2 direction) {
        var cell = Spacer("col-cell");
        cell.AddToClassList("fixed-cell");
        var pill = Spacer("glyph-pill");
        pill.Add(new GamepadGlyph(GamepadGlyph.Kind.Stick, direction));
        var or = new Label("/");
        or.AddToClassList("glyph-sep");
        pill.Add(or);
        pill.Add(new GamepadGlyph(GamepadGlyph.Kind.Dpad, direction));
        cell.Add(pill);
        return cell;
    }

    private VisualElement MakeCell(string label, string actionName, string partName, bool isGamepad) {
        var action = editableControls.FindActionMap("Gameplay", true).FindAction(actionName, true);
        var mask = InputBinding.MaskByGroup(isGamepad ? "Gamepad" : $"KeyboardP{player + 1}");
        mask.name = partName;
        int index = action.GetBindingIndex(mask);
        if (index < 0) return null;

        var cell = new Cell { Label = label, IsGamepad = isGamepad, Action = action, Index = index, Button = new Button() };
        cell.Button.AddToClassList("col-cell");
        cell.Button.AddToClassList("cell");
        cell.Button.clicked += () => BeginCapture(cell);
        FocusOnHover(cell.Button);
        if (isGamepad) {
            cell.Badge = new GamepadButtonBadge();
            cell.Button.Add(cell.Badge);
        } else {
            cell.Key = new Label();
            cell.Key.AddToClassList("keycap");
            cell.Button.Add(cell.Key);
        }
        cells.Add(cell);
        return cell.Button;
    }

    private void RefreshKeys() {
        foreach (var cell in cells) {
            if (!cell.IsGamepad) {
                cell.Key.text = DisplayName(cell);
                continue;
            }
            // Draw the button as it looks on the pad in use (or a generic pad when none is connected)
            string path = cell.Action.bindings[cell.Index].effectivePath;
            var control = Pad != null ? InputControlPath.TryFindControl(Pad, path) : null;
            if (control != null) cell.Badge.SetControl(control);
            else cell.Badge.SetControl(path.Substring(path.LastIndexOf('/') + 1), DisplayName(cell), null);
        }
    }

    private static void SetListening(Cell cell) {
        if (cell.IsGamepad) cell.Badge.SetText("...");
        else cell.Key.text = "...";
    }

    private string DisplayName(Cell cell) {
        // Gamepad bindings use the generic <Gamepad> layout; show the name printed on the pad in use.
        if (cell.IsGamepad && Pad != null) {
            var control = InputControlPath.TryFindControl(Pad, cell.Action.bindings[cell.Index].effectivePath);
            if (control != null) return GamepadButtonBadge.NameOf(control);
        }
        return cell.Action.GetBindingDisplayString(cell.Index);
    }

    // ---- Capture ----

    private void BeginCapture(Cell cell) {
        if (rebind != null || CoolingDown) return;
        bool gamepad = cell.IsGamepad;
        if (gamepad ? Gamepad.all.Count == 0 : Keyboard.current == null) {
            status.text = gamepad ? "Connect a gamepad to change buttons." : "Connect a keyboard to change keys.";
            return;
        }

        string previousPath = cell.Action.bindings[cell.Index].effectivePath;
        string previousOverride = cell.Action.bindings[cell.Index].overridePath;
        cell.Button.AddToClassList("listening");
        SetListening(cell);
        status.text = gamepad
            ? $"Press a gamepad button for {cell.Label} ({DeviceName(cell)})."
            : $"Press a new key for {cell.Label} ({DeviceName(cell)}).";

        rebind = cell.Action.PerformInteractiveRebinding(cell.Index).OnMatchWaitForAnother(0);
        if (gamepad) {
            rebind.WithExpectedControlType("Button")
                .WithCancelingThrough(GamepadCancelPath)
                // Save the generic path ("<Gamepad>/buttonSouth"), never a vendor-specific one
                .OnGeneratePath(control => $"<Gamepad>/{control.name}");
            foreach (string button in BindableGamepadButtons) rebind.WithControlsHavingToMatchPath($"<Gamepad>/{button}");
        } else {
            rebind.WithExpectedControlType("Key")
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithCancelingThrough("<Keyboard>/escape");
        }

        rebind.OnCancel(operation => EndCapture(operation, cell, "Nothing changed."))
            .OnComplete(operation => {
                string newPath = cell.Action.bindings[cell.Index].effectivePath;
                // Another player on the same keyboard has this key: keep the old one
                int owner = gamepad ? -1 : InputBindingPreferences.KeyOwner(editableControls, player, newPath);
                if (owner >= 0) {
                    string taken = $"{DisplayName(cell)} is used by Keyboard {owner + 1}. Nothing changed.";
                    SetOverride(cell, previousOverride);
                    EndCapture(operation, cell, taken);
                    return;
                }
                string message = $"{cell.Label} is now {DisplayName(cell)} on {DeviceName(cell)}.";
                // A gamepad has few buttons: swap with the action that already used it instead of doubling up.
                if (gamepad) {
                    foreach (var other in cells) {
                        if (other == cell || !other.IsGamepad || other.Action.bindings[other.Index].effectivePath != newPath) continue;
                        other.Action.ApplyBindingOverride(other.Index, previousPath);
                        message += $" {other.Label} moved to {DisplayName(other)}.";
                    }
                }
                InputBindingPreferences.Save(editableControls, player);
                EndCapture(operation, cell, message);
            });
        usingGamepad = gamepad;
        rebind.Start();
        RefreshHints();
    }

    private void EndCapture(InputActionRebindingExtensions.RebindingOperation operation, Cell cell, string message) {
        rebind = null;
        operation.Dispose();
        captureEndedAt = Time.unscaledTime;
        cell.Button.RemoveFromClassList("listening");
        RefreshKeys();
        status.text = message;
        RefreshHints();
    }

    private static void SetOverride(Cell cell, string path) {
        if (path == null) cell.Action.RemoveBindingOverride(cell.Index);
        else cell.Action.ApplyBindingOverride(cell.Index, path);
    }

    private void ResetPlayer() {
        if (rebind != null) return;
        var previous = cells.ConvertAll(c => c.Action.bindings[c.Index].overridePath);
        editableControls.RemoveAllBindingOverrides();

        // Someone else may have taken a default key in the meantime: those cells keep their current key
        var kept = new List<string>();
        for (int i = 0; i < cells.Count; i++) {
            var cell = cells[i];
            if (cell.IsGamepad || previous[i] == null) continue;
            if (InputBindingPreferences.KeyOwner(editableControls, player, cell.Action.bindings[cell.Index].effectivePath) < 0) continue;
            SetOverride(cell, previous[i]);
            kept.Add(cell.Label);
        }

        InputBindingPreferences.Save(editableControls, player);
        RefreshKeys();
        status.text = $"Player {player + 1} is back to the default keys and buttons" +
                      (kept.Count == 0 ? "." : $", except {string.Join(", ", kept)}: another keyboard uses the default key.");
    }
}

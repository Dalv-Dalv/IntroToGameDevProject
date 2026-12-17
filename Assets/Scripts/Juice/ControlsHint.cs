using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// First-level controls help, on both sides of the hull bar (elements in UI/Juice/ShipHud.uxml). Added by JuiceCoordinator to the HUD.
// Left: one line per diver with their own keys. Right: what Interact does at each kind of station, the part nobody guesses.
// Every entry goes away as soon as it has been done, and the rest after `showTime`. An action the crew hasn't done yet comes back
// once, for `reminderTime`, when somebody first sits down at its station.
// What was learned is remembered until Play stops, so restarting the level doesn't teach it again.
public class ControlsHint : MonoBehaviour {
    const float StartDelay = 0.8f;

    [SerializeField] float showTime = 12f;
    [SerializeField] float reminderTime = 7f;
    [SerializeField] float fadeTime = 0.45f;

    enum Verb { Boost, Pulse, Fire }

    class Entry {
        public VisualElement element;
        public Label key;
        public float alpha, until;  // shown until this time (Time.time, so a pause doesn't use it up)
        public bool done;
        public bool Wanted(float now) => !done && now < until;
    }

    class Diver {
        public CrewJuice crew;
        public VisualElement row;
        public InputAction move;
        public Entry moveHint, useHint, leaveHint;
    }

    static bool[] learned = new bool[3];

    readonly Entry[] verbs = new Entry[3];
    readonly bool[] reminded = new bool[3];
    readonly List<Diver> divers = new();
    VisualElement crewSide;
    float startTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => learned = new bool[3];

    void Start() {
        var root = GetComponent<UIDocument>().rootVisualElement;
        crewSide = root?.Q("hint-crew");
        if (crewSide == null) { enabled = false; return; }
        startTime = Time.time;
        Setup(Verb.Boost, root.Q("hint-boost"), JuiceSprites.Shape.Helm);
        Setup(Verb.Pulse, root.Q("hint-pulse"), JuiceSprites.Shape.Shield);
        Setup(Verb.Fire, root.Q("hint-fire"), JuiceSprites.Shape.Aim);

        MovementModule.AnyBoosted += HandleBoosted;
        ShieldModule.AnyPulsed += HandlePulsed;
        WeaponFire.AnyFired += HandleFired;
        SpaceshipController.AnyOccupied += HandleOccupied;
        SpaceshipController.AnyReleased += HandleReleased;
    }

    void OnDestroy() {
        MovementModule.AnyBoosted -= HandleBoosted;
        ShieldModule.AnyPulsed -= HandlePulsed;
        WeaponFire.AnyFired -= HandleFired;
        SpaceshipController.AnyOccupied -= HandleOccupied;
        SpaceshipController.AnyReleased -= HandleReleased;
    }

    void Setup(Verb verb, VisualElement element, JuiceSprites.Shape icon) {
        element.Q(className: "hint__icon").style.backgroundImage = new StyleBackground(JuiceSprites.Get(icon));
        verbs[(int)verb] = new Entry { element = element, until = startTime + StartDelay + showTime, done = learned[(int)verb] };
    }

    // ---------- What the crew does ----------

    void HandleBoosted(MovementModule m, Vector2 dir) => Learn(Verb.Boost);
    void HandlePulsed(ShieldModule s) => Learn(Verb.Pulse);
    void HandleFired(WeaponFire w, Projectile p) => Learn(Verb.Fire);

    void Learn(Verb verb) {
        learned[(int)verb] = true;
        verbs[(int)verb].done = true;
    }

    void HandleOccupied(SpaceshipController console, PlayerInteract player) {
        var diver = divers.Find(d => d.crew != null && d.crew.Interact == player);
        if (diver != null) {
            diver.useHint.done = true;
            // Now they need the way out
            if (!diver.leaveHint.done) diver.leaveHint.until = Time.time + reminderTime;
        }
        int verb = console.Module switch { MovementModule => 0, ShieldModule => 1, WeaponFire => 2, _ => -1 };
        if (verb < 0 || verbs[verb].done || reminded[verb]) return;
        reminded[verb] = true;
        verbs[verb].until = Mathf.Max(verbs[verb].until, Time.time + reminderTime);
    }

    void HandleReleased(SpaceshipController console, PlayerInteract player) {
        var diver = divers.Find(d => d.crew != null && d.crew.Interact == player);
        if (diver != null) diver.leaveHint.done = true;
    }

    // ---------- Per frame ----------

    void Update() {
        if (Time.time < startTime + StartDelay) return;
        for (int i = 0; i < CrewJuice.All.Count; i++) {
            var crew = CrewJuice.All[i];
            if (crew != null && crew.Input != null && !Knows(crew)) AddDiver(crew);
        }
        float now = Time.time, step = Time.deltaTime / fadeTime;
        bool playing = LevelGate.IsPlaying && JuiceCoordinator.ControlsHintOn;

        for (int i = divers.Count - 1; i >= 0; i--) {
            var d = divers[i];
            if (d.crew == null) {
                d.row.RemoveFromHierarchy();
                divers.RemoveAt(i);
                continue;
            }
            // The cached names, so a rebind shows at once. The same string again costs nothing
            d.moveHint.key.text = d.crew.MoveLabel;
            d.useHint.key.text = d.crew.InteractLabel;
            d.leaveHint.key.text = d.crew.BackLabel;
            if (d.move != null && d.move.enabled && d.move.ReadValue<Vector2>().sqrMagnitude > 0.2f) d.moveHint.done = true;
            bool any = Fade(d.moveHint, playing, now, step);
            any |= Fade(d.useHint, playing, now, step);
            any |= Fade(d.leaveHint, playing, now, step);
            d.row.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
        }
        foreach (var v in verbs) Fade(v, playing, now, step);
    }

    bool Knows(CrewJuice crew) {
        foreach (var d in divers) if (d.crew == crew) return true;
        return false;
    }

    static bool Fade(Entry e, bool playing, float now, float step) {
        e.alpha = Mathf.MoveTowards(e.alpha, playing && e.Wanted(now) ? 1f : 0f, step);
        e.element.style.opacity = e.alpha;
        e.element.style.display = e.alpha > 0f ? DisplayStyle.Flex : DisplayStyle.None;
        // Slides down and out, the same way for a done entry and a timed out one
        e.element.style.translate = new Translate(0f, (1f - Mathf.SmoothStep(0f, 1f, e.alpha)) * 14f);
        return e.alpha > 0f;
    }

    void AddDiver(CrewJuice crew) {
        var row = new VisualElement();
        row.AddToClassList("hint-row");
        var dot = new VisualElement();
        dot.AddToClassList("hint-dot");
        dot.style.backgroundColor = crew.Color;
        row.Add(dot);
        float until = Time.time + showTime;
        divers.Add(new Diver {
            crew = crew, row = row, move = crew.Input.actions["Move"],
            moveHint = AddKey(row, "MOVE", crew.Color, until),
            useHint = AddKey(row, "USE", crew.Color, until),
            leaveHint = AddKey(row, "LEAVE", crew.Color, 0f), // appears when they sit down
        });
        crewSide.Add(row);
    }

    static Entry AddKey(VisualElement row, string verb, Color color, float until) {
        var element = new VisualElement();
        element.AddToClassList("hint");
        var cap = new Label();
        cap.AddToClassList("hint__key");
        cap.style.borderTopColor = cap.style.borderBottomColor = cap.style.borderLeftColor = cap.style.borderRightColor = color;
        var label = new Label(verb);
        label.AddToClassList("hint__verb");
        element.Add(cap);
        element.Add(label);
        row.Add(element);
        return new Entry { element = element, key = cap, until = until };
    }

    // ---------- Key names ----------

    static bool IsPad(string scheme) => !string.IsNullOrEmpty(scheme) && scheme.Contains("Gamepad");

    // The key or button this player really uses, after rebinding: "E". On a pad, with the brand's own name: "RT", "R2", "CROSS"
    public static string KeyLabel(PlayerInput player, string actionName) {
        var action = player.actions[actionName];
        string scheme = player.currentControlScheme;
        int i = action.GetBindingIndex(InputBinding.MaskByGroup(scheme));
        if (i < 0) return "";
        var control = IsPad(scheme) ? PadControl(player, action, i) : null;
        return Short(control != null ? GamepadButtonBadge.NameOf(control) : action.GetBindingDisplayString(i));
    }

    static InputControl PadControl(PlayerInput player, InputAction action, int binding) =>
        player.devices.Count > 0 ? InputControlPath.TryFindControl(player.devices[0], action.bindings[binding].effectivePath) : null;

    // The four move keys in the order up, left, down, right: "WASD", "UP A S D". On a pad, the stick: "L STICK"
    public static string MoveKeys(PlayerInput player) {
        var move = player.actions["Move"];
        string scheme = player.currentControlScheme;
        if (IsPad(scheme)) {
            int stick = move.GetBindingIndex(InputBinding.MaskByGroup(scheme));
            if (stick < 0) return "";
            var control = PadControl(player, move, stick);
            return Short(control != null ? control.displayName : move.GetBindingDisplayString(stick));
        }
        var keys = new List<string>();
        bool arrows = true, letters = true;
        foreach (string part in new[] { "up", "left", "down", "right" }) {
            var mask = InputBinding.MaskByGroup(scheme);
            mask.name = part;
            int i = move.GetBindingIndex(mask);
            if (i < 0) continue;
            keys.Add(Short(move.GetBindingDisplayString(i)));
            arrows &= move.bindings[i].effectivePath == $"<Keyboard>/{part}Arrow";
            letters &= keys[^1].Length == 1;
        }
        string all = string.Join(letters ? "" : " ", keys);
        return arrows ? "ARROWS" : all.Length > 16 ? "MOVE KEYS" : all;
    }

    // "Right Shift" -> "R SHIFT", so a row of long names stays clear of the hull bar
    static string Short(string label) =>
        label.Trim().ToUpperInvariant().Replace("LEFT ", "L ").Replace("RIGHT ", "R ").Replace("NUMPAD ", "NUM ");
}

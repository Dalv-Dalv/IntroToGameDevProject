using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// The join screen's four diver cards (UI/Juice/Lobby.uxml + .uss), added by MenuStage. Only shows what PlayerRoster holds:
// an empty card offers a way to join that is still free, a taken one gets the diver's colour, portrait and keys.
public class LobbyCards : MonoBehaviour {
    const int Slots = 4;

    // PlayerJoinManager's join keys
    static readonly (string scheme, string key)[] JoinKeys = { ("KeyboardP1", "SPACE"), ("KeyboardP2", "ENTER"), ("KeyboardP3", "R SHIFT"), ("KeyboardP4", "NUM ENTER") };

    class Card {
        public VisualElement root, portrait, eyes;
        public Label name, key, verb, move, use;
        public float blink;
        public bool taken;
    }

    readonly Card[] cards = new Card[Slots];
    PanelSettings panel;
    VisualElement start, startKeys;
    Label waiting;
    int shown = -1;

    public void Build(PanelSettings source, VisualTreeAsset layout) {
        JoinScreenController.ShowText = false;
        panel = Instantiate(source);
        panel.name = "LobbyPanel (runtime)";
        var go = new GameObject("LobbyUI");
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        var document = go.AddComponent<UIDocument>();
        document.panelSettings = panel;
        document.visualTreeAsset = layout;
        go.SetActive(true);

        var root = document.rootVisualElement;
        root.style.position = Position.Absolute;
        root.style.left = root.style.top = root.style.right = root.style.bottom = 0f;
        start = root.Q("start");
        startKeys = root.Q("start-keys");
        waiting = root.Q<Label>("waiting");
        var row = root.Q("cards");
        for (int i = 0; i < Slots; i++) {
            cards[i] = BuildCard();
            row.Add(cards[i].root);
        }
    }

    void OnDestroy() {
        JoinScreenController.ShowText = true;
        if (panel != null) Destroy(panel);
    }

    static Card BuildCard() {
        var c = new Card { root = Box("card"), portrait = Box("portrait"), eyes = Box("portrait__part"), blink = Random.Range(1f, 4f) };
        var helmet = Box("portrait__part");
        helmet.name = "helmet";
        helmet.style.backgroundImage = new StyleBackground(JuiceSprites.Get(JuiceSprites.Shape.Helmet));
        var visor = Box("portrait__visor");
        visor.style.backgroundImage = new StyleBackground(JuiceSprites.Get(JuiceSprites.Shape.Visor));
        for (int i = 0; i < 2; i++) {
            var eye = Box("portrait__eye");
            eye.style.backgroundImage = new StyleBackground(JuiceSprites.Get(JuiceSprites.Shape.Eye));
            eye.style.left = Length.Percent(i == 0 ? 33f : 52f);
            c.eyes.Add(eye);
        }
        c.portrait.Add(helmet);
        c.portrait.Add(visor);
        c.portrait.Add(c.eyes);

        var text = Box("card__text");
        c.name = Text("", "card__name");
        var join = Box("card__row");
        c.key = Text("", "key");
        c.verb = Text("JOIN", "card__verb");
        join.Add(c.key);
        join.Add(c.verb);
        var keys = Box("card__row");
        keys.AddToClassList("card__keys");
        c.move = Text("", "key");
        c.use = Text("", "key");
        keys.Add(c.move);
        keys.Add(Text("MOVE", "card__verb"));
        keys.Add(c.use);
        keys.Add(Text("USE", "card__verb"));
        text.Add(c.name);
        text.Add(join);
        text.Add(keys);
        c.root.Add(c.portrait);
        c.root.Add(text);
        return c;
    }

    static VisualElement Box(string style) {
        var e = new VisualElement { pickingMode = PickingMode.Ignore };
        e.AddToClassList(style);
        return e;
    }

    static Label Text(string text, string style) {
        var l = new Label(text) { pickingMode = PickingMode.Ignore };
        l.AddToClassList(style);
        return l;
    }

    void Update() {
        if (shown != PlayerRoster.Count) Refresh();
        for (int i = 0; i < Slots; i++) {
            var c = cards[i];
            c.blink -= Time.unscaledDeltaTime;
            if (c.blink < -0.12f) c.blink = Random.Range(1.6f, 4.6f);
            c.eyes.style.scale = new Scale(new Vector3(1f, c.blink < 0f ? 0.1f : 1f, 1f));
        }
        float breathe = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 4f);
        start.style.opacity = PlayerRoster.Count > 0 ? 0.75f + 0.25f * breathe : 0f;
    }

    void Refresh() {
        bool first = shown < 0;
        shown = PlayerRoster.Count;
        int free = 0;
        startKeys.Clear();
        for (int i = 0; i < Slots; i++) {
            var c = cards[i];
            bool taken = i < shown;
            c.root.EnableInClassList("card--taken", taken);
            c.name.text = taken ? $"DIVER {i + 1}" : "EMPTY SUIT";
            if (!taken) {
                // The next way in that nobody uses yet
                while (free < JoinKeys.Length && PlayerRoster.UsesScheme(JoinKeys[free].scheme)) free++;
                c.key.text = free < JoinKeys.Length ? JoinKeys[free].key : "START";
                free++;
                SetAccent(c, new Color(0.35f, 0.62f, 0.66f));
                continue;
            }
            Color color = CrewJuice.Palette[i % CrewJuice.Palette.Length];
            SetAccent(c, color);
            var player = FindPlayer(PlayerRoster.Entries[i]);
            string scheme = PlayerRoster.Entries[i].controlScheme;
            c.move.text = player != null ? ControlsHint.MoveKeys(player.actions, scheme) : "";
            c.use.text = player != null ? ControlsHint.KeyLabel(player.actions["Interact"], scheme, ControlsHint.PadLabel(player.actions["Interact"], PlayerRoster.Entries[i].device)) : "";
            var cap = Text(c.use.text, "key");
            Outline(cap, color);
            startKeys.Add(cap);
            if (!c.taken && !first) Splash(color);
            c.taken = true;
        }
        waiting.style.display = shown == 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    static PlayerInput FindPlayer(RosterEntry entry) {
        foreach (var p in PlayerInput.all) if (p.currentControlScheme == entry.controlScheme && (p.devices.Count == 0 || p.devices[0] == entry.device)) return p;
        return null;
    }

    static void SetAccent(Card c, Color color) {
        c.portrait.Q("helmet").style.unityBackgroundImageTintColor = color;
        foreach (var eye in c.eyes.Children()) eye.style.unityBackgroundImageTintColor = Color.Lerp(color, Color.white, 0.75f);
        c.root.style.borderTopColor = color;
        Outline(c.key, color);
        Outline(c.move, color);
        Outline(c.use, color);
    }

    static void Outline(VisualElement e, Color color) {
        e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = color;
    }

    // The newcomer drops into the cabin (PlayerAndSpaceshipSync's spawn point)
    static void Splash(Color color) {
        var ship = MenuStage.Ship;
        if (ship == null) return;
        Vector2 at = ship.position + new Vector3(0f, 1.9f, 0f);
        JuiceVfx.GlowRing(at, 0.4f, 3.4f, JuiceVfx.Hdr(color, 2f), 0.5f);
        JuiceVfx.ShipBurst(at, Vector2.zero, 360f, 18, 12f, color, 0.45f, 0.6f, ship);
        JuiceVfx.Bubbles(at, 10, 1f, 0.6f);
        JuiceAudio.PlaySteady(Sfx.Spawn, null, 0.9f);
        JuiceAudio.PlaySteady(Sfx.ConsoleIn, null, 0.9f);
    }
}

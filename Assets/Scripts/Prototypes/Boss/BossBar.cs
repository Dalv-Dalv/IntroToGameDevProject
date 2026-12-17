using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// The boss's name, one pip per node and the core's health, at the top of the screen. Added to ShipHud's panel, styled in
// UI/Juice/Prototype.uss.
[RequireComponent(typeof(Leviathan))]
public class BossBar : MonoBehaviour {
    [SerializeField] string title = "ABYSSAL LEVIATHAN";
    [SerializeField] StyleSheet style;

    Leviathan boss;
    VisualElement root, fill, chunk;
    Label hint;
    readonly List<(VisualElement pip, LeviathanPart part)> pips = new();
    float shown = 1f;

    void Start() {
        boss = GetComponent<Leviathan>();
        if (ShipHud.Instance == null) { enabled = false; return; }
        var screen = ShipHud.Instance.GetComponent<UIDocument>().rootVisualElement;
        root = Box("boss");
        root.styleSheets.Add(style);
        var name = new Label(title) { pickingMode = PickingMode.Ignore };
        name.AddToClassList("boss__name");
        root.Add(name);
        var row = Box("boss__pips");
        foreach (var p in boss.Parts) {
            if (p.kind != LeviathanPart.Kind.Node) continue;
            var pip = Box("boss__pip");
            var level = Box("boss__pip-fill");
            pip.Add(level);
            row.Add(pip);
            pips.Add((level, p));
        }
        root.Add(row);
        var bar = Box("boss__bar");
        chunk = Box("boss__chunk");
        fill = Box("boss__fill");
        bar.Add(chunk);
        bar.Add(fill);
        root.Add(bar);
        hint = new Label { pickingMode = PickingMode.Ignore };
        hint.AddToClassList("boss__hint");
        root.Add(hint);
        screen.Add(root);
    }

    static VisualElement Box(string style) {
        var e = new VisualElement { pickingMode = PickingMode.Ignore };
        e.AddToClassList(style);
        return e;
    }

    void Update() {
        if (root == null || boss == null) return;
        foreach (var (pip, part) in pips) pip.style.height = Length.Percent(part != null && part.Health != null ? 100f * part.Health.Health / part.Health.MaxHealth : 0f);
        float hp = boss.Head != null ? boss.Head.Health.Health / boss.Head.Health.MaxHealth : 0f;
        shown = Mathf.Lerp(shown, hp, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime));
        fill.style.width = Length.Percent(hp * 100f);
        chunk.style.width = Length.Percent(shown * 100f);
        bool core = boss.CoreOpen && boss.Stage != Leviathan.Phase.Dying;
        root.EnableInClassList("boss--open", core);
        root.EnableInClassList("boss--locked", !core && boss.Stage != Leviathan.Phase.Exposed);
        hint.text = boss.Stage switch {
            Leviathan.Phase.Dying => "",
            _ when core => "THE CORE IS OPEN - EVERYONE FIRE",
            _ when boss.Action == Leviathan.Move.Aim => "LEAVE THE LANE, OR FACE IT WITH THE SHIELD",
            Leviathan.Phase.Hunt => "BREAK THE GLOWING NODES, REFLECT THE ORBS",
            Leviathan.Phase.Fury => "IT CHARGES NOW",
            _ => "WAIT FOR THE CHARGE, THEN HIT THE CORE",
        };
        root.style.opacity = boss.Stage == Leviathan.Phase.Dying ? Mathf.MoveTowards(root.resolvedStyle.opacity, 0f, Time.unscaledDeltaTime) : 1f;
    }

    void OnDestroy() => root?.RemoveFromHierarchy();
}

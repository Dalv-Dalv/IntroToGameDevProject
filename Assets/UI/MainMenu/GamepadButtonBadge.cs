using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// Match each badge to the button shape and label used by the connected pad.
public sealed class GamepadButtonBadge : VisualElement {
    private enum Family { Xbox, PlayStation, Nintendo }
    private enum Shape { None, Cross, Circle, Square, Triangle }

    private static readonly Color XboxA = new(0.42f, 0.78f, 0.36f);
    private static readonly Color XboxB = new(0.91f, 0.36f, 0.30f);
    private static readonly Color XboxX = new(0.30f, 0.58f, 0.95f);
    private static readonly Color XboxY = new(0.96f, 0.78f, 0.25f);
    private static readonly Color PsCross = new(0.53f, 0.71f, 0.95f);
    private static readonly Color PsCircle = new(1f, 0.42f, 0.42f);
    private static readonly Color PsSquare = new(0.93f, 0.58f, 0.84f);
    private static readonly Color PsTriangle = new(0.30f, 0.83f, 0.66f);
    private static readonly Color Neutral = new(0.91f, 1f, 0.98f); // no brand colour: MainMenu.uss colours the badge

    private readonly Label text;
    private readonly VisualElement symbol;
    private Shape shape;
    private Color color = Neutral;

    // The pad's label for this button, also shown as a tooltip.
    public string ButtonName { get; private set; }

    public GamepadButtonBadge() {
        AddToClassList("pad-badge");
        pickingMode = PickingMode.Ignore;
        text = new Label { pickingMode = PickingMode.Ignore };
        text.AddToClassList("pad-badge-text");
        symbol = new VisualElement { pickingMode = PickingMode.Ignore };
        symbol.AddToClassList("pad-badge-symbol");
        symbol.generateVisualContent += DrawSymbol;
        Add(text);
        Add(symbol);
    }

    // Show a placeholder while listening for a button.
    public void SetText(string value) {
        ButtonName = value;
        Apply("pad-other", value, Shape.None, Neutral);
    }

    // The name printed on the pad: "RT", "R2", "Cross". The one place for it, the in-level key hints use it too
    public static string NameOf(InputControl control) => control.shortDisplayName ?? control.name switch {
        "leftStickPress" => "LS",
        "rightStickPress" => "RS",
        _ => control.displayName,
    };

    // Use the active pad so names and shapes match its layout.
    public void SetControl(InputControl control) => SetControl(control.name, NameOf(control), control.device);

    // A null device uses the generic gamepad style.
    public void SetControl(string controlName, string name, InputDevice device) {
        var family = FamilyOf(device);
        ButtonName = name;
        tooltip = name;
        switch (controlName) {
            case "buttonSouth": Face(family, name, Shape.Cross, XboxA, PsCross); break;
            case "buttonEast": Face(family, name, Shape.Circle, XboxB, PsCircle); break;
            case "buttonWest": Face(family, name, Shape.Square, XboxX, PsSquare); break;
            case "buttonNorth": Face(family, name, Shape.Triangle, XboxY, PsTriangle); break;
            case "leftShoulder":
            case "rightShoulder":
                Apply("pad-shoulder", name, Shape.None, Neutral);
                break;
            case "leftTrigger":
            case "rightTrigger":
                Apply("pad-trigger", name, Shape.None, Neutral);
                break;
            default:
                Apply("pad-other", name, Shape.None, Neutral);
                break;
        }
    }

    private void Face(Family family, string name, Shape psShape, Color xboxColor, Color psColor) {
        if (family == Family.PlayStation) Apply("pad-face", "", psShape, psColor);
        // Nintendo face-button labels use different positions.
        else Apply("pad-face", name, Shape.None, family == Family.Xbox ? xboxColor : Neutral);
    }

    private void Apply(string kind, string label, Shape newShape, Color newColor) {
        foreach (var cls in new[] { "pad-face", "pad-shoulder", "pad-trigger", "pad-other" })
            EnableInClassList(cls, cls == kind);
        text.text = label;
        bool branded = newColor != Neutral;
        text.style.color = branded ? new StyleColor(newColor) : new StyleColor(StyleKeyword.Null);
        text.style.display = newShape == Shape.None ? DisplayStyle.Flex : DisplayStyle.None;
        symbol.style.display = newShape == Shape.None ? DisplayStyle.None : DisplayStyle.Flex;
        style.borderTopColor = style.borderBottomColor = style.borderLeftColor = style.borderRightColor =
            branded ? new StyleColor(newColor * new Color(1f, 1f, 1f, 0.7f)) : new StyleColor(StyleKeyword.Null);
        shape = newShape;
        color = newColor;
        symbol.MarkDirtyRepaint();
    }

    private static Family FamilyOf(InputDevice device) {
        if (device == null) return Family.Xbox;
        if (InputSystem.IsFirstLayoutBasedOnSecond(device.layout, "DualShockGamepad")) return Family.PlayStation;
        if (device.layout.Contains("Switch")) return Family.Nintendo;
        return Family.Xbox;
    }

    private void DrawSymbol(MeshGenerationContext context) {
        var r = symbol.contentRect;
        float s = Mathf.Min(r.width, r.height) * 0.5f;
        if (s <= 0f || shape == Shape.None) return;
        var c = r.center;
        var p = context.painter2D;
        p.strokeColor = color;
        p.lineWidth = Mathf.Max(1.5f, s * 0.24f);
        p.lineCap = LineCap.Round;
        p.lineJoin = LineJoin.Round;
        p.BeginPath();
        switch (shape) {
            case Shape.Cross:
                p.MoveTo(c + new Vector2(-s, -s) * 0.8f);
                p.LineTo(c + new Vector2(s, s) * 0.8f);
                p.MoveTo(c + new Vector2(s, -s) * 0.8f);
                p.LineTo(c + new Vector2(-s, s) * 0.8f);
                break;
            case Shape.Circle:
                p.Arc(c, s * 0.85f, 0, 360);
                break;
            case Shape.Square:
                p.MoveTo(c + new Vector2(-s, -s) * 0.78f);
                p.LineTo(c + new Vector2(s, -s) * 0.78f);
                p.LineTo(c + new Vector2(s, s) * 0.78f);
                p.LineTo(c + new Vector2(-s, s) * 0.78f);
                p.ClosePath();
                break;
            case Shape.Triangle:
                p.MoveTo(c + new Vector2(0f, -s * 0.9f));
                p.LineTo(c + new Vector2(s * 0.95f, s * 0.75f));
                p.LineTo(c + new Vector2(-s * 0.95f, s * 0.75f));
                p.ClosePath();
                break;
        }
        p.Stroke();
    }
}

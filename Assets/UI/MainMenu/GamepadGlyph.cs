using UnityEngine;
using UnityEngine.UIElements;

// Draw fixed gamepad movement bindings without texture assets.
public sealed class GamepadGlyph : VisualElement {
    public enum Kind { Stick, Dpad }

    // The deep-sea palette of MainMenu.uss
    private static readonly Color Muted = new(0.22f, 0.45f, 0.48f);     // #38737a
    private static readonly Color Light = new(0.91f, 1f, 0.98f);        // #e9fffb
    private static readonly Color Accent = new(0.15f, 1f, 0.85f);       // #26ffd9

    private readonly Kind kind;
    private readonly Vector2 direction; // UI space: y down

    public GamepadGlyph(Kind kind, Vector2 direction) {
        this.kind = kind;
        this.direction = direction.normalized;
        AddToClassList("glyph");
        pickingMode = PickingMode.Ignore;
        generateVisualContent += Draw;
    }

    private void Draw(MeshGenerationContext context) {
        var rect = contentRect;
        float size = Mathf.Min(rect.width, rect.height);
        if (size <= 0f) return;
        var center = rect.center;
        var painter = context.painter2D;
        if (kind == Kind.Stick) DrawStick(painter, center, size * 0.5f);
        else DrawDpad(painter, center, size * 0.5f);
    }

    // Highlight the pushed side of the stick.
    private void DrawStick(Painter2D painter, Vector2 center, float radius) {
        float ring = radius - 1.5f;
        painter.lineWidth = 2f;
        painter.strokeColor = Muted;
        painter.BeginPath();
        painter.Arc(center, ring, 0, 360);
        painter.Stroke();

        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        painter.lineWidth = 3f;
        painter.lineCap = LineCap.Round;
        painter.strokeColor = Accent;
        painter.BeginPath();
        painter.Arc(center, ring, angle - 40f, angle + 40f);
        painter.Stroke();

        painter.fillColor = Light;
        painter.BeginPath();
        painter.Arc(center + direction * radius * 0.3f, radius * 0.45f, 0, 360);
        painter.Fill();
    }

    // Highlight the arm matching the direction.
    private void DrawDpad(Painter2D painter, Vector2 center, float radius) {
        float arm = radius * 0.72f;       // arm width
        float half = arm * 0.5f;
        float reach = radius - 1f;         // center to arm tip

        painter.fillColor = Muted;
        FillRect(painter, center.x - half, center.y - reach, arm, reach * 2f);
        FillRect(painter, center.x - reach, center.y - half, reach * 2f, arm);

        painter.fillColor = Accent;
        if (direction.y < -0.5f) FillRect(painter, center.x - half, center.y - reach, arm, reach - half);
        else if (direction.y > 0.5f) FillRect(painter, center.x - half, center.y + half, arm, reach - half);
        else if (direction.x < -0.5f) FillRect(painter, center.x - reach, center.y - half, reach - half, arm);
        else if (direction.x > 0.5f) FillRect(painter, center.x + half, center.y - half, reach - half, arm);
    }

    private static void FillRect(Painter2D painter, float x, float y, float w, float h) {
        painter.BeginPath();
        painter.MoveTo(new Vector2(x, y));
        painter.LineTo(new Vector2(x + w, y));
        painter.LineTo(new Vector2(x + w, y + h));
        painter.LineTo(new Vector2(x, y + h));
        painter.ClosePath();
        painter.Fill();
    }
}

using UnityEngine;
using UnityEngine.UIElements;

// Draw fixed gamepad movement bindings without texture assets.
public sealed class GamepadGlyph : VisualElement {
    public enum Kind { Stick, Dpad }

    private static readonly Color Muted = new(0.43f, 0.39f, 0.63f);     // #6d64a0
    private static readonly Color Dim = new(0.43f, 0.39f, 0.63f);       // #6d64a0 (on the #1f1a3d pill)
    private static readonly Color Light = new(0.91f, 0.89f, 1f);        // #e9e4ff
    private static readonly Color Gold = new(1f, 0.81f, 0.35f);         // #ffcf5a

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
        painter.strokeColor = Gold;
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

        painter.fillColor = Dim;
        FillRect(painter, center.x - half, center.y - reach, arm, reach * 2f);
        FillRect(painter, center.x - reach, center.y - half, reach * 2f, arm);

        painter.fillColor = Gold;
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

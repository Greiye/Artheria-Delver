using System.Linq;
using Godot;

public partial class ControllerInputVisualizer : Control
{
    private static readonly string[] Actions =
    [
        "prime_stance", "spin_modifier", "flow", "roll", "jump", "dash",
        "precision_mode", "camera_mod", "freerun", "flip",
    ];

    private static readonly Color Panel = new(0.03f, 0.05f, 0.08f, 0.88f);
    private static readonly Color Accent = new(0.35f, 0.85f, 0.9f);
    private Vector2 _left, _right;
    private float _leftTrigger, _rightTrigger;
    private Font _font;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(330f, 198f);
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        OffsetLeft = -346f;
        OffsetRight = -16f;
        OffsetTop = 16f;
        OffsetBottom = 214f;
        MouseFilter = MouseFilterEnum.Ignore;
        _font = ThemeDB.FallbackFont;
        Visible = false;
        SetProcess(false);
    }

    public void SetDisplayed(bool displayed)
    {
        if (Visible == displayed) return;
        Visible = displayed;
        SetProcess(displayed);
    }

    public override void _Process(double delta)
    {
        var pads = Input.GetConnectedJoypads();
        int device = pads.Count > 0 ? pads[0] : -1;
        _left = device < 0 ? Vector2.Zero : new Vector2(Input.GetJoyAxis(device, JoyAxis.LeftX), Input.GetJoyAxis(device, JoyAxis.LeftY));
        _right = device < 0 ? Vector2.Zero : new Vector2(Input.GetJoyAxis(device, JoyAxis.RightX), Input.GetJoyAxis(device, JoyAxis.RightY));
        _leftTrigger = device < 0 ? 0f : Mathf.Clamp(Input.GetJoyAxis(device, JoyAxis.TriggerLeft), 0f, 1f);
        _rightTrigger = device < 0 ? 0f : Mathf.Clamp(Input.GetJoyAxis(device, JoyAxis.TriggerRight), 0f, 1f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Panel);
        DrawString(_font, new Vector2(12f, 20f), "CONTROLLER INPUT", HorizontalAlignment.Left, -1f, 14, Colors.White);
        Stick(new Vector2(68f, 73f), _left, "L");
        Stick(new Vector2(163f, 73f), _right, "R");
        Trigger(new Vector2(222f, 52f), _leftTrigger, "LT");
        Trigger(new Vector2(222f, 94f), _rightTrigger, "RT");
        string active = string.Join("  ", Actions.Where(a => InputMap.HasAction(a) && Input.IsActionPressed(a)).Select(a => $"[{a.Replace('_', ' ').ToUpperInvariant()}]"));
        DrawString(_font, new Vector2(12f, 145f), active.Length == 0 ? "Buttons: -" : active, HorizontalAlignment.Left, 308f, 12, Accent);
        DrawString(_font, new Vector2(12f, 176f), Input.GetConnectedJoypads().Count == 0 ? "No controller detected" : Input.GetJoyName(Input.GetConnectedJoypads()[0]), HorizontalAlignment.Left, 308f, 11, new Color(1f, 1f, 1f, 0.65f));
    }

    private void Stick(Vector2 center, Vector2 value, string label)
    {
        DrawCircle(center, 28f, new Color(1f, 1f, 1f, 0.08f));
        DrawArc(center, 28f, 0f, Mathf.Tau, 32, new Color(1f, 1f, 1f, 0.4f), 1.5f, true);
        DrawLine(center, center + value.LimitLength(1f) * 24f, Accent, 2f, true);
        DrawCircle(center + value.LimitLength(1f) * 24f, 4f, Accent);
        DrawString(_font, center + new Vector2(-4f, 45f), label, HorizontalAlignment.Center, 8f, 11, Colors.White);
    }

    private void Trigger(Vector2 at, float value, string label)
    {
        DrawString(_font, at + new Vector2(0f, 11f), label, HorizontalAlignment.Left, 24f, 11, Colors.White);
        DrawRect(new Rect2(at + new Vector2(28f, 0f), 66f, 12f), new Color(1f, 1f, 1f, 0.12f));
        DrawRect(new Rect2(at + new Vector2(28f, 0f), 66f * value, 12f), Accent);
    }
}

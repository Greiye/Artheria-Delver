using Godot;

namespace ParkourMovement;

// The power of the jump being charged, and how the last landing went
public partial class PowerMeter : CanvasLayer
{
    public ParkourMotor Motor { get; init; }
    public bool Hidden { get; set; }
    public bool IsShown => _bar.Visible;
    public string Said => _said;

    private Control _bar;
    private string _said = "";
    private Color _color;
    private float _left;

    public override void _Ready()
    {
        AddChild(_bar = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false });
        _bar.Draw += Paint;
        Motor.LandingJudged += Judged;
    }

    public override void _ExitTree() => Motor.LandingJudged -= Judged;

    private void Judged(LandingGrade grade, float off)
    {
        // A plain hop says nothing
        if (grade == LandingGrade.Clean && off < 1f && !Motor.IsPowerJumping) return;
        (_said, _left) = (grade.ToString(), 0.9f);
        _color = grade switch { LandingGrade.Clean => new(0.5f, 1f, 0.55f), LandingGrade.Sketchy => new(1f, 0.75f, 0.25f), _ => new(1f, 0.35f, 0.3f) };
    }

    public override void _Process(double delta)
    {
        if (_left > 0f && (_left -= (float)delta) <= 0f) _said = "";
        _bar.Visible = !Hidden && Motor.ManualPower && (Motor.IsPlyoCharging || _said != "");
        if (_bar.Visible) _bar.QueueRedraw();
    }

    private void Paint()
    {
        Vector2 view = _bar.GetViewportRect().Size, size = new(220f, 10f), at = new((view.X - size.X) * 0.5f, view.Y * 0.68f);
        if (Motor.IsPlyoCharging)
        {
            _bar.DrawRect(new Rect2(at - Vector2.One * 2f, size + Vector2.One * 4f), new Color(0f, 0f, 0f, 0.5f));
            _bar.DrawRect(new Rect2(at, new Vector2(size.X * Motor.PowerMeter, size.Y)), new Color(0.45f, 0.85f, 1f).Lerp(new Color(1f, 0.55f, 0.2f), Motor.PowerMeter));
            // Quarters, to aim by
            for (int i = 1; i < 4; i++) _bar.DrawRect(new Rect2(at + new Vector2(size.X * i / 4f - 1f, 0f), new Vector2(2f, size.Y)), new Color(1f, 1f, 1f, 0.55f));
        }
        else _bar.DrawString(ThemeDB.FallbackFont, at + new Vector2(0f, 4f), _said, HorizontalAlignment.Center, size.X, 24, new Color(_color, Mathf.Min(1f, _left * 3f)));
    }
}

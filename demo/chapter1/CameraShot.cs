using System;
using Godot;

// A camera move with the player standing still and black bars top and bottom. A short one is skipped by any of the usual buttons, a long
// one by holding one. It can end exactly where the player's own camera is, so nobody sees it change over.
public partial class CameraShot : CanvasLayer
{
    public const float HoldTime = 0.7f;
    public bool Over { get; private set; }
    public bool HoldToSkip { get; init; }
    public bool EndsOnPlayer { get; init; }

    private DemoPlayer _player;
    private Stillness _still;
    private (Vector3 From, Vector3 Look)[] _marks;
    private Camera3D _camera;
    private Action _then;
    private float _seconds, _gone, _held, _hint;
    private readonly ColorRect[] _bars = new ColorRect[2];
    private Label _title, _skip;
    private ProgressBar _ring;

    // The camera goes from mark to mark, all of them global
    public static CameraShot Play(DemoPlayer player, Node host, float seconds, Action then, params (Vector3 From, Vector3 Look)[] marks)
        => Start(new CameraShot(), player, host, seconds, then, marks);

    // A scene to open with: smooth through every mark, a title over it, held to skip, and it comes to rest behind the player
    public static CameraShot Opening(DemoPlayer player, Node host, float seconds, string title, Action then, params (Vector3 From, Vector3 Look)[] marks)
    {
        var shot = Start(new CameraShot { HoldToSkip = true, EndsOnPlayer = true }, player, host, seconds, then, [.. marks, default]);
        shot.Titled(title);
        return shot;
    }

    // Follows something: asked every step where the camera is and what it looks at, for the seconds gone. Lasts till End, or a press of any of the buttons
    public static CameraShot Follow(DemoPlayer player, Node host, Func<float, (Vector3 From, Vector3 Look)> live, Action then)
        => Start(new CameraShot { _live = live }, player, host, float.MaxValue, then, []);
    private Func<float, (Vector3 From, Vector3 Look)> _live;

    private static CameraShot Start(CameraShot shot, DemoPlayer player, Node host, float seconds, Action then, (Vector3, Vector3)[] marks)
    {
        (shot.Name, shot.Layer, shot._player, shot._seconds, shot._then, shot._marks) = ("CameraShot", 15, player, seconds, then, marks);
        host.AddChild(shot);
        return shot;
    }

    public override void _Ready()
    {
        _still = Stillness.Of(_player);
        AddChild(_camera = new Camera3D { Fov = 55f, Far = _player.Camera.Camera.Far });
        for (int i = 0; i < 2; i++)
        {
            AddChild(_bars[i] = new ColorRect { Color = Colors.Black, AnchorRight = 1f, AnchorTop = i, AnchorBottom = i, MouseFilter = Control.MouseFilterEnum.Ignore });
        }
        Film(0f);
        _camera.MakeCurrent();
    }

    private void Titled(string title)
    {
        AddChild(_title = new Label { Text = title, HorizontalAlignment = HorizontalAlignment.Center, AnchorRight = 1f, AnchorTop = 0.4f, AnchorBottom = 0.4f, Modulate = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore });
        _title.AddThemeFontSizeOverride("font_size", 68);
        _title.AddThemeColorOverride("font_color", new("f4ecdc"));
        _title.AddThemeColorOverride("font_outline_color", new(0.03f, 0.02f, 0.03f));
        _title.AddThemeConstantOverride("outline_size", 10);
        var corner = new VBoxContainer { AnchorLeft = 0.8f, AnchorRight = 0.97f, AnchorTop = 0.92f, AnchorBottom = 0.92f, GrowVertical = Control.GrowDirection.Both };
        AddChild(corner);
        corner.AddChild(_skip = new Label { Text = ParkourMovement.MoveList.Fill("Hold {ui_accept} to skip", Input.GetConnectedJoypads().Count > 0), HorizontalAlignment = HorizontalAlignment.Right, Modulate = Colors.Transparent });
        corner.AddChild(_ring = new ProgressBar { MaxValue = 1, Step = 0.01, ShowPercentage = false, CustomMinimumSize = new(0f, 5f), Modulate = Colors.Transparent });
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (HoldToSkip)
        {
            bool held = Input.IsActionPressed("ui_accept") || Input.IsActionPressed("jump");
            _held = held ? _held + dt : 0f;
            _hint = held ? 2f : Mathf.Max(0f, _hint - dt);
            if (_skip != null) (_skip.Modulate, _ring.Modulate, _ring.Value) = (new(1f, 1f, 1f, Mathf.Min(1f, _hint)), new(1f, 1f, 1f, held ? 1f : 0f), _held / HoldTime);
            if (_held >= HoldTime) { End(); return; }
        }
        if ((_gone += dt) >= _seconds) End();
        else Film(_gone / _seconds);
    }

    private void Film(float t)
    {
        if (_live != null)
        {
            var (from, look) = _live(_gone);
            _camera.LookAtFromPosition(from, look);
            float dark = 0.11f * Mathf.SmoothStep(0f, 0.35f, _gone);
            (_bars[0].AnchorBottom, _bars[1].AnchorTop) = (dark, 1f - dark);
            return;
        }
        var own = _player.Camera.Camera;
        if (EndsOnPlayer)
        {
            Vector3 at = own.GlobalPosition;
            _marks[^1] = (at, at - own.GlobalBasis.Z * 10f);
        }
        float along = Mathf.SmoothStep(0f, 1f, t) * (_marks.Length - 1);
        int i = Mathf.Min((int)along, _marks.Length - 2);
        float part = along - i;
        var (a, b) = (_marks[i], _marks[i + 1]);
        if (EndsOnPlayer)
        {
            var (before, after) = (_marks[Mathf.Max(0, i - 1)], _marks[Mathf.Min(_marks.Length - 1, i + 2)]);
            _camera.LookAtFromPosition(a.From.CubicInterpolate(b.From, before.From, after.From, part), a.Look.CubicInterpolate(b.Look, before.Look, after.Look, part));
            _camera.Fov = Mathf.Lerp(55f, own.Fov, Mathf.SmoothStep(0.8f, 1f, t));
        }
        else _camera.LookAtFromPosition(a.From.Lerp(b.From, part), a.Look.Lerp(b.Look, part));
        float bars = 0.11f * Mathf.SmoothStep(0f, 0.35f, _gone) * (EndsOnPlayer ? 1f - Mathf.SmoothStep(_seconds - 1.2f, _seconds, _gone) : 1f);
        (_bars[0].AnchorBottom, _bars[1].AnchorTop) = (bars, 1f - bars);
        if (_title != null) _title.Modulate = new(1f, 1f, 1f, Mathf.SmoothStep(2f, 3.5f, _gone) * (1f - Mathf.SmoothStep(8f, 9.5f, _gone)));
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsActionPressed("pause")) return;
        if (HoldToSkip) { if (e is InputEventKey or InputEventJoypadButton or InputEventMouseButton) { _hint = 2f; GetViewport().SetInputAsHandled(); } return; }
        if (!e.IsActionPressed("ui_accept") && !e.IsActionPressed("interact") && !e.IsActionPressed("jump")) return;
        GetViewport().SetInputAsHandled();
        End();
    }

    public void End()
    {
        if (Over) return;
        GiveBack();
        QueueFree();
        _then?.Invoke();
    }

    private void GiveBack()
    {
        Over = true;
        _still.Release();
    }

    public override void _ExitTree() { if (!Over) GiveBack(); }
}

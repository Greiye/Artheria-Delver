using System;
using Godot;

// A short camera move with the player standing still and black bars top and bottom. Any of the usual buttons skips it.
public partial class CameraShot : CanvasLayer
{
    public bool Over { get; private set; }

    private DemoPlayer _player;
    private (Vector3 From, Vector3 Look)[] _marks;
    private Camera3D _camera;
    private Action _then;
    private float _seconds, _gone;
    private Tween _bars;

    // The camera goes from mark to mark, all of them global
    public static CameraShot Play(DemoPlayer player, Node host, float seconds, Action then, params (Vector3 From, Vector3 Look)[] marks)
    {
        var shot = new CameraShot { Name = "CameraShot", Layer = 15, _player = player, _seconds = seconds, _then = then, _marks = marks };
        host.AddChild(shot);
        return shot;
    }

    public override void _Ready()
    {
        _player.Velocity = Vector3.Zero;
        _player.ProcessMode = ProcessModeEnum.Disabled;
        _player.Cinematic(true);
        AddChild(_camera = new Camera3D { Fov = 55f, Far = _player.Camera.Camera.Far });
        Film(0f);
        _camera.MakeCurrent();
        _bars = CreateTween().SetParallel();
        foreach (float edge in new[] { 0f, 1f })
        {
            var bar = new ColorRect { Color = Colors.Black, AnchorRight = 1f, AnchorTop = edge, AnchorBottom = edge, MouseFilter = Control.MouseFilterEnum.Ignore };
            AddChild(bar);
            _bars.TweenProperty(bar, edge == 0f ? "anchor_bottom" : "anchor_top", edge == 0f ? 0.11f : 0.89f, 0.35f);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if ((_gone += (float)delta) >= _seconds) End();
        else Film(_gone / _seconds);
    }

    private void Film(float t)
    {
        float along = Mathf.SmoothStep(0f, 1f, t) * (_marks.Length - 1);
        int i = Mathf.Min((int)along, _marks.Length - 2);
        _camera.LookAtFromPosition(_marks[i].From.Lerp(_marks[i + 1].From, along - i), _marks[i].Look.Lerp(_marks[i + 1].Look, along - i));
    }

    public override void _Input(InputEvent e)
    {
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
        if (!IsInstanceValid(_player)) return;
        _player.ProcessMode = ProcessModeEnum.Inherit;
        _player.Cinematic(false);
        _player.Camera.Camera.MakeCurrent();
    }

    public override void _ExitTree() { if (!Over) GiveBack(); }
}

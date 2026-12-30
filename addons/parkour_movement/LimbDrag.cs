using Godot;

namespace ParkourMovement;

// Limb climbing with the mouse, off by default: drag a hand or foot onto a hold and let go to grab it. The pointer shows while on the
// wall. Holding the right button looks around as usual. Keys and gamepad go on working beside it.
[GlobalClass]
public partial class LimbDrag : CanvasLayer
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public float PickDistance { get; set; } = 90f;     // pixels from a limb that still take hold of it

    public bool Enabled { get; set; }
    public bool IsActive { get; private set; }

    private Control _view;
    private bool _looking;

    public override void _Ready()
    {
        AddChild(_view = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false });
        _view.Draw += Paint;
    }

    public override void _Input(InputEvent e)
    {
        if (!IsActive || e is not InputEventMouseButton button) return;
        if (button.ButtonIndex == MouseButton.Right)
        {
            _looking = button.Pressed;
            if (_looking) Motor.DragLimb = -1;
            Input.MouseMode = _looking ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
            GetViewport().SetInputAsHandled();
        }
        else if (button.ButtonIndex == MouseButton.Left && !_looking)
        {
            Motor.DragLimb = button.Pressed ? LimbAt(button.Position) : -1;
            Aim(button.Position);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        bool on = Enabled && Motor.IsLimbClimbing;
        if (on != IsActive)
        {
            IsActive = _view.Visible = on;
            Motor.DragLimb = -1;
            _looking = false;
            if (!on) Input.MouseMode = Input.MouseModeEnum.Captured;
        }
        if (!on) return;
        if (!_looking && Input.MouseMode == Input.MouseModeEnum.Captured) Input.MouseMode = Input.MouseModeEnum.Visible;   // the pause menu takes it on closing
        Aim(GetViewport().GetMousePosition());
        _view.QueueRedraw();
    }

    // The limb nearest the pointer, or -1
    public int LimbAt(Vector2 pointer)
    {
        int found = -1;
        float best = PickDistance;
        for (int i = 0; i < 4; i++)
            if (OnScreen(Motor.Limbs[i].Point) is { } at && at.DistanceTo(pointer) < best) (found, best) = (i, at.DistanceTo(pointer));
        return found;
    }

    // Where the pointer meets the wall
    private void Aim(Vector2 pointer)
    {
        if (Motor.DragLimb < 0 || GetViewport().GetCamera3D() is not { } camera) return;
        Vector3 wall = Motor.Body.GlobalPosition, off = Motor.ClimbNormal;
        foreach (var limb in Motor.Limbs) if (limb.On) { wall = limb.Point; break; }
        if (new Plane(off, wall).IntersectsRay(camera.ProjectRayOrigin(pointer), camera.ProjectRayNormal(pointer)) is { } at) Motor.DragTo = at;
    }

    private Vector2? OnScreen(Vector3 at) => GetViewport().GetCamera3D() is { } camera && !camera.IsPositionBehind(at) ? camera.UnprojectPosition(at) : null;

    private void Paint()
    {
        int near = Motor.DragLimb >= 0 || _looking ? -1 : LimbAt(GetViewport().GetMousePosition());
        for (int i = 0; i < 4; i++)
        {
            var limb = Motor.Limbs[i];
            if (OnScreen(limb.Point) is not { } at) continue;
            bool held = i == Motor.FreeLimb, good = limb.Quality > 0f;
            Color color = !good ? new Color(1f, 0.35f, 0.3f) : new Color(1f, 0.75f, 0.25f).Lerp(new Color(0.45f, 0.95f, 0.5f), limb.Quality);
            _view.DrawArc(at, i == near || held ? 17f : 12f, 0f, Mathf.Tau, 32, new Color(0f, 0f, 0f, 0.5f), 6f, true);
            _view.DrawArc(at, i == near || held ? 17f : 12f, 0f, Mathf.Tau, 32, color, i == near || held ? 3.5f : 2f, true);
            if (held && OnScreen(Motor.FreeLimbGoal) is { } goal) { _view.DrawLine(at, goal, new Color(color, 0.7f), 2f, true); _view.DrawCircle(goal, 6f, color); }
        }
    }
}

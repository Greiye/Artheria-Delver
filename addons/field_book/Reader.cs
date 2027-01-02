using System;
using System.Collections.Generic;
using Godot;

namespace FieldBook;

// Holds a book up in front of someone's eyes and lets them read it. The game stands still behind it, the view goes down into first person and
// back, and once the book is still nothing is drawn again until something on the page changes.
// The host gives it the eye, puts the hands to Hold, and adds pages.
public partial class Reader : Node3D
{
    [Export] public float LiftTime { get; set; } = 0.38f;       // seconds to bring the book up
    [Export] public float DropTime { get; set; } = 0.26f;
    [Export] public float TurnTime { get; set; } = 0.32f;       // one page
    [Export] public float Fills { get; set; } = 0.95f;          // share of the picture's height
    [Export] public float Down { get; set; } = 0.42f;           // radians the head is bent
    [Export(PropertyHint.Layers3DPhysics)] public uint Walls { get; set; } = 1;
    public const float Fov = 48f;

    public Func<Vector3> Eye { get; set; }
    public Func<Vector3> Ahead { get; set; }
    public string[] BackActions { get; set; } = ["ui_cancel"];
    public Rid[] Skip { get; set; } = [];                       // bodies that are no wall
    public Func<string, string> ButtonName { get; set; } = s => s;
    public IReadOnlyList<Leaf> Leaves => _leaves;
    public Leaf Leaf => _leaves[At];
    public int At { get; private set; }
    public int Going { get; private set; }                      // the tab on its way, or At
    public bool Pad { get; private set; }                       // what was touched last, so that buttons are called what they are
    public Book Book { get; private set; }
    public Camera3D Camera { get; private set; }
    public bool IsOpen { get; private set; }
    public bool Settled => IsOpen && _still > 3;
    public float Lifted { get; private set; }                   // 0 down, 1 in front of the eyes
    public float Near { get; private set; } = 1f;               // smaller where a wall is close: the book is held nearer, and looks the same
    public bool Closing => IsOpen && _closing;
    public event Action Opened, Closed, Leaving;
    public event Action<string> Sound;                          // "open", "close", "page", "move"

    private readonly List<Leaf> _leaves = [];
    private TabNames _names;
    private Camera3D _was;
    private bool _closing, _wasPaused, _backDown, _forward, _lowPower, _lowWas, _quitWas;
    private int _still, _wait, _quitIn;
    private Action _change, _then;
    private float _turn = 1f;
    private Vector3 _eyeWas;
    private Input.MouseModeEnum _mouse;

    public void Add(Leaf leaf) { leaf.ButtonName = s => ButtonName(s); leaf.Moved += () => Sound?.Invoke("move"); leaf.Visible = false; leaf.Reader = this; _leaves.Add(leaf); }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = 1000;         // after whatever moves the eye
        AddChild(Camera = new Camera3D { Near = 0.02f, Far = 400f, TopLevel = true });
        AddChild(Book = new Book { Tabs = _leaves.Count, TopLevel = true });
        Book.Sheet.AddChild(_names = new TabNames { Reader = this, MouseFilter = Control.MouseFilterEnum.Ignore });
        foreach (var leaf in _leaves) Book.Sheet.AddChild(leaf);
        Book.Visible = false;
        Book.Sheet.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
    }

    public void Open(int at = -1)
    {
        if (IsOpen) return;
        (IsOpen, _closing, _still, _turn, _backDown) = (true, false, 0, 1f, false);
        _change = null;
        (_wasPaused, _mouse, _was) = (GetTree().Paused, Input.MouseMode, GetViewport().GetCamera3D());
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Opened?.Invoke();
        Put(at >= 0 ? at : At);
        Book.Turn(1f, true);
        Book.Visible = true;
        Book.Sheet.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        Camera.Far = _was?.Far ?? 400f;
        Camera.Attributes = _was?.Attributes;
        Camera.Environment = _was?.Environment;
        Camera.CullMask = _was?.CullMask ?? 0xFFFFF;
        Place();
        Camera.MakeCurrent();
        Sound?.Invoke("open");
    }

    // And then does this, with the game going again
    public void Close(Action then) { _then = then; Close(); }

    public void Close()
    {
        if (!IsOpen || _closing) return;
        Leaf.Closing();
        Wake();
        _closing = true;
        Leaving?.Invoke();
        Sound?.Invoke("close");
    }

    public void TurnTo(int to)
    {
        if (!IsOpen || _closing) return;
        to = Mathf.PosMod(to, _leaves.Count);
        if (to == Going) return;
        int from = Going;
        Flip(() => Put(to), to > from);
        Going = to;
    }

    // Turns a page over to whatever change puts on the sheet
    public void Flip(Action change, bool forward)
    {
        if (!IsOpen || _closing) { change(); return; }
        if (_change != null) Arrive();      // in a hurry: the page before this one is taken as turned
        Wake();
        Leaf.Closing();
        (_change, _wait, _turn, _forward) = (change, 2, 0f, forward);
        Book.Keep();
        Sound?.Invoke("page");
    }

    // The sheet as it was is kept by now: put the new one on it and let the page go
    private void Arrive()
    {
        var change = _change;
        _change = null;
        change();
    }

    private void Put(int at)
    {
        Leaf.Visible = false;
        At = Going = at;
        Leaf.Visible = true;
        Leaf.Refill();
        Book.Stand(at);
        _names.QueueRedraw();
    }

    // Draw again on every frame, as in play
    private void Wake()
    {
        _still = 0;
        if (!_lowPower) return;
        (_lowPower, OS.LowProcessorUsageMode) = (false, _lowWas);
        GetTree().AutoAcceptQuit = _quitWas;
    }

    // Closing the window while nothing is drawn leaves Godot waiting for its pictures and never ends (seen with Vulkan on Linux): draw a few first
    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest || !_lowPower || !_quitWas) return;
        Wake();
        _quitIn = 6;
    }

    public override void _ExitTree()
    {
        Wake();
        if (IsOpen) { GetTree().Paused = _wasPaused; Input.MouseMode = _mouse; }
    }

    public override void _Process(double delta)
    {
        if (!IsOpen) return;
        if (_quitIn > 0 && --_quitIn == 0) { GetTree().Quit(); return; }
        float dt = (float)delta;
        Leaf.Tick(dt);
        bool moving = false;
        if (_closing || Lifted < 1f)
        {
            moving = true;
            Lifted = Mathf.MoveToward(Lifted, _closing ? 0f : 1f, dt / Mathf.Max(_closing ? DropTime : LiftTime, 0.01f));
        }
        if (_change != null) { moving = true; if (--_wait <= 0) { Arrive(); Book.Turn(0f, _forward); } }
        else if (_turn < 1f)
        {
            moving = true;
            _turn = Mathf.MoveToward(_turn, 1f, dt / Mathf.Max(TurnTime, 0.01f));
            Book.Turn(_turn * _turn * (3f - 2f * _turn), _forward);
        }
        Vector3 eye = Eye();
        if (eye.DistanceTo(_eyeWas) > 0.0005f) moving = true;
        if (moving || _still < 3) Place();
        if (_closing && Lifted <= 0f) { Shut(); return; }
        _still = moving ? 0 : _still + 1;
        // Still: only what changes is drawn from now on, and the world is not
        if (_still != 4 || _quitIn > 0) return;
        (_lowWas, OS.LowProcessorUsageMode, _lowPower) = (OS.LowProcessorUsageMode, true, true);
        (_quitWas, GetTree().AutoAcceptQuit) = (GetTree().AutoAcceptQuit, false);
    }

    private void Shut()
    {
        (IsOpen, _closing) = (false, false);
        Book.Visible = false;
        Book.Sheet.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
        if (IsInstanceValid(_was) && _was.IsInsideTree()) _was.MakeCurrent(); else Camera.ClearCurrent();
        GetTree().Paused = _wasPaused;
        Input.MouseMode = _mouse;
        Closed?.Invoke();
        var then = _then;
        _then = null;
        then?.Invoke();
    }

    private void Place()
    {
        Vector3 eye = _eyeWas = Eye(), ahead = (Ahead() with { Y = 0f }).Normalized();
        var look = Basis.LookingAt(ahead * Mathf.Cos(Down) + Vector3.Down * Mathf.Sin(Down), Vector3.Up);
        float far = Book.FullHigh / Fills * 0.5f / Mathf.Tan(Mathf.DegToRad(Fov * 0.5f));
        Near = Room(eye, look, far);
        float e = Lifted * Lifted * (3f - 2f * Lifted);
        // From where the game was seen to the eyes, and back
        Transform3D from = IsInstanceValid(_was) && _was.IsInsideTree() ? _was.GlobalTransform.Orthonormalized() : new(look, eye), to = new(look, eye);
        Camera.GlobalTransform = from.InterpolateWith(to, e);
        Camera.Fov = Mathf.Lerp(_was?.Fov ?? Fov, Fov, e);
        // Up from the belt, the cover opening on the way
        var lean = look * new Basis(Vector3.Right, Mathf.DegToRad(Mathf.Lerp(-58f, -4f, e)));
        float drop = (Book.FullHigh - Book.High) * 0.5f - 0.004f;
        Vector3 held = eye - look.Z * far * Near - look.Y * (drop + (1f - e) * 0.5f) * Near;
        Book.GlobalTransform = new(lean.Scaled(Vector3.One * Near), held);
        Book.Unfold(Mathf.SmoothStep(0.15f, 0.9f, Lifted));
    }

    // How much of the way to the book is free, straight ahead and at its corners
    private float Room(Vector3 eye, Basis look, float far)
    {
        float least = 1f;
        var space = GetWorld3D().DirectSpaceState;
        foreach (var (x, y) in new[] { (0f, 0f), (-0.5f, 0.5f), (0.5f, 0.5f), (-0.5f, -0.5f), (0.5f, -0.5f) })
        {
            Vector3 way = look * new Vector3(x * Book.Wide * 1.05f, y * Book.FullHigh * 1.05f, -far);
            using var ray = PhysicsRayQueryParameters3D.Create(eye, eye + way * 1.06f, Walls, [.. Skip]);
            using var hit = space.IntersectRay(ray);
            if (hit.Count > 0) least = Mathf.Min(least, eye.DistanceTo(hit["position"].AsVector3()) / (way.Length() * 1.06f) * 0.94f);
        }
        return Mathf.Max(least, 0.12f);
    }

    public override void _Input(InputEvent e)
    {
        if (!IsOpen) return;
        GetViewport().SetInputAsHandled();      // nothing behind the book hears a thing
        if (_closing) return;
        bool pad = e is InputEventJoypadButton or InputEventJoypadMotion { AxisValue: > 0.3f or < -0.3f };
        if (pad != Pad && (pad || e is InputEventKey or InputEventMouse)) { Pad = pad; Leaf.QueueRedraw(); }
        if (e is InputEventMouse mouse)
        {
            Vector2? at = Book.PointAt(Camera.ProjectRayOrigin(mouse.Position), Camera.ProjectRayNormal(mouse.Position));
            int over = at is { } p ? Book.TabAt(p) : -1;
            if (_names.Over != over) { _names.Over = over; _names.QueueRedraw(); }
            if (at is not { } on) return;
            if (over >= 0) { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) TurnTo(over); return; }
            var moved = (InputEventMouse)e.Duplicate();
            (moved.Position, moved.GlobalPosition) = (on, on);
            if (!Leaf.Hear(moved)) Book.Sheet.PushInput(moved, true);
            return;
        }
        int turn = e is InputEventJoypadButton { Pressed: true } b ? (b.ButtonIndex == JoyButton.RightShoulder ? 1 : b.ButtonIndex == JoyButton.LeftShoulder ? -1 : 0)
            : e is InputEventKey { Pressed: true, Echo: false } k ? (k.Keycode == Key.Pagedown ? 1 : k.Keycode == Key.Pageup ? -1 : 0) : 0;
        if (turn != 0) { TurnTo(Going + turn); return; }
        if (Leaf.Hear(e)) return;
        // Back on letting go, so that the game doesn't take the press
        if (Array.Exists(BackActions, a => e.IsActionPressed(a))) _backDown = true;
        else if (_backDown && Array.Exists(BackActions, a => e.IsActionReleased(a))) Close();
        else Book.Sheet.PushInput(e, true);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// The Grapple Line and the Climbing Gloves, played with the buttons on the rope course.
// Run: godot --headless --fixed-fps 60 --path . res://tests/rope_swing_test.tscn
public partial class RopeSwingTest : Node
{
    private int _failures;
    private DemoPlayer _player;
    private readonly List<float> _released = [];
    private int _caught, _launched;
    private bool _trace;

    private ParkourMotor Motor => _player.Motor;
    private Vector3 At => _player.GlobalPosition - RopeCourse.Origin;
    private float Speed => (_player.Velocity with { Y = 0f }).Length();

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _trace = OS.GetCmdlineUserArgs().Contains("--trace");
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _player.Enemies = false;
        Motor.ClumsyMovement = false;
        Motor.Agility.Rating = 12;
        Motor.RopeCaught += () => _caught++;
        Motor.RopeLaunched += () => _launched++;
        Motor.RopeReleased += q => _released.Add(q);
        var parts = new (string Name, Func<Task> Run)[] { ("off", Off), ("chain", Chain), ("timing", Timing), ("corner", Corner), ("pull", Pull), ("gloves", Gloves), ("items", Items) };
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..];
        foreach (var (name, run) in parts)
        {
            if (only != null && only != name) continue;
            try { await run(); }
            catch (Exception e) { Check($"No exception in {name}", false, e.ToString()); }
        }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Off()
    {
        Check("Nobody has either by nature", !_player.WearsLine && !_player.WearsGloves);
        await Place(RopeCourse.SwingStation, Mathf.Pi, false, false);
        await RunOff();
        Input.ActionPress("rope_swing");
        await Frames(20);
        Check("Without the line on, nothing catches", _caught == 0 && !Motor.IsRoping);
        await Place(RopeCourse.WallStation, Mathf.Pi / 2f, false, false);
        Input.ActionPress("forward");
        await Tap("jump");
        await Frames(30);
        Check("Without the gloves on, the bare wall can't be held", !Motor.IsLimbClimbing);
    }

    // Held down, it goes from line to line along the street
    private async Task Chain()
    {
        await Place(RopeCourse.SwingStation, Mathf.Pi);
        await Frames(60);
        float start = _player.Camera.Camera.Fov;
        await RunOff();
        Input.ActionPress("rope_swing");
        float low = 99f, top = 0f, fast = 0f, load = 0f, fov = 0f;
        for (int i = 0; i < 900 && At.Z < 86f; i++)
        {
            await Frames(1);
            Trace(i);
            if (Motor.IsRopeSwinging) { low = Mathf.Min(low, At.Y); load = Mathf.Max(load, Motor.RopeLoad); }
            (top, fast, fov) = (Mathf.Max(top, At.Y), Mathf.Max(fast, Speed), Mathf.Max(fov, _player.Camera.Camera.Fov));
            if (_player.IsOnFloor() || Motor.IsRagdolling) break;
        }
        Check("One line after another down the whole street", At.Z >= 86f && _caught >= 4, $"{_caught} lines, {At.Z:0} m, {fast:0.0} m/s, {top:0.0} m high");
        Check("It clears the ground", low > 0.6f, $"{low:0.0} m");
        Check("Faster than a sprint, and not absurd", fast is > 11f and < 20f, $"{fast:0.0} m/s");
        Check("The line pulls hard at the bottom", load > 1.5f, $"{load:0.0} times the weight");
        Check("The view widens with speed", fov > start + 4f, $"{start:0} to {fov:0} degrees");
        Input.ActionRelease("rope_swing");
        Input.ActionRelease("forward");
        await Until(() => _player.IsOnFloor(), 240);
        await Frames(90);
        Check("And narrows on the ground", _player.Camera.Camera.Fov < start + 4f, $"{_player.Camera.Camera.Fov:0}");
    }

    // The same swing let go early and late
    private async Task Timing()
    {
        var ends = new List<(float Out, float Up)>();
        foreach (float angle in new[] { 14f, 31f })
        {
            await Place(RopeCourse.SwingStation, Mathf.Pi);
            await RunOff();
            Input.ActionPress("rope_swing");
            await Until(() => Motor.IsRopeSwinging, 60);
            await Until(() => Mathf.RadToDeg(Motor.SwingAngle) > angle || !Motor.IsRopeSwinging, 240);
            Vector3 before = _player.Velocity;
            Check($"Still on the line at {angle:0} degrees", Motor.IsRopeSwinging, $"{Mathf.RadToDeg(Motor.SwingAngle):0}");
            Input.ActionRelease("rope_swing");
            await Frames(1);
            Vector3 gain = _player.Velocity - before;
            ends.Add(((gain with { Y = 0f }).Length() * Mathf.Sign(gain.Dot(before with { Y = 0f })), gain.Y));
            float speed = Speed;
            Check("It lets go", Motor.IsRopeFlying);
            await Frames(15);
            Check("The speed stays in the air", Speed > speed * 0.9f, $"{speed:0.0} to {Speed:0.0} m/s");
        }
        Check("Early throws forward, late throws up", ends[0].Out > ends[1].Out + 0.5f && ends[1].Up > ends[0].Up + 0.5f, string.Join(", ", ends.Select(e => $"{e.Out:0.0} out {e.Up:0.0} up")));
    }

    private async Task Corner()
    {
        await Place(RopeCourse.SwingStation, Mathf.Pi);
        await RunOff();
        Input.ActionPress("rope_swing");
        bool turned = false;
        for (int i = 0; i < 600 && !turned; i++)
        {
            await Frames(1);
            Trace(i);
            // Facing +Z, left is +X
            if (At.Z > RopeCourse.CrossAt - 6f) Input.ActionPress("left");
            turned |= Motor.IsRopeCorner;
        }
        Check("At the end of a wall it takes the corner", turned, $"{At}");
        float speed = Speed;
        await Until(() => !Motor.IsRopeCorner, 180);
        Vector3 way = (_player.Velocity with { Y = 0f }).Normalized();
        Check("And comes out down the side street", way.X > 0.8f, $"{way}, {At}");
        Check("With its speed", Speed > speed * 0.85f, $"{speed:0.0} to {Speed:0.0} m/s");
        Input.ActionRelease("forward");
        await Frames(25);
        Check("Clear of the walls", At.X > RopeCourse.Street * 0.5f + 1f && !Motor.IsRagdolling, $"{At}");
    }

    private async Task Pull()
    {
        foreach (bool jump in new[] { false, true })
        {
            await Place(RopeCourse.PullStation, Mathf.Pi);
            // At the tower 7 m high
            Vector3 tower = RopeCourse.Origin + new Vector3(3f, 6.4f, 108.5f), to = tower - _player.GlobalPosition;
            _player.Rotation = new(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
            await Frames(2);
            for (int i = 0; i < 40; i++)
            {
                Vector3 view = -_player.Camera.Camera.GlobalBasis.Z, want = (tower - _player.Camera.Camera.GlobalPosition).Normalized();
                _player.Camera.AddPitch((Mathf.Asin(want.Y) - Mathf.Asin(view.Y)) * 0.5f);
                _player.RotateY(new Vector3(view.X, 0f, view.Z).SignedAngleTo(new Vector3(want.X, 0f, want.Z), Vector3.Up) * 0.5f);
                await Frames(1);
            }
            Check("A ring shows where it would land", Motor.PullTarget is { } ring && Mathf.Abs(ring.Y - 7f) < 0.2f, $"{Motor.PullTarget - RopeCourse.Origin}");
            await Tap("rope_pull");
            Check("It pulls", Motor.IsRopePulling);
            int frames = 0;
            while (Motor.IsRopePulling && frames++ < 200)
            {
                if (jump && _player.GlobalPosition.DistanceTo(tower) < 2.2f) Input.ActionPress("jump");
                await Frames(1);
            }
            Input.ActionRelease("jump");
            await Frames(2);
            if (!jump)
            {
                await Frames(20);
                Check("On to the top, standing", _player.IsOnFloor() && Mathf.Abs(At.Y - 7f) < 0.2f, $"{At}, {frames} frames");
            }
            else Check("Jumped on arrival, it launches", _launched == 1 && _player.Velocity.Y > 4f && Speed > 8f, $"{_player.Velocity}");
        }
    }

    private async Task Gloves()
    {
        await Place(RopeCourse.WallStation, Mathf.Pi / 2f, false);
        Input.ActionPress("forward");
        await Tap("jump");
        await Frames(35);
        Check("The bare wall is held", Motor.IsLimbClimbing, $"{At}");
        float from = At.Y;
        await Frames(120);
        float rate = (At.Y - from) / 2f;
        Check("Up without a stop", Motor.IsLimbClimbing && rate > 1f, $"{rate:0.00} m/s");
        Check("The hands don't tire", Motor.Grip > 0.99f);
        Input.ActionRelease("forward");
        Input.ActionPress("right");
        float z = At.Z;
        await Frames(120);
        Check("Sideways too", Motor.IsLimbClimbing && Mathf.Abs(At.Z - z) > 1.5f, $"{Mathf.Abs(At.Z - z):0.0} m in 2 s");
        Input.ActionRelease("right");
        await Frames(60);
        Check("It hangs on when still", Motor.IsLimbClimbing);
        Input.ActionPress("forward");
        await Until(() => !Motor.IsLimbClimbing && _player.IsOnFloor(), 1500);
        Check("Over the top", _player.IsOnFloor() && At.Y > 23.5f, $"{At}");
        // Round the outside corner into the side street
        _player.GlobalPosition = RopeCourse.Origin + new Vector3(-RopeCourse.Street * 0.5f + 1.2f, 4f, RopeCourse.CrossAt - 1.5f);
        _player.Velocity = Vector3.Zero;
        await Until(() => Motor.IsLimbClimbing, 60);
        Check("Caught from the air by pushing into it", Motor.IsLimbClimbing, $"{At}");
        Input.ActionRelease("forward");
        Input.ActionPress("left");
        Vector3 first = Motor.ClimbNormal;
        for (int i = 0; i < 300 && Motor.IsLimbClimbing && Motor.ClimbNormal.Dot(first) > 0.3f; i++)
        {
            if (_trace && i % 15 == 0) GD.Print($"{i,4} at {At} n {Motor.ClimbNormal} yaw {_player.Rotation.Y:0.00} | {string.Join(" | ", Motor.Limbs.Select(l => $"{l.Point - RopeCourse.Origin} {l.On}"))}");
            await Frames(1);
        }
        Check("Round an outside corner", Motor.IsLimbClimbing && Motor.ClimbNormal.Dot(first) < 0.3f, $"{At}, facing {Motor.ClimbNormal}");
        Input.ActionRelease("left");
        await Tap("slide");
        Check("And lets go", !Motor.IsLimbClimbing);
    }

    private async Task Items()
    {
        await Place(RopeCourse.PullStation, Mathf.Pi, false, false);
        await Pick("gear_line");
        Check("Picked on the wheel, the line goes on", _player.WearsLine && !_player.WearsGloves);
        await Pick("gear_line");
        Check("And off", !_player.WearsLine);
        await Pick("gear_gloves");
        Check("The gloves too", _player.WearsGloves && !_player.WearsLine);
        _player.WearsLine = true;
        _player.UseClass("Fighter");
        await Frames(5);
        Check("On the ground RT is still the jump's power", Motor.PrimeStanceEnabled && !_player.LineHasRight);
        await Tap("jump");
        await Frames(4);
        Check("In the air it is the line's", _player.LineHasRight && !_player.Classes.InCombat);
        _player.UseClass("");
    }

    private async Task Pick(string id)
    {
        Input.ActionPress("grapple_throw");
        await Frames(25);
        if (!_player.Wheel.Items.Any(i => i?.Id == id)) await Tap(DemoPlayer.WheelPageAction);
        Vector2 way = Vector2.Up.Rotated(Array.FindIndex(_player.Wheel.Items, i => i?.Id == id) * Mathf.Tau / _player.Wheel.Items.Length);
        foreach (var (action, much) in new[] { ("look_right", way.X), ("look_left", -way.X), ("look_down", way.Y), ("look_up", -way.Y) }) if (much > 0.01f) Input.ActionPress(action, much);
        await Frames(5);
        foreach (string action in new[] { "look_right", "look_left", "look_down", "look_up" }) Input.ActionRelease(action);
        Input.ActionRelease("grapple_throw");
        await Frames(5);
    }

    private async Task RunOff()
    {
        Input.ActionPress("forward");
        Input.ActionPress("sprint");
        await Until(() => !_player.IsOnFloor() && At.Z > 0f, 240);
        Input.ActionRelease("sprint");
    }

    private async Task Place(Vector3 at, float yaw, bool line = true, bool gloves = true)
    {
        foreach (string a in new[] { "rope_swing", "rope_pull", "forward", "left", "right", "sprint", "jump" }) Input.ActionRelease(a);
        Motor.CancelAll();
        (_player.GlobalPosition, _player.Rotation, _player.Velocity) = (at, new Vector3(0f, yaw, 0f), Vector3.Zero);
        _player.Camera.ResetPitch();
        (_player.WearsLine, _player.WearsGloves) = (line, gloves);
        await Frames(20);
        (_caught, _launched) = (0, 0);
        _released.Clear();
    }

    private void Trace(int frame)
    {
        if (!_trace || frame % 6 != 0) return;
        GD.Print($"{frame,4} at {At.X:0.0} {At.Y:0.0} {At.Z:0.0}  v {_player.Velocity.X:0.0} {_player.Velocity.Y:0.0} {_player.Velocity.Z:0.0}  {(Motor.IsRopeSwinging ? "swing" : Motor.IsRopeCorner ? "corner" : Motor.IsRopeFlying ? "fly" : "-")} age {Motor.RopeAge:0.00} angle {Mathf.RadToDeg(Motor.SwingAngle):0} load {Motor.RopeLoad:0.0} flow {Motor.RopeFlow:0.00} fast at {Motor.RopeAnchor - RopeCourse.Origin}");
    }

    private async Task Tap(string action)
    {
        Input.ActionPress(action);
        await Frames(3);
        Input.ActionRelease(action);
        await Frames(2);
    }

    private async Task Until(Func<bool> done, int most) { for (int i = 0; i < most && !done(); i++) await Frames(1); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool ok, string detail = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $" ({detail})")}");
        if (!ok) _failures++;
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The temple guardian: limb climbing on something that walks, shakes and kneels, with the pad's buttons only.
// Run: godot --headless --fixed-fps 60 --path . res://tests/giant_test.tscn [-- --part=0]
public partial class GiantTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private DemoPlayer _player;
    private Giant _giant;
    private Node3D _scene;
    private int _failures;
    private float _jump, _deep = 9f, _far;
    private Vector3 _was;

    private ParkourMotor Motor => _player.Motor;

    public override async void _Ready()
    {
        GD.Seed(7);
        AddChild(_scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        Motor.ClumsyMovement = false;
        Motor.LimbClimbing = true;
        Motor.FallDamage = false;
        try
        {
            // --part=0..4 runs one of them, to run them side by side
            string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--part="))?.Split('=')[1];
            for (int part = 0; part < 5; part++)
                if (only != null && only != $"{part}") continue;
                else if (part == 4) await Fight();
                else await Route($"{(part % 2 == 0 ? "Right" : "Left")} leg from {(part < 2 ? "behind" : "in front")}", part % 2 == 0 ? -1f : 1f, part < 2);
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Fresh()
    {
        if (IsInstanceValid(_giant)) { _giant.QueueFree(); await Frames(2); }
        _giant = new Giant { Player = _player, Position = Open, Path = [Open + new Vector3(4f, 0f, 0f), Open + new Vector3(-4f, 0f, 3f)] };
        _player.CollisionMask |= Giant.Layer;
        _scene.AddChild(_giant);
        await Frames(2);
    }

    // Beside one leg, facing it
    private async Task<bool> Mount(float side, bool behind)
    {
        Vector3 leg = _giant.GlobalPosition + _giant.GlobalBasis * new Vector3(0.65f * side, 0f, behind ? -1.15f : 0.95f);
        float yaw = _giant.Rotation.Y + (behind ? Mathf.Pi : 0f);
        _player.GoTo(leg, yaw, 12);
        await Frames(6);
        Input.ActionPress("forward");
        await Tap("jump");
        for (int i = 0; i < 30 && !Motor.IsLimbClimbing; i++) await Frames(1);
        return Motor.IsLimbClimbing;
    }

    // Turns the view to face what is being climbed, as a player does, and watches that nothing jumps
    private async Task Climbing(int frames, Func<bool> until = null)
    {
        _was = _player.GlobalPosition;
        for (int i = 0; i < frames && until?.Invoke() != true; i++)
        {
            if (Motor.IsLimbClimbing) _player.Rotation = _player.Rotation with { Y = Mathf.LerpAngle(_player.Rotation.Y, Mathf.Atan2(Motor.ClimbNormal.X, Motor.ClimbNormal.Z), 0.15f) };
            await Frames(1);
            Vector3 at = _player.GlobalPosition;
            if (Motor.IsLimbClimbing)
            {
                _jump = Mathf.Max(_jump, at.DistanceTo(_was));
                _deep = Mathf.Min(_deep, _giant.Clearance(at + Vector3.Up * 0.35f, at + Vector3.Up * 1.45f));
                _far = Mathf.Max(_far, Motor.Limbs.Where(l => l.On).Select(l => l.Point.DistanceTo(at + Vector3.Up * 0.9f)).DefaultIfEmpty().Max());
            }
            _was = at;
        }
    }

    private async Task Route(string name, float side, bool behind)
    {
        await Fresh();
        (_jump, _deep, _far) = (0f, 9f, 0f);
        bool on = await Mount(side, behind);
        _giant.Wake();
        float top = 0f;
        int shakes = 0;
        _giant.Changed += doing => { if (doing == Giant.Doing.Shaking) shakes++; };
        Vector3 began = _giant.GlobalPosition;
        float path = 0f, last = 0f;
        for (int i = 0; i < 300 && top < 8.2f && Motor.IsLimbClimbing; i++)
        {
            Input.ActionRelease("forward");
            // Keeps still while it shakes and until the hands are fresh
            if (_giant.Now is Giant.Doing.Warning or Giant.Doing.Shaking || Motor.Grip < 0.35f) { await Climbing(20); continue; }
            Input.ActionPress("forward");
            await Climbing(20);
            path += _giant.GlobalPosition.DistanceTo(began); began = _giant.GlobalPosition;
            top = Mathf.Max(top, _player.GlobalPosition.Y + 1.7f - Open.Y);
            // Nothing straight above: along to one side for a moment
            if (i % 6 == 5) { if (top - last < 0.1f) { string way = i % 12 == 5 ? "left" : "right"; Input.ActionPress(way); await Climbing(24); Input.ActionRelease(way); } last = top; }
        }
        Input.ActionRelease("forward");
        Check($"{name}: up to the head while it walks", on && top >= 8.2f, $"hands at {top:0.0} m, it walked {path:0.0} m and shook {shakes} times, grip {Motor.Grip:0.00}, {(Motor.IsLimbClimbing ? "on" : "fell off")}");
        Check($"{name}: no jolts and never inside it", _jump < 0.2f && _deep > -0.1f, $"{_jump * 100f:0} cm in a step at most, {_deep * 100f:0} cm clear at least, limbs {_far:0.00} m out");
    }

    private async Task Fight() { await Frames(1); }

    private async Task Tap(string action) { Input.ActionPress(action); await Frames(2); Input.ActionRelease(action); await Frames(1); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private void Check(string name, bool ok, string detail) { if (!ok) _failures++; GD.Print($"{(ok ? "PASS" : "FAIL")}  {name}  ({detail})"); }
}

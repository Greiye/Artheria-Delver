using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Run: godot --headless --fixed-fps 60 --path . res://tests/feet_test.tscn
// Walks every way at a light, middling and firm push of the left stick, from standing, and measures how fast the foot that carries the weight moves over the floor.
// It is read where the skeleton is done, with the feet already put where they belong.
public partial class FeetTest : Node
{
    private DemoPlayer _player;
    private int _failures;
    private Skeleton3D _skeleton;
    private int _left = -1, _right = -1;
    private readonly Vector3[] _was = new Vector3[2];
    private readonly List<(float Drift, float Body, string Clip)> _seen = [];
    private bool _watching, _first;

    public override async void _Ready()
    {
        ClassController.SharedControls = true;
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _player.Enemies = false;
        _player.UseClass("Fighter");
        _player.Motor.ClumsyMovement = false;
        _skeleton = _player.Weapons.Skeleton;
        for (int i = 0; i < _skeleton.GetBoneCount(); i++) { string n = _skeleton.GetBoneName(i); if (n.EndsWith("LeftFoot")) _left = i; if (n.EndsWith("RightFoot")) _right = i; }
        _skeleton.SkeletonUpdated += Watch;
        try
        {
            foreach (bool fight in new[] { false, true })
                foreach (float push in new[] { 0.2f, 0.4f, 0.6f })
                    foreach (var (name, way) in new[] { ("forward", new Vector2(0f, -1f)), ("right", new Vector2(1f, 0f)), ("left", new Vector2(-1f, 0f)), ("back", new Vector2(0f, 1f)), ("aslant", new Vector2(0.7f, -0.7f)) })
                        if (Wanted($"{(fight ? "out" : "foot")}-{name}-{push * 100f:0}")) await Walk(fight, name, way * push, push);
        }
        catch (Exception e) { Check("No exceptions", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // -- --trace --only=foot-right-20 shows the first steps frame by frame
    private static bool Wanted(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..] is not { } only || only.Split(',').Contains(name);

    private void Watch()
    {
        if (!_watching) return;
        Vector3[] now = [_skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(_left).Origin, _skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(_right).Origin];
        float dt = (float)GetProcessDeltaTime();
        if (!_first) _seen.Add((Enumerable.Range(0, 2).Min(i => ((now[i] - _was[i]) with { Y = 0f }).Length()) / dt, (_player.Velocity with { Y = 0f }).Length(), _player.Animator.Current));
        if (!_first && _seen.Count < 40 && OS.GetCmdlineUserArgs().Contains("--trace"))
        {
            var feet = _player.Animator.Feet;
            GD.Print($"  {_seen.Count,2}: body {_seen[^1].Body:0.00}, left {((now[0] - _was[0]) with { Y = 0f }).Length() / dt:0.00} m/s {now[0].Y - _player.GlobalPosition.Y:0.00} m{(feet.IsPlanted(0) ? " down" : "")}, right {((now[1] - _was[1]) with { Y = 0f }).Length() / dt:0.00} m/s {now[1].Y - _player.GlobalPosition.Y:0.00} m{(feet.IsPlanted(1) ? " down" : "")}{(feet.IsTurning ? " turning" : "")} {_seen[^1].Clip} yaw {_player.Animator.Yaw:0.00}");
        }
        (_was[0], _was[1], _first) = (now[0], now[1], false);
    }

    private async Task Walk(bool fight, string name, Vector2 stick, float push)
    {
        Stick(Vector2.Zero);
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (new(20f, 0.05f, 28f), Vector3.Zero, Vector3.Zero);
        if (fight != _player.Classes.InCombat) { if (fight) _player.Classes.Engage(null); else _player.Classes.StandDown(); }
        await Frames(50);
        _seen.Clear();
        (_watching, _first) = (true, true);
        Stick(stick);
        await Frames(140);
        _watching = false;
        // The start, then the steady walk
        var start = _seen.Take(40).ToArray(); var steady = _seen.Skip(40).ToArray();
        float mean = steady.Average(s => s.Drift), worst = steady.Select(s => s.Drift).Order().ElementAt(steady.Length * 9 / 10), first = start.Average(s => s.Drift);
        Check($"{(fight ? "Weapons out" : "On foot")}, {name}, stick {push * 100f:0}%", mean < 0.05f && first < 0.16f, $"body {steady.Average(s => s.Body):0.00} m/s, the foot on the ground {mean:0.000} m/s, a tenth of the time over {worst:0.00}, while starting {first:0.000}. {string.Join('/', _seen.Select(s => s.Clip).Distinct())}");
    }

    private static void Stick(Vector2 to)
    {
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = to.X });
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = to.Y });
    }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool good, string detail = "")
    {
        GD.Print($"{(good ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $": {detail}")}");
        if (!good) _failures++;
    }
}

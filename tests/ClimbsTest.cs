using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Every landmark climb from the ground to the top with the movement keys, then dragging limbs with the mouse, the list and the rules.
// Run: godot --headless --fixed-fps 60 --path . res://tests/climbs_test.tscn   (-- --part=1..9 one climb, 10 the mouse and the rest)
public partial class ClimbsTest : Node
{
    private static readonly string[] Keys = ["forward", "backward", "left", "right", "jump"];
    private Node3D _map;
    private DemoPlayer _player;
    private ClimbLevel _level;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private Vector3 At => _player.GlobalPosition - ClimbLevel.Site;

    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(3); Input.ActionRelease(action); await Frames(2); }
    private static void LetGo() { foreach (var key in Keys) Input.ActionRelease(key); }

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        GD.Seed(7);
        GetWindow().ContentScaleSize = new(1152, 648); GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        Trial.File = $"user://climbs_test_{OS.GetProcessId()}.cfg";
        AddChild(_map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _map.ProcessMode = ProcessModeEnum.Pausable;
        _player = _map.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        try
        {
            for (int i = 0; i < ClimbLevel.All.Length; i++) if (part == 0 || part == i + 1) await Finishes(i);
            for (int i = 0; i < ClimbLevel.All.Length; i++) if (part == 0 || part == i + 1) await Strays(i);
            if (part is 0 or 10) { await ByMouse(); await Rules(); }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(Trial.File));
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Finishes(int index)
    {
        _level = ClimbLevel.Open(_player, index);
        var run = _level.Run;
        await Frames(20);
        string splits = "";
        float grip = 1f;
        for (int stage = 0; stage < _level.Plan.Stages.Length; stage++)
        {
            float least = await Up(stage);
            grip = Mathf.Min(grip, least);
            splits += $"{run.Time:0.0} s (grip {least:0.00}), ";
            if (run.Step <= stage) break;
        }
        LetGo();
        var course = _level.Plan.Course;
        Check($"{course.Title}: from the ground to the top", run.Finished && run.Counts && run.Falls == 0, $"{splits}step {run.Step}, falls {run.Falls}, at {At}");
        Check($"{course.Title}: gold asks for a clean climb, but no more", run.Time <= course.Gold && run.Time > course.Gold * 0.7f, $"{run.Time:0.0} s of {course.Gold:0}: {course.Medal(run.Time)}");
    }

    // Follows the band of good holds, takes hold again when it lets go, and climbs over the edge. Returns the least grip left
    private async Task<float> Up(int stage, bool walk = true)
    {
        var plan = _level.Plan.Stages[stage];
        float foot = _level.Plan.Stages.Take(stage).Sum(s => s.Tall), least = 1f;
        var tower = _level.GetChild<Node3D>(0).Basis.Inverse();
        // To the foot of the band
        async Task Walk() { for (int i = 0; i < 200; i++)
        {
            Vector3 local = tower * At;
            float u = _level.WayAt(stage, 0.8f), r = plan.Wide / 2f, a = plan.Round ? u / r : 0f;
            Vector3 to = plan.Round ? new Vector3(plan.X + Mathf.Sin(a) * (r + 0.5f), 0f, Mathf.Cos(a) * (r + 0.5f)) : new Vector3(plan.X + u, 0f, r + 0.5f), way = (to - local) with { Y = 0f };
            if (way.Length() < 0.15f) break;
            _player.Rotation = new(0f, Mathf.Atan2(-way.X, -way.Z), 0f);
            Input.ActionPress("forward", 0.5f);
            await Frames(1);
        } LetGo(); await Frames(10); }
        if (walk) await Walk();
        float best = 0f;
        int since = 0;
        for (int i = 0; i < 60 * 90 && _level.Run.Step <= stage; i++)
        {
            Vector3 local = tower * At;
            float r = plan.Wide / 2f, a = plan.Round ? Mathf.Atan2(local.X - plan.X, local.Z) : 0f, u = plan.Round ? a * r : local.X - plan.X;
            if (!Motor.IsHanging) _player.Rotation = new(0f, a, 0f);
            if (Motor.IsLimbClimbing)
            {
                least = Mathf.Min(least, Motor.Grip);
                float aside = Mathf.Clamp((_level.WayAt(stage, local.Y - foot + 1.3f) - u) * 2f, -1f, 1f);
                // No higher for two seconds: a second of only sideways, as anyone would try
                if (local.Y > best + 0.05f) (best, since) = (local.Y, 0);
                bool across = ++since > 120 && since % 120 < 60;
                if (across) { Input.ActionRelease("forward"); aside = Mathf.Sign(aside); best = local.Y; } else Input.ActionPress("forward");
                if (aside > 0.15f) Input.ActionPress("right", aside); else Input.ActionRelease("right");
                if (aside < -0.15f) Input.ActionPress("left", -aside); else Input.ActionRelease("left");
            }
            else if (i % 240 == 239 && _player.IsOnFloor() && local.Y < foot + 0.3f) { LetGo(); await Walk(); best = 0f; }
            else { Input.ActionRelease("left"); Input.ActionRelease("right"); Input.ActionPress("forward"); if (i % 30 == 5 && (Motor.IsOnLedge || _player.IsOnFloor())) await Tap("jump"); }
            await Frames(1);
        }
        LetGo();
        await Frames(30);
        return least;
    }

    // Straight up from the wrong place, off among the red holds, then back to the green ones: nobody may be stuck for good
    private async Task Strays(int index)
    {
        _level = ClimbLevel.Open(_player, index);
        await Frames(5);
        var plan = _level.Plan.Stages[0];
        float r = plan.Wide / 2f, u = index % 2 == 0 ? 2.1f : -2.1f, a = plan.Round ? u / r : 0f;
        _player.GlobalPosition = ClimbLevel.Site + (plan.Round ? new Vector3(Mathf.Sin(a) * (r + 0.6f), 0.1f, Mathf.Cos(a) * (r + 0.6f)) : new Vector3(u, 0.1f, r + 0.6f));
        _player.Rotation = new(0f, a, 0f);
        Input.ActionPress("forward");
        for (int i = 0; i < 60 * 6 && _level.Run.Step == 0; i++) { if (i % 30 == 5 && !Motor.IsLimbClimbing) await Tap("jump"); await Frames(1); }
        LetGo();
        float height = At.Y;
        await Up(0, false);
        Check($"{_level.Plan.Course.Title}: gets back from the poor holds", _level.Run.Step >= 1, $"strayed to {height:0.0} m, step {_level.Run.Step}, at {At}");
    }

    // ---------- the mouse ----------
    private Vector2 Screen(Vector3 at) => GetViewport().GetCamera3D().UnprojectPosition(at);

    private void Mouse(Vector2 at, bool? left = null, MouseButton button = MouseButton.Left)
    {
        InputEvent e = left is { } down ? new InputEventMouseButton { ButtonIndex = button, Pressed = down, Position = at, GlobalPosition = at } : new InputEventMouseMotion { Position = at, GlobalPosition = at };
        GetViewport().PushInput(e, true);
    }

    private async Task Onto()
    {
        _level = ClimbLevel.Open(_player, 0);
        await Frames(20);
        Input.ActionPress("forward");
        for (int i = 0; i < 600 && !(Motor.IsLimbClimbing && At.Y > 0.6f && Motor.Limbs.All(l => l.On && l.Quality > 0.5f)); i++) { if (i % 40 == 39 && !Motor.IsLimbClimbing) await Tap("jump"); await Frames(1); }
        LetGo();
        await Frames(30);
    }

    private async Task ByMouse()
    {
        Check("Dragging is off unless asked for", !_player.Drag.Enabled);
        await Onto();
        Mouse(Screen(Motor.Limbs[1].Point), true);
        await Frames(10);
        Check("Off, a click does nothing to a limb", !_player.Drag.IsActive && Motor.DragLimb == -1);
        Mouse(Vector2.Zero, false);

        _player.Drag.Enabled = true;
        await Frames(5);
        Check("On, it is live on the wall", _player.Drag.IsActive && Motor.IsLimbClimbing);
        var hand = Motor.Limbs[1];
        Vector3 from = hand.Point, shoulder = _player.GlobalPosition + Vector3.Up * 1.42f + Vector3.Up.Cross(Motor.ClimbNormal) * 0.17f;
        // The best hold near the right hand but not under it, within reach of the arm
        var goal = GetTree().GetNodesInGroup("climb_hold").Cast<Node3D>().Where(h => h.GlobalPosition.Y > shoulder.Y && h.GlobalPosition.DistanceTo(from) is > 0.15f and < 0.55f && h.GlobalPosition.DistanceTo(Motor.Limbs[0].Point) > 0.15f && h.GlobalPosition.DistanceTo(shoulder) < 0.68f)
            .OrderBy(h => h.GlobalPosition.DistanceTo(from) - h.GetMeta("quality").AsSingle()).First().GlobalPosition;
        Mouse(Screen(from), true);
        await Frames(4);
        Check("Pressing on the right hand takes it", Motor.DragLimb == 1 && Motor.FreeLimb == 1, $"limb {Motor.DragLimb}, free {Motor.FreeLimb}");
        // Headless there is no pointer to follow, so the drag is given its goal the way the pointer would
        _player.Drag.SetProcess(false);
        Motor.DragTo = goal;
        await Frames(40);
        Mouse(Screen(goal), false);
        _player.Drag.SetProcess(true);
        await Frames(40);
        Check("Let go on a hold, the hand takes it", hand.On && hand.Point.DistanceTo(goal) < 0.12f && hand.Point.DistanceTo(from) > 0.1f, $"{hand.Point.DistanceTo(goal):0.00} m off, moved {hand.Point.DistanceTo(from):0.00} m, on {hand.On}");
        Check("And the body follows", Motor.IsLimbClimbing && Motor.DragLimb == -1);
        Vector2 empty = new(5f, 5f);
        Mouse(empty, true); await Frames(3);
        Check("Pressing on nothing takes nothing", Motor.DragLimb == -1);
        Mouse(empty, false);
        await Tap("slide");
        await Frames(30);
        Check("Off the wall the mouse is the camera's again", !_player.Drag.IsActive);
        _player.Drag.Enabled = false;
    }

    private async Task Rules()
    {
        // A fall
        _level = ClimbLevel.Open(_player, 5);
        await Frames(10);
        var gates = _level.Plan.Course.Gates;
        _player.GlobalPosition = gates[0].Back;
        await Frames(20);
        Check("A ledge is a checkpoint", _level.Run.Step == 1, $"step {_level.Run.Step} at {At}");
        _player.GlobalPosition = gates[0].Back + new Vector3(0f, 1f, 5f);
        await Frames(120);
        Check("Falling off goes back to it", _level.Run.Falls == 1 && _player.GlobalPosition.DistanceTo(gates[0].Back) < 1f, $"{_level.Run.Falls} falls, at {At}");

        // One at a time, and gone when the player goes elsewhere
        bool limbs = Motor.LimbClimbing;
        ClimbLevel.Open(_player, 1);
        await Frames(5);
        Check("One climb at a time", _map.GetChildren().OfType<ClimbLevel>().Count() == 1 && _map.GetChildren().OfType<Trial>().Count() == 1 && limbs);
        _map.GetNode<TestStations>("Stations").Go(0);
        await Frames(10);
        Check("Going elsewhere clears it away", !_map.GetChildren().OfType<ClimbLevel>().Any() && !_map.GetChildren().OfType<Trial>().Any() && !Motor.LimbClimbing);

        // The list
        var picker = ClimbPicker.Open(_player);
        await Frames(3);
        Check("The list has every climb and stops the game", GetTree().Paused && ClimbLevel.All.Select((_, i) => picker.FindChild("Climb" + i, true, false)).All(b => b != null));
        ((CheckButton)picker.FindChild("Drag", true, false)).ButtonPressed = true;
        Check("Mouse dragging can be switched on there", _player.Drag.Enabled);
        ((Button)picker.FindChild("Climb7", true, false)).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(5);
        Check("Picking one starts it", !GetTree().Paused && _map.GetNodeOrNull<ClimbLevel>("ClimbLevel")?.Plan == ClimbLevel.All[7]);
    }
}

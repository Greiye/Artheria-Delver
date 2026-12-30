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
    private readonly bool _trace = OS.GetCmdlineUserArgs().Contains("--trace");
    private float _jump, _deep = 9f, _far;
    private Vector3 _was;
    private string _where = "";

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
        Vector3 leg = _giant.PartAt(side < 0f ? "RightLeg" : "LeftLeg") with { Y = Open.Y } + _giant.GlobalBasis.Z * (behind ? -0.95f : 0.95f);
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
                float clear = _giant.Clearance(at + Vector3.Up * 0.35f, at + Vector3.Up * 1.45f);
                if (clear < _deep) (_deep, _where) = (clear, $"{_giant.NearestPart(at + Vector3.Up * 0.35f, at + Vector3.Up * 1.45f)} while {_giant.Now}");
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
        bool resting = false;
        _giant.Changed += doing => { if (doing == Giant.Doing.Shaking) shakes++; };
        if (!on) GD.Print($"      at {_giant.ToLocal(_player.GlobalPosition)}, floor {_player.IsOnFloor()}, holds near {string.Join(" ", _giant.Holds.Where(h => h.GlobalPosition.DistanceTo(_player.GlobalPosition + Vector3.Up * 1.2f) < 1.2f).Select(h => $"{_giant.ToLocal(h.GlobalPosition):0.0}"))}");
        Vector3 began = _giant.GlobalPosition;
        float path = 0f, last = 0f;
        for (int i = 0; i < 300 && top < 8.2f && Motor.IsLimbClimbing; i++)
        {
            Input.ActionRelease("forward");
            // Keeps still while it shakes and until the hands are fresh
            resting = Motor.Grip < (resting ? 0.85f : 0.45f);
            if (_giant.Now is Giant.Doing.Warning or Giant.Doing.Shaking || resting) { await Climbing(20); continue; }
            Input.ActionPress("forward");
            await Climbing(20);
            path += _giant.GlobalPosition.DistanceTo(began); began = _giant.GlobalPosition;
            top = Mathf.Max(top, _player.GlobalPosition.Y + 1.7f - Open.Y);
            // Nothing straight above: along to one side for a moment
            if (i % 6 == 5) { if (top - last < 0.1f) { string way = i % 12 == 5 ? "left" : "right"; Input.ActionPress(way); await Climbing(24); Input.ActionRelease(way); } last = top; }
        }
        Input.ActionRelease("forward");
        Check($"{name}: up to the head while it walks", on && top >= 8.2f, $"hands at {top:0.0} m, it walked {path:0.0} m and shook {shakes} times, grip {Motor.Grip:0.00}, {(Motor.IsLimbClimbing ? "on" : "fell off")}");
        Check($"{name}: no jolts and never inside it", _jump < 0.2f && _deep > -0.1f, $"{_jump * 100f:0} cm in a step at most, {_deep * 100f:0} cm clear at least ({_where}), limbs {_far:0.00} m out");
    }

    // The whole of it where it stands in the temple, with the pad alone and hands no stronger than anyone's
    private async Task Fight()
    {
        GD.Print($"      agility {Motor.Row.Rating}");
        Motor.FallDamage = true;
        var chapter = Chapter1.Open(_player, 3);
        await Frames(5);
        GameMode.Debug = false;
        _giant = chapter.Guardian;
        foreach (var foe in _player.GetTree().Root.FindChildren("*", "ClassEnemy", true, false)) foe.QueueFree();
        chapter.Shot.End();     // the one of Floor 2
        if (OS.GetCmdlineUserArgs().Contains("--clip")) await Tap("hud_all");       // nothing over the picture
        await Frames(4);
        _player.GlobalPosition = Chapter1.Site + new Vector3(0f, -11.95f, 57f);
        await Frames(10);
        Check("It is shown first, asleep", chapter.Shot is { Over: false } && _giant.Now == Giant.Doing.Asleep, $"{_giant.Now}");
        chapter.Shot.End();
        await Frames(4);
        Check("Entering the hall wakes it and lets you climb", _giant.Now == Giant.Doing.Walking && Motor.LimbClimbing, $"{chapter.Now}, {_giant.Now}");
        (_jump, _deep) = (0f, 9f);
        int falls = 0, slams = 0, frames = 0, stuck = 0;
        bool resting = false, was = false;
        float near = 99f, floor = 0f;
        string times = "";
        _giant.Slammed += _ => slams++;
        _giant.Broke += n => times += $" {n} after {frames / 60} s,";
        while (chapter.Now == Chapter1.Phase.Golem && frames < 60 * 240)
        {
            Vector3 me = _player.GlobalPosition;
            floor = Mathf.Min(floor, me.Y - (Chapter1.Site.Y - 12f));
            int side = 0;
            if (Motor.IsLimbClimbing)
            {
                was = true;
                if (_trace && frames % 120 < 6) GD.Print($"      {frames / 60} s at {_giant.ToLocal(me):0.0} grip {Motor.Grip:0.00} stuck {stuck} {_giant.Now} to {_giant.ToLocal(_giant.CoreAt):0.0} normal {_giant.GlobalBasis.Inverse() * Motor.ClimbNormal:0.0} deep {_deep:0.00} rest {resting} stick");
                resting = Motor.Grip < (resting ? 0.8f : 0.4f);
                bool still = _giant.Now is Giant.Doing.Warning or Giant.Doing.Shaking || resting;
                Vector3 to = _giant.CoreAt - (me + Vector3.Up * 1.4f), right = Vector3.Up.Cross(Motor.ClimbNormal);
                if (to.Length() < near - 0.1f) (near, stuck) = (to.Length(), 0); else if (!still) stuck++;
                if (_giant.AtCore) { Stick(0f, 0f); Pad(JoyButton.X, true); await Climbing(4); frames += 4; near = 99f; continue; }
                Pad(JoyButton.X, false);
                // Round to its side of the leg first, then up to it. Another way for a while when that leads nowhere
                bool behind = Motor.ClimbNormal.Dot(-_giant.GlobalBasis.Z) < 0.3f;
                float aside = behind ? Mathf.Sign(right.Dot(-_giant.GlobalBasis.Z)) : Mathf.Clamp(to.Dot(right) * 1.5f, -1f, 1f);
                float up = Mathf.Abs(to.Y) < 0.15f ? 0f : Mathf.Sign(to.Y);
                if (stuck > 25) { (aside, up) = (stuck / 25 % 2 == 0 ? 1f : -1f, stuck % 50 < 25 ? 0.3f : 1f); if (stuck > 110) (stuck, near) = (0, 99f); }
                if (still) Stick(0f, 0f); else Stick(aside, up);
                await Climbing(6);
                frames += 6;
                continue;
            }
            Pad(JoyButton.X, false);
            if (was) { falls++; GD.Print($"      {frames / 60} s: off at {_giant.ToLocal(me):0.0} with grip {Motor.Grip:0.00}, stuck {stuck}, {_giant.Now}, health {_player.Classes.Self.Health:0}"); was = false; near = 99f; stuck = 0; }
            // On foot: round behind it to the right leg, then jump
            Vector3 leg = _giant.PartAt("RightLeg") with { Y = me.Y }, goal = leg - _giant.GlobalBasis.Z * 1f, way = goal - me;
            bool there = way.Length() < 0.6f;
            if (!there && (me - _giant.GlobalPosition).Dot(_giant.GlobalBasis.Z) > -0.5f) way = _giant.GlobalPosition with { Y = me.Y } - _giant.GlobalBasis.X * 3f - _giant.GlobalBasis.Z * 1.2f - me;
            Vector3 look = there ? leg - me : way;
            _player.Rotation = new Vector3(0f, Mathf.Atan2(-look.X, -look.Z), 0f);
            Stick(0f, 1f);
            if (Motor.IsProne) { Stick(0f, 0f); Pad(JoyButton.Y, true); await Frames(3); Pad(JoyButton.Y, false); await Frames(40); frames += 43; continue; }      // up after a bad fall
            if (there) { Pad(JoyButton.Y, true); await Frames(3); Pad(JoyButton.Y, false); frames += 3; }
            await Frames(3);
            frames += 3;
            if (!_player.Classes.Self.IsAlive) { GD.Print($"      died at {frames / 60} s"); break; }
        }
        Stick(0f, 0f);
        Pad(JoyButton.X, false);
        Check("All three cores broken with the pad", chapter.Now == Chapter1.Phase.Gold && _giant.Broken == 3, $"{_giant.Broken} broken,{times} {frames / 60} s in all, fell {falls} times, {slams} slams, health {_player.Classes.Self.Health:0}");
        Check("In the hall: no jolts, never inside it or under the floor", _jump < 0.2f && _deep > -0.1f && floor > -0.2f, $"{_jump * 100f:0} cm in a step at most, {_deep * 100f:0} cm clear at least ({_where}), lowest {floor:0.00} m");
        for (int i = 0; i < 40 && Motor.IsLimbClimbing; i++) await Climbing(10);
        await Climbing(300);
        float high = _player.GlobalPosition.Y - (Chapter1.Site.Y - 12f);
        if (Motor.IsLimbClimbing) { Pad(JoyButton.A, true); await Frames(3); Pad(JoyButton.A, false); }
        await Frames(240);
        Check("It bows, and lets you down gently", _giant.Now == Giant.Doing.Done && _player.IsOnFloor() && _player.Classes.Self.IsAlive, $"let go {high:0.0} m up, stands at {_giant.ToLocal(_player.GlobalPosition)}, health {_player.Classes.Self.Health:0}");
        _player.GlobalPosition = Chapter1.Site + new Vector3(14f, -11f, 64f);
        await Frames(10);
        Check("Climbing goes back to how it was", chapter.Now == Chapter1.Phase.Floor3 && Motor.LimbButtons && Motor.HoldShake == 0f && Motor.FallDamage && (_player.CollisionMask & Giant.Layer) == 0, $"{chapter.Now}");
    }

    private static void Pad(JoyButton button, bool down)
    {
        if (Input.IsJoyButtonPressed(0, button) == down) return;
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Pressure = down ? 1f : 0f });
    }

    private static void Stick(float side, float up)
    {
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = side });
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = -up });
    }

    private async Task Tap(string action) { Input.ActionPress(action); await Frames(2); Input.ActionRelease(action); await Frames(1); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private void Check(string name, bool ok, string detail) { if (!ok) _failures++; GD.Print($"{(ok ? "PASS" : "FAIL")}  {name}  ({detail})"); }
}

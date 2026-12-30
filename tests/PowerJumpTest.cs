using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// The Parkour class's jumps by hand: the power picked is the distance flown, nothing aims for the player, and the landing is judged
public partial class PowerJumpTest : Node
{
    private int _failures;
    private Node3D _scene;
    private DemoPlayer _player;
    private readonly List<LandingGrade> _grades = [];
    private static readonly Vector3 Open = new(20f, 60f, 20f);      // a floor of its own, high above the map

    private ParkourMotor Motor => _player.Motor;

    public override async void _Ready()
    {
        AddChild(_scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _player.Enemies = false;
        Motor.ClumsyMovement = Motor.FallDamage = false;
        Motor.LandingJudged += (grade, _) => _grades.Add(grade);
        Box(Open + Vector3.Down * 0.5f, new(40f, 1f, 40f));
        try { await Distances(); await Gap(); await Turns(); await Rolls(); await Camera(); await LongPrime(); await Others(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Distances()
    {
        _player.UseClass("Parkour");
        var flown = new List<float>();
        foreach (int hold in new[] { 17, 40, 78 })
        {
            await Place(Open + Vector3.Up * 0.05f);
            bool shown = false;
            Input.ActionPress("prime_stance");
            for (int i = 0; i < hold; i++) { await Frames(1); shown |= _player.Power.IsShown; }
            float meter = Motor.PowerMeter;
            Input.ActionRelease("prime_stance");
            await Land();
            flown.Add(Open.Z - _player.GlobalPosition.Z);
            Check($"Held {hold} frames: the meter shows", shown, $"{meter:0.00}, {flown[^1]:0.00} m");
        }
        Check("More power flies further", flown[1] > flown[0] + 0.5f && flown[2] > flown[1] + 0.5f, string.Join(", ", flown));
        Check("As far as a person can", flown[0] > 0.4f && flown[2] is > 2.4f and < 4f, $"{flown[0]:0.00} to {flown[2]:0.00} m");
    }

    // The same gap can be undershot, hit and overshot
    private async Task Gap()
    {
        Motor.Agility.Rating = 8;       // an ordinary body from here on
        Vector3 from = Open + Vector3.Up * 1.5f;
        Box(from + Vector3.Down * 0.75f, new(1f, 1.5f, 1f));
        Vector3 post = from + Vector3.Forward * 2.4f;
        Box(post + Vector3.Down * 0.75f, new(1f, 1.5f, 0.6f));
        var ends = new List<string>();
        foreach (int hold in new[] { 17, 60, 78 })
        {
            await Place(from + Vector3.Up * 0.05f);
            Input.ActionPress("prime_stance");
            await Frames(hold);
            Input.ActionRelease("prime_stance");
            await Land(false);
            Vector3 at = _player.GlobalPosition - post;
            ends.Add($"{(at.Y > -0.2f && !Motor.IsHanging ? "on" : at.Z > 0f ? "short" : "over")}");
        }
        Check("One gap: short, on it, over it", ends is ["short", "on", "over"], string.Join(", ", ends));
    }

    private async Task Turns()
    {
        async Task<LandingGrade> Turn(bool strict, int push, bool tuck)
        {
            Motor.StrictLandings = strict;
            await Place(Open + Vector3.Up * 0.05f + Vector3.Right * 6f);
            Input.ActionPress("prime_stance");
            await Frames(78);
            Input.ActionRelease("prime_stance");
            await Frames(3);
            if (push > 0) { Input.ActionPress("look_down"); Input.ActionPress("spin_modifier"); }
            if (tuck) Input.ActionPress("slide");
            await Frames(push);
            Input.ActionRelease("look_down"); Input.ActionRelease("spin_modifier"); Input.ActionRelease("slide");
            await Until(() => _grades.Count > 0, 120);
            await Frames(3);
            return _grades.Count > 0 ? _grades[0] : (LandingGrade)(-1);
        }
        Check("Strict: a plain jump lands clean", await Turn(true, 0, false) == LandingGrade.Clean, Said);
        Check("Strict: half over is a bail", await Turn(true, 40, false) == LandingGrade.Bail && Motor.IsRagdolling, $"{Said}, limp {Motor.IsRagdolling}");
        Check("Strict: a little over is sketchy", await Turn(true, 12, false) == LandingGrade.Sketchy && Motor.IsStumbling, $"{Said}, stumbling {Motor.IsStumbling}");
        Check("Forgiving: the same finds its feet", await Turn(false, 12, false) == LandingGrade.Clean, Said);
        Check("Forgiving: half over, let go in time, is no bail", await Turn(false, 30, false) != LandingGrade.Bail, Said);
        Motor.StrictLandings = false;
        // On the map's own floor, which is thin enough to be left lying under
        var limp = (ParkourRagdoll)_player.FindChildren("*", "", true, false).First(n => n is ParkourRagdoll);
        float lowest = 100f;
        foreach (int push in new[] { 32, 40, 48 })
        {
            Motor.StrictLandings = true;
            await Place(new Vector3(50f, 0.05f, 36f));
            await Frames(25);
            _grades.Clear();
            Input.ActionPress("prime_stance");
            await Frames(78);
            Input.ActionRelease("prime_stance");
            await Frames(3);
            Input.ActionPress("spin_modifier"); Input.ActionPress("look_down"); Input.ActionPress("slide");
            await Frames(push);
            Input.ActionRelease("look_down"); Input.ActionRelease("spin_modifier"); Input.ActionRelease("slide");
            for (int i = 0; i < 90; i++) { await Frames(1); lowest = Mathf.Min(lowest, Mathf.Min(_player.GlobalPosition.Y, limp.IsActive ? limp.Center.Y : 1f)); }
            Check($"Bail after {push} frames of turning", _grades.Contains(LandingGrade.Bail), Said);
        }
        Motor.StrictLandings = false;
        Check("A bail stays on the floor", lowest > -0.3f, $"{lowest:0.00} m");
        async Task<float> Over(bool tuck)
        {
            await Place(Open + Vector3.Up * 12f);
            Input.ActionPress("spin_modifier"); Input.ActionPress("look_down");
            if (tuck) Input.ActionPress("slide");
            await Frames(30);
            float over = Mathf.Abs(Motor.AirSpinRotation.Y);
            Input.ActionRelease("look_down"); Input.ActionRelease("spin_modifier"); Input.ActionRelease("slide");
            return over;
        }
        float open = await Over(false), tucked = await Over(true);
        Check("A tuck turns faster", tucked > open * 1.6f, $"{open:0.00}, {tucked:0.00} rad");
        Motor.StrictLandings = true;
        await Over(false);
        float before = Mathf.Abs(Motor.AirSpinRotation.Y);
        await Frames(20);
        Check("Let go, the turn goes on, slower", Mathf.Abs(Motor.AirSpinRotation.Y) is var after && after > before + 0.1f && after < before + 0.8f, $"{before:0.00} to {after:0.00} rad");
        Motor.StrictLandings = false;
    }

    // A drop: rolls by itself when forgiving, by the button when strict
    private async Task Rolls()
    {
        async Task<(bool Rolled, LandingGrade Grade)> Drop(bool strict, bool press)
        {
            Motor.StrictLandings = strict;
            await Place(Open + Vector3.Up * 2.6f + Vector3.Left * 8f);
            bool rolled = false;
            for (int i = 0; i < 90; i++)
            {
                bool near = press && _player.GlobalPosition.Y - Open.Y < 0.45f && !_player.IsOnFloor();
                if (near) Input.ActionPress("roll");
                await Frames(1);
                rolled |= Motor.IsRolling;
                if (_player.IsOnFloor()) Input.ActionRelease("roll");
            }
            Input.ActionRelease("roll");
            Motor.StrictLandings = false;
            return (rolled, _grades.Count > 0 ? _grades[0] : (LandingGrade)(-1));
        }
        int own = Motor.Agility.Rating;
        Motor.Agility.Rating = 9;       // rolling by oneself starts here
        var easy = await Drop(false, false);
        Motor.Agility.Rating = own;
        Check("Forgiving: rolls out of a drop by itself", easy is (true, LandingGrade.Clean), $"{easy}");
        var missed = await Drop(true, false);
        Check("Strict: no press, no roll", missed is (false, LandingGrade.Sketchy), $"{missed}");
        var timed = await Drop(true, true);
        Check("Strict: a timed press rolls", timed is (true, LandingGrade.Clean), $"{timed}");
    }

    // In the air the right stick looks round, and turns the body only with the modifier held
    private async Task Camera()
    {
        async Task<(float View, float Body)> Look(bool modifier)
        {
            await Place(Open + Vector3.Up * 12f);
            if (modifier) Input.ActionPress("spin_modifier");
            await Frames(2);
            float from = _player.Rotation.Y;
            Input.ActionPress("look_right");
            await Frames(20);
            var turned = (Mathf.Abs(_player.Rotation.Y - from), Mathf.Abs(Motor.AirSpinRotation.X));
            Input.ActionRelease("look_right"); Input.ActionRelease("spin_modifier");
            return turned;
        }
        var plain = await Look(false);
        var held = await Look(true);
        Check("In the air the stick looks round", plain is (> 0.5f, 0f), $"{plain}");
        Check("With RB held it turns the body", held is (< 0.01f, > 0.3f), $"{held}");
        _player.UseClass("None");
        plain = await Look(false);
        Check("Without a class it looks round as well", plain is (> 0.5f, 0f), $"{plain}");
        _player.UseClass("Parkour");
    }

    // Held since long before the box
    private async Task LongPrime()
    {
        Box(Open + new Vector3(-12f, 0.4f, 0f), new(4f, 0.8f, 0.4f));
        foreach (string name in new[] { "Parkour", "Fighter" })
        {
            _player.UseClass(name);
            Motor.AutoVault = false;
            await Place(Open + new Vector3(-12f, 0.05f, 6f));
            Input.ActionPress("prime_stance"); Input.ActionPress("forward");
            await Until(() => Motor.IsVaulting, 120);
            Check($"{name}: RT held all the way to a box vaults it", Motor.IsVaulting, $"{_player.GlobalPosition - Open}");
        }
        _player.UseClass("Parkour");
    }

    private async Task Others()
    {
        _player.UseClass("None");
        await Place(Open + Vector3.Up * 0.05f);
        await Frames(5);
        Check("Without the class, jumps are as before", !Motor.ManualPower && !_player.Power.IsShown);
    }

    private string Said => string.Join(", ", _grades);

    private void Box(Vector3 at, Vector3 size)
    {
        var body = new StaticBody3D { Position = at };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _scene.AddChild(body);
    }

    private async Task Place(Vector3 at)
    {
        foreach (string a in new[] { "prime_stance", "look_down", "look_right", "forward", "spin_modifier", "slide", "roll" }) Input.ActionRelease(a);
        Motor.CancelAll();
        (_player.GlobalPosition, _player.Rotation, _player.Velocity) = (at, Vector3.Zero, Vector3.Zero);
        await Frames(at.Y - Open.Y is < 1f or (> 1.5f and < 1.6f) ? 25 : 1);
        _grades.Clear();
    }

    private async Task Land(bool rest = true)
    {
        await Frames(6);
        await Until(() => _player.IsOnFloor() || Motor.IsHanging, 150);
        await Frames(rest ? 20 : 12);
    }

    private async Task Until(Func<bool> done, int most) { for (int i = 0; i < most && !done(); i++) await Frames(1); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool ok, string detail = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $" ({detail})")}");
        if (!ok) _failures++;
    }
}

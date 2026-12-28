using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourSports;

// Shots land by the numbers and in the real physics, the court swaps the class and gives it back, and every button does its thing.
public partial class BasketballTest : Node
{
    private int _failures;
    private DemoPlayer _player;
    private BasketballCourt _court;
    private BasketballKit Kit => _court.Kit;

    public override async void _Ready()
    {
        Numbers();
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        _court = (BasketballCourt)scene.FindChildren("BasketballCourt", "", true, false)[0];
        await Frames(10);
        await Swap();
        await Passing();
        await Dribbling();
        await Shots();
        await Finishes();
        await Loose();
        await Catching();
        GD.Print(_failures == 0 ? "BASKETBALL TEST PASSED" : $"BASKETBALL TEST FAILED: {_failures}");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Numbers()
    {
        float worst = 0f, flattest = 90f;
        for (float x = 0.8f; x < 11f; x += 0.4f)
        {
            Vector3 from = new(x, 2.4f, 0f), ring = new(0f, ShotMath.RimHeight, 0f), v = ShotMath.Launch(from, ring, ShotMath.Angle(from, ring), step: 1f / 60f), at = from, was = from;
            while (v.Y > 0f || at.Y > ring.Y) { was = at; v.Y -= ShotMath.Gravity / 60f; at += v / 60f; }
            Vector3 through = was.Lerp(at, (was.Y - ring.Y) / (was.Y - at.Y));
            worst = Mathf.Max(worst, (through - ring).Length());
            flattest = Mathf.Min(flattest, Mathf.RadToDeg(Mathf.Atan2(-v.Y, Mathf.Abs(v.X))));
        }
        Check("A perfect shot from anywhere comes down through the middle of the ring", worst < 0.02f && flattest > 38f, $"off by {worst * 100f:0.0} cm at most, {flattest:0} degrees at the flattest");
        Check("The green is wide up close, narrow far out and gone past the range", ShotMath.Window(1.5f, 7.4f) > ShotMath.Window(7f, 7.4f) && ShotMath.Window(7f, 7.4f) > 0.03f && ShotMath.Window(12f, 7.4f) == 0f);
        Check("Early falls short and late goes long", ShotMath.Miss(-0.12f, 0.04f, 5f, 7.4f) < -0.2f && ShotMath.Miss(0.12f, 0.04f, 5f, 7.4f) > 0.2f && ShotMath.Miss(0.03f, 0.04f, 5f, 7.4f) == 0f);
        Check("Strength sets the range", ShotMath.Range(new CharacterStats { Strength = 16 }.ThrowPower) > ShotMath.Range(new CharacterStats { Strength = 8 }.ThrowPower) + 1f);
        Check("Threes from behind the line", ShotMath.Points(6.8f) == 3 && ShotMath.Points(6.6f) == 2);
    }

    private async Task Swap()
    {
        foreach (var name in new[] { "Fighter", "None", "Parkour" })
        {
            _player.UseClass(name);
            await Frames(3);
            _player.Classes.Self.Health = _player.Classes.Self.MaxHealth * 0.5f;
            var mode = _player.Motor.Mode;
            int agility = _player.Motor.Agility.Rating;
            Put(new(0f, 0.1f, 5f));
            await Until(() => Kit != null, 60);
            await Frames(3);
            bool on = _player.Classes.Kit is BasketballKit && _player.HomeClass == name && _player.Classes.KitHasButtons;
            float health = _player.Classes.Self.Health / _player.Classes.Self.MaxHealth;
            Put(new(-12f, 0.1f, 5f));
            await Frames(5);
            Check($"The court makes {name} a Basketball Player and gives the class back", on && Kit == null && (_player.Classes.Kit?.Definition.Name ?? "None") == name && _player.Motor.Mode == mode && _player.Motor.Agility.Rating == agility && _player.WipVelocity == null,
                $"on {on}, now {_player.Classes.Kit?.Definition.Name ?? "None"}, {_player.Motor.Mode}, agility {agility} -> {_player.Motor.Agility.Rating}");
            Check("Walking on is no way to heal", health < 0.6f, $"{health:0.00}");
        }
        _player.UseClass("Fighter");
        Put(new(0f, 0.1f, 5f));
        await Until(() => Kit != null, 60);
        _player.UseClass("Monk");
        await Frames(2);
        Check("A class picked in the menu on the court waits until the player leaves", _player.Classes.Kit is BasketballKit && _player.HomeClass == "Monk");
        string saves = OptionsStore.Keys.Contains("class") ? Saved() : "";
        Check("And that one is what gets saved", saves == "Monk", saves);
        _player.Respawn();
        await Frames(5);
        Check("Starting over off the court is leaving it", Kit == null && _player.Classes.Kit is MonkKit);
        _player.Classes.Self.Restore();
        Put(new(0f, 0.1f, 5f));
        await Until(() => Kit != null, 60);
    }

    private async Task Passing()
    {
        await GetBall();
        Check("A slow pass is caught by itself", Kit.HasBall);
        foreach (var (action, name) in new[] { ("ball_chest_pass", "chest"), ("ball_bounce_pass", "bounce"), ("ball_lob_pass", "lob") })
        {
            await GetBall();
            await Frames(20);
            await Tap(action);
            bool caught = await Until(() => _court.Mate.HasBall, 150);
            Check($"A {name} pass reaches the passer", caught, $"{_court.Ball.State} at {_court.Ball.GlobalPosition - _court.GlobalPosition}");
        }
        // A hard one has to be caught
        await Until(() => _court.Mate.HasBall, 200);
        Kit.Mate.KeepsFor = 100f;
        await Frames(30);
        _court.Mate.Call(true);
        await Until(() => _court.Ball.State == BallState.Pass, 60);
        bool held = await Until(() => Kit.HasBall, 45);
        Check("A hard pass left alone gets away", !held);
        await Until(() => _court.Mate.HasBall, 600);
        await Frames(30);
        _court.Mate.Call(true);
        await Until(() => _court.Ball.State == BallState.Pass, 60);
        await Until(() => _court.Ball.GlobalPosition.DistanceTo(_player.GlobalPosition + Vector3.Up * 1.15f) < 2.4f, 60);
        await Tap("ball_chest_pass");
        Check("A hard pass is caught with a press in time", await Until(() => Kit.HasBall, 30));
        Kit.Mate.KeepsFor = 1f;
    }

    private async Task Dribbling()
    {
        await GetBall();
        await Until(() => Kit.Play == BallPlay.Dribble, 60);
        float low = 9f, high = 0f;
        int still = 0;
        for (int i = 0; i < 120; i++) { await Frames(1); low = Mathf.Min(low, _court.Ball.GlobalPosition.Y); high = Mathf.Max(high, _court.Ball.GlobalPosition.Y); if (Kit.Play == BallPlay.Dribble) still++; }
        Check("Automatic: the ball bounces between floor and hand by itself", still == 120 && low < 0.2f && high is > 0.85f and < 1.2f, $"{low:0.00}..{high:0.00} m");

        foreach (var (stick, name) in new[] { (new Vector2(-1f, 0f), "Left"), (new Vector2(1f, 0f), "Right"), (new Vector2(0f, 1f), "Behind") })
        {
            int before = Kit.Hand;
            float x = _player.GlobalPosition.X;
            await Stick(stick, 4);
            var move = Kit.Move;
            await Frames(40);
            int want = name switch { "Left" => 0, "Right" => 1, _ => 1 - before };
            Check($"Right stick, {name}: the ball ends in that hand and the feet go along", move.ToString() == name && Kit.Hand == want && Mathf.Abs(_player.GlobalPosition.X - x) > 0.25f, $"{move}, hand {before} -> {Kit.Hand}, {_player.GlobalPosition.X - x:0.00} m");
        }
        int hand = Kit.Hand;
        Vector3 from = _player.GlobalPosition;
        await Tap("ball_spin");
        bool spun = Kit.Play == BallPlay.Spin;
        await Frames(40);
        Check("The spin move carries on past, in the other hand", spun && Kit.Play == BallPlay.Dribble && Kit.Hand != hand && _player.GlobalPosition.DistanceTo(from) > 1.2f, $"{_player.GlobalPosition.DistanceTo(from):0.0} m");

        BasketballKit.Rules.ManualDribble = true;
        Put(new(0f, 0.1f, 5f));
        await Frames(2);
        int bounces = 0;
        float was = 0f;
        for (int i = 0; i < 260 && Kit.Play == BallPlay.Dribble; i++)
        {
            if (Kit.Phase < was) { bounces++; await Tap("ball_push"); }
            was = Kit.Phase;
            await Frames(1);
        }
        Check("Manual: a press for every bounce keeps it going", bounces >= 4 && Kit.Play == BallPlay.Dribble, $"{bounces} bounces");
        await Frames(90);
        Check("Manual: without one the ball is picked up, and slows the feet", Kit.Play == BallPlay.Hold && Kit.MoveScale < 0.5f);
        await Tap("ball_push");
        await Frames(2);
        Check("Manual: another press dribbles again", Kit.Play == BallPlay.Dribble);
        BasketballKit.Rules.ManualDribble = false;
    }

    // Holds the shot button for so long, from there, and says what came of it
    private async Task<(bool In, ShotCall? Call)> Shot(Vector3 spot, int frames)
    {
        await GetBall();
        Put(spot);
        await Until(() => Kit.Play is BallPlay.Hold or BallPlay.Dribble && _player.IsOnFloor(), 60);
        await Frames(15);       // down from where it was put
        int made = Kit.Made, taken = Kit.Taken;
        Input.ActionPress("ball_shoot");
        await Until(() => Kit.Play is BallPlay.Shoot or BallPlay.Layup or BallPlay.Dunk, 10);
        await Until(() => Kit.Meter >= frames / 60f - 0.001f, 70);
        Input.ActionRelease("ball_shoot");
        await Until(() => Kit.Taken > taken, 60);
        var call = Kit.LastCall;
        await Until(() => Kit.Made > made || _court.Ball.Shot == null, 200);
        return (Kit.Made > made, call);
    }

    private async Task Shots()
    {
        int points = Kit.Points;
        foreach (var spot in new Vector3[] { new(0f, 0.1f, 8.2f), new(-4f, 0.1f, 9f), new(4.2f, 0.1f, 11f), new(0f, 0.1f, 5.3f), new(-6.3f, 0.1f, 8f) })
        {
            float far = (spot with { Y = 0f }).DistanceTo(new Vector3(0f, 0f, BasketballCourt.HoopAt));
            var (went, call) = await Shot(spot, 30);
            Check($"Let go in the green from {far:0.0} m it goes in", went && call == ShotCall.Excellent, $"{call}, {Kit.Made}/{Kit.Taken}, last {_court.Ball.GlobalPosition - _court.GlobalPosition}");
        }
        Check("Two for near ones and three from behind the line", Kit.Points - points == 2 + 2 + 2 + 3 + 3, $"{Kit.Points - points}");
        var early = await Shot(new(0f, 0.1f, 6.5f), 14);
        Check("Too early: short", !early.In && early.Call == ShotCall.Early, $"{early}, {Kit.Play}, meter {Kit.Meter:0.00}, {Kit.Host.Notice}, {_court.Ball.State}, {_player.GlobalPosition - _court.GlobalPosition}");
        var late = await Shot(new(0f, 0.1f, 6.5f), 50);
        Check("Held too long: it goes by itself, late", !late.In && late.Call == ShotCall.Late, $"{late}");

        await GetBall();
        int taken = Kit.Taken;
        await Until(() => Kit.Play == BallPlay.Dribble, 60);
        await Tap("ball_shoot");
        await Frames(8);
        Check("A tap is a pump fake: the ball stays in the hands", Kit.HasBall && Kit.Taken == taken, $"{Kit.Play}");
    }

    private async Task Finishes()
    {
        foreach (bool dunk in new[] { false, true })
        {
            await GetBall();
            Put(new(-1.5f, 0.1f, 7.6f));
            await Until(() => Kit.Play == BallPlay.Dribble, 60);
            int made = Kit.Made;
            Input.ActionPress("forward");
            if (dunk) Input.ActionPress("ball_turbo");
            await Until(() => Kit.Distance < 3.2f, 120);
            Input.ActionPress("ball_shoot");
            await Frames(3);
            var play = Kit.Play;
            Input.ActionRelease("ball_shoot");
            float top = 0f;
            for (int i = 0; i < 100 && Kit.Made == made; i++) { await Frames(1); top = Mathf.Max(top, _player.GlobalPosition.Y); }
            Input.ActionRelease("forward");
            Input.ActionRelease("ball_turbo");
            Check(dunk ? "With turbo, running in is a dunk" : "Running in is a layup", play == (dunk ? BallPlay.Dunk : BallPlay.Layup) && Kit.Made == made + 1, $"{play}, up {top:0.00} m, ball {_court.Ball.GlobalPosition - _court.GlobalPosition}");
            await Until(() => Kit.Play == BallPlay.Free && _player.IsOnFloor(), 90);
            Check("And lands on its feet", _player.IsOnFloor() && _player.WipVelocity == null && !_player.Motor.IsRagdolling);
        }
    }

    private async Task Loose()
    {
        await GetBall();
        _court.Ball.Drop(new Vector3(0f, 2f, -4f));
        await Frames(60);
        Put((_court.Ball.GlobalPosition - _court.GlobalPosition) with { Y = 0.1f });
        Check("A ball on the floor is picked up by walking to it", await Until(() => Kit.HasBall, 60));
        // Up for one coming down
        Put(new(0f, 0.1f, 5f));
        await Frames(10);
        _court.Ball.Drop(Vector3.Zero);
        _court.Ball.GlobalPosition = _player.GlobalPosition + new Vector3(0f, 3.7f, 0.2f);
        _court.Ball.LinearVelocity = Vector3.Zero;
        await Frames(24);
        await Tap("ball_lob_pass");
        bool up = false;
        for (int i = 0; i < 40 && !up; i++) { await Frames(1); up = Kit.HasBall && !_player.IsOnFloor(); }
        Check("Jumping takes the rebound out of the air", up || Kit.HasBall, $"{Kit.Play}, {_court.Ball.State}");
        await Until(() => _player.IsOnFloor(), 60);
        _court.Ball.Drop(Vector3.Zero);
        _court.Ball.GlobalPosition = _court.GlobalPosition + new Vector3(30f, 2f, 5f);
        Check("One that leaves the court comes back to the passer", await Until(() => _court.Mate.HasBall || Kit.HasBall, 300));
        Put(new(-12f, 0.1f, 5f));
        await Frames(10);
        Check("Leaving with the ball leaves the ball", Kit == null && _court.Ball.Holder != _player);
    }

    private async Task Catching()
    {
        _player.UseClass("None");
        Put(new(-14f, 0.1f, 3f));
        await Frames(20);
        var bottle = Prop.Spawn(_player.GetParent(), PropKind.Bottle, _player.GlobalPosition + _player.Classes.Self.Facing * 5f + Vector3.Up);
        await Frames(2);
        bottle.Release(PropHands.Lob(bottle.GlobalPosition, _player.GlobalPosition + Vector3.Up * 1.2f, 9f, 9.8f));
        await Until(() => _player.PropHands.Incoming() == bottle, 60);
        Check("A thrown bottle can be seen coming", _player.PropHands.Incoming() == bottle);
        await Tap("attack");
        await Frames(2);
        Check("Attack catches it out of the air", _player.PropHands.Held == bottle);
    }

    // --- helpers

    private static string Saved()
    {
        OptionsStore.Save("class");
        var file = new ConfigFile();
        file.Load(OptionsStore.File);
        return file.GetValue("options", "class", "").AsString();
    }

    private void Put(Vector3 at)
    {
        _player.GlobalPosition = _court.GlobalPosition + at;
        _player.Velocity = Vector3.Zero;
        Vector3 to = new Vector3(0f, 0f, BasketballCourt.HoopAt) - at;
        _player.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
    }

    private async Task GetBall()
    {
        await Until(() => Kit.Play is BallPlay.Free or BallPlay.Hold or BallPlay.Dribble && _player.IsOnFloor(), 120);
        if (Kit.HasBall) return;
        if (!On()) Put(new(0f, 0.1f, 5f));
        if (!_court.Mate.HasBall) _court.Mate.Give();
        await Until(() => Kit.HasBall, 240);
        await Frames(10);
        bool On() => BasketballCourt.On(_player.GlobalPosition);
    }

    private async Task Tap(string action)
    {
        Input.ActionPress(action);
        await Frames(2);
        Input.ActionRelease(action);
        await Frames(1);
    }

    private async Task Stick(Vector2 at, int frames)
    {
        foreach (var (axis, value) in new[] { (JoyAxis.RightX, at.X), (JoyAxis.RightY, at.Y) }) Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });
        await Frames(frames);
        foreach (var axis in new[] { JoyAxis.RightX, JoyAxis.RightY }) Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = 0f });
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task<bool> Until(Func<bool> done, int most)
    {
        for (int i = 0; i < most && !done(); i++) await Frames(1);
        return done();
    }

    private void Check(string what, bool ok, string detail = "")
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $"  ({detail})")}");
    }
}

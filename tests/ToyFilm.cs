using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Films one toy in the toy corner of the yard, in the player's own view: -- film=Nailgun|Lasso|Flamethrower|Grease|Wand
// With --write-movie and --fixed-fps 30. Cut what it makes to the frames of its FILM line, as tools/film.sh does.
public partial class ToyFilm : Node
{
    private DemoPlayer _p;
    private ToyYard _yard;
    private const string Use = DemoPlayer.UseOrbAction, Alt = DemoPlayer.ToyAltAction;

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Tap(string action, int held = 4) { Input.ActionPress(action); await Frames(held); Input.ActionRelease(action); await Frames(4); }
    private Vector3 At(int i, float high) => _yard.Person(i) is not { } one ? ToyYard.People : one.Doll?.Center ?? one.GlobalPosition + Vector3.Up * one.Combatant.Height * high;

    // The view swings round to it over this many steps
    private async Task Aim(Func<Vector3> at, int steps = 30)
    {
        for (int i = steps; i > 0; i--)
        {
            Vector3 to = at() - _p.Camera.Camera.GlobalPosition, now = -_p.Camera.Camera.GlobalBasis.Z;
            float share = Mathf.Min(1f, 2f / i);
            _p.RotateY(Mathf.AngleDifference(Mathf.Atan2(-now.X, -now.Z), Mathf.Atan2(-to.X, -to.Z)) * share);
            _p.Camera.AddPitch((Mathf.Asin(to.Normalized().Y) - Mathf.Asin(now.Y)) * share);
            await Frames(1);
        }
    }

    public override async void _Ready()
    {
        GD.Seed(3);
        RenderingServer.RenderLoopEnabled = false;      // until the action starts. Needs --fixed-fps
        typeof(DemoPlayer).GetProperty("YardRules")?.SetValue(null, true);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _p = map.GetNode<DemoPlayer>("Player");
        await Frames(20);
        _yard = (ToyYard)FindChild("ToyYard", true, false);
        (_p.GlobalPosition, _p.Rotation) = (new(22.4f, 0.05f, 8.2f), new(0f, -Mathf.Pi / 2f, 0f));
        _yard.Summon(true);
        var toy = Enum.Parse<ToyKind>(OS.GetCmdlineUserArgs().First(a => a.StartsWith("film="))[5..]);
        _p.TakeToy(toy);
        await Aim(() => At(1, 0.68f));
        await Frames(40);
        foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) if (!_p.Toys.IsAncestorOf(layer)) ((CanvasLayer)layer).Visible = false;
        RenderingServer.RenderLoopEnabled = true;
        int from = Engine.GetFramesDrawn();
        await Frames(20);
        switch (toy)
        {
            case ToyKind.Nailgun:
                for (int i = 0; i < 4; i++) { await Aim(() => At(i, i % 2 == 0 ? 0.68f : 0.5f), 26); await Tap(Use); await Frames(14); await Tap(Use); }
                await Frames(70); await Tap(Alt); await Frames(70);
                break;
            case ToyKind.Lasso:
                await Aim(() => At(0, 0.9f)); await Tap(Use); await Frames(35);
                await Aim(() => ToyYard.Gallows + Vector3.Up * (ToyYard.BeamHigh + 0.15f)); await Tap(Alt); await Frames(10);
                await Tap(Use, 130); await Aim(() => At(0, 0.5f)); await Frames(130);
                break;
            case ToyKind.Flamethrower:
                _p.GlobalPosition += Vector3.Right * 2f; await Frames(5);
                Input.ActionPress(Use); await Aim(() => At(2, 0.6f), 50); await Frames(20); Input.ActionRelease(Use); await Frames(50);
                await Aim(() => At(3, 0.3f)); await Tap(Alt); await Frames(110);
                break;
            case ToyKind.Grease:
                await Aim(() => At(1, 0f)); await Tap(Use); await Frames(50); await Aim(() => At(3, 0f)); await Tap(Use); await Frames(100);
                await Tap(Alt); await Frames(130);
                break;
            case ToyKind.Wand:
                await Aim(() => At(1, 0.68f), 10); Input.ActionPress(Use); await Frames(15);
                await Aim(() => ToyYard.People + new Vector3(0f, 4f, 1f), 50); await Aim(() => ToyYard.People + new Vector3(0f, 2.6f, -1f), 40);
                await Aim(() => At(3, 0.6f), 24); await Tap(Alt); Input.ActionRelease(Use); await Frames(60);
                await Aim(() => new Vector3(24.1f, 0.5f, 13.2f)); Input.ActionPress(Use); await Frames(10); await Aim(() => ToyYard.People + new Vector3(0f, 3f, 0f), 40); await Aim(() => At(0, 0.6f), 24); await Tap(Alt); Input.ActionRelease(Use); await Frames(70);
                break;
        }
        GD.Print($"FILM {from} {Engine.GetFramesDrawn()}");
        GetTree().Quit();
    }
}

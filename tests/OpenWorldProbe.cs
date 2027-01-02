using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;
using Rideables;

// What the five suites of the open-world area have in common: the map with the area open, and hands on the sticks
public abstract partial class OpenWorldProbe : Node
{
    protected DemoPlayer Player;
    protected OpenWorld World;
    protected Node3D Map;
    private int _failed, _checked;

    protected void Check(string name, bool ok, string detail = "")
    {
        _checked++;
        if (!ok) _failed++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name}{(detail == "" ? "" : $"  ({detail})")}");
    }

    protected async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    protected async Task<bool> Until(Func<bool> done, float seconds)
    {
        for (int i = 0; i < seconds * 60f && !done(); i++) await Frames(1);
        return done();
    }

    protected abstract Task Run();

    public override async void _Ready()
    {
        try
        {
            Map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
            AddChild(Map);
            Player = Map.GetNode<DemoPlayer>("Player");
            Player.Enemies = false;
            await Frames(3);
            World = OpenWorld.Open(Player);
            await Frames(20);
            await Run();
        }
        catch (Exception e) { Check("no exception", false, e.ToString()); }
        GD.Print(_failed == 0 ? $"ALL PASSED ({_checked})" : $"{_failed} of {_checked} FAILED");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    // From the world's corner, and above the ground there: the other way round from World.At
    protected Vector3 Local(Vector3 global) { Vector3 at = global - World.GlobalPosition; return at with { Y = at.Y - Land.Level(at.X, at.Z) }; }
    protected Vector3 Me => Local(Player.GlobalPosition);

    // On foot or astride: the stick toward a place, whichever way one looks
    protected void Steer(Vector3 to, bool fast, float push = 1f)
    {
        Vector3 way = ((to - Me) with { Y = 0f }).Normalized().Rotated(Vector3.Up, -Player.Rotation.Y) * push;
        void Hold(string action, float much) { if (much > 0.01f) Input.ActionPress(ButtonMap.Id(action), much); else Input.ActionRelease(ButtonMap.Id(action)); }
        Hold("right", way.X); Hold("left", -way.X); Hold("backward", way.Z); Hold("forward", -way.Z);
        Hold("sprint", fast ? 1f : 0f);
    }

    protected void Loose() { foreach (string action in new[] { "right", "left", "backward", "forward", "sprint" }) Input.ActionRelease(ButtonMap.Id(action)); }

    protected async Task<bool> GoBy(Vector3[] way, bool fast, float near = 3f, float each = 25f, Action every = null)
    {
        foreach (var to in way)
        {
            int left = (int)(each * 60f);
            while (((Me - to) with { Y = 0f }).Length() > near && left-- > 0) { Steer(to, fast); every?.Invoke(); await Frames(1); }
            if (left <= 0) { Loose(); GD.Print($"      stuck at {Me} on the way to {to}, going {Player.Ride?.Going}, balked {World.Horse.Balked}"); return false; }
        }
        Loose();
        return true;
    }

    protected async Task Tap(string action)
    {
        Input.ActionPress(ButtonMap.Id(action));
        await Frames(2);
        Input.ActionRelease(ButtonMap.Id(action));
        await Frames(2);
    }

    // Nothing of the body in a wall and ground under the feet
    protected bool StandsFree(out string why)
    {
        var space = Player.GetWorld3D().DirectSpaceState;
        var ask = new PhysicsShapeQueryParameters3D { Shape = new CapsuleShape3D { Radius = 0.25f, Height = 1.5f }, Transform = new(Basis.Identity, Player.GlobalPosition + Vector3.Up * 1f), CollisionMask = 1, Exclude = [Player.GetRid()] };
        var hits = space.IntersectShape(ask);
        why = string.Join(", ", hits.Select(h => ((Node)h["collider"].AsGodotObject()).Name)) + $" at {Me}";
        return hits.Count == 0 && Player.IsOnFloor();
    }
}

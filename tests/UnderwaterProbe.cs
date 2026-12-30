using System;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// What the swimming suites have in common: the map with the sunken temple open, and hands on the sticks in all three directions
public abstract partial class UnderwaterProbe : Node
{
    protected DemoPlayer Player;
    protected SunkenTemple Temple;
    protected ParkourClasses.Combatant Self => Player.Classes.Self;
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
            var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
            AddChild(map);
            Player = map.GetNode<DemoPlayer>("Player");
            Player.Enemies = false;
            await Frames(3);
            Temple = SunkenTemple.Open(Player);
            await Frames(20);
            await Run();
        }
        catch (Exception e) { Check("no exception", false, e.ToString()); }
        Loose();
        GD.Print(_failed == 0 ? $"ALL PASSED ({_checked})" : $"{_failed} of {_checked} FAILED");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    protected Vector3 Me => Player.GlobalPosition - SunkenTemple.Site;
    protected static void Hold(string action, bool on) { if (on) Input.ActionPress(ButtonMap.Id(action)); else Input.ActionRelease(ButtonMap.Id(action)); }
    protected void Loose() { foreach (string action in new[] { "right", "left", "backward", "forward", "sprint", "jump", "slide", "roll" }) Hold(action, false); }

    protected async Task Put(Vector3 at, float yaw = Mathf.Pi)
    {
        Loose();
        Player.GoTo(SunkenTemple.Site + at, yaw, 8);
        await Frames(4);
    }

    // Looks at a place, all the way up or down too, and swims there. to is where the hips should go
    protected void Look(Vector3 to)
    {
        Vector3 way = to - Me - Vector3.Up * 0.95f;
        Player.Rotation = new(0f, Mathf.Atan2(-way.X, -way.Z), 0f);
        Player.Camera.AddPitch(Mathf.Atan2(way.Y, new Vector2(way.X, way.Z).Length()) - Player.Camera.Pitch);
    }

    protected async Task<bool> SwimTo(Vector3 to, float near = 0.8f, bool kick = false, float seconds = 20f, Action every = null)
    {
        int left = (int)(seconds * 60f);
        while ((to - Me - Vector3.Up * 0.95f).Length() > near && left-- > 0) { Look(to); Hold("forward", true); Hold("sprint", kick); every?.Invoke(); await Frames(1); }
        Loose();
        return left > 0;
    }
}

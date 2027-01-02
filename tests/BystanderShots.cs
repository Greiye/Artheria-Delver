using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The player's blows on a townsperson and on the guardian, by the pad's own buttons: pictures, or the moves for a clip. Runs on older versions too.
//   godot --path . res://tests/bystander_shots.tscn -- out=<folder> | --write-movie x.avi ... -- film
public partial class BystanderShots : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private DemoPlayer _p;
    private Camera3D _eye;
    private string _out;

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        _out = args.FirstOrDefault(a => a.StartsWith("out="))?[4..];
        Wounds.Roll = () => 0.99f;
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _p = map.GetNode<DemoPlayer>("Player");
        _p.Enemies = false;
        await Frames(3);
        AddChild(_eye = new Camera3D { Fov = 32f });
        var who = new Townsfolk { Called = "Barkeeper", Shirt = new(0.55f, 0.5f, 0.4f), Position = Open + new Vector3(0f, 0f, -0.72f), Rotation = new(0f, Mathf.Pi, 0f) };
        map.AddChild(who);
        _p.GoTo(Open, 0f, 8);
        Look(Open + new Vector3(1.9f, 1.6f, 1.2f), Open + new Vector3(0f, 1.15f, -0.7f));
        foreach (CanvasLayer l in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) l.Visible = false;
        await Frames(40);
        await Punches(4);
        await Fence();
        await Frames(50);
        await Blows(3);
        _p.Classes.StandDown();
        _p.GoTo(Open + new Vector3(-2.5f, 0f, 1f), 0f, 8);
        Look(Open + new Vector3(0.5f, 1.55f, 1.6f), Open + new Vector3(0f, 1.1f, -1f));
        await Frames(50);
        await Shot("person");

        who.QueueFree();
        var giant = new Giant { Player = _p, Position = Open + new Vector3(0f, 0f, -3f) };
        map.AddChild(giant);
        _p.CollisionMask |= Giant.Layer;
        await Frames(5);
        Vector3 leg = giant.PartAt("RightLeg") with { Y = Open.Y };
        _p.GoTo(leg + Vector3.Back * 0.85f, 0f, 8);
        Look(leg + new Vector3(2.4f, 2f, 3f), leg + new Vector3(0f, 1.3f, 0.3f));
        await Frames(30);
        await Punches(3);
        await Fence();
        await Frames(50);
        await Blows(3);
        _p.GoTo(leg + new Vector3(-3f, 0f, 2f), 0f, 8);
        Look(leg + new Vector3(0.3f, 1.5f, 2.6f), leg + Vector3.Up * 1.3f);
        await Frames(50);
        await Shot("giant");
        GD.Print("SHOTS DONE");
        GetTree().Quit();
    }

    // LT held: RT straight, then from either side and from below
    private async Task Punches(int n)
    {
        void Axis(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });
        ClassController.SharedControls = true;      // as the game has it, not the suites
        _p.UseClass("Boxer");
        await Frames(5);
        if (!_p.Classes.InCombat) await Press("shared_lock", 20);
        Axis(JoyAxis.TriggerLeft, 1f);
        await Frames(30);
        for (int i = 0; i < n; i++)
        {
            Axis(JoyAxis.RightX, i % 3 - 1f); Axis(JoyAxis.RightY, i % 2 == 0 ? 0f : -0.6f); await Frames(25);
            Axis(JoyAxis.TriggerRight, 1f); await Frames(5); Axis(JoyAxis.TriggerRight, 0f); await Frames(35);
        }
        Axis(JoyAxis.RightX, 0f); Axis(JoyAxis.RightY, 0f); Axis(JoyAxis.TriggerLeft, 0f);
        await Frames(20);
    }
    private async Task Fence() { ClassController.SharedControls = false; _p.UseClass("Fighter"); await Frames(10); if (!_p.Classes.SwordOut) _p.Classes.ToggleSword(); if (!_p.Classes.InCombat) await Press("shared_lock", 5); }
    private async Task Blows(int n) { for (int i = 0; i < n; i++) await Press(ClassController.SwingAction, 45); }
    private async Task Press(string button, int after) { Input.ActionPress(button); await Frames(4); Input.ActionRelease(button); await Frames(after); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) { if (IsInstanceValid(_eye)) _eye.Current = true; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); } }
    private void Look(Vector3 from, Vector3 at) => _eye.LookAtFromPosition(from, at);
    private async Task Shot(string name) { await Frames(2); if (_out != null) GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png"); }
}

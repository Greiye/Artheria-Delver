using System;
using System.Linq;
using Godot;

// A picture of the hall from anywhere, of any version of it: -- out=/tmp/a.png from=-9,2.1,2.4 to=-12.5,0.8,-2.4
// For tools/progress.sh. Needs a display and --fixed-fps 60
public partial class HallShot : Node
{
    public override async void _Ready()
    {
        string Arg(string name) => OS.GetCmdlineUserArgs().First(a => a.StartsWith(name + "="))[(name.Length + 1)..];
        Vector3 Point(string name) => Arg(name).Split(',').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray() is var p ? new(p[0], p[1], p[2]) : default;
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        var camera = new Camera3D { Fov = 55f };
        AddChild(camera);
        camera.LookAtFromPosition(Point("from"), Point("to"));
        for (int i = 0; i < 6; i++) { camera.MakeCurrent(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(Arg("out"));
        GetTree().Quit();
    }
}

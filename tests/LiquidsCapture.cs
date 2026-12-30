using System.Threading.Tasks;
using BuildingModule;
using Godot;

// Renders the pools of the building yard:
//   godot --fixed-fps 60 --path . res://tests/liquids_capture.tscn -- --out=<dir>
public partial class LiquidsCapture : Node
{
    public override async void _Ready()
    {
        string dir = "user://liquids-capture";
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--out=")) dir = arg["--out=".Length..];
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(dir));
        GetWindow().Size = new Vector2I(1280, 720);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        var yard = map.GetNode<BuildingYard>("BuildingYard");
        await Frames(6);
        yard.Visit("res://demo/buildings/pools.building.json");
        var pools = yard.Visitor;
        Vector3 At(float x, float y, float z) => pools.ToGlobal(pools.Data.Settled * new Vector3(x, y, z));
        var camera = new Camera3D { Fov = 60f };
        AddChild(camera);
        foreach (var (name, stand, from, to) in new[]
        {
            ("all", new Vector3(-10f, 2f, 0f), new Vector3(-13f, 7f, 7f), new Vector3(0f, 1.5f, 0f)),
            ("water", new Vector3(-9f, 1f, 0.5f), new Vector3(-11f, 4.2f, 4.5f), new Vector3(-7f, 1.6f, 0f)),
            ("lava", new Vector3(-0.25f, 2f, 0f), new Vector3(-3.5f, 4f, 4.5f), new Vector3(0f, 1.8f, 0f)),
            ("acid", new Vector3(3f, 2f, 0f), new Vector3(2f, 4.2f, 4.5f), new Vector3(6f, 1.6f, 0f)),
        })
        {
            player.GlobalPosition = At(stand.X, stand.Y + 0.02f, stand.Z);
            player.Velocity = Vector3.Zero;
            camera.LookAtFromPosition(At(from.X, from.Y, from.Z), At(to.X, to.Y, to.Z));
            camera.MakeCurrent();
            await Frames(12);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
            GD.Print($"saved {name}, {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls, liquid {pools.Liquids.Triangles} triangles");
        }
        GetTree().Quit();
    }

    // Draws only the last few. Needs --fixed-fps; take the switch out if the yard gets GPU particles
    private async Task Frames(int n)
    {
        RenderingServer.RenderLoopEnabled = false;
        for (int i = 0; i < n; i++) { if (n - i == 5) RenderingServer.RenderLoopEnabled = true; await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    }
}

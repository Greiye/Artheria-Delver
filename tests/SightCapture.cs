using System.Threading.Tasks;
using Godot;

// Renders the dungeon with limited sight off, on, and with the torch burnt out:
//   godot --fixed-fps 60 --path . res://tests/sight_capture.tscn -- --out=<dir>
public partial class SightCapture : Node
{
    private string _out = "user://sight-capture";

    // Draws nothing while waiting but the last frames. Needs --fixed-fps; take the switch out if the dungeon gets GPU particles.
    private async Task Frames(int n)
    {
        RenderingServer.RenderLoopEnabled = false;
        for (int i = 0; i < n; i++) { if (n - i == 5) RenderingServer.RenderLoopEnabled = true; await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    }

    private async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png");
        GD.Print($"saved {name} draw calls {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)}");
    }

    public override async void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--out=")) _out = arg["--out=".Length..];
        OptionsStore.File = "user://sight_capture.cfg";     // not the player's own switches
        SystemRegistry.Reload();
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(_out));
        GetWindow().Size = new Vector2I(1280, 720);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        await Frames(2);
        player.UseClass("Fighter");
        var chapter = Chapter1.Open(player, 3);
        await Frames(20);
        foreach (var (name, z) in new[] { ("hall", 9f), ("golem", 50f) })
            foreach (bool on in new[] { false, true })
            {
                SystemRegistry.SetPending("limited-sight", on);
                player.GoTo(Chapter1.Site + new Vector3(0, -11.5f, z), Mathf.Pi, player.Motor.Row.Rating);
                await Frames(8);
                await Shot($"{name}-{(on ? "limited" : "off")}");
            }
        Chapter1Rules.TorchBurnSeconds = 0.5f;
        player.GoTo(Chapter1.Site + new Vector3(0, -11.5f, 26f), Mathf.Pi, player.Motor.Row.Rating);
        await Frames(240);
        GD.Print($"torch {chapter.TorchBurn:0.00} sight {chapter.SightRange:0.0} m");
        await Shot("torch-out");
        GetTree().Quit(0);
    }
}

using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Renders the WIP bay professions for visual checks (UI minimized: meters off,
// only the bay readout shows):
//   godot --path . res://tests/wip_capture.tscn -- --out=<dir>
// Saves numbered PNG frames (for an mp4) plus named stills: bay, ride, ollie,
// kickflip, butterfly.
public partial class WipCapture : Node
{
    private string _out = "user://wip-capture";
    private int _frame;
    private DemoPlayer _player;
    private TestStations _stations;

    private async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png");
        GD.Print("saved " + name);
    }

    private async Task Frames(int n, bool record = true)
    {
        for (int i = 0; i < n; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (record && i % 3 == 0)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng($"{_out}/frame_{_frame++:D4}.png");
            }
        }
    }

    public override async void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--out=")) _out = arg["--out=".Length..];
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(_out));
        GetWindow().Size = new Vector2I(1280, 720);

        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        _player.MetersOnScreen = false;
        _player.UiModeSetting = UiMode.Minimal;   // clip UI: minimized + transparent
        _stations = _player.GetParent().GetNode<TestStations>("Stations");
        var bay = _stations.Wip;
        await Frames(10, record: false);

        // Bay overview from the gate
        _stations.Go(System.Array.FindIndex(TestStations.All, s => s.Position == WipBay.SwordStation));
        await Frames(20, record: false);
        _player.GlobalPosition = WipBay.Origin + new Vector3(0f, 1.2f, -14f);
        _player.Rotation = new Vector3(0f, Mathf.Pi, 0f);
        _player.Camera.ResetPitch();
        await Frames(15);
        await Shot("01-wip-bay");

        // Sword-rider: deploy, ride the lane, ollie the barrier, kickflip the pad
        _stations.Go(System.Array.FindIndex(TestStations.All, s => s.Position == WipBay.SwordStation));
        await Frames(20, record: false);
        bay.Sword.ForceToggle();
        await Frames(28);
        _player.GlobalPosition = WipBay.Origin + new Vector3(-21f, 0.2f, -4f);
        _player.Velocity = Vector3.Zero;
        await Frames(10, record: false);
        await Shot("02-deploy-ride");
        bay.Sword.ForceSpeed(6.5f);
        await Frames(38);
        await Shot("03-riding-lane");
        bay.Sword.ForceTrick(SwordTrick.Ollie);
        await Frames(11);
        await Shot("04-ollie");
        await Frames(55);
        _player.GlobalPosition = WipBay.Origin + new Vector3(-6f, 0.2f, -4f);
        _player.Velocity = Vector3.Zero;
        await Frames(15);
        bay.Sword.ForceSpeed(4.5f);
        bay.Sword.ForceTrick(SwordTrick.Kickflip);
        await Frames(14);
        await Shot("05-kickflip");
        await Frames(60);

        // Literal Trickster: butterfly kick down the mat lane
        _stations.Go(System.Array.FindIndex(TestStations.All, s => s.Position == WipBay.TricksterStation));
        await Frames(25, record: false);
        _player.GlobalPosition = WipBay.Origin + new Vector3(11f, 0.2f, 4f);
        _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
        _player.Velocity = Vector3.Zero;
        await Frames(15, record: false);
        bay.Trickster.ForceLaunch();
        await Frames(13);
        await Shot("06-butterfly-kick");
        await Frames(70);
        await Shot("07-butterfly-landing");

        GD.Print($"frames={_frame}");
        GetTree().Quit(0);
    }
}

using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Renders the WIP bay professions for visual checks (UI minimized: meters off,
// only the bay readout shows):
//   godot --path . res://tests/wip_capture.tscn -- --out=<dir>
// Saves numbered PNG frames (for an mp4) plus named stills: bay, deploy, lean, ollie,
// kickflip, butterfly, dismiss.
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

        // Sword-rider animations: mid-draw deploy, carve lean, ollie tuck,
        // kickflip with the blade mid-spin, dismiss mid-sheathe. Positions are
        // clear of station signs so nothing blocks the character.
        _stations.Go(System.Array.FindIndex(TestStations.All, s => s.Position == WipBay.SwordStation));
        await Frames(20, record: false);
        _player.GlobalPosition = WipBay.Origin + new Vector3(-20f, 0.2f, -4f);
        _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
        _player.Velocity = Vector3.Zero;
        await Frames(12, record: false);
        bay.Sword.ForceToggle();
        await Frames(7);                       // ~halfway through the 0.35 s draw
        await Shot("02-deploy-anim");
        await Frames(28);
        bay.Sword.ForceSpeed(6.5f);
        bay.Sword.ForceLean(1f, 2f);
        await Frames(34);
        await Shot("03-riding-lean-anim");
        await Frames(20, record: false);

        _player.GlobalPosition = WipBay.Origin + new Vector3(-19f, 0.2f, -4f);
        bay.Sword.ForceHeading(-Mathf.Pi / 2f);
        _player.Velocity = Vector3.Zero;
        await Frames(12, record: false);
        bay.Sword.ForceSpeed(5f);
        bay.Sword.ForceTrick(SwordTrick.Ollie);
        await Frames(14);                       // knees tucked over the blade
        await Shot("04-ollie-anim");
        await Frames(55);

        _player.GlobalPosition = WipBay.Origin + new Vector3(-6f, 0.2f, -4f);
        bay.Sword.ForceHeading(-Mathf.Pi / 2f);
        _player.Velocity = Vector3.Zero;
        await Frames(12, record: false);
        bay.Sword.ForceSpeed(4f);
        bay.Sword.ForceTrick(SwordTrick.Kickflip);
        await Frames(9);                        // blade edge-on, halfway through its roll through its roll
        await Shot("05-kickflip-anim");
        await Frames(60);
        bay.Sword.ForceToggle();                // dismiss: kick hilt up, sheathe
        await Frames(11);
        await Shot("07-dismiss-anim");
        await Frames(30);

        // Literal Trickster: butterfly kick, horizontal mid-spin. Start east
        // of the station label so it stays behind the camera.
        _stations.Go(System.Array.FindIndex(TestStations.All, s => s.Position == WipBay.TricksterStation));
        await Frames(25, record: false);
        _player.GlobalPosition = WipBay.Origin + new Vector3(20f, 0.2f, 4f);
        _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);   // east, camera behind, station sign behind camera
        _player.Velocity = Vector3.Zero;
        await Frames(15, record: false);
        bay.Trickster.ForceLaunch();
        await Frames(21);                       // phase ~0.5: body flat, legs scissored
        await Shot("06-butterfly-anim");
        await Frames(45);
        await Shot("08-butterfly-landing-anim");

        GD.Print($"frames={_frame}");
        GetTree().Quit(0);
    }
}

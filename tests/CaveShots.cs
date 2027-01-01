using System.Linq;
using System.Threading.Tasks;
using Godot;

// Stills of the temple caves. Run windowed: godot --path . res://tests/cave_shots.tscn -- out=/tmp/shots [only=name] [walk=2]
public partial class CaveShots : Node
{
    private static readonly (string Name, int Part, Vector3 From, Vector3 To, float Fov)[] Views =
    [
        ("f1_entry", 2, new(-3.6f, 3.4f, -32f), new(1.2f, 5.2f, 4f), 72f),
        ("f1_stone", 2, new(-4.9f, 1.75f, -12.6f), new(-3.5f, 1.4f, -8.4f), 55f),
        ("f1_disc", 2, new(5.5f, 6.5f, -22f), new(-1f, 3f, -4f), 75f),
        ("f1_face", 2, new(6f, 3f, -6f), new(-20f, 7f, -16f), 70f),
        ("f1_house", 2, new(-6f, 3f, -20f), new(16f, 3f, -11f), 65f),
        ("f1_up", 2, new(-2f, 1.8f, -20f), new(0f, 16f, -6f), 85f),
        ("f2_hall", 3, new(1.5f, -9.8f, 6f), new(-0.5f, -10.4f, 26f), 72f),
        ("f2_mid", 3, new(-4f, -9.5f, 34f), new(1f, -9.5f, 60f), 72f),
        ("f2_guardian", 3, new(4.5f, -9f, 51f), new(-1f, -8f, 64f), 72f),
        ("torch", 3, Vector3.Zero, Vector3.Zero, 50f),        // the player on Floor 2, from in front
        ("f3_top", 4, new(-3f, 0.5f, 98f), new(1f, 3f, 114f), 75f),
        ("f3_traps", 4, new(3.5f, -6.5f, 77f), new(0f, -7.4f, 88f), 75f),
        ("f3_climb", 4, new(2f, -8.5f, 78f), new(0f, -1f, 104f), 75f),
    ];

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        string Arg(string key) => args.FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];
        string dir = Arg("out") ?? "/tmp/shots", only = Arg("only");
        DirAccess.MakeDirRecursiveAbsolute(dir);
        if (Arg("walk") is { } walk) { await Walk(int.Parse(walk)); GetTree().Quit(); return; }
        int part = -1; Node3D map = null; DemoPlayer player = null; Camera3D camera = null;
        foreach (var view in Views.Where(v => only == null || v.Name.Contains(only)))
        {
            if (view.Part != part)
            {
                map?.Free();
                map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
                AddChild(map);
                player = map.GetNode<DemoPlayer>("Player");
                player.Enemies = false;
                await Frames(2);
                player.UseClass("Fighter");
                Enter(player, part = view.Part);
                await Frames(20);
                foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) ((CanvasLayer)layer).Visible = false;
                map.AddChild(camera = new Camera3D { Far = 300f });
                camera.MakeCurrent();
            }
            camera.Fov = view.Fov;
            if (view.Name == "torch")
            {
                // Not drawn while waiting: without a graphics card every frame takes a second. Needs --fixed-fps
                RenderingServer.RenderLoopEnabled = false;
                for (int i = 0; i < 400 && !player.CanProcess(); i++) await Frames(1);      // held still while the floor's title shows
                await Frames(90);       // time to take it out
                RenderingServer.RenderLoopEnabled = true;
                // From in front: the game's own camera is behind the player, and takes the view back every frame
                Vector3 at = player.GlobalPosition, ahead = ((at - player.Camera.Camera.GlobalPosition) with { Y = 0f }).Normalized(), side = ahead.Cross(Vector3.Up);
                camera.LookAtFromPosition(at + ahead * 2.6f - side * 1.4f + Vector3.Up * 1.55f, at - side * 0.25f + Vector3.Up * 1.2f);
                for (int i = 0; i < 12; i++) { camera.MakeCurrent(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            else
            {
                camera.LookAtFromPosition(Chapter1.Site + view.From, Chapter1.Site + view.To);
                await Frames(14);
            }
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{view.Name}.png");
            GD.Print("shot ", view.Name, " draws ", Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame), " tris ", Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame));
        }
        GetTree().Quit();
    }

    // Part 2 starts with the climb up to the temple: past it, to Floor 1
    private static void Enter(DemoPlayer player, int part)
    {
        var chapter = Chapter1.Open(player, part);
        if (part != 2) return;
        player.GetParent().GetNode<DelveIntro>("DelveIntro").QueueFree();
        chapter.StartDungeon();
    }

    // For --write-movie: the player's own camera, walking in. walk=2 the cavern, walk=4 the climb out.
    private async Task Walk(int part)
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Frames(2);
        player.UseClass("Fighter");
        Enter(player, part);
        foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) ((CanvasLayer)layer).Visible = false;
        await Frames(30);
        Input.ActionPress("forward");
        await Frames(170);
        Input.ActionRelease("forward");
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}

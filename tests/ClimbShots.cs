using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Stills of every landmark climb, or with film=1 and --write-movie the start of each, ending with the mouse. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/climb_shots.tscn -- out=/tmp/climbs [only=6] [film=1] [list=1]
public partial class ClimbShots : Node
{
    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        string Arg(string key) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];
        string dir = Arg("out") ?? "/tmp/climbs", only = Arg("only");
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        GetViewport().Disable3D = true;
        await Frames(3);
        if (Arg("list") != null)
        {
            GetViewport().Disable3D = false;
            ClimbPicker.Open(player);
            for (int k = 0; k < 8; k++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/list.png");
            GetTree().Quit();
            return;
        }
        if (Arg("film") != null) { await Film(player, only?.Split(',').Select(int.Parse).ToArray() ?? [1]); GetTree().Quit(); return; }
        for (int i = 0; i < ClimbLevel.All.Length; i++)
        {
            if (only != null && !only.Split(',').Contains((i + 1).ToString())) continue;
            var level = ClimbLevel.Open(player, i);
            player.Cinematic(true);
            level.Run.Visible = false;
            foreach (var l in level.Run.GetChildren().OfType<Label3D>()) l.Modulate = l.OutlineModulate = Colors.Transparent;
            await Frames(10);
            Input.ActionPress("forward");
            for (int j = 0; j < 420 && !(player.Motor.IsLimbClimbing && player.GlobalPosition.Y > 1.6f); j++) { if (j % 40 == 39) Input.ActionPress("jump"); if (j % 40 == 3) Input.ActionRelease("jump"); await Frames(1); }
            Input.ActionRelease("forward"); Input.ActionRelease("jump");
            await Frames(20);
            float h = level.Plan.Height;
            using var camera = new Camera3D { Far = 400f, Fov = 60f };
            AddChild(camera);
            camera.LookAtFromPosition(ClimbLevel.Site + new Vector3(h * 0.5f, h * 0.45f, h * 1.15f + 6f), ClimbLevel.Site + new Vector3(0f, h * 0.55f, 0f));
            camera.MakeCurrent();
            GetViewport().Disable3D = false;
            for (int k = 0; k < 6; k++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{i + 1}.png");
            player.Camera.Camera.MakeCurrent();
            for (int k = 0; k < 4; k++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{i + 1}_near.png");
            GetViewport().Disable3D = true;
            camera.QueueFree();
        }
        GetTree().Quit();
    }
    // A few seconds high up on each, then on the last one the right hand and left foot moved by a pointer drawn over the picture
    private async Task Film(DemoPlayer player, int[] which)
    {
        foreach (int n in which)
        {
            GetViewport().Disable3D = true;
            var level = ClimbLevel.Open(player, n - 1);
            player.Cinematic(true);
            foreach (var l in level.Run.GetChildren().OfType<Label3D>()) l.Modulate = l.OutlineModulate = Colors.Transparent;
            int stage = level.Plan.Stages.Length - 2;
            var ledge = level.Plan.Course.Gates[stage].Back;
            player.GoTo(ledge, 0f, 12);
            await Frames(10);
            Input.ActionPress("forward");
            for (int j = 0; j < 200 && !player.Motor.IsLimbClimbing; j++) { if (j % 40 == 9) Input.ActionPress("jump"); if (j % 40 == 13) Input.ActionRelease("jump"); await Frames(1); }
            Input.ActionRelease("jump");
            GetViewport().Disable3D = false;
            await Frames(n == which[^1] ? 130 : 170);
            if (n != which[^1]) continue;
            Input.ActionRelease("forward");
            await Frames(30);
            player.Drag.Enabled = true;
            await Frames(20);
            foreach (int limb in new[] { 1, 3, 0, 2 }) await Drag(player, limb);
            await Frames(30);
        }
    }

    private async Task Drag(DemoPlayer player, int limb)
    {
        var motor = player.Motor;
        Vector2 Screen(Vector3 at) => GetViewport().GetCamera3D().UnprojectPosition(at);
        void Mouse(Vector2 at, bool? down) { InputEvent e = down is { } d ? new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = d, Position = at, GlobalPosition = at } : new InputEventMouseMotion { Position = at, GlobalPosition = at }; Input.ParseInputEvent(e); }
        Vector2 from = Screen(motor.Limbs[limb].Point), to = Screen(motor.Limbs[limb].Point + Vector3.Up * 0.42f);
        Input.WarpMouse(from);
        await Frames(12);
        Mouse(from, true);
        for (int i = 1; i <= 40; i++) { Input.WarpMouse(from.Lerp(to, Mathf.SmoothStep(0f, 1f, i / 40f))); await Frames(1); }
        await Frames(8);
        Mouse(to, false);
        GD.Print($"limb {limb} moved by the pointer: on {motor.Limbs[limb].On}, q {motor.Limbs[limb].Quality:0.0}");
        await Frames(25);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

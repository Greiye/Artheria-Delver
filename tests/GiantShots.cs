using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Stills of the guardian in its hall. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/giant_shots.tscn -- out=/tmp/giant
public partial class GiantShots : Node
{
    private DemoPlayer _player;
    private Chapter1 _chapter;
    private string _dir;
    private Giant Giant => _chapter.Guardian;

    public override async void _Ready()
    {
        _dir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "/tmp/giant";
        DirAccess.MakeDirRecursiveAbsolute(_dir);
        GetViewport().Disable3D = true;
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _player = map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        _chapter = Chapter1.Open(_player, 3);
        await Frames(5);
        foreach (var foe in GetTree().Root.FindChildren("*", "ClassEnemy", true, false)) foe.QueueFree();
        GameMode.Debug = false;
        _player.Classes.Self.MaxHealth = _player.Classes.Self.Health = 9999f;
        _player.GoTo(Chapter1.Site + new Vector3(0f, -11.9f, 50.6f), Mathf.Pi, 8);
        await Frames(150);
        await Shot("1_shown");
        await Frames(100);
        await Shot("1_shown_end");
        if (IsInstanceValid(_chapter.Shot)) _chapter.Shot.End();
        await Frames(20);
        await Shot("1_hall");
        await Shot("1_whole", new(-5f, -7f, 56.5f), new(0f, -7f, 66f));
        _player.GoTo(Chapter1.Site + new Vector3(1f, -11.9f, 57f), Mathf.Pi, 8);
        for (int i = 0; i < 900 && !(Giant.Now == Giant.Doing.Slamming); i++) await Frames(1);
        await Frames(75);
        await Shot("2_slam_up", new(-5f, -8f, 55.8f), new(0f, -7f, 63f));
        await Frames(20);
        await Shot("2_slam_down");
        // Up the calf
        for (int i = 0; i < 40 && !_player.Motor.IsLimbClimbing; i++)
        {
            Vector3 leg = Giant.PartAt("RightLeg") with { Y = Chapter1.Site.Y - 11.9f };
            _player.GoTo(leg - Giant.GlobalBasis.Z * 0.95f, Giant.Rotation.Y + Mathf.Pi, 8);
            await Frames(4);
            Input.ActionPress("jump"); await Frames(3); Input.ActionRelease("jump");
            await Frames(20);
        }
        await Up(40);
        await Shot("3_calf");
        await Shot("3_calf_wide", Beside(3.4f, 1.6f, -3.4f), At(1f));
        Input.ActionPress("interact"); await Frames(90);
        await Shot("4_draining");
        await Frames(140); Input.ActionRelease("interact");
        await Shot("5_kneels", Beside(5f, 3.4f, -4.6f), At(3f));
        await Up(330);
        await Shot("6_back");
        await Shot("6_back_wide", Beside(4f, 6.5f, -5.6f), At(5f));
        for (int i = 0; i < 1200 && Giant.Now != Giant.Doing.Shaking; i++) await Frames(1);
        await Frames(45);
        await Shot("7_shaking", Beside(4f, 6.5f, -5.6f), At(5f));
        while (Giant.Broken < 3) { Giant.Break(); await Frames(5); }
        await Frames(420);
        await Shot("8_bowed", new(-5f, -8.5f, 56f), new(0f, -9.5f, 64f));
        GetTree().Quit();
    }

    // Beside it, whichever way it has turned; in the chapter's own space
    private Vector3 Beside(float right, float up, float ahead) => Giant.Position + Giant.Basis * new Vector3(-right, up, ahead);
    private Vector3 At(float up) => Giant.Position + Vector3.Up * up;

    private async Task Up(int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            bool still = Giant.Now is Giant.Doing.Warning or Giant.Doing.Shaking;
            if (still) Input.ActionRelease("forward"); else Input.ActionPress("forward");
            if (_player.Motor.IsLimbClimbing) _player.Rotation = new(0f, Mathf.LerpAngle(_player.Rotation.Y, Mathf.Atan2(_player.Motor.ClimbNormal.X, _player.Motor.ClimbNormal.Z), 0.15f), 0f);
            await Frames(1);
        }
        Input.ActionRelease("forward");
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Shot(string name, Vector3? from = null, Vector3? to = null)
    {
        Camera3D camera = null;
        if (from is { } eye) { _chapter.AddChild(camera = new Camera3D { Far = 300f }); camera.LookAtFromPosition(Chapter1.Site + eye, Chapter1.Site + to.Value); camera.MakeCurrent(); }
        GetViewport().Disable3D = false;
        for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
        GD.Print("shot ", name, " ", Giant.Now, " climbing ", _player.Motor.IsLimbClimbing);
        GetViewport().Disable3D = true;
        if (camera != null) { _player.Camera.Camera.MakeCurrent(); camera.QueueFree(); }
    }
}

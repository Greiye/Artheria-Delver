using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// The stall's gauntlets and boots on whoever bought them, from four sides. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/gear_shots.tscn -- out=/tmp/gear [ware=boots]
public partial class GearShots : Node
{
    public override async void _Ready()
    {
        string Arg(string key) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];
        string dir = Arg("out") ?? "/tmp/gear";
        bool boots = Arg("ware") == "boots";
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Frames(3);
        // A build without them has the class as it was
        var ware = DelveIntro.WareNamed(boots ? "boots" : "gauntlets");
        if (ware.Cue == "longsword") player.UseClass(boots ? "Taekwondo" : "Boxer"); else DelveIntro.Equip(player, ware);
        player.CarrySteered();
        player.GoTo(new(20f, 0.05f, 28f), 0f, 8);
        var light = new OmniLight3D { Position = new(20.6f, 2.2f, 26f), OmniRange = 7f, LightEnergy = 1.5f };
        map.AddChild(light);
        var camera = new Camera3D { Fov = 32f };
        map.AddChild(camera);
        var hud = GetTree().Root.FindChildren("*", "CanvasLayer", true, false).Cast<CanvasLayer>();
        foreach (bool up in new[] { false, true })
        {
            if (up) Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerLeft, AxisValue = 1f });
            await Frames(50);
            foreach (var layer in hud) layer.Visible = false;
            foreach (var hung in player.Weapons.Skeleton.GetChildren().Where(c => c.Name.ToString().StartsWith("Gear_"))) foreach (var thing in hung.GetChildren().OfType<Node3D>()) thing.Visible = false;       // not what the hall gives to carry
            foreach (var (name, side) in new[] { ("front", new Vector3(0.5f, 0.1f, -1f)), ("left", new Vector3(-1f, 0.1f, -0.15f)), ("right", new Vector3(1f, 0.1f, -0.15f)), ("back", new Vector3(-0.3f, 0.2f, 1f)) })
            {
                Vector3 at = player.GlobalPosition + Vector3.Up * (boots ? 0.4f : up ? 1.35f : 1.05f);
                camera.LookAtFromPosition(at + side.Normalized() * (boots ? 2f : 1.9f), at);
                camera.MakeCurrent();
                for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                GetViewport().GetTexture().GetImage().SavePng($"{dir}/{(up ? "up" : "rest")}_{name}.png");
            }
        }
        GetTree().Quit();
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

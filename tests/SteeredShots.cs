using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// A picture of each steered weapon in the Default Fighter's hands, steered up and to the right.
// Run with a display: godot --rendering-driver vulkan --resolution 640x720 --path . res://tests/steered_shots.tscn -- out=/tmp/shots
public partial class SteeredShots : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);

    public override async void _Ready()
    {
        string dir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "user://";
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Frames(3);
        player.UseClass("Fighter");
        player.CarrySteered([.. SteeredWeapon.All.Select(k => k.Id)]);
        player.GlobalPosition = Open;
        player.Rotation = Vector3.Zero;
        if (player.Dog != null) (player.Dog.Visible, player.Visual.Visible, player.Dog.ProcessMode) = (false, true, ProcessModeEnum.Disabled);     // the human body holds them
        var camera = new Camera3D { Fov = 42f };
        map.AddChild(camera);
        var classes = player.Classes;
        foreach (var item in classes.Carried.ToArray())
        {
            classes.Hold(item);
            Input.ActionPress(ClassController.SteerAction);
            Input.ActionPress("look_right", 0.7f);
            Input.ActionPress("look_up", 0.6f);
            await Frames(50);
            camera.LookAtFromPosition(Open + new Vector3(-0.9f, 1.5f, -3.6f), Open + new Vector3(0.25f, 1.35f, 0f));
            for (int i = 0; i < 6; i++)
            {
                foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) ((CanvasLayer)layer).Visible = false;
                camera.MakeCurrent();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{classes.Sword.Kind.Name.ToLower().Replace(' ', '-')}.png");
        }
        GetTree().Quit();
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

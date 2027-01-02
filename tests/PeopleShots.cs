using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Kori, a soldier, somebody from town, the dog, a mermaid, smoke and sparks side by side in the yard, from the same places in every version: their pictures,
// for before and after. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/people_shots.tscn -- out=/tmp/people
public partial class PeopleShots : Node
{
    private static readonly (string Name, Vector3 From, Vector3 At)[] Views =
    [
        ("both", new(20.55f, 1.3f, 16.2f), new(20.55f, 0.95f, 20f)), ("kori", new(20.1f, 1.62f, 18.75f), new(20f, 1.5f, 20f)),
        ("soldier", new(21.0f, 1.66f, 18.75f), new(21.1f, 1.5f, 20f)), ("back", new(20.55f, 1.5f, 23.4f), new(20.55f, 0.95f, 20f)),
        ("town", new(18f, 1.4f, 17.2f), new(18.2f, 1.1f, 20f)), ("dog", new(21.4f, 1.3f, 16.4f), new(23f, 0.75f, 20f)),
        ("mermaid", new(25.4f, 1.6f, 15.8f), new(25f, 1.25f, 20f)), ("coat", new(20.1f, 1.45f, 17.6f), new(20f, 1.05f, 20f)),
        ("effects", new(29.4f, 1.3f, 15.4f), new(29.4f, 1.1f, 20f)),
    ];

    public override async void _Ready()
    {
        string dir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "/tmp/people";
        DirAccess.MakeDirRecursiveAbsolute(dir);
        GD.Seed(1);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Frames(3);
        player.UseClass("Fighter");
        player.GoTo(new(20f, 0.05f, 20f), 0f, 8);
        map.AddChild(new CombatDummy { Position = new(21.1f, 0.05f, 20f) });
        map.AddChild(new Townsfolk { Position = new(18.6f, 0.05f, 20f), Shirt = new(0.25f, 0.42f, 0.3f), Pants = new(0.35f, 0.25f, 0.16f) });
        map.AddChild(new Townsfolk { Position = new(17.7f, 0.05f, 20f), Shirt = new(0.62f, 0.5f, 0.3f), Pants = new(0.2f, 0.22f, 0.3f) });
        Model("res://demo/chapter1/company/dog.glb", new(23f, 0.05f, 20f), 0.9f);
        Model("res://demo/underwater/models/mermaid.glb", new(25f, 0.3f, 20f), 0.645f);
        foreach (float x in new[] { 18.4f, 20.6f, 24f }) map.AddChild(new OmniLight3D { Position = new(x, 2.2f, 17.6f), OmniRange = 8f, LightEnergy = x == 20.6f ? 1.3f : 0.6f });
        SmokeCloud.Rise(map, new(28.4f, 0.05f, 20f), 0.8f);
        var sparks = CombatFx.Sparks(new(0.35f, 0.7f, 1f), 60, 0.8f, 0.14f);
        map.AddChild(sparks);
        (sparks.Position, sparks.Emitting) = (new(30.6f, 1.2f, 20f), true);
        var camera = new Camera3D { Fov = 32f };
        map.AddChild(camera);
        await Frames(50);
        foreach (CanvasLayer layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) layer.Visible = false;
        GetTree().Paused = true;
        foreach (var (name, from, at) in Views)
        {
            if (name == "coat") { player.Outfit = Outfit.LabCoat; player.Dress(); }
            camera.LookAtFromPosition(from, at);
            camera.MakeCurrent();
            for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
        }
        OS.Kill(OS.GetProcessId());        // in the cloud's software renderer Quit() never ends once there has been smoke or sparks, in older versions too

        void Model(string file, Vector3 where, float scale)
        {
            var model = GD.Load<PackedScene>(file).Instantiate<Node3D>();
            (model.Position, model.RotationDegrees, model.Scale) = (where, new(0f, 180f, 0f), Vector3.One * scale);
            map.AddChild(model);
            ((AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0]).Play("idle");
        }
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

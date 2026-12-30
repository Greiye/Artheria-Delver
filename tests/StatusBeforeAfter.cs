using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// The same blows on the same four enemies, for progress/: one is set alight, two are cut down, the last is badly hurt.
// Uses nothing that came with the status effects, so that it runs on a version from before them too.
public partial class StatusBeforeAfter : Node
{
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Block(Vector3 at, Vector3 size, Color color)
    {
        var block = new StaticBody3D { Position = at, CollisionLayer = 1 };
        block.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        block.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = color } } });
        AddChild(block);
    }

    public override async void _Ready()
    {
        GD.Seed(3);
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        var player = scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        player.Enemies = false;
        foreach (CanvasLayer l in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) l.Offset = new Vector2(9000f, 0f);
        Vector3 open = new(-88f, 0.05f, 118f);
        Block(open + new Vector3(0f, -0.55f, -8f), new Vector3(44f, 1f, 40f), new Color(0.42f, 0.4f, 0.36f));
        Block(open + new Vector3(-9f, 1.2f, -13f), new Vector3(5f, 2.5f, 0.5f), new Color(0.5f, 0.36f, 0.24f));
        Block(open + new Vector3(8f, 1.2f, -15f), new Vector3(5f, 2.5f, 0.5f), new Color(0.5f, 0.36f, 0.24f));
        player.GlobalPosition = open;
        var camera = new Camera3D { Fov = 50f };
        AddChild(camera);
        camera.GlobalPosition = open + new Vector3(-1.5f, 4.2f, 7f);
        camera.LookAt(open + new Vector3(0f, 0.6f, -5f));
        camera.MakeCurrent();
        await Frames(5);

        var squad = new EnemySquad(new EnemyTuning { GetUp = false, Damage = 0.1f });
        var foes = new[] { -4f, -1.4f, 1.4f, 4f }.Select(x => player.MakeFoe("Fighter", open + new Vector3(x, 0f, -5f), squad, Mathf.Pi)).ToArray();
        await Frames(30);
        foreach (var foe in foes) foe.Brain.Notice(player.Classes.Self);
        HitInfo Blow(int i, float share, float burn = 0f) => new() { Source = player.Classes.Self, Damage = foes[i].Combatant.MaxHealth * share, Unblockable = true, Burn = burn, Direction = Vector3.Forward };
        GD.Print("FILM ", Engine.GetFramesDrawn());
        await Frames(30);
        foes[0].Combatant.Take(Blow(0, 0.02f, 4f));
        await Frames(75);
        foes[3].Combatant.Take(Blow(3, 0.92f));
        await Frames(20);
        foreach (int i in new[] { 1, 2 }) { foes[i].Combatant.Take(Blow(i, 2f)); await Frames(20); }
        await Frames(420);
        GetTree().Quit();
    }
}

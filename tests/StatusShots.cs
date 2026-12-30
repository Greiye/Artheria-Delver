using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Pictures and a film of the status yard and of enemies running away. Run it with a screen, or under xvfb-run:
//   godot --path . --rendering-driver vulkan --fixed-fps 30 --write-movie out.avi res://tests/status_shots.tscn -- out=/tmp/shots
public partial class StatusShots : Node
{
    private DemoPlayer _p;
    private Camera3D _camera;
    private string _out;

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Still(string name)
    {
        if (DisplayServer.GetName() == "headless") return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png");
    }
    private void Block(Vector3 at, Vector3 size, Color color)
    {
        var block = new StaticBody3D { Position = at, CollisionLayer = 1 };
        block.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        block.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = color } } });
        AddChild(block);
    }
    private void Look(Vector3 from, Vector3 at) { _camera.GlobalPosition = from; _camera.LookAt(at); _camera.MakeCurrent(); }

    public override async void _Ready()
    {
        _out = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "/tmp/shots";
        DirAccess.MakeDirRecursiveAbsolute(_out);
        GD.Seed(3);
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _p = scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _p.Enemies = false;
        foreach (CanvasLayer l in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) l.Offset = new Vector2(9000f, 0f);   // hiding the HUD hides the practice yards with it
        AddChild(_camera = new Camera3D { Fov = 50f });

        // Everyone at their plate, then one after the other from close by
        _p.GlobalPosition = StatusYard.Origin + new Vector3(0f, 0.05f, -5.5f);
        Look(StatusYard.Origin + new Vector3(0f, 6f, -15f), StatusYard.Origin + new Vector3(0f, 0.8f, 2f));
        await Frames(85);
        await Still("yard");
        await Frames(35);
        for (int i = 0; i < 5; i++)
        {
            Vector3 one = StatusYard.PlateAt(i) + new Vector3(i == 3 ? 0.8f : 0f, 1f, 3f);
            // The yard gives them all theirs again every six seconds: this one gets it when it is looked at
            var folk = GetNode<StatusYard>(GetTree().Root.FindChild("StatusYard", true, false).GetPath());
            Look(one + new Vector3(1.2f, 0.5f, i == 3 ? -3.6f : -2.7f), one);
            await Frames(6);
            var who = folk.Folk(i).Combatant;
            who.Restore();
            if (i == 3) { folk.Folk(5).Combatant.Restore(); folk.Folk(5).Combatant.Soak(); who.Soak(); }
            if (i == 0) who.Ignite(3f); else if (i == 1) who.Soak(); else if (i == 2) who.Chill(0.7f); else if (i == 3) who.Shock(0.7f); else who.Frighten(0.95f);
            await Frames(i == 3 ? 8 : 50);
            if (i == 2) { await Still("chilled"); who.Chill(1f); await Frames(30); }
            await Still(new[] { "burning", "wet", "frozen", "shocked", "afraid" }[i]);
            await Frames(45);
        }

        // Three of them, and what the others make of it when one falls
        // Bare ground with walls to get away behind
        Vector3 open = StatusYard.Origin + new Vector3(0f, 0.05f, 60f);
        Block(open + new Vector3(0f, -0.55f, -8f), new Vector3(44f, 1f, 40f), new Color(0.42f, 0.4f, 0.36f));
        Block(open + new Vector3(-9f, 1.2f, -13f), new Vector3(5f, 2.5f, 0.5f), new Color(0.5f, 0.36f, 0.24f));
        Block(open + new Vector3(8f, 1.2f, -15f), new Vector3(5f, 2.5f, 0.5f), new Color(0.5f, 0.36f, 0.24f));
        _p.GlobalPosition = open;
        await Frames(5);
        var squad = new EnemySquad(new EnemyTuning { GetUp = false });
        var foes = new[] { -2.5f, 0f, 2.5f }.Select(x => _p.MakeFoe("Fighter", open + new Vector3(x, 0f, -3.5f), squad, Mathf.Pi)).ToArray();
        Look(open + new Vector3(-1.5f, 4.2f, 7f), open + new Vector3(0f, 0.6f, -7f));
        await Frames(40);
        foreach (var foe in foes) { foe.Brain.Notice(_p.Classes.Self); foe.Combatant.Frighten(0.7f); }
        await Frames(30);
        foes[1].Combatant.Take(new HitInfo { Source = _p.Classes.Self, Damage = 5f, Knockback = 5f, Direction = Vector3.Forward });
        foes[1].Combatant.Suffer(999f, fall: true);
        foreach (int i in new[] { 0, 2 }) foes[i].Combatant.Frighten(0.3f);
        for (int i = 0; i < 260; i++)
        {
            if (i == 45) await Still("running-away");
            await Frames(1);
        }
        GetTree().Quit();
    }
}

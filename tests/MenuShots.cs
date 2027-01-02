using System;
using System.Linq;
using System.Threading.Tasks;
using ParkourWeapons;
using WeaponCrafting;
using Made = WeaponCrafting.Weapon;
using Slot = ParkourWeapons.Weapon;
using Godot;
using ParkourClasses;

// Takes the main menu's pictures again, from the places in demo/menu/views.json: only=training,random for some of them, out=/tmp/a for another folder.
// Needs a display: xvfb-run -a -s "-screen 0 1280x720x24" godot --rendering-driver vulkan --resolution 1280x720 --fixed-fps 60 --path . res://tests/menu_shots.tscn -- only=training
public partial class MenuShots : Node
{
    public override async void _Ready()
    {
        string Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..];
        var tree = GetTree();
        var only = Arg("only")?.Split(',');
        string folder = Arg("out") ?? ProjectSettings.GlobalizePath("res://demo/menu");
        await Frames(2);
        tree.CurrentScene = null;       // outlives the scenes it opens
        ClassController.SharedControls = DemoPlayer.YardRules = true;
        foreach (var (key, value) in StartMenu.Views)
            if (only == null || only.Contains(key.AsString())) try { await Take(value.AsGodotDictionary(), $"{folder}/{key}.jpg"); } catch (Exception e) { GD.Print($"FAIL {key}: {e}"); }
        tree.Quit();
    }

    private async Task Take(Godot.Collections.Dictionary view, string file)
    {
        var tree = GetTree();
        var old = tree.CurrentScene;
        GetViewport().Disable3D = true;     // drawn on the processor here: only the pictures themselves are
        GD.Seed(3);
        StartMenu.Go(tree, view["open"].AsString());
        for (int i = 0; i < 600 && (tree.CurrentScene == null || tree.CurrentScene == old); i++) await Frames(1);
        await Frames(10);
        float Number(string name, float none) => view.TryGetValue(name, out var n) ? n.AsSingle() : none;
        Vector3 Point(string name) { var p = view[name].AsFloat32Array(); return new(p[0], p[1], p[2]); }
        var player = tree.CurrentScene.GetNodeOrNull<DemoPlayer>("Player");
        if (view.TryGetValue("class", out var named)) player.UseClass(named.AsString());
        if (view.ContainsKey("at")) (player.GlobalPosition, player.Rotation, player.Velocity) = (Point("at"), new(0f, Mathf.DegToRad(Number("turn", 0f)), 0f), Vector3.Zero);
        await Frames((int)Number("wait", 20));
        if (view.ContainsKey("foe"))
        {
            player.Enemies = false;
            (player.GlobalPosition, player.Rotation) = (new(20f, 0.05f, 26f), Vector3.Zero);
            tree.CurrentScene.AddChild(new CombatDummy { Mode = DummyMode.Idle, Position = player.GlobalPosition + Vector3.Forward * Number("foe", 2f), Rotation = new(0f, Mathf.Pi, 0f) });
            await Frames(20);
        }
        if (view.TryGetValue("steps", out var steps))
            foreach (var step in steps.AsGodotArray().Select(s => s.AsGodotArray()))
            {
                var held = step[0].AsString().Split(',', StringSplitOptions.RemoveEmptyEntries);
                foreach (string a in held) Input.ActionPress(a);
                await Frames(step[1].AsInt32());
                foreach (string a in held) Input.ActionRelease(a);
            }
        GetViewport().Disable3D = false;
        if (view.ContainsKey("from"))
        {
            var was = GetViewport().GetCamera3D();
            var camera = new Camera3D { Fov = Number("fov", 60f), Far = was?.Far ?? 400f, Environment = was?.Environment, Attributes = was?.Attributes };
            tree.CurrentScene.AddChild(camera);
            bool world = view.ContainsKey("world");
            Vector3 In(Vector3 p) => world ? p : player.GlobalPosition + player.GlobalBasis * p;
            camera.LookAtFromPosition(In(Point("from")), In(Point("to")));
            camera.MakeCurrent();
            for (int i = 0; i < 2; i++) { camera.MakeCurrent(); await ToSignal(tree, SceneTree.SignalName.ProcessFrame); }
        }
        if (view.TryGetValue("bench", out var made))
        {
            ((Workshop)tree.CurrentScene).Bench.Hold(WeaponFile.Read(FileAccess.GetFileAsString(made.AsString())));
            await Frames(60);
        }
        // Nothing drawn over it, some of which comes back by itself. The racks hide with the HUD
        foreach (var layer in tree.Root.FindChildren("*", "CanvasLayer", true, false).Cast<CanvasLayer>()) layer.Visible = false;
        foreach (var label in tree.Root.FindChildren("*", "Control", true, false).Cast<Control>()) label.Modulate = Colors.Transparent;
        if (!view.ContainsKey("signs")) foreach (var words in tree.Root.FindChildren("*", "Label3D", true, false).Cast<Label3D>()) words.Visible = false;
        if (view.ContainsKey("racks") && tree.CurrentScene.GetNodeOrNull<TestStations>("Stations") is { } racks) racks.Visible = racks.Hud.Visible = true;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SaveJpg(file, 0.82f);
        GD.Print($"{file}: at {player?.GlobalPosition}");
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

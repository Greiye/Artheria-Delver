using System;
using System.Linq;
using System.Threading.Tasks;
using CaptureTool;
using Godot;
using ParkourClasses;

// Each steered Taekwondo kick against a dummy: the raised knee and the moment it lands. With film on it plays them through instead, for --write-movie,
// and fixed plays the class's fixed kicks the same way.
// Run with a display: godot --rendering-driver vulkan --fixed-fps 60 --resolution 640x720 --path . res://tests/taekwondo_shots.tscn -- out=/tmp/shots [film] [fixed]
public partial class TaekwondoShots : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private DemoPlayer _player;
    private CombatDummy _foe;
    private Node3D _map;
    private Camera3D _camera;
    private string _dir;
    private bool _angles;       // tools/film.sh taekwondo_shots kicks <out>: eight sides at once, the dummy hidden
    private AngleRig _rig;
    private int _from;

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        _dir = args.FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "user://";
        _angles = args.Contains("film=kicks");
        string only = args.FirstOrDefault(a => a.StartsWith("only="))?[5..];      // kicks by name
        KickPath.Captured = !args.Contains("plain");                                // plain: the steered kicks before the capture
        bool film = _angles || args.Contains("film"), fixed_ = args.Contains("fixed");
        AddChild(_map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _map.GetNode<DemoPlayer>("Player");
        _player.Enemies = _player.UseFamiliarity = _player.BodyParts = _player.Motor.ClumsyMovement = false;
        await Frames(3);
        if (_player.Dog != null) (_player.Dog.Visible, _player.Visual.Visible, _player.Dog.ProcessMode) = (false, true, ProcessModeEnum.Disabled);
        _player.UseClass("Taekwondo");
        TaekwondoKit.SteeredKicks = !fixed_;
        _map.AddChild(_camera = new Camera3D { Fov = film ? 50f : 42f });
        foreach (var (name, x, y, turning, button) in new[]
        {
            ("front", 0f, 0f, false, "monk_left"), ("roundhouse-right", 1f, 0f, false, "monk_right"), ("roundhouse-left", -1f, 0f, false, "monk_right"), ("high-roundhouse", 0.65f, 0.75f, false, "monk_right"),
            ("low-roundhouse", 0.65f, -0.75f, false, "monk_right"), ("axe", 0f, 1f, false, "monk_right"), ("turning-hook", 1f, 0f, true, "monk_kick"),
        })
        {
            if (only != null && !only.Split(',').Contains(name)) continue;
            await Ready(1.6f);
            bool _hit = false;
            if (_angles) { _foe.Visible = false; if (_rig == null) { _rig = AngleRig.On(_player, r => (r.Size, r.Height) = (3f, 1.1f)); _from = Engine.GetFramesDrawn(); } }
            if (!fixed_) Lean(x, y);
            await Frames(film ? 34 : 30);
            if (!film) await Shot(name + "-1");
            if (turning && !fixed_) { Input.ActionPress("monk_stance"); await Frames(3); }
            if (_angles) await _rig.Still(_dir, name + "-knee");
            float health = _foe.Combatant.Health;
            Input.ActionPress(fixed_ ? button : "monk_power");
            await Frames(1);
            Input.ActionRelease(fixed_ ? button : "monk_power");
            for (int i = 0; i < 70 && (film || _foe.Combatant.Health >= health); i++)
            {
                await Frames(1);
                if (film && i == 26) Free();
                if (_angles && !_hit && _foe.Combatant.Health < health) { _hit = true; await _rig.Still(_dir, name + "-hit"); }
            }
            if (!film) await Shot(name + "-2");
        }
        if (_angles) GD.Print($"FILM {_from} {Engine.GetFramesDrawn()}");
        GetTree().Quit();
    }

    private async Task Shot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
    }

    private async Task Ready(float away)
    {
        Free();
        _player.Classes.StandDown();
        _foe?.QueueFree();
        await Frames(2);
        _map.AddChild(_foe = new CombatDummy { Position = Open + Vector3.Forward * away, Rotation = new Vector3(0f, Mathf.Pi, 0f) });
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        _player.Motor.CancelAll();
        _player.Classes.Self.Restore();
        await Frames(8);
        Input.ActionPress("shared_lock");
        await Frames(1);
        Input.ActionRelease("shared_lock");
        foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) if (layer != _rig) ((CanvasLayer)layer).Visible = false;
        _camera.LookAtFromPosition(Open + new Vector3(2.9f, 1.5f, 1.2f), Open + new Vector3(0f, 1f, -0.55f));
        _camera.MakeCurrent();
        await Frames(14);
        _camera.MakeCurrent();
    }

    private static void Lean(float x, float y)
    {
        foreach (var (action, by) in new[] { ("look_right", x), ("look_left", -x), ("look_up", y), ("look_down", -y) })
            if (by > 0f) Input.ActionPress(action, by);
    }

    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

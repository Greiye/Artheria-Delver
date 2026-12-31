using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Stills of the temple climb and Floor 2 with whoever comes along, and with --write-movie a clip of it. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/level_shots.tscn -- out=/tmp/level [only=leap,dog] [film=belly|climb]
public partial class LevelShots : Node
{
    private DemoPlayer _player;
    private Chapter1 _chapter;
    private DelveIntro _intro;
    private string _dir, _only;
    private bool _film;
    private Vector3 _site;

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); }
    private void Put(Vector3 at) => _player.GoTo(_site + at, Mathf.Pi, 8);
    private bool Wants(string name) => _only == null || _only.Split(',').Any(name.Contains);

    public override async void _Ready()
    {
        string Arg(string key) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];
        (_dir, _only) = (Arg("out") ?? "/tmp/level", Arg("only"));
        string film = Arg("film");
        _film = film != null;
        GetViewport().Disable3D = !_film;
        if (_film) GetViewport().Scaling3DScale = 0.5f;       // drawn on the processor, every pixel counts
        DirAccess.MakeDirRecursiveAbsolute(_dir);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _player = map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        _player.UseClass("Fighter");
        bool climb = film == "climb" || (film == null && (_only?.StartsWith("climb") ?? false));
        _chapter = Chapter1.Open(_player, climb ? 2 : 3);
        _intro = map.GetNodeOrNull<DelveIntro>("DelveIntro");
        _site = climb ? DelveIntro.Site : Chapter1.Site;
        await Frames(5);
        if (climb) { await Until(() => _intro.Now == DelveIntro.Beat.Climb, 200); _player.UseClass("Fighter"); }
        _player.Classes.Self.MaxHealth = _player.Classes.Self.Health = 99999f;
        _player.Cinematic(true);
        if (_film) { if (climb) await FilmClimb(); else await FilmBelly(); }
        else if (climb && _only.StartsWith("climbv")) await ClimbViews();
        else if (climb) await Climb();
        else await Belly();
        GetTree().Quit();
    }

    private async Task Shot(string name, Vector3? from = null, Vector3? to = null)
    {
        if (!Wants(name)) return;
        Camera3D camera = null, was = GetViewport().GetCamera3D();
        if (from is { } eye)
        {
            AddChild(camera = new Camera3D { Far = 200f, Fov = 65f, Environment = was.Environment });
            camera.LookAtFromPosition(_site + eye, _site + to.Value);
            camera.MakeCurrent();
        }
        GetViewport().Disable3D = false;
        for (int i = 0; i < 8; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
        GetViewport().Disable3D = true;
        if (camera != null) { was.MakeCurrent(); camera.QueueFree(); }
    }

    private async Task Belly()
    {
        foreach (int t in new[] { 1, 2, 3, 4 }) { await Frames(58); await Shot($"1_opening{t}"); }
        _chapter.Shot.End();
        await Frames(30);
        SystemRegistry.SetPending("limited-sight", false);
        await Shot("2_landing");
        await Shot("3_causeway", new(5.5f, -7f, 10f), new(-1f, -13f, 19f));
        Put(new(2f, -11.9f, 23.6f)); await Frames(10);
        await Until(() => _chapter.Company.Companion.Runner.On?.From == 2, 400); await Frames(12);
        await Shot("4_companion_jumps", new(0.5f, -10.6f, 15f), new(-4f, -11.5f, 17f));
        await Shot("5_gallery", new(4.5f, -8.6f, 24f), new(0f, -12f, 34f));
        await Shot("6_leap", new(1f, -8.4f, 36f), new(1f, -12.5f, 47f));
        Put(new(3.6f, -11.9f, 34f)); await Until(() => _chapter.Hunted, 60); await Frames(40);
        await Shot("7_runner", new(3f, -10.4f, 31f), new(0.8f, -11f, 27f));
        Put(new(0.5f, -11.9f, 52f)); await Until(() => _chapter.Chaser?.Runner?.On != null, 400); await Frames(45);
        await Shot("8_runner_leaps", new(4.5f, -10.6f, 51f), new(0.8f, -10.8f, 45f));
        Put(new(0f, -11.9f, 57f)); await Frames(80);
        await Shot("9_gate", new(1.5f, -10f, 60f), new(0f, -11f, 52f));
        Put(new(4f, -11.9f, 32.6f)); await Until(() => _chapter.Company.Dog.Doing == Pet.Mind.Secret, 200); await Frames(150);
        Vector3 dog = _chapter.Company.Dog.GlobalPosition - _site;
        await Shot("10_dog", dog + new Vector3(-1.8f, 0.9f, -1.6f), dog + Vector3.Up * 0.35f);
    }

    // The same places every time, for before and after: only=climbv
    private async Task ClimbViews()
    {
        _intro.Shot.End();
        await Frames(240);                      // the opening lines are gone
        foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false).OfType<CanvasLayer>()) layer.Visible = false;
        await Shot("climbv1_foot", new(3.5f, 1.8f, 199f), new(-1f, 6.5f, 216f));
        await Shot("climbv2_side", new(-22f, 9f, 206f), new(2f, 7f, 236f));
        await Shot("climbv3_holds", new(1.8f, 1.7f, 210.6f), new(-0.6f, 2.4f, 214f));
        await Shot("climbv4_second", new(4.5f, 8f, 221.5f), new(-2.5f, 8.6f, 234f));
        await Shot("climbv5_door", new(-3f, 13f, 238.5f), new(0f, 14f, 262f));
        await Shot("climbv6_back", new(0f, 14.5f, 258f), new(0f, 8f, 200f));
        await Shot("climbv0_wide", new(-27f, 1.7f, 198.5f), new(-2f, 9f, 232f));
        Put(new(1.2f, 0.1f, 212.8f));
        await Frames(10);
        Input.ActionPress("forward"); await Frames(30); Input.ActionPress("jump"); await Frames(8); Input.ActionRelease("jump"); await Frames(150);
        await Shot("climbv7_player");
        Input.ActionRelease("forward");
    }

    private async Task Climb()
    {
        await Shot("climb0_open");
        await Frames(170); await Shot("climb0b_open"); await Frames(140); await Shot("climb1_foot");
        _intro.Shot.End();
        Put(new(1f, 5.6f, 218f));
        var runner = _chapter.Company.Companion.Runner;
        await Until(() => runner.On?.Move == RouteMove.Climb, 400); await Frames(60);
        await Shot("climb2_companion", new(-5.5f, 3.4f, 208f), new(-1.4f, 2.8f, 214f));
        await Until(() => runner.OverTop, 300); await Frames(30);
        await Shot("climb3_over", new(-4.5f, 6.4f, 210f), new(-1.4f, 5f, 214f));
        Put(new(1f, 5.6f, 228f)); await Until(() => runner.On?.Move == RouteMove.Jump, 500); await Frames(20);
        await Shot("climb4_gap", new(-7f, 7f, 220f), new(-1f, 6f, 225f));
        await Shot("climb5_ledge", new(3f, 7.5f, 224f), new(-2f, 8f, 233f));
        Put(new(-2f, 8.35f, 233.6f)); await Frames(92);
        await Shot("climb6_falls", new(3.5f, 7.5f, 226f), new(-2f, 7f, 233f));
        await Frames(120);
        await Shot("climb7_after", new(3f, 7.5f, 224f), new(-2f, 8f, 233f));
    }

    private void Face(Vector3 to) { Vector3 way = (_site + to - _player.GlobalPosition) with { Y = 0f }; _player.Rotation = new(0f, Mathf.Atan2(-way.X, -way.Z), 0f); }

    private async Task Go(Vector3 to, bool sprint = false, float push = 1f)
    {
        Input.ActionPress("forward", push);
        if (sprint) Input.ActionPress("sprint");
        await Until(() => { Face(to); return ((_site + to - _player.GlobalPosition) with { Y = 0f }).Length() < 0.4f; }, 500);
        Input.ActionRelease("forward");
        Input.ActionRelease("sprint");
    }

    // The opening, the pillars, the companion after, then the gallery at a sprint, the leap and the gate
    private async Task FilmBelly()
    {
        await Until(() => _chapter.Shot.Over, 400);
        foreach (var foe in GetNode("ParkourTest").GetChildren().OfType<ClassEnemy>().Where(f => f is not ClassAlly)) foe.QueueFree();
        await Frames(30);
        await Go(new(-4f, 0f, 11.7f), push: 0.75f);
        foreach (float z in new[] { 14.9f, 17.5f, 20.1f, 23.4f }) { Input.ActionPress("jump"); var go = Go(new(-4f, 0f, z), push: 0.75f); await Frames(8); Input.ActionRelease("jump"); await go; await Frames(14); }
        await Go(new(0.6f, 0f, 24.2f), push: 0.75f);
        Face(new(0.6f, 0f, 60f));
        await Frames(20);
        Input.ActionPress("forward"); Input.ActionPress("sprint");
        foreach (var (z, action) in new[] { (26.3f, "jump"), (29.6f, "slide"), (33.1f, "jump"), (Chapter1.LeapFrom - 0.35f, "jump") })
        {
            await Until(() => { Face(new(0.6f, 0f, 60f)); return _player.GlobalPosition.Z - _site.Z > z; }, 300);
            Input.ActionPress(action); await Frames(8); Input.ActionRelease(action);
        }
        // Knocked out of its stride, only the hands get there: up it goes
        for (int i = 0; i < 400 && _player.GlobalPosition.Z - _site.Z < 57f; i++)
        {
            if (_player.Motor.IsOnLedge && i % 20 == 0) Input.ActionPress("jump"); else if (i % 20 == 6) Input.ActionRelease("jump");
            await Frames(1);
        }
        Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        _player.Rotation = Vector3.Zero;            // back at the gate
        await Frames(240);
    }

    private async Task FilmClimb()
    {
        await Until(() => _intro.Shot.Over, 420);
        await Wall(new(1.2f, 0f, 212.8f), 5.5f);
        await Go(new(1f, 0f, 222.2f));
        Input.ActionPress("jump"); var over = Go(new(1f, 0f, 228f)); await Frames(8); Input.ActionRelease("jump"); await over;
        await Frames(60);
        await Wall(new(1.2f, 0f, 231.8f), 11f);
        await Frames(420);
    }

    private async Task Wall(Vector3 foot, float top)
    {
        await Go(foot, push: 0.75f);
        _player.Rotation = new(0f, Mathf.Pi, 0f);
        Input.ActionPress("forward");
        await Frames(4);
        for (int i = 0; i < 60 * 25 && !(_player.GlobalPosition.Y - _site.Y > top - 0.2f && _player.IsOnFloor()); i++)
        {
            bool tap = i == 0 || (_player.Motor.IsOnLedge && i % 30 == 0) || (!_player.Motor.IsLimbClimbing && _player.IsOnFloor() && i % 40 == 10);
            if (tap) Input.ActionPress("jump"); else if (i % 10 == 5) Input.ActionRelease("jump");
            await Frames(1);
        }
        await Frames(20);
        Input.ActionRelease("jump"); Input.ActionRelease("forward");
    }
}

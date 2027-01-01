using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Stills of the Project Delve intro, one per beat, and with --write-movie a short run through it. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/delve_shots.tscn -- out=/tmp/delve [only=boss] [film=1]
public partial class DelveShots : Node
{
    private DemoPlayer _player;
    private DelveIntro _intro;
    private Chapter1 _chapter;
    private string _dir, _only;
    private bool _film;
    private int _ware = 1;          // which answer to what weapon tonight (ware=5: the gauntlets), and until=3: no further than it changing hands

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        string Arg(string key) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];
        (_dir, _only) = (Arg("out") ?? "/tmp/delve", Arg("only"));
        if (Arg("ware") is { } which) _ware = which.ToInt();
        bool film = _film = Arg("film") != null;
        GetViewport().Disable3D = !film;        // nothing much drawn while it waits
        DirAccess.MakeDirRecursiveAbsolute(_dir);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        map.ProcessMode = ProcessModeEnum.Pausable;
        _player = map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        _chapter = Chapter1.Open(_player);
        _intro = map.GetNode<DelveIntro>("DelveIntro");
        await Frames(20);
        await Go(film);
        GetTree().Quit();
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Shot(string name, Vector3? from = null, Vector3? to = null)
    {
        if (_only != null && !_only.Split(',').Any(name.Contains)) return;
        Camera3D camera = null;
        if (from is { } eye) { _intro.AddChild(camera = new Camera3D { Far = 300f }); camera.LookAtFromPosition(DelveIntro.Site + eye, DelveIntro.Site + to.Value); camera.MakeCurrent(); }
        GetViewport().Disable3D = false;
        for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
        GD.Print("shot ", name, " at ", _intro.Now);
        GetViewport().Disable3D = !_film;
        if (camera != null) { _player.Camera.Camera.MakeCurrent(); camera.QueueFree(); }
    }

    private void Put(Vector3 at, float yaw) => _player.GoTo(DelveIntro.Site + at, yaw, 8);
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(3); Input.ActionRelease(action); }

    private async Task Talk(int answer, bool film)
    {
        for (int i = 0; i < 12; i++) if (_intro.Dialogue.IsActive) break; else await Frames(2);
        while (_intro.Dialogue.IsActive)
        {
            await Frames(film ? 45 : 2);
            if (_intro.Dialogue.Balloon is not { } balloon || !IsInstanceValid(balloon)) continue;
            balloon.CompleteTyping();
            if (balloon.ResponseCount > 0) balloon.ChooseResponse(answer); else balloon.Advance();
        }
    }

    private async Task Go(bool film)
    {
        await Frames(200);
        await Shot("0_opening");
        if (film) await Frames(330);
        _intro.Shot.End();
        await Frames(20);
        if (film) await Tap("hud_all");         // nothing over the picture, and only once the player can press it
        await Shot("1_street");
        if (_only == "game_over")
        {
            _player.Classes.Self.Take(new HitInfo { Damage = 99999f, Unblockable = true });
            while (_chapter.Over == null) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            for (int i = 0; i < 90; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);       // faded in
            await Shot("game_over");
            return;
        }
        if (film) { Input.ActionPress("forward"); await Frames(200); Input.ActionRelease("forward"); }
        Put(new(-3.4f, 0.1f, 32.6f), Mathf.Pi / 2f);
        await Frames(film ? 60 : 30);
        await Shot("2_stall");
        await Shot("2_stall_close", new(-3.2f, 1.9f, 34f), new(-5.4f, 1f, 34f));
        await Tap("interact");
        await Frames(film ? 60 : 30);
        await Shot("3_shop_talk");
        await Pick(_ware);
        await Frames(film ? 60 : 40);
        await Shot("3_weapon_in_focus");
        await Pick(0);
        for (int i = 0; i < 40 && _intro.Taking == null; i++) { _intro.Dialogue.Balloon?.CompleteTyping(); if (_intro.Dialogue.IsActive) _intro.Dialogue.Balloon?.Advance(); await Frames(4); }
        await Frames(120);
        await Shot("3_hand_over");
        if (OS.GetCmdlineUserArgs().Contains("until=3")) return;
        while (_intro.Taking is { Over: false }) await Frames(3);
        await Frames(5);
        Put(new(0f, 0.1f, 57f), Mathf.Pi);
        await Frames(20);
        await Shot("4_tavern_front");
        Put(new(-3.6f, 0.1f, 70.6f), Mathf.Pi / 2f);
        await Frames(film ? 40 : 20);
        await Shot("4_tavern", new(6.8f, 3.4f, 63f), new(-3f, 0.8f, 74f));
        await Shot("4_back_room", new(0f, 2.4f, 81f), new(0f, 1f, 95f));
        await Tap("interact");
        await Frames(film ? 60 : 40);
        await Shot("4_bar_talk");
        await Talk(0, film);
        await Frames(60);
        _player.Classes.Self.MaxHealth = _player.Classes.Self.Health = 9999f;
        await Fight(film ? 240 : 200);
        await Shot("5_brawl");
        foreach (var foe in _intro.Foes.Where(f => f.Combatant.IsAlive).Skip(1)) foe.Combatant.Take(new HitInfo { Damage = 999f, Unblockable = true, Source = _player.Classes.Self });
        await Kneeling();
        while (_intro.Left > 1) { foreach (var foe in _intro.Foes.Where(f => !f.Combatant.Downed).Skip(1)) foe.Combatant.Take(new HitInfo { Damage = 999f, Unblockable = true, Source = _player.Classes.Self }); await Frames(5); }
        while (_intro.Now != DelveIntro.Beat.WaveTwo) await Frames(5);
        await Frames(film ? 90 : 170);
        await Shot("6_second_wave");
        await Fight(film ? 240 : 60);
        foreach (var foe in _intro.Foes) { foe.Combatant.Tough = false; foe.Combatant.Take(new HitInfo { Damage = 9999f, Unblockable = true }); }
        while (_intro.Now != DelveIntro.Beat.BossEntry) await Frames(5);
        await Frames(110);
        await Shot("7_boss_entry");
        while (_intro.Now != DelveIntro.Beat.Boss) await Frames(5);
        _player.Classes.Self.MaxHealth = _player.Classes.Self.Health = 9999f;
        var post = _intro.Things.Standing.First(p => p.Kind.Name == "post");
        for (int i = 0; i < 2400 && _intro.PostsBroken == 0; i++)
        {
            Vector3 beside = post.GlobalPosition with { Y = 0.1f }, away = ((beside - _intro.Boss.GlobalPosition) with { Y = 0f }).Normalized();
            if (_player.GlobalPosition.DistanceTo(beside) > 1.6f) _player.GlobalPosition = beside + away.Rotated(Vector3.Up, 1.3f) * 0.8f;
            Face(_intro.Boss.GlobalPosition);
            await Frames(1);
            if (i == 90) await Shot("8_boss");
        }
        await Frames(8);
        await Shot("9_hammer_stuck");
        await Frames(film ? 60 : 0);
        _intro.Boss.Combatant.Tough = false;
        _intro.Boss.Combatant.Take(new HitInfo { Damage = 99999f, Unblockable = true });
        while (!_intro.Dialogue.IsActive) await Frames(5);
        await Frames(30);
        await Shot("10_offer");
        await Talk(0, film);
        while (_intro.Now != DelveIntro.Beat.Climb) await Frames(5);
        await Frames(film ? 100 : 80);
        await Shot("12_temple");
        await Shot("12_temple_side", new(-24f, 15f, 212f), new(0f, 6f, 238f));
        Put(new(3.2f, 0.1f, 212.8f), Mathf.Pi);
        await Frames(10);
        Input.ActionPress("forward");
        await Frames(40);                       // up against it first
        await Tap("jump");
        await Frames(film ? 360 : 240);
        await Shot("13_climb");
        Input.ActionRelease("forward");
    }

    private async Task Pick(int answer)
    {
        for (int i = 0; i < 60 && _intro.Dialogue.IsActive; i++)
        {
            if (_intro.Dialogue.Balloon is { } balloon && IsInstanceValid(balloon)) { balloon.CompleteTyping(); if (balloon.ResponseCount > 0) { balloon.ChooseResponse(answer); return; } balloon.Advance(); }
            await Frames(4);
        }
    }

    // One of them on their knees, and the button half held
    private async Task Kneeling()
    {
        var foe = _intro.Foes.FirstOrDefault(f => f.Combatant.Downed);
        if (foe == null) return;
        await Frames(50);
        _player.GlobalPosition = foe.GlobalPosition + new Vector3(0f, 0.05f, 1.5f);
        Face(foe.GlobalPosition);
        await Frames(20);
        Input.ActionPress("class_x");
        await Frames(22);
        await Shot("5_on_their_knees");
        await Frames(50);
        Input.ActionRelease("class_x");
    }

    private void Face(Vector3 at) => _player.Rotation = new(0f, Mathf.Atan2(_player.GlobalPosition.X - at.X, _player.GlobalPosition.Z - at.Z), 0f);

    private async Task Fight(int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            var foe = _intro.Foes.Where(f => f.Combatant.IsAlive).OrderBy(f => f.GlobalPosition.DistanceTo(_player.GlobalPosition)).FirstOrDefault();
            if (foe != null) Face(foe.GlobalPosition);
            if (i % 24 == 0) Input.ActionPress(i % 72 == 48 ? "fighter_heavy" : "fighter_light");
            if (i % 24 == 4) { Input.ActionRelease("fighter_light"); Input.ActionRelease("fighter_heavy"); }
            await Frames(1);
        }
    }
}

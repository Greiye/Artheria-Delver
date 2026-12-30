using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The temple climb and Floor 2 as a level: the safe way, the quick way and what momentum has to do with it, the companion, the dog and the chase.
// Run: godot --headless --fixed-fps 60 --path . res://tests/level_test.tscn -- --part=1   (1 to 6, or none for all)
public partial class LevelTest : Node
{
    private int _failures;
    private Node3D _map;
    private DemoPlayer _player;
    private Chapter1 _chapter;
    private DelveIntro _intro;
    private Combatant Self => _player.Classes.Self;

    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        int part = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--part="))?[7..].ToInt() ?? 0;
        OptionsStore.File = "user://level_test.cfg";
        SystemRegistry.Reload();
        try
        {
            if (part is 0 or 1) { Routes(); await SafeWay("Fighter"); await SafeWay("Wizard"); }
            if (part is 0 or 2) await QuickWay();
            if (part is 0 or 3) await Together();
            if (part is 0 or 4) { await Chase(true); await Chase(false); }
            if (part is 0 or 5) await Dog();
            if (part is 0 or 6) await Climb();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames = 600) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }
    private Vector3 At => _player.GlobalPosition - Chapter1.Site;
    private static Vector3 Local(Node3D node) => node.GlobalPosition - Chapter1.Site;

    private async Task Open(int part, string kit = "Fighter")
    {
        if (_map != null) { _map.QueueFree(); await Frames(3); }
        _map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_map);
        _player = _map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        _player.UseClass(kit);
        _chapter = Chapter1.Open(_player, part);
        _intro = _map.GetNodeOrNull<DelveIntro>("DelveIntro");
        await Frames(5);
        Self.MaxHealth = Self.Health = 99999f;
        if (part != 3) return;
        _chapter.Shot.End();
        foreach (var foe in _map.GetChildren().OfType<ClassEnemy>().Where(f => f is not ClassAlly)) foe.QueueFree();
        await Frames(5);
    }

    private void Put(float x, float z, float y = -11.9f) => _player.GoTo(Chapter1.Site + new Vector3(x, y, z), Mathf.Pi, 8);

    private async Task Go(float x, float z, bool jump = false, float push = 0.75f)
    {
        int falls = _chapter.PitFalls;
        Input.ActionPress("forward", push);
        for (int i = 0; i < 400 && _chapter.PitFalls == falls; i++)
        {
            Vector3 way = (new Vector3(x, At.Y, z) - At) with { Y = 0f };
            if (way.Length() < 0.35f) break;
            _player.Rotation = new(0f, Mathf.Atan2(-way.X, -way.Z), 0f);
            if (jump && i == 0) Input.ActionPress("jump");
            if (i == 8) Input.ActionRelease("jump");
            await Frames(1);
        }
        Input.ActionRelease("jump");
        Input.ActionRelease("forward");
        await Frames(10);
    }

    private void Routes()
    {
        var route = new Route();
        int a = route.Stop(Vector3.Zero), b = route.Stop(new(4f, 0f, 0f)), c = route.Stop(new(4f, 5f, 0f)), d = route.Stop(new(8f, 5f, 0f));
        bool open = false;
        route.Join(a, b); route.Join(b, c, RouteMove.Climb, false); route.Join(c, d, RouteMove.Jump, open: () => open);
        Check("The nearest stop is the one on the same floor", route.Nearest(new(3.5f, 1f, 0f)) == b && route.Nearest(new(4f, 4.5f, 0f)) == c);
        Check("A way is found, by moves that can be made", route.Way(a, c, _ => true)?.Count == 2 && route.Way(a, c, l => l.Move != RouteMove.Climb) == null && route.Way(c, a, _ => true) == null);
        var body = new Node3D();
        AddChild(body);
        var runner = new RouteRunner(body, route);
        Check("Nor through one that is shut", runner.WayTo(new(8f, 5f, 0f)) == null);
        open = true;
        Check("Until it opens", runner.WayTo(new(8f, 5f, 0f))?.Count == 3);
        body.Free();
    }

    private async Task SafeWay(string kit)
    {
        await Open(3, kit);
        _player.Motor.ClumsyMovement = false;        // the way itself is on trial, not the Wizard's chance of a botched jump
        Put(-4f, 11.6f);
        await Frames(20);
        foreach (float z in new[] { 14.9f, 17.5f, 20.1f, 23.4f }) await Go(-4f, z, true);
        Check($"{kit}, causeway: over the pillars at a walk", _chapter.PitFalls == 0 && At.Y > -12.2f && At.Z > 22.8f, $"{At}, falls {_chapter.PitFalls}");
        await Go(-3.6f, 30f); await Go(-3.6f, 33f);
        if (IsInstanceValid(_chapter.Chaser)) _chapter.Chaser.QueueFree();       // the chase has a part of its own
        await Go(-3.6f, 37f);
        await Go(6.3f, 39.5f); await Go(6.3f, 44.2f); await Go(6.3f, 47.6f, true); await Go(6.3f, 52f);
        Check($"{kit}, the leap: round by the shelf", _chapter.PitFalls == 0 && At.Y > -12.2f && At.Z > 51f, $"{At}, falls {_chapter.PitFalls}");
        await Go(0f, 57f);
        Check("And on to the guardian", _chapter.Now == Chapter1.Phase.Golem);
        Put(4.2f, 11f);
        _player.Checkpoint(Chapter1.Site + new Vector3(0f, -11.9f, 9f), Mathf.Pi);
        await Go(4.2f, 14.5f);
        await Until(() => _chapter.PitFalls == 1, 200);
        Check("Down a pit is back to the last safe spot", _chapter.PitFalls == 1 && At.DistanceTo(new(0f, -12f, 9f)) < 1.5f, $"{At}");
    }

    // Off the brink at a sprint, with no momentum and with all of it
    private async Task<float> Leap(bool full)
    {
        int falls = _chapter.PitFalls;
        Put(0.6f, 36f);
        await Until(() => _chapter.Hunted, 30);
        if (_chapter.Chaser is { } chaser) chaser.GlobalPosition = Chapter1.Site + new Vector3(-6f, -11.9f, 24f);      // not what this is about
        var motor = _player.Motor;
        float per = motor.MomentumPerSecond;
        motor.MomentumPerSecond = full ? 5f : 0f;
        await Frames(10);
        Input.ActionPress("forward"); Input.ActionPress("sprint");
        await Until(() => At.Z > Chapter1.LeapFrom - 0.35f, 300);
        Input.ActionPress("jump");
        await Frames(12);
        Input.ActionRelease("jump");
        await Until(() => _chapter.PitFalls > falls || (At.Z > Chapter1.LeapTo && _player.IsOnFloor()), 240);
        Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        motor.MomentumPerSecond = per;
        await Frames(5);
        return _chapter.PitFalls > falls ? 0f : At.Z;
    }

    private async Task QuickWay()
    {
        await Open(3);
        float cold = await Leap(false), hot = await Leap(true);
        Check("Fighter: with momentum the leap lands", hot > Chapter1.LeapTo, $"{hot:0.0}");
        Check("Without it only the hands get there", cold < Chapter1.LeapTo, $"{cold:0.0}");
        // The line through the gallery, with the buttons a player would use
        await Open(3);
        Put(0.6f, 23.4f);
        await Frames(10);
        Input.ActionPress("forward"); Input.ActionPress("sprint");
        string log = "";
        foreach (var (z, action) in new[] { (26.3f, "jump"), (29.6f, "slide"), (33.1f, "jump"), (Chapter1.LeapFrom - 0.35f, "jump") })
        {
            await Until(() => At.Z > z, 300);
            log += $" {z:0}: {_player.Motor.Momentum:0.00}";
            Input.ActionPress(action); await Frames(8); Input.ActionRelease(action);
        }
        await Until(() => _chapter.PitFalls > 0 || (At.Z > Chapter1.LeapTo && _player.IsOnFloor()), 240);
        Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        Check("Gallery: over, under, over builds enough for the leap", _chapter.PitFalls == 0 && At.Z > Chapter1.LeapTo, $"momentum at{log}, {At}, falls {_chapter.PitFalls}");
    }

    private async Task Together()
    {
        await Open(3);
        var mate = _chapter.Company.Companion;
        Check("The companion and the dog are there", mate.GlobalPosition.DistanceTo(_player.GlobalPosition) < 4f && _chapter.Company.Dog.GlobalPosition.DistanceTo(_player.GlobalPosition) < 4f);
        await Until(() => _chapter.Company.Line != "", 120);
        Check("And has something to say", _chapter.Company.Line != "", _chapter.Company.Line);
        int moves = 0;
        float jump = 0f;
        mate.Runner.Ended += _ => moves++;
        foreach (var (x, z, name) in new[] { (2f, 23.6f, "causeway"), (4f, 38.8f, "gallery"), (2f, 57f, "leap") })
        {
            _chapter.Shot?.End();
            Put(x, z);
            var was = mate.GlobalPosition;
            bool came = false;
            for (int i = 0; i < 780 && !came; i++)
            {
                await Frames(1);
                if (IsInstanceValid(_chapter.Chaser)) _chapter.Chaser.QueueFree();      // it would stay behind to fight
                jump = Mathf.Max(jump, was.DistanceTo(mate.GlobalPosition));
                was = mate.GlobalPosition;
                came = mate.GlobalPosition.DistanceTo(_player.GlobalPosition) < 4f;
            }
            Check($"The companion comes after by the {name}", came && Local(mate).Y > -12.5f, $"{Local(mate)}, {mate.Brain.Doing}");
        }
        Check("On its own feet, never put there", moves >= 5 && jump < 1f, $"{moves} moves, {jump:0.0} m at most in a tick");
        await Until(() => _chapter.Company.Dog.GlobalPosition.DistanceTo(_player.GlobalPosition) < 5f, 400);
        Check("So does the dog", _chapter.Company.Dog.GlobalPosition.DistanceTo(_player.GlobalPosition) < 5f, $"{Local(_chapter.Company.Dog)}");
    }

    private async Task Chase(bool outrun)
    {
        await Open(3);
        Put(3.6f, 24f);
        await Until(() => _player.IsOnFloor(), 60);
        await Frames(10);
        Put(3.6f, 36f);
        Check("One comes down through the roof", await Until(() => _chapter.Hunted, 60));
        var chaser = _chapter.Chaser;
        Check("Only one of them climbs", _map.GetChildren().OfType<ClassEnemy>().Count(f => f is not ClassAlly && f.Runner != null) == 1);
        if (outrun)
        {
            Put(2f, 57f);
            Check("Past the gate it shuts behind you", await Until(() => _chapter.GateShut, 60));
            await Frames(60);
            Check("With the runner outside and the companion in", !_chapter.Hunted && _chapter.Company.Companion.GlobalPosition.Z - Chapter1.Site.Z > Chapter1.GateAt, $"{Local(_chapter.Company.Companion)}");
            await Frames(260);
            Check("And that is the last of it", !IsInstanceValid(chaser));
            return;
        }
        Put(0f, 52.4f);
        await Frames(2);
        _chapter.Company.Companion.GlobalPosition = _player.GlobalPosition + Vector3.Back;       // left behind, it holds the runner up with a fight now and then
        bool leapt = false, high = false;
        for (int i = 0; i < 600 && Local(chaser).Z < Chapter1.LeapTo; i++) { await Frames(1); leapt |= chaser.Runner?.On?.Move == RouteMove.Jump; high |= leapt && Local(chaser).Y > -11.2f; }
        Check("Left alone it jumps the gap after you", leapt && high && Local(chaser).Z > Chapter1.LeapTo && Local(chaser).Y > -12.5f, $"{Local(chaser)}");
        // Knocked down a pit it is gone
        chaser.Runner?.LetGo();
        chaser.GlobalPosition = Chapter1.Site + new Vector3(0f, -13.5f, 45f);
        Check("An enemy down a pit is done for", await Until(() => !chaser.Combatant.IsAlive, 200));
    }

    private async Task Dog()
    {
        await Open(3);
        var dog = _chapter.Company.Dog;
        int secrets = 0, ways = 0;
        dog.Barked += mind => { if (mind == Pet.Mind.Secret) secrets++; else ways++; };
        Put(4f, 30f);
        Check("The dog goes to a secret nearby and barks", await Until(() => secrets > 0, 600), $"{dog.Doing} {Local(dog)}");
        Check("The companion points it out", await Until(() => _chapter.Company.Said.Contains("dog-Secret"), 10));
        await Open(3);
        dog = _chapter.Company.Dog;
        ways = 0;
        dog.Barked += mind => { if (mind == Pet.Mind.Way) ways++; };
        Check("When the player gets nowhere it goes ahead and barks", await Until(() => ways > 0, 900) && Local(dog).Z > At.Z + 2f, $"{dog.Doing} {Local(dog)} player {At}");
    }

    private async Task Climb()
    {
        await Open(2, "None");
        await Until(() => _intro.Now == DelveIntro.Beat.Climb, 200);
        _intro.Shot.End();
        _player.UseClass("Fighter");
        Vector3 site = DelveIntro.Site;
        var mate = _chapter.Company.Companion;
        var dog = _chapter.Company.Dog;
        int climbs = 0;
        mate.Runner.Ended += l => { if (l.Move == RouteMove.Climb) climbs++; };
        void Stand(Vector3 at) => _player.GoTo(site + at, Mathf.Pi, 8);
        bool Here(Node3D who, float y) => Mathf.Abs(who.GlobalPosition.Y - site.Y - y) < 0.4f && who.GlobalPosition.DistanceTo(_player.GlobalPosition) < 6f;

        Stand(new(1f, 5.6f, 218f));
        Check("The companion climbs the first wall", await Until(() => climbs == 1 && Here(mate, 5.5f), 700), $"{mate.GlobalPosition - site}, climbs {climbs}");
        Check("The dog has its own way up", await Until(() => Here(dog, 5.5f), 500), $"{dog.GlobalPosition - site}");
        Stand(new(1f, 5.6f, 228f));
        Check("And jumps the gap", await Until(() => Here(mate, 5.5f) && mate.GlobalPosition.Z - site.Z > 226.5f, 500), $"{mate.GlobalPosition - site}");
        Check("The ledge holds until someone is on it", !_intro.Collapsed);
        Stand(new(-2f, 8.35f, 233.6f));
        await Frames(30);
        Check("It cracks first", !_intro.Collapsed && _chapter.Company.Said.Contains("collapse"));
        Check("Then it is gone", await Until(() => _intro.Collapsed, 90));
        await Frames(60);
        Check("Whoever was still on it is only back at the foot", _player.GlobalPosition.Y - site.Y is > 5.3f and < 6.2f, $"{_player.GlobalPosition - site}");
        Stand(new(0f, 11.1f, 237.5f));
        Check("Then the companion climbs the wall behind it", await Until(() => climbs == 2 && Here(mate, 11f), 900), $"{mate.GlobalPosition - site}, climbs {climbs}");
        int gold = _chapter.Gold;
        Stand(new(7.4f, 11.1f, 251f));
        await Frames(10);
        Check("A purse off the path", _chapter.Gold == gold + 25, $"{_chapter.Gold}");
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Headless test: WIP professions — Sword-rider + Literal Trickster cores,
// registry, and a driven pass through the bay (deploy, ride, ollie, kickflip,
// bail/retrieve, butterfly kick, segregation outside the fence).
// Run: godot --headless --fixed-fps 60 --path . res://tests/wip_professions_test.tscn
public partial class WipProfessionsTest : Node
{
    private DemoPlayer _player;
    private int _failures, _checks;

    private void Check(string what, bool ok, string detail = "")
    {
        _checks++;
        if (!ok) _failures++;
        GD.Print((ok ? "ok    " : "FAIL  ") + what + (detail == "" ? "" : ": " + detail));
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    public override async void _Ready()
    {
        Cores();
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        try { await InBay(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print($"{_checks - _failures}/{_checks} checks");
        GD.Print(_failures == 0 ? "ALL PASSED" : _failures + " FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Cores()
    {
        // Registry: both professions, labelled, experiment-tagged, kit-backed
        Check("Registry has both professions",
            ProfessionRegistry.All.Select(p => p.Name).SequenceEqual(new[] { "Sword-rider", "Literal Trickster" }));
        Check("Professions tagged EXPERIMENT", ProfessionRegistry.All.All(p => p.Tag == ProfessionRegistry.Experiment));
        Check("Registry makes kits", ProfessionRegistry.Make("Sword-rider") is SwordRiderKit
            && ProfessionRegistry.Make("Literal Trickster") is LiteralTricksterKit
            && ProfessionRegistry.Make("Fighter") == null);
        Check("ClassNames lists professions", DemoPlayer.ClassNames.Contains("Sword-rider")
            && DemoPlayer.ClassNames.Contains("Literal Trickster"));
        Check("KitNamed resolves professions", DemoPlayer.KitNamed("Sword-rider") is SwordRiderKit
            && DemoPlayer.KitNamed("Literal Trickster") is LiteralTricksterKit);
        Check("SkillBook groups professions", SkillBook.TypeOf("Sword-rider") == "Professions (WIP)"
            && SkillBook.TypeOf("Literal Trickster") == "Professions (WIP)");

        // Sword state machine: back slot out, back slot back, never summoned
        var core = new SwordRiderCore();
        Check("Starts on back slot", core.State == RiderSwordState.BackSlot);
        Check("Toggle deploys", core.Toggle(0.35f) && core.State == RiderSwordState.Deploying);
        Check("Toggle mid-deploy refused", !core.Toggle(0.35f));
        core.Tick(0.2f);
        Check("Still deploying at 0.2s", core.State == RiderSwordState.Deploying && core.Transition > 0.5f);
        core.Tick(0.2f);
        Check("Riding after deploy time", core.Riding);
        Check("Toggle dismisses", core.Toggle(0.35f) && core.State == RiderSwordState.Dismissing);
        core.Tick(0.4f);
        Check("Back on back slot", core.State == RiderSwordState.BackSlot);
        core.Toggle(0.35f);
        Check("Deploy is parkour-cancellable", core.Cancel() && core.State == RiderSwordState.BackSlot);
        core.Toggle(0.35f); core.Tick(0.4f);
        core.Bail();
        Check("Bail drops sword in world", core.State == RiderSwordState.Dropped);
        Check("No deploy while dropped", !core.Toggle(0.35f));
        Check("Walk-over retrieves to back slot", core.Retrieve() && core.State == RiderSwordState.BackSlot);

        // Numbers: 8.5 m/s and 0.35 s at Agility 8, scaled either side
        Check("Top speed 8.5 at Agility 8", Mathf.Abs(SwordRiderCore.TopSpeed(8) - 8.5f) < 0.01f,
            SwordRiderCore.TopSpeed(8).ToString("0.00"));
        Check("Top speed scales with Agility", SwordRiderCore.TopSpeed(16) > 8.5f && SwordRiderCore.TopSpeed(4) < 8.5f);
        Check("Deploy 0.35s at Agility 8", Mathf.Abs(SwordRiderCore.DeployTime(8) - 0.35f) < 0.01f);
        Check("Deploy faster at high Agility", SwordRiderCore.DeployTime(16) < 0.35f);

        // Flick-It: up = ollie, up+corner = kickflip, sideways/down = nothing
        var flick = new FlickDetector();
        Check("Flick up is ollie", flick.Feed(new Vector2(0f, -0.9f)) == SwordTrick.Ollie);
        Check("Held stick does not refire", flick.Feed(new Vector2(0f, -0.95f)) == SwordTrick.None);
        flick.Feed(Vector2.Zero);
        Check("Flick up+corner is kickflip", flick.Feed(new Vector2(0.65f, -0.75f)) == SwordTrick.Kickflip);
        flick.Feed(Vector2.Zero);
        Check("Flick sideways is nothing (no shuvit)", flick.Feed(new Vector2(0.95f, 0f)) == SwordTrick.None);
        flick.Feed(Vector2.Zero);
        Check("Flick down is nothing", flick.Feed(new Vector2(0f, 0.95f)) == SwordTrick.None);
        flick.Feed(Vector2.Zero);
        Check("Slow push is not a flick", flick.Feed(new Vector2(0f, -0.5f)) == SwordTrick.None);

        // Landing judge
        Check("Flat caught landing clean", SwordRiderCore.JudgeLanding(0.1f, true) == LandingQuality.Clean);
        Check("Tilted landing sketchy", SwordRiderCore.JudgeLanding(1.1f, true) == LandingQuality.Sketchy);
        Check("Uncaught landing bail", SwordRiderCore.JudgeLanding(0.1f, false) == LandingQuality.Bail);
        Check("Edge landing bail", SwordRiderCore.JudgeLanding(2.4f, true) == LandingQuality.Bail);

        // Butterfly kick core
        var trick = new TricksterCore();
        Check("Airtime 0.7s at Agility 8", Mathf.Abs(TricksterCore.Airtime(8) - 0.7f) < 0.01f,
            TricksterCore.Airtime(8).ToString("0.00"));
        Check("Travel speed covers ~3m", Mathf.Abs(TricksterCore.TravelSpeed(8) * TricksterCore.Airtime(8) - 3f) < 0.01f);
        Check("Launch starts spin", trick.Launch() && trick.Spinning);
        Check("No double launch", !trick.Launch());
        float flatMid = 0f;
        for (int i = 0; i < 21; i++) { trick.Tick(1f / 60f, 8, 0f); if (i == 14) flatMid = trick.Flatness; }
        Check("Body horizontal mid-spin", flatMid > 0.9f, flatMid.ToString("0.00"));
        bool done = false;
        for (int i = 0; i < 40 && !done; i++) done = trick.Tick(1f / 60f, 8, 0f);
        Check("Spin completes one turn", done && !trick.Spinning && trick.Phase >= 1f);
        var steered = new TricksterCore(); steered.Launch();
        for (int i = 0; i < 10; i++) steered.Tick(1f / 60f, 8, 1f);
        var plain = new TricksterCore(); plain.Launch();
        for (int i = 0; i < 10; i++) plain.Tick(1f / 60f, 8, 0f);
        Check("Left stick steers spin speed", steered.Phase > plain.Phase);
        Check("Butterfly landing judge", TricksterCore.JudgeLanding(0.05f) == LandingQuality.Clean
            && TricksterCore.JudgeLanding(0.2f) == LandingQuality.Sketchy
            && TricksterCore.JudgeLanding(0.5f) == LandingQuality.Bail);
    }

    private async Task InBay()
    {
        var ts = _player.GetParent().GetNodeOrNull<TestStations>("Stations");
        Check("TestStations present", ts != null);
        if (ts == null) return;
        Check("WIP bay built (system default on)", ts.Wip != null);
        if (ts.Wip == null) return;
        var bay = ts.Wip;

        // Sword-rider station equips the profession and lands in the bay
        int swordIndex = Array.FindIndex(TestStations.All, s => s.Position == WipBay.SwordStation);
        ts.Go(swordIndex);
        await Frames(5);
        Check("Station equips Sword-rider", _player.Classes.Kit is SwordRiderKit);
        Check("Player inside bay", bay.PlayerInside);

        // Animation clips registered in the PoseClips library
        var anim = (AnimationPlayer)_player.Visual.FindChildren("*", "AnimationPlayer", true, false)[0];
        Check("WIP animation clips registered", new[]
            { "sword_deploy", "sword_dismiss", "sword_ride", "sword_carve_left", "sword_carve_right",
              "sword_pulse", "sword_ollie", "sword_kickflip", "wip_bail", "butterfly_kick" }
            .All(name => anim.HasAnimation(name)));

        // Deploy from back slot, ride east, ollie, kickflip
        bay.Sword.ForceToggle();
        await Frames(4);
        Check("Deploy animation scrubbing", _player.WipClip == "sword_deploy" && _player.WipClipAt > 0f,
            $"{_player.WipClip}@{_player.WipClipAt:0.00}");
        float deployAt = _player.WipClipAt;
        await Frames(6);
        Check("Deploy pose advances frame to frame", _player.WipClipAt > deployAt,
            $"{deployAt:0.00} -> {_player.WipClipAt:0.00}");
        await Frames(30);
        Check("Deployed to riding", bay.Sword.Riding, bay.Sword.StateName);
        Check("Riding stance animated", _player.WipClip == "sword_ride", _player.WipClip ?? "none");
        bay.Sword.ForceSpeed(6f);
        Vector3 before = _player.GlobalPosition;
        await Frames(30);
        GD.Print($"drive: pos={_player.GlobalPosition} vel={_player.Velocity} wip={_player.WipVelocity} floor={_player.IsOnFloor()} speed={bay.Sword.Speed} yaw={_player.Rotation.Y}");
        Check("Riding moves the player", _player.GlobalPosition.DistanceTo(before) > 1.5f,
            _player.GlobalPosition.DistanceTo(before).ToString("0.0") + "m");
        Check("Camera look suppressed while riding", _player.WipSuppressLook);

        bay.Sword.ForceLean(1f);
        await Frames(6);
        Check("Carve lean animated", _player.WipClip == "sword_carve_right", _player.WipClip ?? "none");
        bay.Sword.ForcePulse(true);
        await Frames(4);
        Check("Mana-pulse crouch animated", _player.WipClip == "sword_pulse", _player.WipClip ?? "none");
        bay.Sword.ForcePulse(false);

        bay.Sword.ForceTrick(SwordTrick.Ollie);
        await Frames(8);
        Check("Ollie animation playing", _player.WipClip == "sword_ollie", _player.WipClip ?? "none");
        await Frames(4);
        Check("Ollie leaves the ground", !_player.IsOnFloor() || _player.Velocity.Y > 0.5f,
            "y=" + _player.GlobalPosition.Y.ToString("0.00"));
        await Frames(60);
        Check("Ollie lands still riding", bay.Sword.Riding && _player.IsOnFloor(), bay.Sword.StateName);

        // Kickflip on its pad, clear of the ollie barrier
        _player.GlobalPosition = WipBay.Origin + new Vector3(-6f, 0.2f, -4f);
        _player.Velocity = Vector3.Zero;
        await Frames(15);
        bay.Sword.ForceSpeed(4f);
        bay.Sword.ForceTrick(SwordTrick.Kickflip);
        await Frames(8);
        Check("Kickflip animation playing", _player.WipClip == "sword_kickflip", _player.WipClip ?? "none");
        for (int i = 0; i < 60 && _player.IsOnFloor(); i++) await Frames(1);   // leave the ground first
        for (int i = 0; i < 180 && !_player.IsOnFloor(); i++) await Frames(1);
        await Frames(45);   // any bail tumble + reset settles
        Check("Kickflip lands (riding or bailed to reset)", _player.IsOnFloor(),
            $"pos={_player.GlobalPosition} vel={_player.Velocity} wip={_player.WipVelocity} state={bay.Sword.StateName}");

        // Segregation: outside the fence the profession does nothing
        _player.GlobalPosition = new Vector3(0f, 0.5f, 0f);
        _player.Velocity = Vector3.Zero;
        await Frames(10);
        Check("Outside bay: not inside", !bay.PlayerInside, $"pos={_player.GlobalPosition}");
        Check("Outside bay: sword forced to back slot", !bay.Sword.Riding);
        Check("Outside bay: no WIP drive", _player.WipVelocity == null);

        // Literal Trickster station + butterfly kick
        int trickIndex = Array.FindIndex(TestStations.All, s => s.Position == WipBay.TricksterStation);
        ts.Go(trickIndex);
        await Frames(20);
        Check("Station equips Literal Trickster", _player.Classes.Kit is LiteralTricksterKit);
        Check("Trickster inside bay", bay.PlayerInside);
        Vector3 start = _player.GlobalPosition;
        bay.Trickster.ForceLaunch();
        await Frames(10);
        Check("Butterfly kick spinning", bay.Trickster.Spinning);
        Check("Butterfly pose applied", _player.WipVisualPose != null);
        Check("Butterfly animation scrubbing by phase", _player.WipClip == "butterfly_kick" && _player.WipClipAt > 0.05f,
            $"{_player.WipClip}@{_player.WipClipAt:0.00}");
        await Frames(70);
        Check("Butterfly kick travelled and landed", _player.IsOnFloor()
            && _player.GlobalPosition.DistanceTo(start) > 1f,
            _player.GlobalPosition.DistanceTo(start).ToString("0.0") + "m");
        Check("Pose released after landing", _player.WipVisualPose == null);
        Check("Animation released after landing absorb", _player.WipClip == null, _player.WipClip ?? "none");
    }
}

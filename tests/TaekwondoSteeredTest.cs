using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// The Taekwondo class with its legs on the right stick, through the pad's own actions.
// Run: godot --headless --fixed-fps 60 --path . res://tests/taekwondo_steered_test.tscn
public partial class TaekwondoSteeredTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private const string Kick = "monk_power", Turning = "monk_stance", Lock = "shared_lock";
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;
    private HitInfo _landed;
    private HitResult _result;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private TaekwondoKit Kit => (TaekwondoKit)Classes.Kit;
    private float Dealt => 100f - _foe.Combatant.Health;

    public override async void _Ready()
    {
        Organs.Rules.Blunt = false;      // damage as it is written. What blunt blows do is in organ_test
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = _player.Motor.ClumsyMovement = _player.BodyParts = _player.Enemies = false;
        try
        {
            _player.UseClass("Taekwondo");
            (Stretch(true), Stretch(false)).ToString();
            await Knees();
            await Kicks();
            await TurningKicks();
            await Balance();
            await Shins();
            await Edge();
            await OtherLayouts();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Knees()
    {
        await Ready(1.9f);
        Check("Locked on, the stick is the legs'", Kit.Steers && Classes.LimbsOut && !Kit.KneeUp, $"steers {Kit.Steers}, out {Classes.LimbsOut}");
        float yaw = _player.Rotation.Y;
        foreach (var (x, y, name) in new[] { (1f, 0f, "right"), (-1f, 0f, "left"), (0.7f, 0.7f, "high right"), (0f, 1f, "up"), (0f, -1f, "down") })
        {
            await Ready(1.9f);
            Lean(x, y);
            await Frames(35);
            var leg = Classes.LimbOn(Kit.LeftLeg);
            Vector3 knee = Local(leg, 0f), foot = Foot(Kit.LeftLeg), other = Foot(!Kit.LeftLeg);
            float off = foot.DistanceTo(Local(leg, KickPath.Shin / KickPath.Foot));
            Check($"Stick {name}: that knee comes up", Kit.KneeUp && (x == 0f || Kit.LeftLeg == x < 0f) && knee.Y > 0.7f && (x == 0f || knee.X * x > 0.2f), $"knee {knee:0.00}");
            Check($"Stick {name}: what is seen is what kicks, and the other foot stays down", off < 0.06f && other.Y < 0.2f, $"{off * 100f:0.0} cm off, other foot {other:0.00}");
            Free();
            await Frames(30);
            Check($"Stick {name}: let go, the foot goes down", !Kit.KneeUp && Foot(Kit.LeftLeg).Y < 0.25f, $"foot {Foot(Kit.LeftLeg):0.00}");
        }
        Check("The camera stays on them", Mathf.Abs(Mathf.AngleDifference(yaw, _player.Rotation.Y)) < 0.05f, "");
    }

    private async Task Kicks()
    {
        BodyZone[] legs = [BodyZone.LeftLeg, BodyZone.RightLeg], torso = [BodyZone.Torso], head = [BodyZone.Head], top = [BodyZone.Head, BodyZone.Torso];
        foreach (var (name, x, y, on, least, most) in new[]
        {
            ("Front kick", 0f, 0f, torso, 5f, 9f), ("Low front kick", 0f, -1f, legs, 4f, 8f), ("Roundhouse, right", 1f, 0f, torso, 9f, 14f), ("Roundhouse, left", -1f, 0f, torso, 9f, 14f),
            ("High roundhouse, right", 0.65f, 0.75f, head, 11f, 30f), ("High roundhouse, left", -0.65f, 0.75f, head, 11f, 30f), ("Low roundhouse", 0.65f, -0.75f, legs, 7f, 12f), ("Axe kick", 0f, 1f, top, 13f, 36f),
        })
            foreach (float away in new[] { 1.1f, 1.5f, on == legs || on == head ? 1.7f : 1.9f })     // the leg is shorter up there and down there
            {
                await Ready(away);
                Lean(x, y);
                await Frames(x == 0f && y == 0f ? 1 : 30);
                await Tap(Kick);
                int took = 0;
                while (_landed == null && took < 60) { await Frames(1); took++; }
                float clean = Classes.LimbOn(Kit.LeftLeg).Clean;
                Free();
                await Frames(40);
                Check($"{name} from {away:0.0} m", _landed is { Kick: true, On: { } hit } && on.Contains(hit[0]) && Dealt >= least * (away < 1.2f ? 0.5f : 1f) && Dealt <= most, $"{_landed?.On?[0]} after {took / 60f:0.00} s, {Dealt:0.0} damage, clean {clean:0.00}");
            }
        foreach (float y in new[] { 0f, -1f })
        {
            await Ready(1.5f);
            Lean(0f, y);
            await Frames(y == 0f ? 1 : 30);
            bool left = Kit.LeftLeg;
            await Tap(Kick);
            for (int i = 0; i < 60 && _landed == null; i++) await Frames(1);
            float met = Stretch(left), most = 0f;
            for (int i = 0; i < 12; i++) { await Frames(1); most = Mathf.Max(most, Stretch(left)); }
            Free();
            await Frames(40);
            Check($"The leg goes on to straight after a {(y == 0f ? "" : "low ")}front kick lands", _landed != null && most > 0.92f, $"{met:0.00} of its length at the hit, then {most:0.00}");
        }
        await Ready(3.2f);
        await Tap(Kick);
        await Frames(50);
        Check("Out of reach it lands on nobody", _landed == null && Dealt <= 0f, $"{Dealt}");
    }

    private async Task TurningKicks()
    {
        foreach (var (x, y, clip) in new[] { (0f, 0f, "spin_back_kick"), (1f, 0f, "spin_hook_kick"), (0f, 1f, "tornado_kick"), (0f, -1f, "leg_sweep") })
        {
            await Ready(1.8f);
            Lean(x, y);
            await Frames(20);
            Input.ActionPress(Turning);
            await Frames(4);
            string says = Kit.Label(PadSlot.RT);
            await Tap(Kick);
            await Frames(1);
            string began = Classes.Striker.Current?.Clip ?? "nothing";
            await Frames(60);
            Check($"LB held: {says}", began == clip && Dealt > 5f, $"{began}, {Dealt:0.0} damage");
        }
    }

    private async Task Balance()
    {
        await Ready(2.5f);
        Lean(1f, 0f);
        await Until(() => Kit.KneeUp, 30);
        await Frames(55);
        float after = Self.Poise;
        int left = 0;
        while (Self.Staggered <= 0f && left < 400) { await Frames(1); left++; }
        Check("One leg is free for a second, then costs balance", after >= Self.MostPoise - 0.1f && left / 60f is > 2f and < 3f, $"{after:0} balance after a second, gone {left / 60f:0.0} s later");
    }

    // A kick thrown at the player, by someone who doesn't steer
    private HitResult Kicked(StrikeHeight height, bool kick = true) => Self.Take(new HitInfo { Source = _foe.Combatant, Direction = _player.GlobalBasis.Z, Damage = 10f, Kick = kick, Height = height, On = [BodyZone.Torso] });

    private async Task Shins()
    {
        await Ready(1.3f);
        Check("Both feet down, a kick lands", Kicked(StrikeHeight.Middle) == HitResult.Hit, "");
        foreach (var (x, y, at, stops) in new[] { (1f, 0f, StrikeHeight.Middle, true), (0f, 1f, StrikeHeight.High, true), (0f, -1f, StrikeHeight.Low, true), (0f, -1f, StrikeHeight.High, false), (0f, 1f, StrikeHeight.Low, false) })
        {
            await Ready(1.3f);
            Lean(x, y);
            await Frames(40);
            var stopped = Kicked(at);
            Check($"A shin raised to ({x}, {y}) {(stops ? "stops" : "lets by")} a {at.ToString().ToLower()} kick", stops ? stopped == HitResult.Blocked && Self.Floored <= 0f : stopped == HitResult.Hit, $"{stopped}, {Self.MaxHealth - Self.Health:0.0} damage");
        }
        await Ready(1.3f);
        Lean(1f, 0f);
        await Frames(40);
        var fist = Kicked(StrikeHeight.Middle, false);
        Check("A fist gets past, and on one leg it puts them on the floor", fist == HitResult.Hit && Self.Floored > 0f, $"{fist}, floored {Self.Floored:0.0} s");
    }

    private async Task Edge()
    {
        await Ready(1.5f, DummyMode.Sword);
        (_foe.Sword.Steering, _foe.Sword.Steer) = (true, Vector2.Zero);
        for (int i = 0; i < 40; i++) { (_foe.Sword.Steering, _foe.Sword.Steer) = (true, new(-0.8f, 0f)); await Frames(1); }
        Lean(1f, 0f);
        await Frames(25);
        await Tap(Kick);
        for (int i = 0; i < 40; i++) { (_foe.Sword.Steering, _foe.Sword.Steer) = (true, new(-0.8f, 0f)); await Frames(1); }
        Check("Kicked onto a sword's edge, the leg is cut", Self.Health < Self.MaxHealth && Dealt <= 0f, $"{Self.MaxHealth - Self.Health:0.0} damage to the leg, {Dealt:0.0} to them");
    }

    private async Task OtherLayouts()
    {
        TaekwondoKit.SteeredKicks = false;
        await Ready(1.7f);
        await Tap("monk_right");
        await Frames(2);
        Check("Switched off, the buttons play the fixed kicks", !Kit.Steers && Classes.Striker.Current?.Clip == "round_kick", $"{Classes.Striker.Current?.Clip}");
        TaekwondoKit.SteeredKicks = true;
        await Ready(1.7f);
        Free();
        await Tap(Lock);
        await Frames(5);
        Check("With no lock the stick is the camera's again", !Kit.Steers && !Classes.LimbsOut && !Classes.TakesLook, "");
    }

    private Vector3 Inside(Vector3 at) => _player.GlobalTransform.Orthonormalized().AffineInverse() * at;
    private Vector3 Local(Sword leg, float along) => Inside(leg.On(along));
    private readonly System.Collections.Generic.Dictionary<string, BoneAttachment3D> _bones = new();
    private Vector3 Foot(bool left) => Drawn(left ? "LeftFoot" : "RightFoot");
    private Vector3 Drawn(string name)
    {
        if (!_bones.TryGetValue(name, out var at))       // the bone as it is drawn, after everything that moves it
        {
            var sk = _player.Animator.Kicks.GetSkeleton();
            sk.AddChild(at = _bones[name] = new BoneAttachment3D { BoneName = Enumerable.Range(0, sk.GetBoneCount()).Select(sk.GetBoneName).First(n => n.EndsWith(name)) });
        }
        return Inside(at.GlobalPosition);
    }
    // How straight a leg is drawn: 1 is straight
    private float Stretch(bool left)
    {
        string side = left ? "Left" : "Right";
        Vector3 hip = Drawn(side + "UpLeg"), knee = Drawn(side + "Leg"), foot = Foot(left);
        return hip.DistanceTo(foot) / (hip.DistanceTo(knee) + knee.DistanceTo(foot));
    }

    private async Task Ready(float away, DummyMode mode = DummyMode.Idle)
    {
        Free();
        Classes.StandDown();
        if (_foe != null) { _foe.QueueFree(); await Frames(2); }
        _foe = new CombatDummy { Mode = mode, Position = Open + Vector3.Forward * away, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        if (_foe.Drill != null) _foe.Drill.On = false;
        _foe.Combatant.Struck += (hit, result, _) => (_landed, _result) = (hit, result);
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        _player.Motor.CancelAll();
        Self.Restore();
        (Self.Floored, Self.Stunned, Self.Exposed) = (0f, 0f, 0f);
        await Frames(10);
        await Tap(Lock);
        await Frames(12);
        _landed = null;
    }

    private static void Lean(float x, float y)
    {
        foreach (var (action, by) in new[] { ("look_right", x), ("look_left", -x), ("look_up", y), ("look_down", -y) })
            if (by > 0f) Input.ActionPress(action, by); else Input.ActionRelease(action);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }
}

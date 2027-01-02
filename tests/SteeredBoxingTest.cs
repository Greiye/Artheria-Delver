using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// The Boxer's gloves: where the stick has them, along the path it draws, and stopping what they are in the way of.
// Run: godot --headless --fixed-fps 60 --path . res://tests/steered_boxing_test.tscn       (-- --reach prints what each punch does at each distance)
public partial class SteeredBoxingTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;
    private readonly List<(BladeMeeting Kind, bool Mine)> _met = new();

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private float Dealt => Foe.MaxHealth - Foe.Health;
    private Sword Fist(bool left) => Classes.LimbOn(left);

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        _player.Motor.ClumsyMovement = false;
        _player.BodyParts = false;
        _player.Enemies = false;
        BoxerKit.RealGloves = true;
        _player.UseClass("Boxer");
        foreach (var fist in new[] { Classes.Limb, Classes.OffLimb }) fist.Met += (kind, mine, _) => _met.Add((kind, mine));
        try
        {
            if (OS.GetCmdlineUserArgs().Contains("--reach")) await Reach();
            else if (OS.GetCmdlineUserArgs().Contains("--enemy")) await AnEnemy();
            else
            {
                await Placing();
                await Throwing();
                await HowWell();
                await Guarding();
                await Slipping();
                await CounterFeintClinch();
                await AnEnemy();
                await TheOldWay();
            }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Placing()
    {
        await Dummy(3f);
        Check("The gloves are out with the stance", Classes.LimbsOut && Classes.SteersByStick, $"{Classes.LimbsOut}");
        Vector3 rest = At(false);
        Check("They wait at the cheeks", rest.Y is > 1.4f and < 1.65f && rest.X > 0.05f && At(true).X < -0.05f, $"right {rest:0.00}, left {At(true):0.00}");
        HandOff(true); HandOff(false); await Frames(3);
        Check("The hands are where they are", HandOff(false) < 0.09f && HandOff(true) < 0.09f, $"{HandOff(true) * 100f:0} and {HandOff(false) * 100f:0} cm off");
        Vector3 left = At(true);
        for (int i = 1; i <= 12; i++) { Stick(100f, i / 24f); await Frames(2); }       // slowly: nothing is thrown
        Check("The stick's right half moves the right glove alone", At(false).X > rest.X + 0.04f && At(true).DistanceTo(left) < 0.02f && !Classes.LimbsBusy, $"{At(false):0.00}");
        Centre();
        await Frames(30);
        // A hook half drawn has the fist out beside, and nobody has been hit yet
        Stick(-90f); await Frames(4); Stick(-60f); await Frames(5);
        Check("A half-drawn hook is out beside the shoulder", At(true).X < -0.4f && !Fist(true).IsBusy, $"{At(true):0.00}");
        Centre();
        await Frames(30);
        Check("Let go of, it comes home", At(true).DistanceTo(left) < 0.05f, $"{At(true):0.00}");
    }

    private async Task Throwing()
    {
        foreach (var (name, throws, hand, zone, low, least) in new (string, Func<Task>, bool, BodyZone, bool, float)[]
        {
            ("Jab", () => Flick(-30f), true, BodyZone.Head, false, 3f), ("Cross", () => Flick(30f), false, BodyZone.Head, false, 6f),
            ("Left hook", () => Roll(-90f, -60f, -30f, 0f), true, BodyZone.Head, false, 7f), ("Right hook", () => Roll(90f, 60f, 30f, 0f), false, BodyZone.Head, false, 7f),
            ("Left uppercut", () => Roll(-90f, -120f, -150f, -180f, -150f, -120f, -90f), true, BodyZone.Head, false, 8f),
            ("Body cross", () => Flick(30f), false, BodyZone.Torso, true, 4f), ("Body hook", () => Roll(-90f, -60f, -30f, 0f), true, BodyZone.Torso, true, 5f),
        })
        {
            await Dummy(name.Contains("hook") || name.Contains("uppercut") ? 0.9f : 1f);
            await HeadLow(low);
            await throws();
            await Frames(35);
            Check($"{name} lands, with that hand and on that part", Dealt >= least && Fist(hand).Reached == zone, $"{Dealt} dealt, {Fist(hand).Reached}, clean {Fist(hand).Clean:0.00}");
        }
        await HeadLow(false);
        await Dummy(1f);
        Input.ActionPress("boxing_power");
        await Flick(30f);
        await Frames(50);
        Free();
        Check("With RT it is a power punch", Dealt > 14f, $"{Dealt}");
        await Dummy(1f);
        await Flick(-30f);
        await Until(() => !Classes.LimbsBusy, 90);
        await Flick(30f);
        await Frames(35);
        Check("One, two", Dealt > 12f, $"{Dealt}");
        await Dummy(2.2f);
        await Flick(30f);
        await Frames(70);
        Check("Out of reach is out of reach", Dealt == 0f && Fist(false).State == SwordState.Ready, $"{Dealt}");
    }

    // The same punch is worth less when the glove is slow
    private async Task HowWell()
    {
        float quick = 0f, slow = 0f;
        await Dummy(0.9f); await Roll(-90f, -60f, -30f, 0f); await Frames(40); quick = Dealt;
        await Dummy(0.9f);
        foreach (float a in new[] { -90f, -60f, -30f, 0f }) { Stick(a); await Frames(9); }
        Centre(); await Frames(45); slow = Dealt;
        Check("A hook drawn slowly is weaker", slow > 0f && slow < quick, $"{slow} slow, {quick} quick");
    }

    // Someone else's punches at the player, one at a time
    private async Task Guarding()
    {
        foreach (var (name, kind, left, low, guard, stops) in new (string, PunchKind, bool, bool, float?, bool)[]
        {
            ("A jab at gloves held at the cheeks", PunchKind.Jab, true, false, null, true),
            ("A left hook round them", PunchKind.Hook, true, false, null, false),
            ("A right hook round them", PunchKind.Hook, false, false, null, false),
            ("A left hook at a guard to the right", PunchKind.Hook, true, false, 90f, true),
            ("A right hook at a guard to the left", PunchKind.Hook, false, false, -90f, true),
            ("A left hook at a guard to the left", PunchKind.Hook, true, false, -90f, false),
            ("An uppercut inside them", PunchKind.Uppercut, false, false, null, false),
            ("An uppercut at a low guard", PunchKind.Uppercut, false, false, 180f, true),
            ("A body cross under them", PunchKind.Cross, false, true, null, false),
            ("A body cross at a low guard", PunchKind.Cross, false, true, 180f, true),
        })
        {
            await Boxer(kind == PunchKind.Cross || kind == PunchKind.Jab ? 1f : 0.9f);
            if (guard is { } way) { Input.ActionPress("boxing_guard"); Stick(way); await Still(30); }
            _met.Clear();
            float far = _foe.GlobalPosition.DistanceTo(_player.GlobalPosition);
            // It may be in the middle of something of its own
            for (int i = 0; i < 60 && !Enemy.Classes.LimbsBusy; i++) { Throw(kind, left, low); if (!Enemy.Classes.LimbsBusy) await Still(1); }
            await Still(50);
            bool stopped = _met.Any(m => !m.Mine);
            Check($"{name} {(stops ? "is stopped" : "lands")}", stopped == stops && (Self.Health < Self.MaxHealth) != stops, $"stopped {stopped}, {Enemy.Classes.LimbOn(left).State} {far:0.00} to {_foe.GlobalPosition.DistanceTo(_player.GlobalPosition):0.00} m, {Self.MaxHealth - Self.Health} taken, {Enemy.Classes.LimbOn(left).Reached}");
            Free();
        }

        // On their knees it is over: their gloves are no guard any more
        await Boxer(1f);
        (Enemy.Combatant.Kneels, Combatant.KneelsDown) = (true, true);
        Enemy.Combatant.Take(new HitInfo { Source = Self, Direction = Vector3.Forward, Damage = 999f, Unblockable = true, On = [BodyZone.Head] });
        await Still(10);
        _met.Clear();
        bool knelt = Enemy.Combatant.Downed;
        await Flick(30f);
        await Still(40);
        Combatant.KneelsDown = false;
        Check("The gloves of someone on their knees stop nothing", knelt && !_met.Any(m => m.Mine), $"downed {knelt}, {string.Join(' ', _met)}");

        // Moving into it as it comes
        await Boxer(0.9f);
        Input.ActionPress("boxing_guard");
        await Frames(30);
        _met.Clear();
        Throw(PunchKind.Hook, true, false);
        await Until(() => Enemy.Classes.OffLimb.State == SwordState.Swing, 60);
        Stick(90f);
        await Frames(30);
        Check("A glove moved into a hook parries it", _met.Any(m => m == (BladeMeeting.Parry, false)) && _player.CounterOpen | Self.Health == Self.MaxHealth, string.Join(' ', _met));
        Free();
    }

    private async Task Slipping()
    {
        foreach (var (name, way) in new[] { ("left", -90f), ("right", 90f), ("under", 0f) })
        {
            await Boxer(1f);
            Input.ActionPress("lean_dodge");
            Stick(way);
            await Frames(20);
            Throw(PunchKind.Cross, false, false);
            bool opened = false;
            for (int i = 0; i < 50; i++) { await Still(1); opened |= _player.CounterOpen; }
            Check($"Slipping {name} takes the head out of a cross's way", Self.Health == Self.MaxHealth, $"{Self.MaxHealth - Self.Health} taken, head {Self.HeadShift:0.00}");
            if (way != 0f) Check($"and opens a counter ({name})", opened, $"head {Self.HeadShift.Length():0.00}, {Enemy.Classes.Limb.State}, {_foe.GlobalPosition.DistanceTo(_player.GlobalPosition):0.00} m");
            Free();
        }
        await HeadLow(false);
    }

    private async Task CounterFeintClinch()
    {
        // The arm that was slipped is still out, and a counter goes in past it
        await Boxer(1f);
        Input.ActionPress("lean_dodge"); Stick(90f); await Frames(20);
        Throw(PunchKind.Cross, false, false);
        await Until(() => _player.CounterOpen, 50);
        Free(); await Frames(2);
        bool out_ = Enemy.Classes.Limb.Slipped || Enemy.Classes.OffLimb.Slipped;
        float health = _foe.Combatant.Health;
        await Flick(-30f); await Still(25);
        Check("A slipped fist is slow home and stops nothing", out_, $"{Enemy.Classes.Limb.State} {Enemy.Classes.OffLimb.State}");
        Check("and the counter lands past it", _foe.Combatant.Health < health && _player.LastCombatMove.StartsWith("Counter"), $"{health - _foe.Combatant.Health:0.0} from {_player.LastCombatMove}");
        await Until(() => !Enemy.Classes.LimbsBusy, 60);
        await HeadLow(false);
        Check("It blocks again once it is back", !Enemy.Classes.Limb.Slipped && !Enemy.Classes.OffLimb.Slipped, $"{Enemy.Classes.Limb.State} {Enemy.Classes.OffLimb.State}");

        // A hook drawn and let go of takes their guard out to that side
        await Boxer(1f, blocks: true);
        await Still(10);
        float breath = Self.Stamina;
        Centre(); await Frames(2); foreach (float a in new[] { 90f, 75f, 60f, 45f }) { Stick(a); await Frames(2); }
        float drawn = Enemy.Classes.Limb.Spot.Length() + Enemy.Classes.OffLimb.Spot.Length();
        Centre(); await Frames(3);
        Check("Letting go of a drawn hook is a feint", _player.LastCombatMove.StartsWith("Fake") && _foe.Combatant.Fooled > 0f && Self.Stamina < breath, $"{_player.LastCombatMove}, fooled {_foe.Combatant.Fooled:0.00}");
        await Still(12);
        float moved = Mathf.Max(Mathf.Abs(Enemy.Classes.Limb.Spot.X), Mathf.Abs(Enemy.Classes.OffLimb.Spot.X));
        Check("Their gloves go to the hook that isn't coming", moved > 0.5f, $"{Enemy.Classes.Limb.Spot:0.00} {Enemy.Classes.OffLimb.Spot:0.00}, {drawn:0.00} while it was drawn");
        await Until(() => _foe.Combatant.Fooled <= 0f, 60); await Still(25);
        Check("and come back", Enemy.Classes.Limb.Spot.Length() < 0.3f, $"{Enemy.Classes.Limb.Spot:0.00}");

        // Tied up chest to chest
        await Boxer(0.9f);
        breath = _foe.Combatant.Stamina;
        Input.ActionPress("grapple_throw"); await Frames(3); Input.ActionRelease("grapple_throw");
        await Until(() => ((BoxerKit)Classes.Kit).ClinchVictim != null, 40);
        await Frames(30);
        float apart = (_foe.GlobalPosition - _player.GlobalPosition).Length();
        Check("A clinch ties them up chest to chest and takes their breath", ((BoxerKit)Classes.Kit).ClinchVictim != null && apart < 0.55f && _foe.Combatant.Stamina < breath, $"{apart:0.00} m, {breath - _foe.Combatant.Stamina:0} breath");
        ((BoxerKit)Classes.Kit).BreakClinch(true);
        await Frames(20);
    }

    // On its own, against someone with gloves
    private async Task AnEnemy()
    {
        await Boxer(1.6f, alive: true);
        int landed = 0, stopped = 0;
        _met.Clear();
        int threw = 0, missed = 0;
        Enemy.Classes.Limb.Swung += _ => threw++; Enemy.Classes.OffLimb.Swung += _ => threw++;
        Enemy.Classes.Limb.Missed += _ => missed++; Enemy.Classes.OffLimb.Missed += _ => missed++;
        Self.Struck += Count;
        float least = 9f, high = 0f;
        for (int i = 0; i < 1200 && Self.IsAlive; i++)
        {
            await Frames(1);
            high = Mathf.Max(high, _foe.GlobalPosition.Y);
            Self.Health = Self.MaxHealth;
            least = Mathf.Min(least, _foe.GlobalPosition.DistanceTo(_player.GlobalPosition));
        }
        Self.Struck -= Count;
        stopped = _met.Count(m => !m.Mine);
        Check("An enemy boxer comes, and its gloves are out", Enemy.Classes.LimbsOut && least < 1.2f, $"{least:0.00} m");
        Check("It keeps its feet on the floor", high < 0.2f, $"{high:0.00} m up");
        Check("It throws them, from where they get there", landed + stopped >= 3 && missed <= threw / 2, $"{threw} thrown, {missed} missed, {landed} landed, {stopped} stopped in 20 s");
        void Count(HitInfo hit, HitResult result, float damage) { if (result == HitResult.Hit && damage > 0f && hit.Boxing) landed++; }

        await Boxer(1f, blocks: true);
        // Its guard stops some of the same punches, thrown at it over and over
        int blocked = 0, hits = 0;
        Enemy.Combatant.Struck += (_, result, _) => { if (result == HitResult.Hit) hits++; else if (result == HitResult.Blocked) blocked++; };
        for (int i = 0; i < 16; i++)
        {
            Enemy.Combatant.Restore();
            await Place(_foe.GlobalPosition + (_player.GlobalPosition - _foe.GlobalPosition with { Y = _player.GlobalPosition.Y }).Normalized() * 0.95f, false);
            if (i % 2 == 0) await Flick(i % 4 == 0 ? -30f : 30f); else await Roll(-90f, -60f, -30f, 0f);
            await Until(() => !Classes.LimbsBusy, 60);
            await Frames(10);
            Self.Restore();
        }
        Check("Some punches get to it and some are stopped", hits >= 2 && blocked >= 2, $"{hits} hit, {blocked} blocked of 16");
    }

    private async Task TheOldWay()
    {
        BoxerKit.RealGloves = false;
        await Dummy(1.1f);
        bool put = !Classes.LimbsOut;
        await Flick(-30f);
        bool clip = Classes.Striker.Current is { Clip: "box_jab" };
        await Frames(25);
        Check("Switched off, a punch is the fixed one again", put && clip && Dealt is >= 5f and <= 7f, $"{Dealt} from {_player.LastCombatMove}, counter {_player.CounterOpen}");
        BoxerKit.RealGloves = true;
        _player.SwapLayout();
        await Frames(10);
        Check("The shared fighting layout has no steered gloves", !Classes.LimbsOut && !Classes.SteersByStick, "");
        _player.SwapLayout();
    }

    private async Task Reach()
    {
        foreach (var kind in new[] { PunchKind.Jab, PunchKind.Cross, PunchKind.Hook, PunchKind.Uppercut })
            foreach (bool low in new[] { false, true })
                foreach (float far in new[] { 0.7f, 0.8f, 0.9f, 1f, 1.1f, 1.2f, 1.3f, 1.4f, 1.5f })
                {
                    await Dummy(far);
                    bool left = kind is PunchKind.Jab or PunchKind.Hook;
                    ((BoxerKit)Classes.Kit).Punch(BoxingFullSpectrum.StrikeFor(kind, left, new(low, false, false, 0f, false)));
                    int came = 0;
                    for (int i = 0; i < 45 && Dealt == 0f; i++) { await Frames(1); came = i; }
                    GD.Print($"{kind}{(low ? " low" : "")} {far:0.0} m: {Dealt} dealt after {came}, {(Dealt > 0f ? Fist(left).Reached : "-")}, clean {Fist(left).Clean:0.00}");
                }
    }

    // --- what the checks are made of

    private ClassEnemy Enemy => (ClassEnemy)_foe;

    private BoxerKit Throw(PunchKind kind, bool left, bool low)
    {
        var kit = (BoxerKit)Enemy.Classes.Kit;
        kit.Punch(BoxingFullSpectrum.StrikeFor(kind, left, new(low, false, false, 0f, false)));
        return kit;
    }

    private Vector3 At(bool left) => Fist(left).Pose.Origin * new Vector3(left ? -1f : 1f, 1f, 1f);

    // Metres from the middle of the fist that is steered to the hand that is seen
    private float HandOff(bool left)
    {
        _hands[left ? 0 : 1] ??= Follow(left ? "LeftHand" : "RightHand");
        var hand = _hands[left ? 0 : 1].GlobalTransform;
        return (hand.Origin + hand.Basis.Y.Normalized() * 0.08f).DistanceTo(_player.GlobalTransform * At(left));
    }
    private readonly BoneAttachment3D[] _hands = new BoneAttachment3D[2];

    private BoneAttachment3D Follow(string bone)
    {
        var sk = _player.Weapons.Skeleton;
        var follow = new BoneAttachment3D { BoneName = Enumerable.Range(0, sk.GetBoneCount()).Select(i => sk.GetBoneName(i).ToString()).First(n => n.EndsWith(bone)) };
        sk.AddChild(follow);
        return follow;
    }

    private void Stick(float clock, float far = 1f)
    {
        float r = Mathf.DegToRad(clock);
        var v = new Vector2(Mathf.Sin(r), -Mathf.Cos(r)) * far;
        Input.ActionPress(v.X >= 0f ? "look_right" : "look_left", Mathf.Abs(v.X));
        Input.ActionRelease(v.X >= 0f ? "look_left" : "look_right");
        Input.ActionPress(v.Y >= 0f ? "look_down" : "look_up", Mathf.Abs(v.Y));
        Input.ActionRelease(v.Y >= 0f ? "look_up" : "look_down");
    }
    private void Centre() { foreach (var a in new[] { "look_left", "look_right", "look_up", "look_down" }) Input.ActionRelease(a); }
    private void Free() { Centre(); foreach (var a in new[] { "boxing_guard", "boxing_power", "lean_dodge" }) Input.ActionRelease(a); }
    private async Task Flick(float clock) { Centre(); await Frames(2); Stick(clock); await Frames(3); Centre(); await Frames(2); }
    private async Task Roll(params float[] clock) { Centre(); await Frames(2); foreach (float a in clock) { Stick(a); await Frames(2); } Centre(); await Frames(2); }
    private async Task HeadLow(bool low) { Input.ActionPress("lean_dodge"); Stick(low ? 0f : 180f); await Frames(3); Centre(); await Frames(2); Input.ActionRelease("lean_dodge"); await Frames(12); }

    private async Task Dummy(float far)
    {
        await Clear();
        _foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + Vector3.Forward * far, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        await LockOn();
    }

    private async Task Boxer(float far, bool alive = false, bool blocks = false)
    {
        await Clear();
        var squad = new EnemySquad(new EnemyTuning { Attack = alive, Block = alive || blocks, Chase = alive, Dodge = false, Kneel = false, Damage = 1f });
        _foe = _player.MakeFoe("Boxer", Open + Vector3.Forward * far, squad, Mathf.Pi);
        await LockOn();
        Enemy.Classes.Engage(Self);
        _foe.GlobalPosition = Open + Vector3.Forward * far;
        if (alive) await Frames(5); else { for (int i = 0; i < 90 && !Enemy.Classes.LimbsOut; i++) await Still(1); await Still(20); }
    }

    private async Task Clear()
    {
        Free();
        await Frames(3);
        await Until(() => !Classes.LimbsBusy, 120);
        Classes.StandDown();
        if (_foe != null && IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(3); }
        Self.Restore();
    }

    private async Task LockOn()
    {
        await Frames(3);
        await Place(Open);
        await Frames(5);
        Input.ActionPress("shared_lock"); await Frames(2); Input.ActionRelease("shared_lock");
        await Frames(25);
    }

    private async Task Place(Vector3 at, bool turn = true)
    {
        _player.GlobalPosition = at;
        if (turn) _player.Rotation = Vector3.Zero;
        _player.Velocity = Vector3.Zero;
        await Frames(2);
    }

    // With the foe's feet kept where they are
    private async Task Still(int frames)
    {
        for (var at = _foe.GlobalPosition; frames > 0; frames--) { await Frames(1); _foe.GlobalPosition = at; }
    }

    private async Task Until(Func<bool> done, int most) { for (int i = 0; i < most && !done(); i++) await Frames(1); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool ok, string detail)
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "ok  " : "FAIL")} {name}{(ok && detail == "" ? "" : $": {detail}")}");
    }
}

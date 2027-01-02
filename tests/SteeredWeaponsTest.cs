using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Every weapon that is steered like the sword: drawn, steered, swung, and put in the way of a cut, through the pad's own actions.
// Run: godot --headless --fixed-fps 60 --path . res://tests/steered_weapons_test.tscn
public partial class SteeredWeaponsTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private const string Steer = ClassController.SteerAction, Swing = ClassController.SwingAction, Draw = ClassController.SwordAction;
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;
    private readonly List<BladeMeeting> _met = new();

    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;
    private Sword Mine => Classes.Sword;
    private Sword Theirs => _foe.Sword;

    public override async void _Ready()
    {
        Organs.Rules.Blunt = false;      // damage as it is written. What blunt blows do is in organ_test
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        _player.Motor.ClumsyMovement = false;
        _player.BodyParts = false;
        _player.Enemies = false;
        Mine.Met += (kind, _, _) => _met.Add(kind);
        Classes.Off.Met += (kind, _, _) => _met.Add(kind);
        try
        {
            _player.UseClass("Fighter");
            _player.CarrySteered([.. SteeredWeapon.All.Select(k => k.Id)]);      // the hall's are on the rack: PackTest
            Check("Any of them can be carried", Classes.Carried.Select(i => i.Id).SequenceEqual(SteeredWeapon.All.Select(k => k.Id)), string.Join(' ', Classes.Carried.Select(i => i.Id)));
            // In parts, to run beside each other: -- part=0/3, or part=rest for what comes after them
            string part = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("part="))?[5..];
            for (int i = 0; i < SteeredWeapon.All.Length; i++) if (part == null || part != "rest" && part != "bodies" && i % int.Parse(part.Split('/')[1]) == int.Parse(part.Split('/')[0])) await Each(SteeredWeapon.All[i]);
            if (part == "bodies") await Bodies();
            if (part is not (null or "rest")) { GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED"); GetTree().Quit(_failures == 0 ? 0 : 1); return; }
            await Lines();
            await Twins();
            await Bodies();
            await Choosing();
            await OtherClasses();
            await PickedUp();
            await Bought();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private WeaponItem Item(SteeredWeapon kind) => Classes.Carried.Find(i => i.Id == kind.Id);

    private async Task Each(SteeredWeapon kind)
    {
        string name = kind.Name;
        // In the hand, and as long as it fights
        await Ready(kind);
        Lean(1f, 0f);
        await Frames(200);          // the sway of the move there has died down
        float off = 0f;
        for (int i = 0; i < 150; i++) { off += _player.SwordArms.Tip.DistanceTo(Mine.On(1f)) / 150f; await Frames(1); }      // over a whole breath: a long one in the hands drifts 1 to 7 cm with it
        float length = Length(_player.SwordArms.Mesh);
        Vector3 hilt = Local(0f), tip = Local(1f);
        Check($"{name}: drawn like the sword", Mine.Drawn && Mine.Kind == kind && Classes.InCombat && Classes.SwordTakes(PadSlot.X) && Classes.SwordTakes(PadSlot.LT), $"{Mine.Kind.Name}, drawn {Mine.Drawn}");
        if (_player.SwordArms.Hanging == null || kind.Far > 0f) Check($"{name}: what is seen is what hits", off < 0.06f && Mathf.Abs(length - kind.Tip) < 0.06f, $"{off * 100f:0.0} cm off, model {length:0.00} m, fights to {kind.Tip:0.00} m");
        Check($"{name}: steered to the right it stands there", hilt.X > 0.2f && tip.X > 0.2f && tip.Y > hilt.Y + 0.6f * Mathf.Min(1f, kind.Tip - kind.Guard), $"hilt {hilt:0.00}, tip {tip:0.00}");
        Lean(0f, 1f);
        await Frames(45);
        Check($"{name}: and overhead", Mathf.Min(Local(0f).Y, Local(1f).Y) > 1.5f, $"hilt {Local(0f):0.00}, tip {Local(1f):0.00}");
        Free();

        // Cuts as the sword does, where it reaches
        float near = Mathf.Clamp(kind.Tip + 0.5f, 0.8f, 1.35f);
        foreach (var from in new Vector2[] { new(1f, 0f), new(-1f, 0f), new(0f, 1f), Vector2.Zero })
        {
            await Ready(kind, DummyMode.Sword, near);
            (_foe.Sword.Drawn, _foe.Combatant.Armed) = (false, false);
            Lean(from.X, from.Y);
            await Frames(30);
            await Tap(Swing);
            Free();
            await Until(() => Mine.State == SwordState.Recover, 90);
            float dealt = 100f - _foe.Combatant.Health;
            Check($"{name}: from {from} it hits once, with the sword's weight", dealt is > 10f and < 25f, $"{dealt:0.0} damage at {near:0.00} m");
        }
        await Ready(kind, DummyMode.Sword, Mathf.Max(kind.Tip, kind.Far) + 1.7f);
        await Tap(Swing);
        await Frames(60);
        Check($"{name}: out of its reach it hits nobody", _foe.Combatant.Health >= 100f, $"{_foe.Combatant.Health}");

        // In the way it stops a cut, on the wrong side it doesn't
        int stopped = 0;
        string seen = "";
        foreach (var from in new Vector2[] { new(1f, 0f), new(-1f, 0f), new(0f, 1f) })
        {
            await TheySwing(kind, from, new(-from.X, from.Y));
            bool held = Self.Health >= Self.MaxHealth && _met.Count > 0;
            if (held) stopped++;
            seen += $"{from}: {(held ? "stopped" : $"hit for {Self.MaxHealth - Self.Health:0}")} {string.Join(',', _met)} ";
            Free();
        }
        Check($"{name}: in the way it stops a cut from each side", stopped == 3, seen);
        await TheySwing(kind, new(1f, 0f), new(1f, 0f));
        if (kind.Twin) Check($"{name}: steered to the wrong side, the other one's guard still stops it", Self.Health >= Self.MaxHealth && _met.Count > 0, $"{Self.Health}, {string.Join(',', _met)}");
        else Check($"{name}: on the wrong side it doesn't", Self.Health < Self.MaxHealth, $"{Self.Health}");
        Free();

        // Moved into the cut it parries
        int good = 0;
        for (int late = 0; late <= 40; late += 2)
        {
            await TheySwing(kind, new(1f, 0f), new(0.5f, 0f), async () => { await Frames(late); Lean(-1f, 0f); });
            if (_met.Contains(BladeMeeting.Parry) && Self.Health >= Self.MaxHealth && _foe.Combatant.Exposed > 0.5f) good++;
            Free();
        }
        Check($"{name}: moved into the cut it parries", good >= 2, $"{good} of 21 moments");

        await Ready(kind);
        await Press(Draw, 10);
        Check($"{name}: a tap puts it away, and the class has its buttons", !Mine.Drawn && !Classes.SwordTakes(PadSlot.X), "");
        Classes.StandDown();
    }

    private Vector3 LocalOff(float along) => _player.GlobalTransform.Orthonormalized().AffineInverse() * Classes.Off.On(along);

    // A whip and a chain hang until they strike, and then are where they hit
    private async Task Lines()
    {
        foreach (var kind in SteeredWeapon.All)
        {
            await Ready(kind);
            if (_player.SwordArms.Hanging is not { } line) continue;
            bool flies = kind.Far > 0f;
            Lean(flies ? 0f : 1f, 0f);
            await Frames(90);
            float hangs = line.End.DistanceTo(Mine.On(1f));
            await Tap(Swing);
            await Until(() => Mine.State == SwordState.Swing, 90);
            float off = 9f, reach = 0f;
            while (Mine.State == SwordState.Swing)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (Mine.State != SwordState.Swing) break;
                (off, reach) = (Mathf.Min(off, line.End.DistanceTo(_player.SwordArms.Mesh.GlobalTransform.Orthonormalized() * (Vector3.Forward * Mathf.Max(kind.Tip, kind.Far)))), Mine.On(1f).DistanceTo(Mine.On(0f)) + kind.Guard);
            }
            Check($"{kind.Name}: hangs, and is straight where it strikes", hangs > 0.1f && off < (kind.Tip > 1f ? 0.25f : 0.12f) && Mathf.Abs(reach - Mathf.Max(kind.Tip, kind.Far)) < 0.01f, $"{hangs * 100f:0} cm from where it is steered, then {off * 100f:0} cm, {reach:0.00} m long");
            Free();
        }
    }

    private async Task Twins()
    {
        var twin = SteeredWeapon.All.First(k => k.Twin);
        var off = Classes.Off;
        await Ready(twin);
        Lean(1f, 0f);
        await Frames(45);
        Vector3 right = Local(1f), left = LocalOff(1f);
        float seen = _player.OffArms.Tip.DistanceTo(off.On(1f));
        Check("Twin daggers: one in each hand", off.Drawn && _player.OffArms.Mesh.Visible && seen < 0.06f && left.X < 0f, $"left one drawn {off.Drawn}, at {left:0.00}, {seen * 100f:0.0} cm off");
        Check("The right half of the stick is the right one's, and the left one keeps its guard", right.X > 0.3f && Mathf.Abs(left.X) < 0.3f && off.Steering, $"right {right:0.00}, left {left:0.00}");
        Lean(-1f, 0f);
        await Frames(45);
        (right, left) = (Local(1f), LocalOff(1f));
        Check("The left half is the left one's, and the right one keeps its guard", left.X < -0.3f && Mathf.Abs(right.X) < 0.3f, $"right {right:0.00}, left {left:0.00}");
        Lean(-0.7f, 0.7f);
        await Frames(45);
        Check("Up and to the left, the left one goes up there", LocalOff(1f).Y > 1.5f && LocalOff(1f).X < 0f, $"{LocalOff(1f):0.00}");
        Free();

        await Ready(twin, DummyMode.Sword, 0.8f);
        (_foe.Sword.Drawn, _foe.Combatant.Armed) = (false, false);
        var by = new List<string>();
        Mine.Swung += OnRight;
        off.Swung += OnLeft;
        void OnRight(bool thrust) => by.Add(thrust ? "right thrust" : "right cut");
        void OnLeft(bool thrust) => by.Add(thrust ? "left thrust" : "left cut");
        Input.ActionPress(Steer);
        string first = null;
        for (int i = 0; i < 4; i++)
        {
            await Tap(Swing);
            await Until(() => by.Count > i, 90);
            await Until(() => !Mine.IsBusy && !off.IsBusy, 90);
            if (i == 1) first = $"{100f - _foe.Combatant.Health:0}";     // after two, they have been knocked out of a dagger's reach
        }
        Check("In the middle they thrust in turn, and each lands", by.Count == 4 && by.All(b => b.EndsWith("thrust")) && by[0] != by[1] && by[0] == by[2] && by[1] == by[3] && first == "28", $"{string.Join(", ", by)}; {first} damage from the first two");
        foreach (var (x, name) in new[] { (-1f, "left cut"), (1f, "right cut") })
        {
            await Ready(twin, DummyMode.Sword, 0.8f);
            (_foe.Sword.Drawn, _foe.Combatant.Armed) = (false, false);
            by.Clear();
            Lean(x, 0f);
            await Frames(30);
            await Tap(Swing);
            await Frames(70);
            Check($"Steered to that side, the {name.Split(' ')[0]} one cuts", by.SequenceEqual([name]) && _foe.Combatant.Health is < 90f and > 75f, $"{string.Join(", ", by)}; {100f - _foe.Combatant.Health:0} damage");
            Free();
        }
        Mine.Swung -= OnRight;
        off.Swung -= OnLeft;
        Free();
        Classes.Hold(Item(SteeredWeapon.Sword));
        await Frames(10);
        Check("With any other weapon the left hand is empty", !off.Drawn && !_player.OffArms.Mesh.Visible && Mine.Drawn, "");
        Classes.StandDown();
    }

    // The draw button held: the wheel, the right stick, and letting go
    // The body behind the weapon. Looks only: what it hits and stops is as above
    private async Task Bodies()
    {
        var arms = _player.SwordArms;
        var skeleton = _player.Weapons.Skeleton;
        int hand = Enumerable.Range(0, skeleton.GetBoneCount()).First(i => skeleton.GetBoneName(i).EndsWith("LeftHand"));
        Vector3 LeftHand() => _player.GlobalTransform.Orthonormalized().AffineInverse() * (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(hand).Origin);
        float OffShaft() { Vector3 to = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(hand).Origin - arms.Mesh.GlobalPosition, way = arms.Mesh.GlobalBasis.Z.Normalized(); return (to - way * to.Dot(way)).Length(); }
        async Task<float> Trailed(int frames) { float most = 0f; for (int i = 0; i < frames; i++) { await Frames(1); most = Mathf.Max(most, arms.Trail.Length()); } return most; }

        await Ready(SteeredWeapon.Named(WeaponFamiliarity.Halberd));
        Lean(0.9f, 0.3f);
        await Frames(45);
        float right = arms.Body.Twist;
        Lean(-0.9f, 0.3f);
        float heavy = await Trailed(45);
        float left = arms.Body.Twist;
        await Frames(155);
        float settled = arms.Trail.Length();
        Check("The chest turns after the weapon, either way", right < -0.15f && left > 0.15f, $"{right:0.00} to the right, {left:0.00} to the left");
        Check("A halberd trails where it is steered, and comes to rest there", heavy > 0.08f && settled < 0.03f, $"{heavy:0.00} m behind at most, {settled:0.000} m at rest");
        Check("Both hands are on its shaft", OffShaft() < 0.16f, $"left hand {OffShaft():0.00} m from the shaft");
        Lean(-0.9f, 0.3f);
        await Tap(ClassController.SwingAction);
        float step = 0f;
        for (int i = 0; i < 50; i++) { await Frames(1); step = Mathf.Min(step, (_player.GlobalBasis.Orthonormalized().Inverse() * arms.Body.Step).Z); }
        Check("The hips go into a swing", step < -0.04f, $"{step:0.000} m");
        await Frames(30);

        await Ready(SteeredWeapon.Named(WeaponFamiliarity.Knife));
        Lean(0.9f, 0.3f);
        await Frames(45);
        Lean(-0.9f, 0.3f);
        float light = await Trailed(45);
        const float breath = 0.014f;        // on top of it, in or out of it by the moment: from 4.6 to 5.5 cm in all for the same move
        Check("A dagger hardly trails at all", light < heavy * 0.5f && light < 0.05f + breath, $"{light:0.000} m, the halberd {heavy:0.00}");
        Check("Its other hand is out for balance", LeftHand().X < -0.2f && LeftHand().Y > 0.85f, $"{LeftHand():0.00}");
        // A thumb is never still on the stick. The blade is, unless the hand that holds it shakes
        var rng = new RandomNumberGenerator { Seed = 7 };
        async Task<float> Shaking(float tremor)
        {
            Mine.Tremor = tremor;
            Vector3 was = default, before = default;
            float sum = 0f;
            for (int i = 0; i < 150; i++)
            {
                Lean(0.6f + rng.RandfRange(-0.03f, 0.03f), 0.3f + rng.RandfRange(-0.03f, 0.03f));
                await Frames(1);
                Vector3 tip = _player.GlobalTransform.Orthonormalized().AffineInverse() * arms.Tip;
                if (i >= 32) sum += (tip - 2f * was + before).Length();
                (before, was) = (was, tip);
            }
            Mine.Tremor = 0f;
            return sum / 118f * 1000f;
        }
        Free();
        await Swaying();
        await Ready(SteeredWeapon.Sword);
        float steady = await Shaking(0f), old = await Shaking(1f);
        Check("A thumb's small movements on the stick don't shake the blade", steady < 1f, $"{steady:0.00} mm a frame");
        Check("An old hand's does shake", old > 8f, $"{old:0.0} mm a frame");
        Free();
    }

    // The slow swing over it, and the way back in front
    private async Task Swaying()
    {
        var arms = _player.SwordArms;
        async Task<float> Most(int frames) { float most = 0f; for (int i = 0; i < frames; i++) { await Frames(1); most = Mathf.Max(most, arms.Sway.Length()); } return most; }
        foreach (string id in new[] { WeaponFamiliarity.Knife, WeaponFamiliarity.Sword, WeaponFamiliarity.Halberd })
        {
            await Ready(SteeredWeapon.Named(id));
            Lean(-0.9f, 0.3f);
            await Frames(200);
            Lean(0.9f, 0.3f);
            float first = await Most(30), second = await Most(60), third = await Most(60);
            await Frames(30);
            float last = await Most(60);
            Check($"{Mine.Kind.Name}: it swings after a move, less and less, and has settled in 3 s", first > second && second > third && third > last && last < 0.028f, $"{first * 100f:0.0}, {second * 100f:0.0}, {third * 100f:0.0} and then {last * 100f:0.0} cm");
        }
        await Ready(SteeredWeapon.Sword);
        Lean(0.9f, 0.3f);
        await Frames(60);
        Lean(0f, 0f);
        await Frames(60);
        float one = Mine.Spot.Length();
        await Frames(60);
        float two = Mine.Spot.Length();
        await Frames(65);
        Check("Let go of, it takes 3 s back to the middle", one is > 0.3f and < 0.6f && two is > 0.12f and < 0.3f && Mine.Spot.Length() < 0.1f, $"{one:0.00} after 1 s, {two:0.00} after 2, {Mine.Spot.Length():0.00} after 3");
        Lean(0.9f, 0.3f);
        await Frames(60);
        Lean(0f, 0f);
        await Frames(6);
        bool thrust = false;
        void Swung(bool t) => thrust = t;
        Mine.Swung += Swung;
        await Tap(ClassController.SwingAction);
        await Until(() => Mine.State == SwordState.Swing, 60);
        Check("A thrust doesn't wait for that", thrust && Mine.State == SwordState.Swing, $"{Mine.State}");
        Mine.Swung -= Swung;
        Check("And there is no sway in a blow", arms.Sway.Length() < 0.01f, $"{arms.Sway.Length() * 100f:0.0} cm");
        Free();
    }

    private async Task Choosing()
    {
        await Away();
        await Place(Open);
        Classes.Hold(Item(SteeredWeapon.Sword));
        await Frames(5);
        var items = Classes.Carried;
        foreach (int pick in new[] { 3, 9, 6 })
        {
            Input.ActionPress(Draw);
            await Frames(25);
            bool open = Classes.Choosing && _player.Wheel.IsOpen && _player.Wheel.Items.Length == items.Count + 1;
            float angle = (pick + 1) * Mathf.Tau / (items.Count + 1);
            Vector2 stick = new(Mathf.Sin(angle), -Mathf.Cos(angle));
            foreach (var (action, by) in new[] { ("look_right", stick.X), ("look_left", -stick.X), ("look_down", stick.Y), ("look_up", -stick.Y) })
                if (by > 0.05f) Input.ActionPress(action, by); else Input.ActionRelease(action);
            await Frames(5);
            Free();
            await Frames(10);
            Check($"Held, the button offers them all, and letting go takes the {items[pick].Name.ToLower()}", open && !_player.Wheel.IsOpen && Mine.Item == items[pick] && Mine.Drawn, $"open {open}, in hand {Mine.Item.Name}, drawn {Mine.Drawn}");
        }
        Input.ActionPress(Draw);
        await Frames(25);
        Input.ActionPress("look_up");
        await Frames(5);
        Free();
        await Frames(10);
        Check("The top of the wheel puts it away", !Mine.Drawn && !Classes.SwordOut, "");
        await Press(Draw, 10);
        Check("and a tap brings the last one back", Mine.Drawn && Mine.Item == items[6], Mine.Item.Name);
        Classes.StandDown();
    }

    private async Task OtherClasses()
    {
        var halberd = SteeredWeapon.Named(WeaponFamiliarity.Halberd);
        foreach (string name in DemoPlayer.ClassNames.Where(n => DemoPlayer.KitNamed(n) is { NonCombat: false }))
        {
            _player.UseClass(name);
            await Place(Open);
            Classes.Hold(Item(halberd));
            await Frames(20);
            bool drawn = Mine.Drawn && Mine.Kind == halberd;
            await Press(Swing, 5);
            bool swings = Mine.IsBusy;
            await Frames(60);
            await Press(Draw, 10);
            Check($"{name} takes up the halberd, and has its buttons back after", drawn && swings && !Mine.Drawn && !Classes.SwordTakes(PadSlot.X), $"drawn {drawn}, swings {swings}");
            Classes.StandDown();
        }
        _player.UseClass("Fighter");
    }

    private async Task PickedUp()
    {
        await Away();
        await Place(Open);
        LooseWeapon.Lay(Self, SteeredWeapon.Named(WeaponFamiliarity.Mace).Item().Another(false));
        await Frames(60);
        var lying = _scene.GetChildren().OfType<LooseWeapon>().FirstOrDefault();
        bool took = lying != null && lying.Kind.Name == "mace" && lying.ArmWith(Self);
        await Frames(5);
        Check("A mace off the floor is steered too", took && Mine.Drawn && Mine.Kind.Id == WeaponFamiliarity.Mace, $"{lying?.Kind.Name}, in hand {Mine.Kind.Name}");
        Classes.StandDown();
    }

    private async Task Bought()
    {
        foreach (var (cue, id) in new[] { ("spear", WeaponFamiliarity.Spear), ("daggers", WeaponFamiliarity.Daggers), ("staff", WeaponFamiliarity.Staff), ("longsword", WeaponFamiliarity.Sword), ("axe", WeaponFamiliarity.Axe) })
        {
            await Away();
            DelveIntro.Equip(_player, DelveIntro.Wares.First(w => w.Cue == cue));
            await Place(Open);
            _player.PropHands.PutDown();
            await Frames(10);
            await Press(Draw, 20);
            Check($"The shop's {cue}: the one weapon owned, steered on the draw button", Classes.Carried.Count == 1 && Mine.Drawn && Mine.Kind.Id == id, $"{Classes.Carried.Count} owned, in hand {Mine.Kind.Name}, drawn {Mine.Drawn}");
            Classes.StandDown();
        }
    }

    // --- helpers

    // How far the model in the hand goes along the blade, metres
    private static float Length(Node3D model)
    {
        float far = 0f;
        void Look(Node3D node, Transform3D at)
        {
            if (node is WeaponLine) return;
            if (node is MeshInstance3D { Mesh: { } mesh }) { var box = mesh.GetAabb(); for (int i = 0; i < 8; i++) far = Mathf.Max(far, -(at * box.GetEndpoint(i)).Z); }
            foreach (var child in node.GetChildren().OfType<Node3D>()) Look(child, at * child.Transform);
        }
        Look(model, Transform3D.Identity);
        return far;
    }

    private async Task TheySwing(SteeredWeapon kind, Vector2 from, Vector2 guard, Func<Task> as_ = null)
    {
        await Ready(kind, DummyMode.Sword, 1.35f);
        Lean(guard.X, guard.Y);
        (Theirs.Steering, Theirs.Steer) = (true, from);
        await Frames(35);
        _met.Clear();
        Theirs.Swing();
        if (as_ != null) await as_();
        await Until(() => Theirs.State == SwordState.Swing, 40);
        await Until(() => Theirs.State != SwordState.Swing, 60);
    }

    private Vector3 Local(float along) => _player.GlobalTransform.Orthonormalized().AffineInverse() * Mine.On(along);

    private static void Lean(float x, float y)
    {
        Input.ActionPress(Steer);
        foreach (var (action, by) in new[] { ("look_right", x), ("look_left", -x), ("look_up", y), ("look_down", -y) })
            if (by > 0f) Input.ActionPress(action, by); else Input.ActionRelease(action);
    }

    private async Task Ready(SteeredWeapon kind, DummyMode? mode = null, float away = 1.35f)
    {
        await Away();
        if (mode is { } m)
        {
            _foe = new CombatDummy { Mode = m, Position = Open + Vector3.Forward * away, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
            _scene.AddChild(_foe);
            if (_foe.Drill != null) _foe.Drill.On = false;
        }
        Self.Restore();
        await Place(Open);
        await Frames(5);
        Classes.Hold(Item(kind));
        await Frames(2);
        if (_foe != null && Classes.Target == null || !Classes.InCombat) await Tap("shared_lock");
        await Frames(25);
    }

    private async Task Away()
    {
        Free();
        Classes.StandDown();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        _foe = null;
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Press(string action, int then) { await Tap(action); await Frames(then); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }

    private async Task Place(Vector3 at)
    {
        Free();
        _player.Rotation = Vector3.Zero;
        _player.GlobalPosition = at;
        _player.Velocity = Vector3.Zero;
        _player.Motor.CancelAll();
        await Frames(1);
    }
}

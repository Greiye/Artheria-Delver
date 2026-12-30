using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Weapons knocked out of the hand: they lie where they land, anyone who fights with them can pick them up, and a hard enough blow on the arms does it.
// Run: godot --headless --fixed-fps 60 --path . res://tests/weapon_drop_test.tscn
public partial class WeaponDropTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private Node3D _scene;
    private DemoPlayer _player;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private LooseWeapon[] Loose => Prop.All.OfType<LooseWeapon>().Where(w => !w.IsQueuedForDeletion()).ToArray();

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Wounds.Roll = () => 0.95f;
        try { await Shapes(); await Player(); await Swords(); await Knives(); await Dummies(); await Enemies(); await Stolen(); await Gripping(); await Rules(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Every class's own: it falls, lies still, and hurts nobody on the way
    private async Task Shapes()
    {
        foreach (string name in new[] { "Fighter", "Rogue", "Ranger", "Trapper", "Wizard", "Bard", "Stick Fighter", "Staff Fighter", "Duelist", "Gunslinger", "Shieldbearer", "Cartomancer" })
        {
            await Ready(name);
            string what = ClassController.KnockLoose(Self);
            await Until(() => Loose.Length > 0 && Loose.All(w => w.Sleeping), 360);
            var lies = Loose;
            Check($"{name}: lies on the floor", lies.Length == (name == "Stick Fighter" ? 2 : 1) && lies.All(w => w.GlobalPosition.Y < 0.6f && w.GlobalPosition.Y > -0.05f && w.Sleeping && w.Extent.Length() > 0.05f),
                $"{what}: {string.Join(", ", lies.Select(w => $"{w.Kind.Name} at {w.GlobalPosition.Y:0.00} m, {(w.Sleeping ? "still" : $"{w.LinearVelocity} {w.AngularVelocity} {w.GetContactCount()}")}, {w.Extent * 2f}"))}");
            Check($"{name}: unhurt by it, and still without it", Self.Health == Self.MaxHealth && Classes.IsUnarmed, $"{Self.Health:0}, {Classes.Disarmed + Classes.SwordGone:0.0} s");
        }
    }

    // It stays gone until picked up, and there are fists until then
    private async Task Player()
    {
        await Ready("Ranger");
        ClassController.KnockLoose(Self);
        await Frames(900);
        Check("No timer brings it back", Classes.IsUnarmed && Loose.Length == 1, $"{Classes.Disarmed:0.0} s after 15 s");
        Check("It says to pick it up", Classes.WeaponBack("Weapon", 1f) == "Pick up your bow", Classes.WeaponBack("Weapon", 1f));

        var foe = new CombatDummy { Position = _player.GlobalPosition + _player.Classes.Self.Facing * 1.1f, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(foe);
        await Tap("shared_lock", 20);
        string rt = Classes.Kit.Actions.First(a => a.Slot == PadSlot.RT).Name;
        await Tap(rt, 30);
        Check("Fists meanwhile", foe.Combatant.Health < foe.Combatant.MaxHealth && Classes.IsUnarmed, $"{foe.Combatant.MaxHealth - foe.Combatant.Health:0.0}");
        foe.QueueFree();
        await Frames(2);

        Stand(Loose[0]);
        await Frames(3);
        Check("The button offers it", _player.InteractPrompt.EndsWith("Pick up bow"), _player.InteractPrompt);
        await Tap(DemoPlayer.InteractAction, 5);
        Check("Picked up", !Classes.IsUnarmed && Loose.Length == 0 && _player.PropHands.Held == null, Classes.Notice);

        await Ready("Stick Fighter");
        ClassController.KnockLoose(Self);
        await Frames(120);
        Loose[0].ArmWith(Self);
        await Frames(2);
        Check("One stick brings its pair", Loose.Length == 0 && !Classes.IsUnarmed, $"{Loose.Length} left");

        // Out of reach for good
        await Ready("Ranger");
        ClassController.KnockLoose(Self);
        await Frames(30);
        Loose[0].QueueFree();
        await Frames(300);
        Check("Gone for good: not at once", Classes.IsUnarmed, $"{Classes.Disarmed:0.0} s");
        await Frames(330);
        Check("but another turns up", !Classes.IsUnarmed, $"{Classes.Disarmed:0.0} s");

        // Not theirs to fight with
        await Ready("Ranger");
        ClassController.KnockLoose(Self);
        await Frames(120);
        _player.Classes.StandDown();
        Mixed.Use(_player, "None");
        Stand(Loose[0]);
        await Frames(3);
        await Tap(DemoPlayer.InteractAction, 30);
        Check("Anyone else carries it as a thing", _player.PropHands.Held is LooseWeapon { Kind.Name: "bow" }, $"{_player.PropHands.Held?.Kind.Name}");
        _player.PropHands.PutDown();
        await Frames(60);
        Check("and can put it down again", Loose.Length == 1 && Loose[0].Carrier == null && Loose[0].GlobalPosition.Y < 0.7f, $"{Loose.Length}");
    }

    private async Task Swords()
    {
        await Ready("Duelist");
        _player.UseFamiliarity = true;
        string own = Classes.Sword.Item.Id;
        _player.Familiarity.Xp[own] = 50f;
        ClassController.KnockLoose(Self);
        await Frames(400);
        Check("The sword stays gone", !Classes.Sword.Drawn && Classes.SwordGone > 0f, $"{Classes.SwordGone:0.0} s");
        Loose[0].ArmWith(Self);
        await Frames(3);
        Check("Back in the hand, and still well known", Classes.Sword.Drawn && Classes.Sword.Item.Id == own && _player.Familiarity.Xp[own] == 50f, $"{Classes.Sword.Item.Id}, {_player.Familiarity.Xp[own]}");
        _player.UseFamiliarity = false;

        // A stranger's: any class can take it up, and swaps one for another
        await Ready("Boxer");
        LooseWeapon.Lay(Self, WeaponItem.New(Weapon.Sword, "Estoc"));
        await Frames(60);
        bool took = Loose[0].ArmWith(Self);
        await Frames(3);
        Check("Any class takes up a sword", took && Classes.Sword.Drawn && Classes.Sword.Item.Name == "Estoc", Classes.Sword.Item.Name);
        LooseWeapon.Lay(Self, WeaponItem.New(Weapon.Sword, "Sabre"));
        await Frames(60);
        Loose[0].ArmWith(Self);
        await Frames(3);
        Check("and leaves the last one for it", Classes.Sword.Item.Name == "Sabre" && Loose.Length == 1 && Loose[0].Item.Name == "Estoc", $"{Classes.Sword.Item.Name}, {Loose.Length} lying");
    }

    private async Task Knives()
    {
        await Ready("None");
        LooseWeapon.Lay(Self, WeaponItem.New(Weapon.Hammer));
        await Frames(60);
        bool took = Loose[0].ArmWith(Self);
        await Frames(3);
        Check("No class: a hammer goes in the hand", took && _player.Weapons.Current == Weapon.Hammer, $"{_player.Weapons.Current}");
        _player.Weapons.DropTaken();

        await Ready("Fighter");
        var found = WeaponItem.New(Weapon.Knife, "Dirk");
        _player.Weapons.TakeFromEnemy(found);
        await Frames(5);
        ClassController.KnockLoose(Self);
        await Frames(60);
        Check("A taken knife falls, and is no longer carried", Loose.Length == 1 && Loose[0].Item == found && !_player.Weapons.Items.Contains(found), $"{Loose.FirstOrDefault()?.Item?.Name}");
        Loose[0].ArmWith(Self);
        await Frames(10);
        Check("and can be had again", !Classes.IsUnarmed && _player.Weapons.Item == found, $"{_player.Weapons.Item?.Name}");
        _player.Weapons.DropTaken();

        // One's own made knife, knocked away and picked up by an enemy
        await Ready("Fighter");
        _player.UseFamiliarity = true;
        var mine = new WeaponItem { Id = "knife#mine", Name = "Mine", Slot = Weapon.Knife, Made = new MadeWeapon { Mesh = LooseWeapon.OneMesh(WeaponModels.Knife()), Swing = 10f, Stab = 15f, Throw = 20f, Reach = 1f } };
        _player.Weapons.Items.Add(mine);
        _player.Weapons.Draw(mine);
        _player.Familiarity.SetLevel(mine.Id, 0.8f);
        await Frames(5);
        ClassController.KnockLoose(Self);
        await Frames(60);
        var thief = new CombatDummy { Mode = DummyMode.Knife, Fights = false, Position = _player.GlobalPosition + Vector3.Forward * 1.2f };
        _scene.AddChild(thief);
        await Frames(5);
        (thief.Combatant.Armed, thief.Combatant.Holding) = (false, null);
        bool stolen = Loose[0].ArmWith(thief.Combatant) && thief.Combatant.Holding == mine;
        var back = Classes.TakeWeapon(thief.Combatant);
        Check("One's own, won back from an enemy, is as well known as before", stolen && back == mine && Mathf.Abs(_player.Familiarity.Level(mine.Id) - 0.8f) < 0.001f, $"stolen {stolen}, {_player.Familiarity.Level(mine.Id):0.00}");
        thief.QueueFree();
        _player.UseFamiliarity = false;
        _player.Weapons.Items.Remove(mine);
    }

    // Training partners walk over to theirs, and back
    private async Task Dummies()
    {
        foreach (var mode in new[] { DummyMode.Knife, DummyMode.Sword, DummyMode.Hammer })
        {
            await Ready("None");
            _player.GlobalPosition = Open + Vector3.Back * 6f;
            await Frames(5);
            var dummy = new CombatDummy { Mode = mode, Fights = false, Position = Open, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
            _scene.AddChild(dummy);
            await Frames(10);
            var held = dummy.Combatant.Holding;
            ClassController.KnockLoose(dummy.Combatant);
            await Frames(2);
            Check($"{mode} dummy: disarmed", !dummy.Combatant.Armed && Loose.Length == 1 && Loose[0].Item == held, $"{Loose.Length}");
            await Until(() => dummy.Combatant.Armed, 400);
            Check($"{mode} dummy: fetches the same one", dummy.Combatant.Armed && dummy.Combatant.Holding == held && Loose.Length == 0, $"{dummy.Combatant.Holding?.Id} for {held.Id}");
            await Frames(240);
            Check($"{mode} dummy: goes back to its place", (dummy.GlobalPosition - Open).Length() < 0.6f, $"{dummy.GlobalPosition} for {Open}, facing {dummy.Combatant.Facing}, {dummy.Combatant.Armed}");
            dummy.QueueFree();
        }
    }

    private async Task Enemies()
    {
        foreach (string name in new[] { "Ranger", "Duelist", "Stick Fighter", "Fighter" })
        {
            await Ready("None");
            var foe = await Enemy(name, Open + Vector3.Forward * 4f);
            ClassController.KnockLoose(foe.Combatant);
            bool lost = foe.Classes.IsUnarmed;
            bool went = false;
            await Until(() => { went |= foe.Brain.Doing == "going for a weapon"; return !foe.Classes.IsUnarmed; }, 300);
            Check($"{name}: goes and gets it", lost && went && !foe.Classes.IsUnarmed && Loose.Length == 0, $"{foe.Brain.Doing}, {Loose.Length} lying");
            await Frames(20);
            Check($"{name}: has it in the hand", ClassController.HasWeapon(foe.Combatant), foe.Brain.Doing);
            Leave(foe);
        }

        // With nothing to fetch it fights on with its fists
        await Ready("None");
        var bare = await Enemy("Ranger", Open + Vector3.Forward * 2f);
        _player.FoeTuning.Attack = true;
        ClassController.KnockLoose(bare.Combatant);
        foreach (var w in Loose) w.QueueFree();
        bool punched = false;
        bare.Striker.Started += s => punched |= s.Weapon == WeaponFamiliarity.Unarmed;
        await Until(() => punched, 480);
        Check("Nothing to fetch: it uses its fists", punched, bare.Brain.Doing);
        _player.FoeTuning.Attack = false;
        Leave(bare);
    }

    // Yours, in someone else's hands, until you knock it out of them
    private async Task Stolen()
    {
        await Ready("Duelist");
        var foe = await Enemy("Duelist", Open + Vector3.Forward * 3f);
        ClassController.KnockLoose(Self);
        await Frames(90);
        var mine = Loose[0].Item;
        ClassController.KnockLoose(foe.Combatant);
        foreach (var w in Loose) if (w.Item != mine) w.QueueFree();
        await Until(() => foe.Combatant.Holding == mine, 400);
        Check("An enemy takes yours", foe.Combatant.Holding == mine && foe.Classes.Sword.Item == mine, foe.Brain.Doing);
        Check("and yours is no longer there to fetch", !Self.MissesWeapon, $"{Classes.SwordGone:0.0} s");
        ClassController.KnockLoose(foe.Combatant);
        await Frames(2);
        bool back = Loose.First(w => w.Item == mine).ArmWith(Self);
        await Frames(3);
        Check("Knocked out of its hand, it is yours again", back && Classes.Sword.Item == mine && Classes.Sword.Drawn, Classes.Sword.Item.Id);
        Leave(foe);
    }

    private async Task Gripping()
    {
        await Ready("Ranger");
        HitInfo Blow(float poise, BodyZone on = BodyZone.RightArm, bool boxing = false) => new() { Damage = 1f, Poise = poise, On = [on], Direction = Vector3.Back, Boxing = boxing };
        float Odds(float poise, HitResult how = HitResult.Hit, BodyZone on = BodyZone.RightArm, bool boxing = false) => Grips.Odds(Grips.Of(Self), Blow(poise, on, boxing), how, on);
        float light = Odds(10f), heavy = Odds(40f), full = Self.Stamina;
        Check("A light blow never does, a heavy one may", light == 0f && heavy is > 0.1f and < 0.75f, $"{light:0.00}, {heavy:0.00}");
        Check("Only on the arms or a guard", Odds(40f, on: BodyZone.Torso) == 0f && Odds(40f, HitResult.Blocked) < heavy && Odds(80f, HitResult.Blocked) > 0f && Odds(40f, HitResult.Evaded) == 0f && Odds(40f, boxing: true) == 0f, $"blocked {Odds(80f, HitResult.Blocked):0.00}");
        Self.Stamina = 0f;
        float tired = Odds(40f);
        Self.Stamina = full;
        Self.Wounds.Take(18f, [BodyZone.RightArm], false, false);
        float hurt = Odds(40f);
        Self.Restore();
        Check("Likelier when tired, and with a hurt hand", tired > heavy && hurt > heavy, $"{heavy:0.00}, tired {tired:0.00}, hurt {hurt:0.00}");

        Self.Take(Blow(40f));
        Check("Bad luck is needed too", !Classes.IsUnarmed, "rolled 0.95");
        Wounds.Roll = () => 0f;
        await Ready("Ranger");
        Self.Take(Blow(10f));
        Check("and a hard enough blow", !Classes.IsUnarmed, "10 poise");
        Self.Take(Blow(40f));
        Check("Then it is out of the hand", Classes.IsUnarmed && Loose.Length == 1, Classes.Notice);

        await Ready("None");
        var dummy = new CombatDummy { Mode = DummyMode.Knife, Fights = false, Position = Open + Vector3.Forward * 2f };
        _scene.AddChild(dummy);
        await Frames(5);
        dummy.Combatant.Take(Blow(45f));
        Check("The same for them", !dummy.Combatant.Armed && Loose.Length == 1, $"{Loose.Length}");
        dummy.QueueFree();
        LooseWeapon.Drops.Grip = 0f;
        await Ready("Ranger");
        Self.Take(Blow(60f));
        Check("Never, with the chance at 0", !Classes.IsUnarmed, "60 poise");
        LooseWeapon.Drops = new();
        Wounds.Roll = () => 0.95f;
    }

    private async Task Rules()
    {
        LooseWeapon.Drops.Real = false;
        await Ready("Ranger");
        ClassController.KnockLoose(Self);
        await Frames(5);
        Check("Switched off, nothing to pick up", Loose.Length == 0 && Classes.Disarmed is > 2f and <= 3f, $"{Classes.Disarmed:0.0} s");
        await Frames(190);
        Check("and it comes back by itself", !Classes.IsUnarmed, $"{Classes.Disarmed:0.0} s");
        LooseWeapon.Drops = new();

        await Ready("None");
        for (int i = 0; i < LooseWeapon.Most + 6; i++) LooseWeapon.Lay(Self, WeaponItem.New(Weapon.Knife));
        await Frames(2);
        Check("The floor never fills up", Loose.Length == LooseWeapon.Most, $"{Loose.Length}");

        await Ready("Ranger");
        ClassController.KnockLoose(Self);
        await Frames(5);
        Self.Health = 1f;
        Self.Take(new HitInfo { Damage = 50f, Direction = Vector3.Back });
        await Frames(5);
        Self.Restore();
        await Frames(3);
        Check("Up again after a defeat, armed", !Classes.IsUnarmed, $"{Classes.Disarmed:0.0} s");
    }

    // --- helpers

    // In this class with its weapon out, on open floor with nothing lying about
    private async Task Ready(string name)
    {
        foreach (var w in Loose) w.QueueFree();
        if (_player.PropHands.Held != null) _player.PropHands.PutDown();
        Classes.StandDown();
        Mixed.Use(_player, "None");
        if (name != "None") Mixed.Use(_player, name);
        _player.Motor.CancelAll();
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        await Frames(10);
        Self.Restore();
        if (name == "None") return;
        Classes.Engage(null);
        await Until(() => Classes.CanAct, 60);
        await Frames(10);
    }

    private async Task<ClassEnemy> Enemy(string name, Vector3 at)
    {
        var tuning = _player.FoeTuning;
        (tuning.Attack, tuning.Block, tuning.Dodge, tuning.HealChance) = (false, false, false, 0f);
        var foe = _player.AddFoe(name, at, new EnemySquad(tuning), Mathf.Pi);
        await Until(() => foe.Classes.InCombat, 90);
        await Frames(20);
        foe.Combatant.Restore();
        return foe;
    }

    private void Leave(ClassEnemy foe) { _player.FoesOn = true; _player.FoesOn = false; if (IsInstanceValid(foe) && !foe.IsQueuedForDeletion()) foe.QueueFree(); }

    // Facing it, a step away
    private void Stand(Node3D by)
    {
        (_player.GlobalPosition, _player.Rotation, _player.Velocity) = ((by.GlobalPosition with { Y = Open.Y }) + Vector3.Back * 0.7f, Vector3.Zero, Vector3.Zero);
    }

    private async Task Tap(string action, int after)
    {
        Mixed.Press(action);
        await Frames(2);
        Mixed.Release(action);
        await Frames(after);
    }

    private async Task Until(Func<bool> done, int most) { for (int i = 0; i < most && !done(); i++) await Frames(1); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool ok, string seen)
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what} ({seen})");
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourWeapons;
using SpellOrbs;

// Headless test: the toys of the yard, by their own buttons, on people who stand in front of a wall.
// Run: godot --headless --fixed-fps 60 --path . res://tests/toys_test.tscn     -- only=Lasso runs one
public partial class ToysTest : Node
{
    private static readonly Vector3 Open = new(20f, 60.05f, 20f);
    private DemoPlayer _p;
    private Node _map;
    private int _failures;

    private void Check(string what, bool ok, string detail = "")
    {
        if (!ok) _failures++;
        GD.Print((ok ? "ok    " : "FAIL  ") + what + (detail == "" ? "" : ": " + detail));
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int most) { for (int i = 0; i < most; i++) { if (done()) return true; await Frames(1); } return done(); }
    private async Task Tap(string action, int held = 2) { Input.ActionPress(action); await Frames(held); Input.ActionRelease(action); await Frames(3); }
    private const string Use = DemoPlayer.UseOrbAction, Alt = DemoPlayer.ToyAltAction;

    private async Task<CombatDummy> Dummy(Vector3 off, DummyMode mode = DummyMode.Idle)
    {
        var dummy = new CombatDummy { Mode = mode, Fights = false, Position = Open + off, Rotation = new(0f, Mathf.Pi, 0f) };
        _map.AddChild(dummy);
        await Frames(5);
        return dummy;
    }

    private async Task Aim(Vector3 at)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector3 to = at - _p.Camera.Camera.GlobalPosition, now = -_p.Camera.Camera.GlobalBasis.Z;
            _p.RotateY(Mathf.AngleDifference(Mathf.Atan2(-now.X, -now.Z), Mathf.Atan2(-to.X, -to.Z)));
            _p.Camera.AddPitch(Mathf.Asin(to.Normalized().Y) - Mathf.Asin(now.Y));
            await Frames(2);
        }
    }

    private static Vector3 Head(CombatDummy d) => d.GlobalPosition + Vector3.Up * d.Combatant.Height * 0.9f;
    private static Vector3 Chest(CombatDummy d) => d.GlobalPosition + Vector3.Up * d.Combatant.Height * 0.68f;

    private async Task Fresh(ToyKind toy)
    {
        Nail.PullAll();
        foreach (var rope in ToyRope.All.ToArray()) rope.QueueFree();
        foreach (var puddle in GreasePuddle.All.ToArray()) puddle.QueueFree();
        foreach (var c in Combatant.All.ToArray()) if (c.Body is CombatDummy d) d.QueueFree();
        _p.Motor.CancelAll();
        (_p.GlobalPosition, _p.Velocity) = (Open, Vector3.Zero);
        _p.Classes.Self.Restore();
        _p.EquipToy(ToyKind.None);
        await Frames(3);
        if (toy != ToyKind.None) _p.TakeToy(toy);
        await Frames(10);
    }

    private StaticBody3D Solid(Vector3 off, Vector3 size)
    {
        var body = new StaticBody3D { Position = Open + off };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
        return body;
    }

    public override async void _Ready()
    {
        GD.Seed(5);
        _map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(_map);
        _p = _map.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _p.Enemies = false;
        Solid(Vector3.Down * 0.55f, new(60f, 1f, 60f));
        Solid(new(0f, 3f, -9.5f), new(16f, 6f, 1f));        // its face 9 m ahead
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("only="))?[5..];
        foreach (var (name, run) in new (string, Func<Task>)[] { ("Nailgun", Nails), ("Lasso", Ropes), ("Flamethrower", Flames), ("Grease", Slips), ("Wand", Lifts), ("Hands", Hands), ("Yard", Yard) })
        {
            if (only != null && only != name) continue;
            GD.Print($"== {name}");
            try { await run(); } catch (Exception e) { Check("No exception", false, e.ToString()); }
            foreach (var action in new[] { Use, Alt }) Input.ActionRelease(action);
        }
        GD.Print(_failures == 0 ? "ALL PASSED" : _failures + " FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Nails()
    {
        await Fresh(ToyKind.Nailgun);
        var foe = await Dummy(new(0f, 0f, -6f));
        await Aim(Chest(foe));
        await Tap(Use);
        bool pinned = await Until(() => Nail.All.Any(n => n.Holding), 90);
        Check("A nail carries them to the wall and pins them", pinned && foe.IsLimp && foe.Combatant.IsAlive, $"z {foe.Doll?.Center.Z - Open.Z:0.0}, health {foe.Combatant.Health:0}");
        await Frames(240);
        float high = foe.Doll?.Center.Y - Open.Y ?? 0f;
        Check("They hang there", foe.IsLimp && high > 0.6f, $"{high:0.00} m up after four seconds");
        await Tap(Alt);
        bool fell = await Until(() => foe.IsLimp && foe.Doll.Center.Y - Open.Y < 0.5f, 90);
        bool up = await Until(() => !foe.IsLimp && foe.Combatant.Floored <= 0f, 400);
        await Frames(90);
        Check("The nails out, they fall and get up again", fell && up && foe.Combatant.IsAlive && foe.IsOnFloor(), $"fell {fell}, up {up}, {foe.GlobalPosition - Open}");
        var soldier = _p.MakeFoe("Fighter", Open + new Vector3(2f, 0f, -6f), new EnemySquad(new EnemyTuning { Chase = false, Attack = false, Block = false, Dodge = false }), Mathf.Pi);
        await Frames(10);
        await Aim(Chest(soldier));
        await Tap(Use, 60);
        await Until(() => Nail.All.Any(n => n.Holding && n.Foe == soldier), 90);
        soldier.Combatant.Suffer(500f);
        await Frames(120);
        Check("Dead, they still hang", !soldier.Combatant.IsAlive && soldier.IsLimp && soldier.Doll.Center.Y - Open.Y > 0.5f, $"{soldier.Doll?.Center.Y - Open.Y:0.00} m up");
        int holds = _p.Motor.Handholds.Count;
        await Aim(Open + new Vector3(-4f, 2.2f, -9f));
        await Tap(Use);
        await Frames(40);
        Check("A nail in the bare wall is a handhold", _p.Motor.Handholds.Count == holds + 1, $"{holds} -> {_p.Motor.Handholds.Count}");
        Nail.PullAll();
        await Frames(3);
        Check("Pulled, it is none", _p.Motor.Handholds.Count == holds);
    }

    private async Task Ropes()
    {
        await Fresh(ToyKind.Lasso);
        var beam = Solid(new(0f, 4f, -5f), new(4f, 0.3f, 0.3f));
        var foe = await Dummy(new(0f, 0f, -5f));
        await Aim(Head(foe));
        await Tap(Use);
        bool caught = await Until(() => ToyRope.All.Any(r => r.Caught), 90);
        var rope = ToyRope.All.FirstOrDefault();
        Check("Thrown at the head it has them by the neck", caught && rope.ByNeck && foe.IsLimp);
        float before = (foe.Doll?.Center ?? foe.GlobalPosition).DistanceTo(_p.GlobalPosition);
        Input.ActionPress(Use);
        await Frames(45);
        Input.ActionRelease(Use);
        float after = (foe.Doll?.Center ?? foe.GlobalPosition).DistanceTo(_p.GlobalPosition);
        Check("Reeled in, they come closer", after < before - 1f, $"{before:0.0} -> {after:0.0} m");
        await Aim(beam.GlobalPosition);
        await Tap(Alt);
        Check("The end is tied to the beam", rope.Tied);
        float health = foe.Combatant.Health;
        Input.ActionPress(Use);
        bool hangs = await Until(() => rope.Hangs, 240);
        await Frames(120);
        Input.ActionRelease(Use);
        float feet = Mathf.Min(foe.Doll.Limb("LeftFoot").GlobalPosition.Y, foe.Doll.Limb("RightFoot").GlobalPosition.Y) - Open.Y;
        Check("Reeled up, their feet leave the ground", hangs && feet > 0.15f, $"feet {feet:0.00} m up, rope {rope.Length:0.00} long, {rope.Hangs}, head {foe.Doll.Limb("Head").GlobalPosition - Open}");
        bool dead = await Until(() => !foe.Combatant.IsAlive, 1200);
        Check("Hung by the neck they choke", dead, $"{health:0} -> {foe.Combatant.Health:0}, hangs {rope.Hangs}, rope {rope.Length:0.00}, head {foe.Doll?.Limb("Head").GlobalPosition - Open}");
        await Frames(60);
        Check("and go on hanging", foe.IsLimp && foe.Doll.Center.Y - Open.Y > 1f);
        await Tap(Alt);
        // By the chest, and tied to somebody else
        beam.QueueFree();
        await Fresh(ToyKind.Lasso);
        var (one, two) = (await Dummy(new(-1.5f, 0f, -5f)), await Dummy(new(1.5f, 0f, -5f)));
        await Aim(Chest(one) + Vector3.Down * 0.15f);
        await Tap(Use);
        await Until(() => ToyRope.All.Any(r => r.Caught), 90);
        await Aim(Chest(two));
        await Tap(Alt);
        rope = ToyRope.All.FirstOrDefault();
        Check("Two people on one rope", rope is { ByNeck: false, Tied: true } && rope.Other == two && one.IsLimp && two.IsLimp, $"neck {rope?.ByNeck}, tied {rope?.Tied}, other {rope?.Other == two}");
        Input.ActionPress(Use);
        await Frames(90);
        Input.ActionRelease(Use);
        float gap = one.Doll.Center.DistanceTo(two.Doll.Center);
        Check("are pulled together", gap < 2f, $"{gap:0.0} m apart");
        rope.QueueFree();
        bool up = await Until(() => !one.IsLimp && !two.IsLimp, 400);
        Check("and get up without it", up && one.Combatant.IsAlive && two.Combatant.IsAlive);
    }

    private async Task Flames()
    {
        await Fresh(ToyKind.Flamethrower);
        var (near, beside, far) = (await Dummy(new(0f, 0f, -4f)), await Dummy(new(0.6f, 0f, -4.7f)), await Dummy(new(5f, 0f, -4f)));
        await Aim(Chest(near));
        Input.ActionPress(Use);
        await Frames(12);
        Input.ActionRelease(Use);
        Check("Whoever is in the way burns, nobody else", near.Combatant.Burning > 0f && far.Combatant.Burning <= 0f, $"{near.Combatant.Burning:0.0}, {far.Combatant.Burning:0.0}");
        beside.Combatant.Restore();
        bool passed = await Until(() => beside.Combatant.Burning > 0f, 90);
        Check("They pass it on to whoever is next to them", passed);
        float health = near.Combatant.Health;
        await Frames(120);
        Check("It hurts", near.Combatant.Health < health, $"{health:0} -> {near.Combatant.Health:0}");
        await Aim(Chest(far));
        await Tap(Alt);
        Check("A fireball throws them off their feet", await Until(() => far.IsLimp, 60) && far.Combatant.Burning > 0f);
    }

    private async Task Slips()
    {
        await Fresh(ToyKind.Grease);
        await Aim(Open + new Vector3(0f, 0f, -6f));
        await Tap(Use);
        bool broke = await Until(() => GreasePuddle.All.Count > 0, 120);
        Check("The flask breaks into a puddle", broke);
        if (!broke) return;
        var puddle = GreasePuddle.All[0];
        var foe = await Dummy(puddle.GlobalPosition - Open + Vector3.Up * 0.05f);
        Check("Whoever stands in it goes down", await Until(() => foe.IsLimp, 60));
        // The one who threw it may walk but not run
        _p.GlobalPosition = puddle.GlobalPosition + new Vector3(0f, 0.05f, 4f);
        await Frames(5);
        _p.Velocity = Vector3.Forward * 1.5f;
        Input.ActionPress("forward");
        bool tripped = await Until(() => _p.Motor.IsRagdolling, 120);
        Input.ActionRelease("forward");
        Check("So does the player who runs through", tripped);
        _p.Motor.CancelAll();
        _p.GlobalPosition = puddle.GlobalPosition + new Vector3(0f, 0.05f, 6f);
        await Until(() => !_p.Motor.IsRagdolling && _p.IsOnFloor(), 60);
        await Frames(30);
        await Aim(puddle.GlobalPosition);
        await Tap(Alt);
        Check("A match sets it alight", await Until(() => puddle.Burning, 120));
        foe.QueueFree();
        foe = await Dummy(puddle.GlobalPosition - Open + Vector3.Up * 0.05f);      // the first may have slid out
        Check("and whoever is in it", await Until(() => foe.Combatant.Burning > 0f || !foe.Combatant.IsAlive, 60));
        Check("It burns out", await Until(() => !IsInstanceValid(puddle), 600));
        if (IsInstanceValid(foe)) Check("Out of it they get up, or are dead", await Until(() => !foe.Combatant.IsAlive || !foe.IsLimp, 400));
    }

    private async Task Lifts()
    {
        await Fresh(ToyKind.Wand);
        var (foe, bystander) = (await Dummy(new(0f, 0f, -5f)), await Dummy(new(-3f, 0f, -7.5f)));
        await Aim(Chest(foe));
        Input.ActionPress(Use);
        await Frames(10);
        await Aim(Open + new Vector3(0f, 4f, -5f));
        await Frames(60);
        float high = (foe.Doll?.Center.Y ?? 0f) - Open.Y;
        Check("They are lifted where the camera looks", foe.IsLimp && high > 2f, $"{high:0.0} m up");
        await Aim(Chest(bystander));
        await Frames(5);
        float health = foe.Combatant.Health;
        await Tap(Alt);
        bool bowled = await Until(() => bystander.IsLimp, 60);
        await Frames(60);
        Input.ActionRelease(Use);
        Check("Hurled at somebody, both go down", bowled, $"{bystander.Combatant.Health:0}");
        Check("Hitting things that fast hurts", foe.Combatant.Health < health, $"{health:0} -> {foe.Combatant.Health:0}");
        Check("Let go of, they get up", await Until(() => !foe.IsLimp || !foe.Combatant.IsAlive, 500));
        var barrel = Prop.Spawn(_map, PropKind.Barrel, Open + new Vector3(3f, 0f, -4f));
        await Frames(20);
        await Aim(barrel.GlobalPosition);
        Input.ActionPress(Use);
        await Frames(10);
        await Aim(Open + new Vector3(3f, 3.5f, -4f));
        await Frames(50);
        high = barrel.GlobalPosition.Y - Open.Y;
        Input.ActionRelease(Use);
        Check("A barrel too", high > 1.5f, $"{high:0.0} m up");
        bystander.QueueFree();
        await Frames(60);
        foe.Combatant.Restore();
        await Until(() => !foe.IsLimp, 200);
        foe.GlobalPosition = Open + new Vector3(0f, 0f, -2.5f);
        await Aim(Chest(foe));
        await Tap(Alt);
        Check("Empty-handed it shoves", await Until(() => foe.IsLimp, 20));
    }

    private async Task Hands()
    {
        foreach (ToyKind kind in Enum.GetValues<ToyKind>()) _p.ReturnToy(kind);
        await Fresh(ToyKind.Nailgun);
        _p.TakeToy(ToyKind.Wand);
        await Frames(3);
        Check("The last one taken is in the hand", _p.Toys.Kind == ToyKind.Wand && _p.HasToy(ToyKind.Nailgun) && _p.Classes.HandTaken);
        _p.EquipOrb(OrbKind.Sonar);
        await Frames(3);
        Check("An orb in hand puts the toy away", _p.Toys.Kind == ToyKind.None && _p.Orbs.Held == OrbKind.Sonar);
        _p.EquipToy(ToyKind.Nailgun);
        await Frames(3);
        Check("and a toy the orb", _p.Toys.Kind == ToyKind.Nailgun && _p.Orbs.Held == OrbKind.None && _p.Classes.HandTaken);
        Input.ActionPress("grapple_throw");
        await Frames(25);
        if (!(_p.Wheel.Items.Any(i => i?.Id == "toy_wand"))) await Tap(DemoPlayer.WheelPageAction);
        int carried = _p.Wheel.Items.Count(i => i?.Id.StartsWith("toy_") == true);
        Input.ActionRelease("grapple_throw");
        await Frames(5);
        Check("The wheel has those carried", carried == 2, $"{carried}");
        _p.ReturnToy(ToyKind.Nailgun);
        await Frames(3);
        Check("Given back, the hand is empty", _p.Toys.Kind == ToyKind.None && !_p.HasToy(ToyKind.Nailgun) && !_p.Classes.HandTaken);
    }

    private async Task Yard()
    {
        await Fresh(ToyKind.None);
        foreach (ToyKind kind in Enum.GetValues<ToyKind>()) _p.ReturnToy(kind);
        var yard = new ToyYard { Player = _p };
        _map.AddChild(yard);
        await Frames(5);
        foreach (ToyKind kind in Enum.GetValues<ToyKind>().Where(k => k != ToyKind.None))
        {
            var spot = Interactable.All.First(i => i.Name == kind.ToString() && yard.IsAncestorOf(i));
            spot.Act();
            await Frames(2);
            Check($"The rack gives the {kind}", _p.Toys.Kind == kind);
        }
        yard.Summon(true);
        await Frames(30);
        Check("People come when called", Enumerable.Range(0, 4).All(i => yard.Person(i)?.Combatant.IsAlive == true && yard.Person(i).IsOnFloor()), string.Join(", ", Enumerable.Range(0, 4).Select(i => yard.Person(i)?.GlobalPosition)));
        var space = _p.GetWorld3D().DirectSpaceState;
        for (int i = 0; i < 4; i++)
        {
            Vector3 from = yard.Person(i).GlobalPosition + Vector3.Up * 1.3f;
            var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, from + Vector3.Right * Nail.Takes, 1));
            if (hit.Count == 0 || i == 0) Check("There is a wall behind them to nail them to", hit.Count > 0, hit.Count > 0 ? $"{from.DistanceTo((Vector3)hit["position"]):0.0} m" : $"person {i}");
        }
        yard.Summon(false);
        yard.QueueFree();
        await Frames(5);
    }
}

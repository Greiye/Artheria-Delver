using System;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Blows that land on people with no part in any fight and on the temple guardian: each leaves a mark, and none does harm.
// Run: godot --headless --fixed-fps 60 --path . res://tests/bystander_test.tscn
public partial class BystanderTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private Node3D _map;
    private DemoPlayer _p;
    private int _failures;
    private static Strike Punch => new(1.6f, 1.5f, 12f, 0.1f, 0.1f);
    private Combatant Self => _p.Classes.Self;

    public override async void _Ready()
    {
        Wounds.Roll = () => 0.99f;
        AddChild(_map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _p = _map.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _p.Enemies = false;
        _p.UseClass("Fighter");
        try { await People(); await Stone(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task<Townsfolk> Someone()
    {
        var who = new Townsfolk { Called = "Barkeeper", Position = Open + Vector3.Forward * 0.8f, Rotation = new(0f, Mathf.Pi, 0f) };
        _map.AddChild(who);
        _p.Motor.CancelAll();
        (_p.GlobalPosition, _p.Rotation, _p.Velocity) = (Open, Vector3.Zero, Vector3.Zero);
        await Frames(10);
        return who;
    }

    private static (float Blows, float Cuts) Marks(Townsfolk who)
    {
        float blows = 0f, cuts = 0f;
        if (who.Marks != null) foreach (var zone in Wounds.All) { var on = who.Marks.On(zone); (blows, cuts) = (Mathf.Max(blows, on.Blows), Mathf.Max(cuts, on.Cuts)); }
        return (blows, cuts);
    }

    private async Task People()
    {
        foreach (var (name, cuts, act) in new (string, bool, Func<Townsfolk, Task>)[]
        {
            ("A punch", false, async _ => { _p.Classes.Striker.Begin(Punch); await Frames(20); }),
            ("A cut with the sword", true, async _ => { _p.Classes.ToggleSword(); await Frames(50); await Press(ClassController.SwingAction, 40); _p.Classes.ToggleSword(); await Frames(20); }),
            ("An arrow", true, async _ => { Shoot(); await Frames(20); }),
            ("A bullet", true, async who => { var at = Ray(); if (at.What is IDamageable thing) thing.TakePierce(20f, at.At, Vector3.Forward, 1f); await Frames(5); }),
            ("A blast", false, async who => { Area.Hit(Self, Open, 3f, new HitInfo { Damage = 20f }); await Frames(5); }),
        })
        {
            var who = await Someone();
            bool clean = who.Marks == null;
            int fighters = Combatant.All.Count;
            await act(who);
            var (blows, cut) = Marks(who);
            Check($"{name} leaves its mark on a townsperson", clean && (cuts ? cut : blows) > 0.05f, $"blows {blows:0.00}, cuts {cut:0.00}");
            Check("And does them no harm", who.Hurt is { IsAlive: true } h && h.Health == h.MaxHealth && Combatant.All.Count == fighters, $"{fighters} fighters, then {Combatant.All.Count}; health {who.Hurt?.Health}");
            who.QueueFree();
            await Frames(2);
        }

        var one = await Someone();
        for (int i = 0; i < 40; i++) one.Mark(new HitInfo { Damage = 60f, Cuts = i % 2 == 0, At = one.GlobalPosition + Vector3.Up * (0.4f + i % 5 * 0.3f), Direction = Vector3.Forward });
        await Frames(60);
        Check("Forty heavy blows later they still stand there", one.Hurt.IsAlive && one.IsInsideTree() && Bystanders.All.Count == 1, $"{one.Hurt.Health}");
        one.QueueFree();
        await Frames(2);

        one = await Someone();
        one.Mark(new HitInfo { Damage = 12f, At = one.GlobalPosition + Vector3.Up * 1.2f, Direction = Vector3.Forward });
        float fresh = Marks(one).Blows;
        await Frames(60 * 6);
        Check("The marks fade", fresh > 0.05f && Marks(one).Blows < 0.01f, $"{fresh:0.00}, then {Marks(one).Blows:0.00}");
        one.QueueFree();
        await Frames(2);

        one = await Someone();
        var town = new TownArea { Position = Open, Size = new(20f, 10f, 20f) };
        _map.AddChild(town);
        Shoot();
        Area.Hit(Self, Open, 3f, new HitInfo { Damage = 20f });
        if (Ray().What is IDamageable body) body.TakePierce(20f, Ray().At, Vector3.Forward, 1f);
        await Frames(20);
        Check("Nothing lands where there is no fighting", one.Marks == null);
        town.QueueFree();
        var foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + Vector3.Right * 8f };
        _map.AddChild(foe);
        await Frames(3);
        Area.Hit(foe.Combatant, Open, 3f, new HitInfo { Damage = 20f });
        Check("An enemy's blow passes them by", one.Marks == null);
        foe.QueueFree();
        one.QueueFree();
        await Frames(3);
        Check("Nobody is left on the list", Bystanders.All.Count == 0, $"{Bystanders.All.Count}");
    }

    private async Task Stone()
    {
        var giant = new Giant { Player = _p, Position = Open + Vector3.Forward * 3f };
        _map.AddChild(giant);
        await Frames(5);
        Vector3 leg = giant.PartAt("RightLeg") with { Y = Open.Y };
        _p.Motor.CancelAll();
        (_p.GlobalPosition, _p.Rotation, _p.Velocity) = (leg + Vector3.Back * 0.9f, Vector3.Zero, Vector3.Zero);
        await Frames(10);
        float drained = giant.Drained;
        int was = giant.Marked;
        async Task Leaves(string name, Func<Task> act) { int before = giant.Marked; await act(); Check($"{name} leaves its mark on the giant", giant.Marked > before, $"{giant.Marked - before}"); }
        await Leaves("A punch", async () => { _p.Classes.Striker.Begin(Punch); await Frames(20); });
        await Leaves("A cut with the sword", async () => { _p.Classes.ToggleSword(); await Frames(50); await Press(ClassController.SwingAction, 40); _p.Classes.ToggleSword(); await Frames(20); });
        await Leaves("An arrow", async () => { Shoot(); await Frames(20); });
        await Leaves("A bullet", async () => { if (Ray().What is IDamageable thing) thing.TakePierce(20f, Ray().At, Vector3.Forward, 1f); await Frames(2); });
        Check("And it feels none of it", giant.Now == Giant.Doing.Asleep && giant.Broken == 0 && giant.Drained == drained && was == 0, $"{giant.Now}");
        for (int i = 0; i < Giant.MostMarks * 2; i++) giant.Mark(new HitInfo { Damage = 10f, At = leg + new Vector3(0f, 0.5f + i * 0.03f, 0.3f) });
        Check("The oldest marks make way", giant.Marked > Giant.MostMarks);
        giant.QueueFree();
        await Frames(3);
        Check("Its layer goes with it", (_p.Weapons.TargetLayers & Giant.Layer) == 0 && Bystanders.All.Count == 0);
    }

    private void Shoot() => Projectile.Fire(new Projectile { Source = Self, Velocity = Vector3.Forward * 30f, Hit = new HitInfo { Damage = 15f, Cuts = true } }, _p.GlobalPosition + Vector3.Up * 1.3f + Vector3.Forward * 0.1f, null);

    // What a shot from the player's chest straight ahead finds, on the layers the weapons look at
    private (GodotObject What, Vector3 At) Ray()
    {
        Vector3 from = _p.GlobalPosition + Vector3.Up * 1.3f;
        using var ask = PhysicsRayQueryParameters3D.Create(from, from + Vector3.Forward * 5f, _p.Motor.WorldMask | _p.Weapons.TargetLayers, [_p.GetRid()]);
        using var hit = _p.GetWorld3D().DirectSpaceState.IntersectRay(ask);
        return hit.Count == 0 ? default : (hit["collider"].AsGodotObject(), hit["position"].AsVector3());
    }

    private async Task Press(string button, int after) { Input.ActionPress(button); await Frames(4); Input.ActionRelease(button); await Frames(after); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private void Check(string what, bool ok, string detail = "") { if (!ok) _failures++; GD.Print($"{(ok ? "ok  " : "FAIL")} {what}{(detail == "" ? "" : $" ({detail})")}"); }
}

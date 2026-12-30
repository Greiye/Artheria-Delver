using System;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Headless test: fire, water, cold, lightning and fear, how they work on one another, and enemies that have had enough.
// Run: godot --headless --fixed-fps 60 --path . res://tests/status_test.tscn
public partial class StatusTest : Node
{
    private static readonly Vector3 Open = new(20f, 60.05f, 20f);
    private DemoPlayer _p;
    private int _failures;
    private Combatant Self => _p.Classes.Self;

    private void Check(string what, bool ok, string detail = "")
    {
        if (!ok) _failures++;
        GD.Print((ok ? "ok    " : "FAIL  ") + what + (detail == "" ? "" : ": " + detail));
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int most) { for (int i = 0; i < most; i++) { if (done()) return true; await Frames(1); } return done(); }
    private static bool Near(float a, float b, float off = 0.02f) => Mathf.Abs(a - b) <= off;

    private CombatDummy Dummy(Vector3 off, DummyMode mode = DummyMode.Idle)
    {
        var dummy = new CombatDummy { Mode = mode, Fights = false, Position = Open + off };
        AddChild(dummy);
        return dummy;
    }

    private async Task Fresh(params CombatDummy[] all) { Self.Restore(); foreach (var d in all) d.Combatant.Restore(); await Frames(2); }

    public override async void _Ready()
    {
        GD.Seed(5);
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _p = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _p.Enemies = false;
        var floor = new StaticBody3D { Position = Open + Vector3.Down * 0.55f };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(60f, 1f, 60f) } });
        AddChild(floor);
        (_p.GlobalPosition, _p.Velocity) = (Open, Vector3.Zero);
        await Frames(10);
        try
        {
            await Elements();
            await Conduct();
            await FearOf();
            await Routing();
            await PanicAndPlayer();
            await Yard();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : _failures + " FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Elements()
    {
        var foe = Dummy(new(0f, 0f, -6f));
        await Frames(5);
        var c = foe.Combatant;
        var look = c.GetNode<StatusLook>("StatusLook");

        c.Ignite(3f);
        float health = c.Health;
        await Frames(40);
        Check("Flames show", look.Alight);
        await Frames(160);
        Check("3 s of fire is 12 health, as before", Near(health - c.Health, 12f, 2.1f) && c.Burning <= 0f, $"{health - c.Health}");

        c.Ignite(3f);
        c.Soak();
        Check("Water puts fire out", c.Burning == 0f && c.Wet == 1f);
        c.Ignite(2f);
        Check("The wet don't catch fire, they dry", c.Burning == 0f && Near(c.Wet, 0.2f), $"wet {c.Wet:0.00}");
        c.Ignite(3f);
        Check("Then they do", c.Burning > 2f, $"{c.Burning:0.0}");
        c.Smother();
        Check("A roll takes 1.5 s off", c.Burning is > 0.5f and < 1.6f, $"{c.Burning:0.0}");

        await Fresh(foe);
        c.Chill(0.4f);
        Check("Cold slows", Near(c.Pace, 0.8f) && Near(c.Quicken, 0.9f), $"pace {c.Pace:0.00}, blows {c.Quicken:0.00}");
        await Frames(2);
        Check("and frosts them over", look.Coated);
        await Fresh(foe);
        c.Soak();
        c.Chill(0.4f);
        Check("Twice as cold when wet", Near(c.Chilled, 0.8f), $"{c.Chilled:0.00}");
        c.Chill(0.4f);
        await Frames(2);
        Check("Frozen: no moving", c.Frozen > 2f && c.Pace == 0f && c.Stunned > 0f, $"{c.Frozen:0.0} s");
        bool out_ = await Until(() => c.Frozen <= 0f, 240);
        Check("Out of the ice in 3 s, still cold", out_ && Near(c.Chilled, 0.4f, 0.05f) && c.Stunned <= 0.1f, $"chilled {c.Chilled:0.00}, stunned {c.Stunned:0.00}");
        c.Chill(1f);
        Check("Not frozen again at once", c.Frozen <= 0f && c.Chilled > 0.9f);

        await Fresh(foe);
        c.Chill(2f);
        health = c.Health;
        c.Take(new HitInfo { Source = Self, Damage = 10f, Poise = 15f, Direction = Vector3.Forward });
        Check("A blow breaks the ice and hurts half as much again", c.Frozen <= 0f && Near(health - c.Health, 15f, 0.1f), $"{health - c.Health}");
        await Fresh(foe);
        c.Chill(2f);
        c.Ignite(2f);
        Check("Fire thaws", c.Frozen <= 0f && c.Chilled < 0.1f, $"{c.Chilled:0.00}");

        await Fresh(foe);
        c.Take(new HitInfo { Source = Self, Damage = 1f, Wind = 0.35f, Direction = Vector3.Forward });
        float dry = c.Chilled;
        c.Take(new HitInfo { Source = Self, Damage = 1f, Wet = 1f, Direction = Vector3.Forward });
        c.Take(new HitInfo { Source = Self, Damage = 1f, Wind = 0.35f, Direction = Vector3.Forward });
        Check("Wind chills only the wet", dry == 0f && Near(c.Chilled, 0.7f), $"{dry:0.00}, {c.Chilled:0.00}");
        foe.QueueFree();
        await Frames(2);
    }

    private async Task Conduct()
    {
        CombatDummy a = Dummy(new(0f, 0f, -6f), DummyMode.Knife), b = Dummy(new(2f, 0f, -6f)), far = Dummy(new(4f, 0f, -6f)), dry = Dummy(new(-1.5f, 0f, -6f));
        await Frames(5);
        a.Combatant.Shock(0.5f);
        Check("The dry keep a shock to themselves", a.Combatant.Shocked > 0f && b.Combatant.Shocked == 0f);
        await Fresh(a, b, far, dry);
        foreach (var one in new[] { a, b, far }) one.Combatant.Soak();
        a.Combatant.Shock(0.5f);
        Check("From one wet body to the next", b.Combatant.Shocked > 0f && far.Combatant.Shocked > 0f && far.Combatant.Shocked < b.Combatant.Shocked && dry.Combatant.Shocked == 0f,
            $"{a.Combatant.Shocked:0.00}, {b.Combatant.Shocked:0.00}, {far.Combatant.Shocked:0.00}, dry {dry.Combatant.Shocked:0.00}");
        Check("It locks the muscles", a.Combatant.Stunned >= a.Combatant.Shocked && a.Combatant.Shocked <= Combatant.LongestShock);
        await Until(() => a.Combatant.Shocked <= 0f, 100);
        a.Combatant.Shock(0.5f);
        Check("Not over and over", a.Combatant.Shocked <= 0f);
        await Fresh(a, b);
        a.Combatant.Insulated = true;
        a.Combatant.Shock(0.5f);
        Check("Insulated, nothing", a.Combatant.Shocked <= 0f);
        a.Combatant.Insulated = false;
        int dropped = 0;
        for (int i = 0; i < 60; i++)
        {
            a.Combatant.Restore();
            a.Combatant.Armed = true;
            a.Combatant.Shock(0.5f);
            if (!a.Combatant.Armed) dropped++;
        }
        Check("About one in three drops its weapon", dropped is > 8 and < 36, $"{dropped} of 60");
        foreach (var one in new[] { a, b, far, dry }) one.QueueFree();
        foreach (var lost in GetTree().Root.FindChildren("*", "LooseWeapon", true, false)) lost.QueueFree();
        await Frames(2);
    }

    private async Task FearOf()
    {
        await Fresh();
        Self.Frighten(0.2f);
        Check("A little doesn't show", Self.Shaking == 0f && Near(Self.Fear, 0.2f), $"{Self.Fear:0.00}");
        Self.Frighten(5f);
        Check("The player's hands shake by half at most", Near(Self.Shaking, 0.5f), $"{Self.Shaking:0.00}");
        await Frames(2);
        Check("and so does the aim", Near(_p.Camera.Tremble, Self.Shaking), $"{_p.Camera.Tremble:0.00}");
        await Frames(120);
        Check("It never runs away with the player", !Self.Routed && Self.Fear < 1f, $"{Self.Fear:0.00}");
        Self.Restore();
        int will = Self.Stats.Willpower;
        Self.Stats.Willpower = 20;
        Self.Frighten(0.5f);
        Check("Willpower resists", Near(Self.Fear, 0.5f / 1.8f), $"{Self.Fear:0.00}");
        Self.Stats.Willpower = will;
        Self.Restore();
        Self.Fears = FearTrait.Timid;
        Self.Frighten(0.3f);
        Check("The timid take it harder", Near(Self.Fear, 0.5f), $"{Self.Fear:0.00}");

        Self.Restore();
        Self.Fears = FearTrait.Heights;
        await Frames(60);
        float flat = Self.Fear;
        (_p.GlobalPosition, _p.Velocity) = (Open + new Vector3(0f, 0f, -29.6f), Vector3.Zero);
        _p.Rotation = Vector3.Zero;
        await Frames(120);
        Check("Heights frighten only those they frighten", flat == 0f && Self.Fear > 0.05f, $"on the flat {flat:0.00}, at the edge {Self.Fear:0.00}, facing {Self.Facing}");
        Self.Restore();
        Self.Fears = FearTrait.None;
        await Frames(120);
        Check("and nobody else", Self.Fear == 0f, $"{Self.Fear:0.00}");
        (_p.GlobalPosition, _p.Velocity) = (Open, Vector3.Zero);
        FearRules.Players = false;
        Self.Frighten(1f);
        Check("Can be switched off", Self.Fear == 0f);
        FearRules.Reset();
    }

    private async Task Routing()
    {
        await Fresh();
        var wall = new StaticBody3D { Position = Open + new Vector3(0f, 1.5f, -16f) };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(8f, 4f, 0.5f) } });
        AddChild(wall);
        var tuning = new EnemyTuning { GetUp = false, Attack = false };
        var squad = new EnemySquad(tuning);
        ClassEnemy one = _p.MakeFoe("Fighter", Open + new Vector3(-1f, 0f, -6f), squad, Mathf.Pi), two = _p.MakeFoe("Fighter", Open + new Vector3(1.5f, 0f, -6f), squad, Mathf.Pi);
        var boss = _p.MakeFoe("Fighter", Open + new Vector3(5f, 0f, -6f), squad, Mathf.Pi, leader: true);
        await Frames(30);
        foreach (var foe in new[] { one, two, boss }) foe.Brain.Notice(Self);
        two.Combatant.Take(new HitInfo { Source = Self, Damage = 5f, Direction = Vector3.Forward });
        float before = two.Combatant.Fear;
        one.Combatant.Take(new HitInfo { Source = Self, Damage = 5f, Direction = Vector3.Forward });
        one.Combatant.Suffer(9999f, fall: true);
        Check("A friend going down frightens", two.Combatant.Fear > before + 0.15f, $"{before:0.00} -> {two.Combatant.Fear:0.00}");
        boss.Combatant.Frighten(9f);
        two.Combatant.Frighten(9f);
        await Frames(3);
        Check("Enough and it runs, the leader never", two.Combatant.Routed && two.Brain.Foe == null && !boss.Combatant.Routed && boss.Combatant.Fear == 0f, two.Brain.Doing);
        Vector3 from = two.GlobalPosition;
        await Frames(60);
        Check("Away from the player", two.GlobalPosition.DistanceTo(Self.GlobalPosition) > from.DistanceTo(Self.GlobalPosition) + 1.5f, $"{from.DistanceTo(Self.GlobalPosition):0.0} -> {two.GlobalPosition.DistanceTo(Self.GlobalPosition):0.0} m");
        bool gone = await Until(() => two.Combatant.Left, 900);
        Vector3 at = two.GlobalPosition - Open;
        Check("Gone once out of sight, and counts as beaten", gone && !two.Visible && !two.Combatant.IsAlive, $"{at}, {two.Brain.Doing}");
        Check("It went behind the wall", at.Z < -15.5f, $"{at}");
        foreach (var foe in new[] { one, two, boss }) foe.QueueFree();
        await Frames(2);

        // With its back to a corner it gives up
        var pen = new StaticBody3D { Position = Open + new Vector3(0f, 0f, 12f) };
        foreach (var (off, size) in new[] { (new Vector3(-0.95f, 1.5f, 0f), new Vector3(0.3f, 4f, 3.5f)), (new Vector3(0.95f, 1.5f, 0f), new Vector3(0.3f, 4f, 3.5f)), (new Vector3(0f, 1.5f, 1.6f), new Vector3(3.5f, 4f, 0.3f)) })
            pen.AddChild(new CollisionShape3D { Position = off, Shape = new BoxShape3D { Size = size } });
        AddChild(pen);
        (_p.GlobalPosition, _p.Velocity) = (Open + new Vector3(0f, 0f, 10.4f), Vector3.Zero);
        var third = _p.MakeFoe("Fighter", Open + new Vector3(0f, 0f, 12.6f), new EnemySquad(tuning), 0f);
        await Frames(20);
        third.Combatant.Frighten(9f);
        bool gave = await Until(() => third.Combatant.Yielded > 0f, 900);
        Check("Cornered, it gives up", gave && third.Combatant.IsAlive, $"{third.Brain.Doing}, {third.GlobalPosition - Open}");
        third.QueueFree();
        pen.QueueFree();
        wall.QueueFree();
        (_p.GlobalPosition, _p.Velocity) = (Open, Vector3.Zero);
        await Frames(3);
    }

    private async Task PanicAndPlayer()
    {
        await Fresh();
        var foe = _p.MakeFoe("Fighter", Open + new Vector3(0f, 0f, -5f), new EnemySquad(new EnemyTuning { GetUp = false }), Mathf.Pi);
        await Frames(20);
        foe.Combatant.Ignite(3f);
        await Frames(10);
        Check("On fire it runs about", foe.Brain.Doing == "on fire", foe.Brain.Doing);
        bool over = await Until(() => foe.Brain.Doing != "on fire", 240);
        Check("until it is out", over && foe.Combatant.IsAlive);
        foe.QueueFree();
        await Frames(2);

        Self.Chill(2f);
        await Frames(2);
        float left = Self.Frozen;
        for (int i = 0; i < 5; i++) { Input.ActionPress("jump"); Input.ParseInputEvent(new InputEventKey { Keycode = Key.F9, PhysicalKeycode = Key.F9, Pressed = true }); await Frames(2); Input.ParseInputEvent(new InputEventKey { Keycode = Key.F9, PhysicalKeycode = Key.F9 }); Input.ActionRelease("jump"); await Frames(2); }
        Check("Pressing buttons breaks the ice sooner", left - Self.Frozen > 0.9f, $"{left:0.00} -> {Self.Frozen:0.00} in a third of a second");
        await Fresh();
    }

    private async Task Yard()
    {
        (_p.GlobalPosition, _p.Velocity) = (StatusYard.PlateAt(1) + Vector3.Up * 0.05f, Vector3.Zero);
        await Frames(90);
        var yard = (StatusYard)GetTree().Root.FindChild("StatusYard", true, false);
        Check("The water plate soaks", Self.Wet > 0.9f && yard.Active, $"{Self.Wet:0.00}");
        Check("Its people burn, freeze and shake", yard.Folk(0).Combatant.Burning > 0f && yard.Folk(2).Combatant.Frozen > 0f && yard.Folk(4).Combatant.Shaking > 0.5f, $"{yard.Folk(0).Combatant.Burning:0.0}, {yard.Folk(2).Combatant.Frozen:0.0}, {yard.Folk(4).Combatant.Shaking:0.0}");
        (_p.GlobalPosition, _p.Velocity) = (Open, Vector3.Zero);
        await Frames(3);
        Check("and are gone when nobody is there", !yard.Active);
        await Fresh();
    }
}

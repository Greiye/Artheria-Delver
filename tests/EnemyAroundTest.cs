using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// What enemies do with what stands about: over low things without leaping, to a noise, behind cover, in a doorway, crates and tables.
// Run: godot --headless --fixed-fps 60 --path . res://tests/enemy_around_test.tscn [-- --only=low | noise | cover | door | kick]
public partial class EnemyAroundTest : Node
{
    private static readonly Vector3 At = new(50f, 0.05f, 36f);     // empty floor
    private int _failures;
    private Node3D _map, _set;
    private DemoPlayer _player;
    private Combatant Self => _player.Classes.Self;

    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..];
        OptionsStore.File = "user://enemy_around_test.cfg";
        GD.Seed(ulong.Parse(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--seed="))?[7..] ?? "7"));
        AddChild(_map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        // The Dojo's rope posts and stands are in the way here: 0.8 m high, so something to go over
        foreach (var shape in _map.FindChildren("*", "CollisionShape3D", true, false).OfType<CollisionShape3D>())
            if (shape.GetParent() is StaticBody3D && shape.Shape is CylinderShape3D or BoxShape3D { Size.X: < 1f } && ((shape.GlobalPosition - At) with { Y = 0f }).Length() < 9f) shape.GetParent().QueueFree();
        _player.UseClass("Fighter");
        Self.MaxHealth = Self.Health = 1e6f;
        try
        {
            if (only is null or "low") await Low();
            if (only is null or "noise") await Noises();
            if (only is null or "cover") await Cover();
            if (only is null or "door") await Door();
            if (only is null or "kick") await Kick();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Box(Vector3 off, Vector3 size)
    {
        var body = new StaticBody3D { Position = At + off + Vector3.Up * size.Y / 2f };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _set.AddChild(body);
    }

    private readonly List<ClassEnemy> _foes = new();

    private async Task Clear(float up = 0f)
    {
        foreach (var foe in _foes) if (IsInstanceValid(foe)) foe.QueueFree();
        _foes.Clear();
        _set?.QueueFree();
        _map.AddChild(_set = new Node3D());
        await Frames(4);
        _player.GoTo(At + Vector3.Up * up, 0f, 8);
    }

    private ClassEnemy Foe(string kind, Vector3 off, EnemySquad squad, bool knows = true, float yaw = Mathf.Pi)
    {
        var foe = _player.MakeFoe(kind, At + off, squad, yaw);
        _foes.Add(foe);
        if (knows) foe.Brain.Notice(Self);
        return foe;
    }

    private void Stay(float up = 0f) { _player.GlobalPosition = new(At.X, Mathf.Max(_player.GlobalPosition.Y, At.Y + up), At.Z); _player.Rotation = Vector3.Zero; Self.Health = 1e6f; }

    // A wall right across, or what the player stands on: they get to them, and never rise higher than it takes
    private async Task Low()
    {
        foreach (var (name, tall, deep, up) in new[] { ("a step of 0.4 m", 0.4f, 0.4f, false), ("a wall of 0.7 m", 0.7f, 0.4f, false), ("a wall of 1 m", 1f, 0.4f, false), ("a platform of 0.8 m", 0.8f, 3f, true), ("a platform of 1.2 m", 1.2f, 3f, true) })
        {
            await Clear(up ? tall : 0f);
            Box(up ? Vector3.Zero : new(0f, 0f, -3f), new(up ? 3f : 24f, tall, deep));
            await Frames(10);
            var squad = new EnemySquad(new EnemyTuning { Sight = 30f, Furniture = false });
            for (int i = 0; i < 4; i++) Foe(i % 2 == 0 ? "Fighter" : "Brawler", new((i - 1.5f) * 1.6f, 0f, -6f), squad);
            float top = 0f, reached = -1f;
            int vaults = 0, hops = 0;
            var leaping = new HashSet<ClassEnemy>();
            foreach (var foe in _foes) { foe.Motor.VaultStarted += () => vaults++; }
            for (int f = 0; f < 60 * 14; f++)
            {
                await Frames(1);
                Stay(up ? tall : 0f);
                foreach (var foe in _foes)
                {
                    // A tackle or a flying kick leaves the ground by itself
                    if (foe.Striker.IsBusy) leaping.Add(foe); else if (foe.IsOnFloor()) leaping.Remove(foe);
                    if (!leaping.Contains(foe)) top = Mathf.Max(top, foe.GlobalPosition.Y - At.Y);
                    if (foe.Brain.Hop) hops++;
                    if (reached < 0f && ((foe.GlobalPosition - At) with { Y = 0f }).Length() < 2.6f && foe.GlobalPosition.Y - At.Y < tall + 0.3f && (!up || foe.GlobalPosition.Y - At.Y > tall - 0.1f || (tall < 1f && foe.Brain.Doing == "attacking"))) reached = f / 60f;
                }
            }
            Check($"Over {name} without leaping", top < tall + 0.35f, $"{top:0.00} m up, {vaults} vaults, {hops} hops");
            Check($"Past {name} they reach the player", reached is > 0f and < 8f, $"{reached:0.0} s");
        }
    }

    // Two of three go and look, nobody starts a fight, and they go back
    private async Task Noises()
    {
        await Clear();
        Self.Hidden = true;
        _player.GoTo(At + new Vector3(0f, 0f, 14f), 0f, 8);
        var squad = new EnemySquad(new EnemyTuning());
        for (int i = 0; i < 3; i++) Foe("Fighter", new((i - 1) * 2f, 0f, -8f), squad, false, 0f);
        await Frames(30);
        Vector3 at = At + new Vector3(0f, 0f, -1.5f);
        Prop.Spawn(_set, PropKind.Crate, at).Shatter(Vector3.Zero, at);
        var went = new HashSet<ClassEnemy>();
        bool fought = false;
        for (int f = 0; f < 60 * 8; f++)
        {
            await Frames(1);
            foreach (var foe in _foes) { if (foe.GlobalPosition.DistanceTo(at) < 3f) went.Add(foe); fought |= foe.Brain.Foe != null; }
        }
        Check("A smashed crate: two of three go to look", went.Count == 2 && !fought, $"{went.Count}, {string.Join(", ", _foes.Select(f => f.Brain.Doing))}");
        await Frames(60 * 12);
        Check("And back again", _foes.All(f => f.Brain.Doing == "waiting"), string.Join(", ", _foes.Select(f => f.Brain.Doing)));
        squad.Tuning.Noises = false;
        Prop.Spawn(_set, PropKind.Crate, at).Shatter(Vector3.Zero, at);
        await Frames(90);
        Check("Switched off, nobody minds", _foes.All(f => f.Brain.Doing == "waiting"), string.Join(", ", _foes.Select(f => f.Brain.Doing)));
        squad.Tuning.Noises = true;
        Racket.Make(at + Vector3.Back * 12f, Racket.Smash);
        await Frames(60);
        Check("Too far off, nobody hears", _foes.All(f => f.Brain.Doing == "waiting"));
        Self.Hidden = false;
    }

    // Out of sight between shots, and out again to shoot
    private async Task Cover()
    {
        foreach (bool on in new[] { true, false })
        {
            await Clear();
            Box(new(-2f, 0f, -9f), new(1.2f, 2.6f, 0.5f));
            await Frames(5);
            int shots = 0, unseen = 0, frames = 60 * 20, lost = 0;
            var foe = Foe("Ranger", new(0f, 0f, -10f), new EnemySquad(new EnemyTuning { Sight = 30f, Cover = on }));
            foe.Classes.Striker.Fighter = foe.Combatant;
            bool drawn = false;
            for (int f = 0; f < frames; f++)
            {
                await Frames(1);
                Stay();
                if (!foe.Striker.CanSee(Self)) unseen++;
                if (foe.Brain.Doing is "searching" or "going back") lost++;
                bool now = foe.Brain.Doing == "attacking";
                if (now && !drawn) shots++;
                drawn = now;
            }
            if (on) Check("An archer hides between shots, and still shoots", unseen > frames * 0.15f && shots >= 3 && lost < 30, $"hidden {100f * unseen / frames:0}% of the time, {shots} attacks, lost {lost}");
            else Check("Switched off, it stays in the open", unseen < frames * 0.1f, $"hidden {100f * unseen / frames:0}%, {shots} attacks");
        }
    }

    // A wall with a door in it between them and the player
    private async Task Door()
    {
        await Clear();
        Box(new(-6.6f, 0f, -7f), new(12f, 3f, 0.3f));
        Box(new(6.6f, 0f, -7f), new(12f, 3f, 0.3f));
        await Frames(5);
        var squad = new EnemySquad(new EnemyTuning { Sight = 30f, Furniture = false });
        for (int i = 0; i < 3; i++) Foe("Fighter", new(0f, 0f, -9f - i * 1.5f), squad);
        int held = 0, frames = 60 * 20, twice = 0, through = 0;
        for (int f = 0; f < frames; f++)
        {
            await Frames(1);
            Stay();
            int now = _foes.Count(x => x.Brain.Doing == "holding the doorway" && x.GlobalPosition.DistanceTo(At + new Vector3(0f, 0f, -7f)) < 0.7f);
            if (now > 0) held++;
            if (now > 1) twice++;
            through = Mathf.Max(through, _foes.Count(x => x.GlobalPosition.Z > At.Z - 5.5f));
        }
        Check("One holds the doorway, the others come in", held > frames * 0.5f && twice == 0 && through == 2, $"{100f * held / frames:0}% of the time, {through} came in");
        // The others beaten: no use holding it alone
        foreach (var foe in _foes.Where(x => x.Brain.Door == null)) { foe.Combatant.Tough = false; foe.Combatant.Take(new HitInfo { Damage = 9999f, Unblockable = true }); }
        squad.Tuning.GetUp = false;
        bool came = false;
        for (int f = 0; f < 60 * 8 && !came; f++) { await Frames(1); Stay(); came = _foes.Any(x => x.Combatant.IsAlive && x.GlobalPosition.DistanceTo(_player.GlobalPosition) < 3f); }
        Check("Left alone, it comes too", came);
    }

    private async Task Kick()
    {
        foreach (var kind in new[] { PropKind.Crate, PropKind.Table })
        {
            await Clear();
            var prop = Prop.Spawn(_set, kind, At + new Vector3(0f, 0f, -3.6f));
            await Frames(20);
            Vector3 was = prop.GlobalPosition;
            Foe("Brawler", new(0f, 0f, -6.5f), new EnemySquad(new EnemyTuning { Sight = 30f, Dodge = false }));
            float far = 0f, tipped = 1f;
            for (int f = 0; f < 60 * 7; f++)
            {
                await Frames(1);
                Stay();
                if (!IsInstanceValid(prop) || prop.IsBroken) break;

                far = Mathf.Max(far, was.DistanceTo(prop.GlobalPosition));
                tipped = prop.GlobalBasis.Y.Y;
            }
            if (kind == PropKind.Crate) Check("A Brawler kicks a crate at the player", far > 1.2f, $"{far:0.0} m");
            else Check("And tips a table over", tipped < 0.4f, $"upright {tipped:0.00}, {far:0.0} m");
        }
    }
}

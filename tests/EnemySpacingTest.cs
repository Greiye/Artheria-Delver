using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using Brink = ParkourClasses.Edges;

// Where enemies stand: round their foe rather than in a heap, and never over an edge by their own doing.
// Run: godot --headless --fixed-fps 60 --path . res://tests/enemy_spacing_test.tscn [-- --only=ring | --only=edges | --only=0 to 11 for one fight at an edge | --only=shove] [--seed=7]
public partial class EnemySpacingTest : Node
{
    private int _failures;
    private Node3D _map;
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
        OptionsStore.File = "user://enemy_spacing_test.cfg";      // not what another run has set meanwhile
        GD.Seed(ulong.Parse(OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--seed="))?[7..] ?? "7"));
        try
        {
            if (only is null or "ring") await Ring();
            if (only != "ring") await Edges(int.TryParse(only, out int one) ? one : null, only == "shove");
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Open()
    {
        if (_map != null) { _map.QueueFree(); await Frames(3); }
        AddChild(_map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        _player.UseClass("Fighter");
        Self.MaxHealth = Self.Health = 1e6f;
    }

    private static float Apart(float a, float b) => Mathf.Abs(Mathf.RadToDeg(Mathf.AngleDifference(a, b)));

    // Four of them, all in front to begin with, and a player who stands there
    private async Task Ring()
    {
        await Open();
        Vector3 at = new(50f, 0.05f, 36f);
        foreach (int count in new[] { 2, 4, 6 })
        {
            _player.GoTo(at, 0f, 8);
            await Frames(10);
            var tuning = new EnemyTuning { Sight = 30f };
            var squad = new EnemySquad(tuning);
            var foes = Enumerable.Range(0, count).Select(i => _player.MakeFoe(i % 2 == 0 ? "Brawler" : "Fighter", at + new Vector3((i - (count - 1) / 2f) * 1.4f, 0f, -6f), squad, Mathf.Pi)).ToList();
            foreach (var foe in foes) foe.Brain.Notice(Self);
            float behind = -1f, together = 0f, worst = 0f, touching = 99f;
            int turns = 0, ringed = 0, looked = 0;
            for (int f = 1; f <= 60 * 18; f++)
            {
                await Frames(1);
                _player.GlobalPosition = at with { Y = _player.GlobalPosition.Y };
                _player.Rotation = Vector3.Zero;
                float Round(ClassEnemy foe) => Vector3.Forward.SignedAngleTo((foe.GlobalPosition - _player.GlobalPosition) with { Y = 0f }, Vector3.Up);
                float Far(ClassEnemy foe) => ((foe.GlobalPosition - _player.GlobalPosition) with { Y = 0f }).Length();
                if (behind < 0f && foes.Any(foe => Far(foe) < 4.5f && Apart(Round(foe), Mathf.Pi) < 50f)) behind = f / 60f;
                turns = Mathf.Max(turns, foes.Count(foe => foe.Brain.HasTurn));
                if (f < 60 * 4) continue;
                var waiting = foes.Where(foe => !foe.Brain.HasTurn && foe.Combatant.Stunned <= 0f).ToList();
                bool close = false;
                for (int a = 0; a < waiting.Count; a++) for (int b = 0; b < a; b++) if (Apart(Round(waiting[a]), Round(waiting[b])) < (count > 5 ? 40f : 60f)) close = true;
                worst = Mathf.Max(worst, together = close ? together + 1f / 60f : 0f);
                for (int a = 0; a < count; a++) for (int b = 0; b < a; b++) touching = Mathf.Min(touching, foes[a].GlobalPosition.DistanceTo(foes[b].GlobalPosition));
                foreach (var foe in waiting) { looked++; if (Far(foe) is > 2.2f and < 4.2f) ringed++; }
            }
            Check($"{count} of them: one gets behind within 4 s", behind is > 0f and <= 4f, $"{behind:0.0} s");
            // Two whose turn just ended may pass each other on the way back to their places, which takes a second or two
            Check($"{count} of them: those waiting keep apart", worst <= 2.5f, $"longest together {worst:0.0} s");
            Check($"{count} of them: two attack at most, and nobody walks through another", turns <= 2 && touching > 0.45f, $"{turns}, {touching:0.00} m");
            if (looked > 0) Check($"{count} of them: they wait a few steps off", ringed > looked * 0.75f, $"{100f * ringed / looked:0}% of the time");
            if (count == 4)
            {
                // One down: another takes its place at the back
                var back = foes.MinBy(foe => Apart(foe.Brain.Self.IsAlive ? Vector3.Forward.SignedAngleTo((foe.GlobalPosition - at) with { Y = 0f }, Vector3.Up) : 0f, Mathf.Pi));
                back.Combatant.Tough = false;
                back.Combatant.Take(new HitInfo { Damage = 9999f, Unblockable = true });
                bool filled = false;
                for (int f = 0; f < 60 * 5 && !filled; f++)
                {
                    await Frames(1);
                    _player.GlobalPosition = at with { Y = _player.GlobalPosition.Y };
                    _player.Rotation = Vector3.Zero;
                    filled = foes.Any(foe => foe != back && foe.Combatant.IsAlive && Apart(Vector3.Forward.SignedAngleTo((foe.GlobalPosition - at) with { Y = 0f }, Vector3.Up), Mathf.Pi) < 50f);
                }
                Check("When the one at the back falls, another goes there", filled);
            }
            foreach (var foe in foes) foe.QueueFree();
            await Frames(3);
        }
    }

    // Where the player stands for each fight beside the pits of Floor 2, in the chapter's own metres
    private static readonly Vector2[] Spots = [new(0f, 11.6f), new(4f, 11.6f), new(-6f, 11.2f), new(-2f, 23.6f), new(4f, 24f), new(0f, 39.8f), new(-5f, 39.8f), new(5f, 40f), new(0f, 50.6f), new(5f, 50.6f),
        new(0f, 17.5f), new(0f, 45f)];      // these two down in the pit, with them up on the edge

    private async Task Edges(int? only, bool shove)
    {
        await Open();
        var chapter = Chapter1.Open(_player, 3);
        await Frames(5);
        chapter.Shot.End();
        foreach (var foe in _map.GetChildren().OfType<ClassEnemy>().Where(f => f is not ClassAlly)) foe.QueueFree();
        foreach (var ally in _map.GetChildren().OfType<ClassAlly>()) ally.QueueFree();
        if (IsInstanceValid(chapter.Company)) chapter.Company.QueueFree();
        await Frames(5);
        int fell = 0;
        string how = "";
        var kinds = new[] { "Fighter", "Rogue", "Brawler", "Staff Fighter", "Boxer", "Karateka" }.Where(k => DemoPlayer.KitNamed(k) != null).ToArray();
        await Shoved();
        for (int n = 0; n < Spots.Length && !shove; n++)
        {
            if (only != null && only != n) continue;
            Vector3 spot = Chapter1.Site + new Vector3(Spots[n].X, -11.9f, Spots[n].Y);
            bool below = n >= 10;
            if (below) { spot.Y = Chapter1.Site.Y - 16.8f; chapter.SetPhysicsProcess(false); }
            bool near = Spots[n].Y is < 12.5f or (> 30f and < 41f);      // the pit is ahead of the player, along +Z, or behind
            _player.GoTo(spot, near ? 0f : Mathf.Pi, 8);
            await Frames(10);
            var squad = new EnemySquad(new EnemyTuning { Sight = 40f, Aggression = 0.8f });
            var foes = Enumerable.Range(0, 3).Select(i => _player.MakeFoe(kinds[(n + i) % kinds.Length], (below ? spot with { Y = Chapter1.Site.Y - 11.9f } : spot) + new Vector3((i - 1) * 1.6f, 0f, below ? n == 10 ? 7.5f : -7f : near ? -4f : 4f), squad, near ? Mathf.Pi : 0f)).ToList();
            foreach (var foe in foes) foe.Brain.Notice(Self);
            var last = new Dictionary<ClassEnemy, string>();
            var pushed = new Dictionary<ClassEnemy, float>();
            for (int f = 0; f < 60 * 20; f++)
            {
                await Frames(1);
                Self.Health = 1e6f;
                // Along the edge, back and forth, a step at a time, turning to whoever is nearest
                Vector3 to = spot + Vector3.Right * Mathf.Sin(f / 60f * 0.8f) * 1.5f;
                _player.GlobalPosition = new(to.X, Mathf.Max(_player.GlobalPosition.Y, spot.Y - 0.1f), spot.Z);
                if (foes.Where(IsInstanceValid).Where(x => x.Combatant.IsAlive).MinBy(x => x.GlobalPosition.DistanceSquaredTo(to)) is { } close)
                    _player.Rotation = new(0f, Mathf.Atan2(to.X - close.GlobalPosition.X, to.Z - close.GlobalPosition.Z), 0f);
                foreach (var foe in foes.ToArray())
                {
                    if (!IsInstanceValid(foe)) { foes.Remove(foe); continue; }
                    if ((foe.Combatant.Push - foe.Combatant.Lunge).Length() > 0.5f) pushed[foe] = f;
                    if (foe.GlobalPosition.Y > Chapter1.Site.Y - 12.3f)
                    {
                        if (foe.IsOnFloor()) last[foe] = $"{foe.Kind} {foe.Brain.Doing}, run {foe.Brain.Run}, {(foe.Velocity with { Y = 0f }).Length():0.0} m/s, lunge {foe.Combatant.Lunge.Length():0.0}, dash {foe.Motor.IsDashing}, roll {foe.Motor.IsRolling}, free {foe.Motor.FreeToAct}, clip {foe.Striker.Current?.Clip}";
                        continue;
                    }
                    if (foe.GlobalPosition.Y > Chapter1.Site.Y - 13.2f) continue;
                    if (!pushed.TryGetValue(foe, out float when) || f - when > 60f) { fell++; how += $"\n   fight {n}: {last.GetValueOrDefault(foe)}"; }
                    foes.Remove(foe);
                    foe.QueueFree();
                }
            }
            foreach (var foe in foes) if (IsInstanceValid(foe)) foe.QueueFree();
            await Frames(3);
        }
        if (!shove) Check("Nobody goes down a pit by their own doing", fell == 0, $"{fell} did{how}");
    }

    // Somebody in the very place of one at the edge: the physics parts the two, and not down the pit
    private async Task Shoved()
    {
        Vector3 spot = Chapter1.Site + new Vector3(0f, -11.9f, 11.6f);
        _player.GoTo(spot, 0f, 8);
        await Frames(10);
        var foe = _player.MakeFoe("Brawler", spot + Vector3.Back * 0.2f, new EnemySquad(new EnemyTuning { Sight = 0.1f }), 0f);
        await Frames(5);
        float edge = 0f;
        while (edge < 6f && Brink.Floor(foe.Combatant, spot + Vector3.Back * edge)) edge += 0.05f;
        foe.GlobalPosition = spot + Vector3.Back * (edge - 0.55f);
        float low = 0f;      // it may catch the edge and climb back out
        for (int f = 0; f < 90; f++)
        {
            Self.Health = 1e6f;
            _player.GlobalPosition = foe.GlobalPosition with { Z = Mathf.Min(foe.GlobalPosition.Z - 0.2f, spot.Z + edge - 0.15f), Y = _player.GlobalPosition.Y };
            await Frames(1);
            low = Mathf.Min(low, foe.GlobalPosition.Y - spot.Y);
        }
        Check("One at the edge isn't shoved down by somebody in the same place", edge < 6f && low > -0.3f, $"edge {edge:0.0} m on, {low:0.0} m at the lowest");
        foe.QueueFree();
        await Frames(3);
    }
}

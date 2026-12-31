using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BuildingModule;
using Godot;
using ParkourClasses;

// Chapter 1's traps: each strikes whoever is careless, says so first, and can be got past.
// Run: godot --headless --fixed-fps 60 --path . res://tests/chapter_traps_test.tscn
public partial class ChapterTrapsTest : Node
{
    private int _failures;
    private DemoPlayer _player;
    private Chapter1 _chapter;
    private readonly List<string> _heard = new();
    private Combatant Self => _player.Classes.Self;
    private Vector3 At => _player.GlobalPosition - Chapter1.Site;

    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }
    private void Put(float x, float y, float z) { _player.GoTo(Chapter1.Site + new Vector3(x, y, z), Mathf.Pi, 8); Fresh(); }
    private void Fresh() { Self.Restore(); (Self.Stamina, Self.StaminaCap) = (100f, 1f); _struck = 0; }
    private int _struck;
    private string _last = "nothing";

    private async Task Walk(float x, float z, int most = 500)
    {
        Input.ActionPress("forward", 0.75f);
        for (int i = 0; i < most; i++)
        {
            Vector3 way = (new Vector3(x, At.Y, z) - At) with { Y = 0f };
            if (way.Length() < 0.3f) break;
            _player.Rotation = new(0f, Mathf.Atan2(-way.X, -way.Z), 0f);
            await Frames(1);
        }
        Input.ActionRelease("forward");
        await Frames(5);
    }

    private void Clear() { foreach (var foe in _player.GetParent().GetChildren().OfType<ClassEnemy>().Where(f => f is not ClassAlly)) foe.QueueFree(); }

    private async Task Open(int part)
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        foreach (Node old in GetChildren()) old.QueueFree();
        await Frames(3);
        AddChild(map);
        _player = map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        _player.UseClass("Fighter");
        _player.HitSounds.Played += (name, _) => _heard.Add(name);
        Self.Struck += (hit, result, _) => { _last = $"{hit.Source?.GetType().Name ?? "trap"} {hit.Damage} {result}"; if (hit.Source == null && result == HitResult.Hit) _struck++; };
        SystemRegistry.SetPending("monsters", false);
        _chapter = Chapter1.Open(_player, part);
        await Frames(5);
        if (part == 3) _chapter.Shot.End();
        Clear();
        await Frames(3);
    }

    public override async void _Ready()
    {
        OptionsStore.File = "user://chapter_traps_test.cfg";
        SystemRegistry.Reload();
        try { await Cavern(); await Gallery(); await Ascent(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private int Spikes() => _chapter.GalleryTraps.Parts.Values.Count(p => p.Type == "trap_spikes");

    private void Break(float x, float y, float z)
    {
        Vector3 at = Chapter1.Site + new Vector3(x, y, z);
        foreach (var floor in GetTree().GetNodesInGroup("stone_floors").OfType<StoneFloor>().Where(f => _chapter.IsAncestorOf(f)))
            if (_player.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 0.3f, at + Vector3.Down * 0.3f)) is { Count: > 0 } hit && hit["collider"].AsGodotObject() == floor)
                for (int i = 0; i < 40 && floor.HealthAt(at) > 0f; i++) floor.TakeBlow(200f, at, Vector3.Down);
    }

    private static bool Awake(BuildingMachines machines) => machines.CanProcess();

    private async Task Cavern()
    {
        await Open(2);
        // Part 2 starts with the climb up to the temple: past it
        _player.GetParent().GetNode<DelveIntro>("DelveIntro").QueueFree();
        _chapter.StartDungeon();
        await Frames(5);
        Check("Only the traps of the floor one is on run", Awake(_chapter.CavernTraps) && !Awake(_chapter.GalleryTraps) && !Awake(_chapter.AscentTraps));
        Put(0f, 0.1f, -28f);
        await Walk(0f, -23.8f);
        Check("Floor 1: straight ahead treads on the plate, and darts come", _struck > 0 && Self.Stamina < 95f && Self.Health == Self.MaxHealth, $"struck {_struck}, stamina {Self.Stamina:0}, health {Self.Health}");
        Check("Heard: the plate, then the darts", _heard.IndexOf("trap_click") is >= 0 and var click && _heard.IndexOf("trap_dart") > click, string.Join(' ', _heard.Distinct()));
        Put(3f, 0.1f, -28f);
        await Walk(3f, -23.8f); await Walk(0f, -22.6f);
        Check("Round the plate, nothing happens", _struck == 0, $"{_struck}");
        int parts = _chapter.CavernTraps.Parts.Count;
        Put(3f, 0.1f, -28f);
        Break(0f, 0f, -25.5f);
        await Frames(5);
        Check("The plate goes with its flagstone, the darts stay", _chapter.CavernTraps.Parts.Values.All(p => p.Type == "trap_darts") && _chapter.CavernTraps.Parts.Count == parts - 1, string.Join(' ', _chapter.CavernTraps.Parts.Values.Select(p => p.Type)));
        StoneFloor.Mend(_chapter);
        await Frames(5);
        Check("A mended floor has its plate again", _chapter.CavernTraps.Parts.Count == parts && Awake(_chapter.CavernTraps));
        Self.Stamina = 0f;
        float before = Self.Health;
        Put(0f, 0.1f, -26.8f); Self.Stamina = 0f;
        await Walk(0f, -25.4f, 60);
        Check("Out of breath it costs blood, but never much at once", Self.Health < before && Self.Health >= before - 24f, $"{before} to {Self.Health}");
    }

    private async Task Gallery()
    {
        await Open(3);
        Check("Floor 2 wakes its own", Awake(_chapter.GalleryTraps) && !Awake(_chapter.CavernTraps));
        var companion = _chapter.Company.Companion;
        int bitten = 0;
        companion.Combatant.Struck += (hit, _, _) => { if (hit.Source == null) bitten++; };
        _heard.Clear();
        Put(-3.5f, -11.9f, 25.5f);
        Check("Floor 2: a blade cuts whoever stands under it", await Until(() => _struck > 0, 300), $"stamina {Self.Stamina:0}");
        Check("And is heard going by", await Until(() => _heard.Contains("trap_blade"), 200));
        // Go when the first has just been: a walk under both is a matter of timing
        bool through = false;
        for (int wait = 0; wait < 8 && !through; wait++)
        {
            Put(-3.6f, -11.9f, 23.9f);
            _heard.Clear();
            await Until(() => _heard.Contains("trap_blade"), 300);
            await Frames(wait * 8);
            await Walk(-3.6f, 27.2f);
            through = _struck == 0;
        }
        Check("Well timed, one walks under it unhurt", through && At.Z > 26.8f, $"{At}");
        Put(5.3f, -11.9f, 29f);
        await Walk(5.35f, 34f);
        Check("On the right there is room between the plates", _struck == 0, $"{_struck} at {At}");
        Put(4.3f, -11.9f, 30f); _heard.Clear();
        await Walk(4.3f, 33.5f);
        Check("On a plate the dart wall shoots", _struck > 0 && _heard.Contains("trap_dart"), $"{_struck}");
        Put(-4.5f, -11.9f, 36f); _heard.Clear();
        Check("Spikes come up on the left", await Until(() => _struck > 0 && _heard.Contains("trap_spikes"), 400), $"stamina {Self.Stamina:0}");
        int spikes = Spikes();
        Break(-4.5f, -12f, 36f);
        await Frames(5);
        Check("Broken flagstones take their spikes along, the rest go on", Spikes() < spikes && Spikes() > 0, $"{Spikes()} of {spikes}");
        StoneFloor.Mend(_chapter);
        await Frames(5);
        Check("They are back with the floor", Spikes() == spikes, $"{Spikes()}");
        Clear();        // the runner, set off by the walk to the plates: only the traps are asked about here
        Put(0.6f, -11.9f, 24.5f);
        await Frames(420);
        Check("The quick way is clear of all of them", _struck == 0 && Self.Health == Self.MaxHealth, $"{_struck}, health {Self.Health} of {Self.MaxHealth} at {At}, last {_last}");
        companion.GlobalPosition = Chapter1.Site + new Vector3(-4.5f, -11.9f, 36f);
        var foe = _player.MakeFoe("Fighter", Chapter1.Site + new Vector3(-4.5f, -11.9f, 36.4f), new EnemySquad(new EnemyTuning { Sight = 0.1f }), 0f);
        Check("Spikes hurt an enemy in full", await Until(() => foe.Combatant.Health <= foe.Combatant.MaxHealth - 30f, 400), $"{foe.Combatant.Health}");
        Check("Not the companion", bitten == 0, $"{bitten}");
        foe.QueueFree();
    }

    private async Task Ascent()
    {
        await Open(4);
        Check("Floor 3 wakes its own", Awake(_chapter.AscentTraps) && !Awake(_chapter.GalleryTraps));
        _heard.Clear();
        Put(0f, -9.3f, 81.6f);
        Check("Floor 3: flames out of the stairs", await Until(() => _struck > 0, 400) && _heard.Contains("trap_flame"), $"stamina {Self.Stamina:0}");
        Put(1.1f, -9.3f, 81.6f);
        await Frames(400);
        Check("Between two jets one is safe", _struck == 0, $"{_struck}");
        Put(2.5f, -6.7f, 89.5f);
        Check("A press comes down and floors one", await Until(() => _struck > 0, 500) && Self.Floored > 0f && await Until(() => _heard.Contains("trap_crush"), 60), $"floored {Self.Floored:0.0}");
        Put(0f, -7.3f, 87.6f);
        await Walk(0f, 91.4f);
        Check("Between the two there is a way", _struck == 0 && At.Z > 91f, $"{At}");
        Put(-1.5f, -3.8f, 98.3f);
        Check("Spikes on the stairs above", await Until(() => _struck > 0, 500), $"stamina {Self.Stamina:0}");
        Put(0f, -4.3f, 96.6f);
        bool through = false;
        for (int wait = 0; wait < 14 && !through; wait++)
        {
            Put(0.5f, -4.3f, 96.6f);
            await Frames(1 + wait * 13);
            Fresh();
            await Walk(0.5f, 100.3f);
            through = _struck == 0;
        }
        Check("Well timed, one gets over them", through, $"{At}");
        Check("Every noise has a recording, and those that run on loop", HitSoundsKnown());
    }

    private bool HitSoundsKnown() => TrapSounds.Single.Values.All(s => _player.HitSounds.Has(s.Name)) && TrapSounds.Running.Values.All(s => TrapSounds.Loop(s.Name).LoopEnd > 40000);
}

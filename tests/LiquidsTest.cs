using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BuildingModule;
using Godot;
using ParkourClasses;

// Headless test of water, lava and acid in buildings: reads them, then visits the pools made in Architect with the demo player
// and an enemy.
// Run: godot --headless --fixed-fps 60 --path . res://tests/liquids_test.tscn
public partial class LiquidsTest : Node
{
    private DemoPlayer _player;
    private BuildingYard _yard;
    private int _failures;

    private Combatant Self => _player.Classes.Self;
    private Building Pools => _yard.Visitor;

    public override async void _Ready()
    {
        try
        {
            Reading();
            Meshes();
            var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
            AddChild(scene);
            _player = scene.GetNode<DemoPlayer>("Player");
            _yard = scene.GetNode<BuildingYard>("BuildingYard");
            await Frames(2);
            Check("A building without liquids has none", _yard.GetNode<Building>("Yard").Liquids == null, "the parkour yard");
            Interactable.All.First(i => i.Prompt() == "Go to the pools").Act();
            await Frames(30);
            Check("A stand leads to the pools", Pools.Data.Name == "Pools" && Pools.Liquids != null && _player.IsOnFloor(), Pools.Data.Name);
            await Water();
            await Harm();
            await Enemies();
            await Broken();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // --- reading and drawing

    private static string File(string liquids, string front = "-z") =>
        $$$"""{"format":"iron-sparrow-building","version":1,"name":"t","front":"{{{front}}}","world":{"format":"build-world","version":3,"cell":0.5,"thin":0.15,"mats":["stone"],"cells":[[0,0,0,0],[9,0,0,0],[0,0,9,0],[9,0,9,0]],"walls":[],"pieces":[],"liquids":{{{liquids}}}}}""";

    private void Reading()
    {
        var data = BuildingFile.Parse(File("""[["water",1,0,1,3,2,3],["lava",5,-3,5,1,1,1],["tar",0,0,0,1,1,1],["acid",0,0,0,0,1,1],["acid",1,2],7,["water",0,0,0,2000,400,2000]]"""));
        Check("Rows are read, bad ones left out", data.Liquids.Count == 2 && data.Liquids[0].Skin.Id == "water" && data.Liquids[0].Count == new Vector3I(3, 2, 3), $"{data.Liquids.Count}");
        Check("A liquid it doesn't know is named", data.Skipped.SequenceEqual(["tar"]), string.Join(",", data.Skipped));
        Check("They don't move the building", Mathf.IsZeroApprox(data.Settled.Origin.Y) && data.Size.IsEqualApprox(new(5f, 0.5f, 5f)), $"{data.Settled.Origin} {data.Size}");

        foreach (string front in new[] { "-z", "+x" })
        {
            var building = new Building { Position = new(20f, 3f, -7f) };
            AddChild(building);
            building.Show(BuildingFile.Parse(File("""[["water",1,0,1,3,2,3],["lava",1,2,1,1,1,1]]""", front)));
            LiquidTouch? At(float x, float y, float z) => BuildingLiquids.Touching(building.ToGlobal(building.Data.Settled * new Vector3(x, y, z)), 1.8f);
            Check($"Depth is up to the surface, door side {front}", At(1.75f, 0.1f, 1.25f) is { Skin.Id: "water" } deep && Mathf.IsEqualApprox(deep.Depth, 0.82f, 0.001f), $"{At(1.75f, 0.1f, 1.25f)}");
            Check("Of two liquids it is the worse one", At(0.75f, 0.5f, 0.75f) is { Skin.Id: "lava" }, $"{At(0.75f, 0.5f, 0.75f)}");
            Check("Beside it and over it one is dry", At(0.4f, 0.1f, 1f) == null && At(1.75f, 0.95f, 1.25f) == null, "");
            RemoveChild(building);
            Check("With the building gone so is its water", At0() == null, "");
            building.Free();
        }
        static LiquidTouch? At0() => BuildingLiquids.Touching(new(20f, 3.1f, -7f), 1.8f);
    }

    private void Meshes()
    {
        int Of(string rows)
        {
            var building = new Building();
            AddChild(building);
            building.Show(BuildingFile.Parse(File(rows)));
            int count = building.Liquids.Triangles;
            foreach (var mesh in building.Liquids.GetChildren().OfType<MeshInstance3D>()) Outward(mesh.Mesh);
            building.Free();
            return count;
        }
        int pool = Of("""[["water",1,0,1,8,3,8]]""");
        Check("A pool is six faces, however wide", pool == 6 * 2 + 4 * 2, $"{pool} triangles");     // each side is the open row and the rest
        int kinds = Of("""[["water",1,0,1,2,1,2],["lava",3,0,1,2,1,2]]""");
        Check("Where two liquids meet, one face is drawn", kinds == 22, $"{kinds}");
        int steps = Of("""[["water",1,0,1,2,2,2],["water",3,0,1,2,1,2]]""");
        Check("Over a lower surface next to it there is no gap", steps > 0, $"{steps}");
    }

    // Godot draws what runs clockwise
    private void Outward(Mesh mesh)
    {
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            for (int i = 0; i < index.Length; i += 3)
            {
                Vector3 a = points[index[i]], b = points[index[i + 1]], c = points[index[i + 2]];
                if ((c - a).Cross(b - a).Normalized().Dot(normals[index[i]]) > 0.99f) continue;
                Check("Every face looks outward", false, $"{a} {b} {c} {normals[index[i]]}");
                return;
            }
        }
    }

    // --- in the game. The pools stand along the file's x: water -9.5 to -4.5, lava -3 to 2, acid 3.5 to 8.5; z from -2.5 to 2.5.
    // Their first two metres are 0.92 m deep, the rest 1.42

    private Vector3 World(float x, float y, float z) => Pools.ToGlobal(Pools.Data.Settled * new Vector3(x, y, z));
    private Vector3 Local(Vector3 at) => Pools.Data.Settled.AffineInverse() * Pools.ToLocal(at);

    private async Task Water()
    {
        await Stand(-10f, 2f, 0f);
        Check("At the rim one is dry", _player.IsOnFloor() && Self is { Wading: 1f, Swims: false }, $"{Local(_player.GlobalPosition)}");
        float dry = await Pace(new(0f, 2f, -3.5f));
        await Stand(-9f, 1f, 0f);
        Self.Burning = 3f;
        await Frames(3);
        Check("Shallow water slows, and is stood in", Self is { Wading: 0.55f, Swims: false } && _player.IsOnFloor(), $"{Self.Wading}, {Local(_player.GlobalPosition).Y}");
        Check("Water puts out who burns", Self.Burning == 0f, $"{Self.Burning}");
        float wet = await Pace(new(-9f, 1f, -2f));
        Check("Wading takes longer", wet < dry * 0.7f && wet > 0.3f, $"{wet:0.00} m against {dry:0.00}");

        await Heal();
        _player.GlobalPosition = World(-6f, 6f, 0f);
        _player.Velocity = Vector3.Zero;
        await Until(() => Self.Swims, 120);
        await Frames(6);
        Check("Deep water breaks a fall", _player.Velocity.Y > -4f && Self.Health == Self.MaxHealth, $"{_player.Velocity.Y:0.0} m/s");
        await Frames(60);
        Input.ActionPress(ParkourMovement.ButtonMap.Id("jump"));
        bool up = await Until(() => !Self.Swims, 120);
        await Frames(30);
        float high = Local(_player.GlobalPosition).Y;
        Input.ActionRelease(ParkourMovement.ButtonMap.Id("jump"));
        Check("Jump swims to the surface and stays there", up && high is > 0.7f and < 1.3f, $"{high:0.00}");

        // As anyone, whatever they can do. Out over the side at the deep end
        foreach (int rating in new[] { 1, 5, 10 })
        {
            _player.Motor.Agility.Rating = rating;
            await Stand(-6f, 0.5f, 1f);
            _player.LookAt(World(-6f, 0.5f, 5f) with { Y = _player.GlobalPosition.Y });
            Input.ActionPress("forward");
            Input.ActionPress(ParkourMovement.ButtonMap.Id("jump"));
            bool dryAgain = await Until(() => Local(_player.GlobalPosition) is { Y: > 1.95f, Z: > 2.4f }, 400);
            Input.ActionRelease("forward");
            Input.ActionRelease(ParkourMovement.ButtonMap.Id("jump"));
            Check($"One climbs out of the deep end, agility {rating}", dryAgain, $"{Local(_player.GlobalPosition)}");
            await Frames(30);
        }
        Check("Out of it one is quick again", Self is { Wading: 1f, Swims: false }, $"{Self.Wading}");
    }

    private async Task Harm()
    {
        await Stand(-2.75f, 1f, 0f);
        await Frames(60);
        float lava = Self.MaxHealth - Self.Health;
        Check("Lava takes 40 a second and sets one alight", lava is > 30f and < 60f && Self.Burning > 0f, $"{lava}, burning {Self.Burning:0.0}");
        await Stand(4f, 1f, 0f);
        Self.Burning = 0f;
        await Frames(60);
        float acid = Self.MaxHealth - Self.Health;
        Check("Acid takes 15 a second", acid is >= 10f and < 20f && Self.Burning == 0f, $"{acid}");
        await Stand(0.25f, 2f, 0f);
        await Frames(30);
        Check("The stones in the lava are safe", Self.Health == Self.MaxHealth, $"{Self.Health} at {Local(_player.GlobalPosition)}");

        await Stand(-2.75f, 1f, 0f);
        _player.LookAt(World(-10f, 1f, 0f) with { Y = _player.GlobalPosition.Y });
        Input.ActionPress("forward");
        Input.ActionPress(ParkourMovement.ButtonMap.Id("jump"));
        bool free = await Until(() => Local(_player.GlobalPosition) is { Y: > 1.95f, X: < -3f }, 150);
        Input.ActionRelease("forward");
        Input.ActionRelease(ParkourMovement.ButtonMap.Id("jump"));
        Check("One can get out of lava alive", free && Self.IsAlive, $"{Self.Health} at {Local(_player.GlobalPosition)}");
    }

    private async Task Enemies()
    {
        await Stand(-10f, 2f, 0f);
        Self.Endless = true;
        var squad = new EnemySquad(new EnemyTuning());
        foreach (var (name, from, to) in new[] { ("lava", new Vector3(2.75f, 2f, 0f), new Vector3(-3.75f, 2f, 0f)), ("acid", new Vector3(9.5f, 2f, 0f), new Vector3(2.75f, 2f, 0f)), ("deep water", new Vector3(-3.75f, 2f, 0f), new Vector3(-10f, 2f, 0f)) })
        {
            await Stand(to.X, to.Y, to.Z);
            var foe = _player.AddFoe("Fighter", World(from.X, from.Y, from.Z), squad, Mathf.Atan2(-(World(to.X, 0f, 0f) - World(from.X, 0f, 0f)).X, -(World(to.X, 0f, 0f) - World(from.X, 0f, 0f)).Z));
            float least = foe.Combatant.Health;
            bool wet = false;
            bool there = await Until(() => { wet |= name == "deep water" ? foe.Combatant.Swims : foe.Combatant.Wading < 1f; return foe.GlobalPosition.DistanceTo(_player.GlobalPosition) < 2.2f; }, 900);
            Check($"An enemy goes round {name}", there && !wet, $"{Local(foe.GlobalPosition)}, in it: {wet}, {foe.Brain.Doing}");
            if (name == "lava")
            {
                foe.GlobalPosition = World(-0.7f, 2f, 2.8f);
                await Until(() => foe.IsOnFloor() && foe.Motor.FreeToAct && !foe.Striker.IsBusy, 60);
                Vector3 over = World(-3.75f, 2f, 0f) - World(-0.7f, 2f, 2.8f), along = World(2f, 2f, 2.8f) - World(-0.7f, 2f, 2.8f);
                bool leapt = foe.Motor.TryDodgeStep(over, 4.25f, 0.2f), rolled = foe.Motor.TryDodgeRoll(over, 3f), free = foe.Motor.TryDodgeStep(along, 1.5f, 0.2f);
                Check("Nor does it leap or roll across, only where there is ground", !leapt && !rolled && free, $"leapt {leapt}, rolled {rolled}, along the edge {free}");
            }
            if (name == "deep water")
            {
                foe.GlobalPosition = World(-6f, 0.5f, 1f);
                bool swims = await Until(() => foe.Combatant.Swims, 30);
                bool climbs = await Until(() => foe.Combatant.Wading == 1f && foe.IsOnFloor(), 900);
                Check("Knocked into it, it swims out", swims && climbs, $"{swims}, {Local(foe.GlobalPosition)}");
                foe.GlobalPosition = World(0f, 1f, 1.5f);
                float before = foe.Combatant.Health;
                await Until(() => !foe.Combatant.IsAlive || foe.Combatant.Health < before - 20f, 120);
                Check("Lava hurts it as much as anyone", foe.Combatant.Health < before - 20f, $"{before} to {foe.Combatant.Health}");
            }
            _player.SpawnFoes();
            await Frames(2);
        }
        Self.Endless = false;
    }

    private async Task Broken()
    {
        await Stand(-10f, 2f, 0f);
        var liquids = Pools.Liquids;
        Pools.Damage(World(-6f, 1.5f, 3f), 5000f, 1f);
        await Frames(5);
        Check("The basin breaks, the water stays", Pools.Broken > 0 && Pools.Liquids == liquids && BuildingLiquids.Touching(World(-6f, 0.6f, 1f), 1.8f) != null, $"{Pools.Broken} broken");
        await Stand(4f, 1f, 0f);
        Pools.Repair();
        await Heal();
        await Frames(60);
        Check("Mended, it still hurts, once", Pools.Liquids != liquids && Self.MaxHealth - Self.Health is >= 10f and < 20f, $"{Self.Health}");
        await Stand(-9f, 1f, 0f);
        _yard.Visit("res://demo/buildings/vault.building.json");
        await Frames(3);
        Check("Nobody stays slow when the building goes", Self is { Wading: 1f, Swims: false }, $"{Self.Wading}");
    }

    // --- helpers

    private async Task Stand(float x, float y, float z)
    {
        await Heal();
        _player.GlobalPosition = World(x, y + 0.02f, z);
        _player.Velocity = Vector3.Zero;
        await Frames(4);
        await Heal();
    }

    // How far a second's walk gets
    private async Task<float> Pace(Vector3 to)
    {
        Vector3 from = _player.GlobalPosition;
        _player.LookAt(World(to.X, to.Y, to.Z) with { Y = from.Y });
        Input.ActionPress("forward");
        await Frames(25);
        Input.ActionRelease("forward");
        return (_player.GlobalPosition - from).Length();
    }

    private async Task Heal()
    {
        _player.Motor.CancelAll();
        Self.Restore();
        await Frames(1);
    }

    private async Task<bool> Until(Func<bool> done, int frames)
    {
        for (int i = 0; i < frames; i++) { if (done()) return true; await Frames(1); }
        return done();
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool ok, string saw)
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")} {what} ({saw})");
    }
}

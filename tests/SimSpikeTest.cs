using System;
using System.Diagnostics;
using System.IO;
using Godot;
using ParkourSim;
using ParkourSim.Godot;

// Slice 1 spike: core correctness + 1,000 struct vs 1,000 Node benchmark.
// Run: godot --headless --fixed-fps 60 --path . res://tests/sim_spike_test.tscn
public partial class SimSpikeTest : Node
{
    private int _bad;
    private void Check(bool ok, string what) { if (!ok) _bad++; GD.Print((ok ? "ok    " : "FAIL  ") + what); }

    public override void _Ready()
    {
        try { CoreZeroGodot(); Store(); GridAndDefs(); Determinism(); Bench(); }
        catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private CreatureDef[] Defs(out System.Collections.Generic.Dictionary<string, int> byId)
    {
        string path = ProjectSettings.GlobalizePath("res://data/sim/creatures.json");
        return DefTables.LoadCreatures(File.ReadAllText(path), out byId);
    }

    private void CoreZeroGodot()
    {
        string dir = ProjectSettings.GlobalizePath("res://addons/parkour_sim/core");
        bool clean = true;
        foreach (var f in Directory.GetFiles(dir, "*.cs"))
            if (File.ReadAllText(f).Contains("using Godot")) clean = false;
        Check(clean, "core has zero Godot references");
        Check(SimWorld.ActiveCap == 64 && SimWorld.NearbyCap == 256 && SimWorld.TickHz == 20,
            "locked caps 64/256, 20 Hz");
    }

    private void Store()
    {
        var s = new EntityStore(4);
        var a = s.Spawn(0, 1, 1, SimTier.Active);
        var b = s.Spawn(0, 2, 2, SimTier.Nearby);
        Check(s.AliveCount == 2 && s.IsAlive(a) && s.CountTier(SimTier.Active) == 1, "spawn + tier count");
        Check(s.Despawn(a) && !s.IsAlive(a), "despawn invalidates id");
        var c = s.Spawn(0, 3, 3, SimTier.Active);
        Check(c.Index == a.Index && c.Generation != a.Generation && !s.IsAlive(a) && s.IsAlive(c),
            "free-list reuse bumps generation, stale id stays dead");
        s.Spawn(0, 0, 0, SimTier.Active); s.Spawn(0, 0, 0, SimTier.Active);
        Check(!s.Spawn(0, 0, 0, SimTier.Active).IsValid, "capacity full = invalid, no resize");
        Check(s.IsAlive(b), "unrelated entity untouched");
    }

    private void GridAndDefs()
    {
        var defs = Defs(out var byId);
        Check(defs.Length == 3 && byId["creature:ghoul"] == 0, "JSON defs load, ids resolve");
        bool dup = false;
        try { DefTables.LoadCreatures("[{\"id\":\"x\",\"speed\":1,\"sense_radius\":1,\"fear_of_noise\":1},{\"id\":\"x\",\"speed\":1,\"sense_radius\":1,\"fear_of_noise\":1}]", out _); }
        catch (InvalidOperationException) { dup = true; }
        Check(dup, "duplicate def id rejected");
        var g = new SimGrid(128, 128);
        g.Stamp(g.Noise, 64, 64, 10f, 3);
        Check(g.Noise[g.Cell(64, 64)] > g.Noise[g.Cell(67, 64)] && g.Noise[g.Cell(67, 64)] > 0,
            "1 m grid stamp falls off with distance");
        float before = g.Noise[g.Cell(64, 64)];
        g.Decay(0.5f, 0.95f);
        Check(Math.Abs(g.Noise[g.Cell(64, 64)] - before * 0.5f) < 0.001f, "field decay");
    }

    private SimWorld MakeWorld(int n, ulong seed)
    {
        var defs = Defs(out _);
        var w = new SimWorld(Math.Max(n, 1), 128, 128, defs, seed);
        var rng = SimRng.Stream(seed, "spawn");
        for (int i = 0; i < n; i++)
            w.Store.Spawn(i % defs.Length, rng.NextFloat() * 127, rng.NextFloat() * 127,
                i < 64 ? SimTier.Active : SimTier.Nearby);
        w.Grid.Stamp(w.Grid.Noise, 64, 64, 10f, 10);
        return w;
    }

    private void Determinism()
    {
        var a = MakeWorld(200, 42); var b = MakeWorld(200, 42);
        for (int t = 0; t < 100; t++) { a.Tick(); b.Tick(); }
        bool same = true;
        for (int i = 0; i < 200; i++)
            if (a.Store.Creatures[i].X != b.Store.Creatures[i].X
                || a.Store.Creatures[i].Heading != b.Store.Creatures[i].Heading) same = false;
        Check(same, "same seed + ticks = identical state (100 ticks, 200 creatures)");
    }

    private void Bench()
    {
        const int N = 1000, Ticks = 200;
        var w = MakeWorld(N, 7);
        for (int t = 0; t < 20; t++) w.Tick(); // warmup/JIT
        var sw = new Stopwatch();
        long alloc0 = GC.GetAllocatedBytesForCurrentThread();
        sw.Start();
        for (int t = 0; t < Ticks; t++) w.Tick();
        sw.Stop();
        long alloc = GC.GetAllocatedBytesForCurrentThread() - alloc0;
        double structMs = sw.Elapsed.TotalMilliseconds / Ticks;
        GD.Print($"BENCH struct 1000: {structMs:F3} ms/tick, {alloc} B alloc over {Ticks} ticks");
        Check(alloc == 0, "struct tick zero allocations");
        Check(structMs < 2.5, $"struct 1000 under 2.5 ms sim budget ({structMs:F3})");

        var nodes = new SimNodeCreature[N];
        var rng = SimRng.Stream(7, "spawn");
        for (int i = 0; i < N; i++)
        {
            nodes[i] = new SimNodeCreature { NoiseField = w.Grid.Noise };
            AddChild(nodes[i]);
            nodes[i].Position = new Vector3(rng.NextFloat() * 127, 0, rng.NextFloat() * 127);
        }
        for (int t = 0; t < 20; t++) foreach (var n in nodes) n.Step(t % 2 == 0);
        alloc0 = GC.GetAllocatedBytesForCurrentThread();
        sw.Restart();
        for (int t = 0; t < Ticks; t++) foreach (var n in nodes) n.Step(t % 2 == 0);
        sw.Stop();
        alloc = GC.GetAllocatedBytesForCurrentThread() - alloc0;
        double nodeMs = sw.Elapsed.TotalMilliseconds / Ticks;
        GD.Print($"BENCH node   1000: {nodeMs:F3} ms/tick, {alloc} B alloc over {Ticks} ticks (excl. _Process/scene overhead)");
        GD.Print($"BENCH ratio node/struct: {nodeMs / Math.Max(structMs, 0.0001):F1}x");
        Check(nodeMs > structMs, "struct path faster than Node path");
        foreach (var n in nodes) n.QueueFree();
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;
using WorldStream;

// Cells come and go with the player, never the ground under anyone, and are as they were left.
public partial class WorldStreamTest : OpenWorldProbe
{
    private static int Count(Node node) => 1 + node.GetChildren(true).Sum(Count);

    protected override async Task Run()
    {
        var cells = World.Cells;
        Check("20 cells", cells.Cells.Count() == 20);
        await Until(() => cells.Cells.All(c => cells.PhaseOf(c) is CellStreamer.Phase.Here or CellStreamer.Phase.Away), 10f);
        Check("the cells round the start are there", new[] { new Vector2I(1, 1), new(1, 2), new(0, 1), new(2, 1) }.All(c => cells.PhaseOf(c) == CellStreamer.Phase.Here));
        Check("the far corner isn't, and shows its stand-in", cells.PhaseOf(new(3, 3)) == CellStreamer.Phase.Away && cells.GetNode<MeshInstance3D>("Far_3_3").Visible && !cells.GetNode<MeshInstance3D>("Far_1_1").Visible);
        Check("the player stands on the ground", Player.IsOnFloor() && Mathf.Abs(Me.Y) < 0.2f, $"{Me}");
        Check("tuned: small things have an end to their sight", cells.Root(new(1, 1)).FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Any(m => m.VisibilityRangeEnd > 0f) && cells.Root(new(1, 1)).HasNode("Occluders"));

        // What is small is drawn as two meshes, made of the cells as they are now
        var old = cells.Cells.Where(c => GD.Load<Mesh>($"{OpenWorld.Folder}/joined/ground_{c.X}_{c.Y}.res").GetMeta("from").AsString() != FileAccess.GetFileAsString($"{OpenWorld.Folder}/cells/cell_{c.X}_{c.Y}.tscn").Replace("\r", "").Md5Text()).ToArray();
        Check("the joined cells are up to date", old.Length == 0, old.Length == 0 ? "" : $"{string.Join(" ", old)}: run tools/open_world/join_cells.gd");
        var market = cells.Root(new(1, 1));
        Check("and stand in for their small things", market.HasNode("JoinedThings") && !market.GetNode<Node3D>("Barrel_6/Mesh").Visible && market.GetNode<Node3D>("CoffeeHouse/coffee_shop").Visible);
        int drawn = market.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Count(m => m.IsVisibleInTree());
        Check("fewer than 30 things left to draw in the market", drawn < 30, $"{drawn}");

        // One border, 20 times
        Player.GoTo(World.At(96f, 0.1f, 122f), 0f, 8);
        async Task Stand(float z) { Player.GlobalPosition = World.At(93f, 0.1f, z); await Frames(2); await Until(() => cells.Cells.All(c => cells.PhaseOf(c) is CellStreamer.Phase.Here or CellStreamer.Phase.Away), 10f); await Frames(30); }
        await Stand(122f); await Stand(134f); await Stand(122f);
        int before = Count(cells);
        string Each() => string.Join(" ", cells.Cells.Where(c => cells.Root(c) != null).Select(c => $"{c.X},{c.Y}:{Count(cells.Root(c))}"));
        string first = Each();
        for (int i = 0; i < 10; i++) { await Stand(134f); await Stand(122f); }
        int after = Count(cells);
        Check("20 crossings of one border leave the nodes as they were", before == after,  $"{before} -> {after}{(before == after ? "" : $"\n{first}\n{Each()}")}");

        // Far off and back, again and again, so that cells do come and go
        cells.ResetMeasure();
        int left = 0;
        void Went(Vector2I at, Node3D root) => left++;
        cells.Leaving += Went;
        for (int i = 0; i < 3; i++) { await Stand(20f); await Stand(236f); }
        await Stand(122f);
        cells.Leaving -= Went;
        Check("going from end to end takes cells out and leaves no node behind", left > 6 && Count(cells) == before, $"{left} left, {before} -> {Count(cells)}");

        // State
        Player.GoTo(World.At(236f, 0.1f, 236f), 0f, 8);
        cells.Settle(Player.GlobalPosition);
        await Frames(30);
        KeptDoor Door() => cells.Root(new(3, 3))?.GetNodeOrNull<KeptDoor>("HutDoor_1");
        KeptItem Loot() => cells.Root(new(3, 3))?.GetNodeOrNull<KeptItem>("Loot_1");
        KeptFoe Bandit() => cells.Root(new(3, 3))?.GetNodeOrNull<KeptFoe>("Bandit_1");
        Check("a door, something to take and a bandit are there", Door() is { Open: false } && Loot() is { Taken: false } && Bandit()?.Foe != null);
        Door().Use();
        Loot().Take();
        var foe = Bandit().Foe;
        foe.Combatant.Health = 1f;
        foe.Combatant.Take(new ParkourClasses.HitInfo { Damage = 500f, Source = Player.Classes.Self });
        await Frames(5);
        foe.Combatant.EndDowned(true, new ParkourClasses.HitInfo { Source = Player.Classes.Self });
        await Frames(30);
        Check("the bandit is beaten", !foe.Combatant.IsAlive);
        Player.GoTo(World.At(20f, 0.1f, 98f), 0f, 8);
        await Until(() => cells.PhaseOf(new(3, 3)) == CellStreamer.Phase.Away, 5f);
        Check("left behind, the cell goes", cells.PhaseOf(new(3, 3)) == CellStreamer.Phase.Away);
        await Frames(60);
        Check("the bandit's body goes with it", !IsInstanceValid(foe));
        Player.GoTo(World.At(236f, 0.1f, 236f), 0f, 8);
        await Until(() => cells.PhaseOf(new(3, 3)) == CellStreamer.Phase.Here, 5f);
        await Frames(20);
        Check("a jump across the map never drops the player", Me.Y > -0.3f, $"{Me}, ground waited for {cells.Forced}");
        Check("the door is open, the purse gone, the bandit gone", Door() is { Open: true } && Loot() is { Taken: true } && Bandit() is { Beaten: true, Foe: null });

        var kept = cells.Export();
        Check("and it can be saved", kept.Count >= 4 && kept["3,3/HutDoor_1"].AsBool());

        // The horse: through all 16 and back
        Player.GoTo(World.At(103f, 0.1f, 144f), 0f, 8);
        await Frames(30);
        World.Horse.GlobalPosition = World.At(100f, 0.1f, 146f);
        Check("on the horse", Player.GetOn(World.Horse));
        await Until(() => cells.Cells.All(c => cells.PhaseOf(c) is CellStreamer.Phase.Here or CellStreamer.Phase.Away), 10f);
        cells.ResetMeasure();
        var seen = new HashSet<Vector2I>();
        float low = 0f, worst = 0f;
        int over = 0;
        var paused = System.GC.GetTotalPauseDuration();
        var slow = new List<string>();
        string lastIn = "none";
        cells.Entered += (at, _) => lastIn = $"{at}";
        int gen0 = System.GC.CollectionCount(0);
        ulong was = Time.GetTicksUsec();
        void Watch()
        {
            seen.Add(cells.CellAt(Player.GlobalPosition));
            low = Mathf.Min(low, Local(World.Horse.GlobalPosition).Y);
            ulong now = Time.GetTicksUsec();
            float took = (now - was) / 1000f;
            if (took > 33f) { over++; if (slow.Count < 12) slow.Add($"{took:0} ms at {Me.X:0},{Me.Z:0}, last in {lastIn}, {(System.GC.GetTotalPauseDuration() - paused).TotalMilliseconds:0} of it garbage collection"); }
            paused = System.GC.GetTotalPauseDuration();
            (worst, was) = (Mathf.Max(worst, took), now);
        }
        Vector3 P(float x, float z) => new(x, 0f, z);
        Vector3[] way = [P(96, 126), P(96, 97), P(64.6f, 96), P(62.5f, 66), P(62, 58), P(64.6f, 66), P(64.6f, 95), P(28, 96), P(28, 134), P(28, 196), P(28, 218), P(62, 220), P(96, 216), P(96, 223.5f), P(126, 224), P(156, 224), P(192, 224), P(204, 222), P(202, 190), P(180, 172), P(182, 150), P(201.5f, 140), P(201.5f, 100), P(190, 96), P(188, 66), P(194, 56), P(201.5f, 30), P(204, 5), P(224, 4), P(224, 34), P(224, 68), P(226, 118), P(224, 130)];
        bool there = await GoBy(way, true, 4f, 25f, Watch);
        Check("ridden there", there);
        Check("on top of the cliff", World.Horse.GlobalPosition.Y > 25f && Mathf.Abs(Local(World.Horse.GlobalPosition).Y) < 0.5f, $"{Local(World.Horse.GlobalPosition)}");
        bool back = there && await GoBy(way.Reverse().ToArray(), true, 4f, 25f, Watch);
        Check("and back", back);
        seen.Add(new(1, 1));
        Check("through the cells, but for the castle hill's", seen.Count(c => c.Y >= 0) == 16, $"{seen.Count}, not {string.Join(" ", cells.Cells.Except(seen))}");
        Check("the horse never went through the ground", low > -0.3f, $"lowest {low:0.00}");
        Check("no step over 33 ms from streaming", cells.SlowestStep < 33f, $"slowest {cells.SlowestStep:0.0} ms, ground waited for {cells.Forced} times, slowest whole frame {worst:0.0} ms, no graphics card");
        GD.Print($"      {over} whole frames over 33 ms, {System.GC.CollectionCount(0) - gen0} collections: {string.Join("; ", slow)}");
        // Left standing far off, the horse keeps its cell
        Player.ThrowOff();
        var stable = cells.CellAt(World.Horse.GlobalPosition);
        Player.GoTo(World.At(236f, 0.1f, 236f), 0f, 8);
        await Frames(240);
        Check("the cell the mount stands in is held", cells.PhaseOf(stable) == CellStreamer.Phase.Here && stable != cells.CellAt(Player.GlobalPosition) && World.Horse.GlobalPosition.Y > -0.3f, $"{stable}");
    }
}

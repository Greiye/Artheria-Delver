using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using BuildingModule;
using Godot;
using ParkourClasses;

// Headless test of what comes down when its support goes, what it does to whoever is under it, and Chapter 1's floors.
// Run: godot --headless --fixed-fps 60 --path . res://tests/collapse_test.tscn
public partial class CollapseTest : Node
{
    private static readonly Vector3 Open = new(20f, 0f, 28f);

    private Node3D _scene;
    private DemoPlayer _player;
    private Building _made;
    private readonly List<BrokenBlock> _news = new();
    private int _failures, _landed;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Building.Rules = new();
        Building.AnyFalling += Falling;
        try
        {
            await Gate();
            await Span();
            await Weight();
            await Floating();
            await Off();
            await Things();
            await Line();
            await Crush();
            await Designs();
            await Tavern();
            await Paving();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        Building.AnyFalling -= Falling;
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Falling(Building building, FallingBlocks piece) { if (piece.Landed) _landed++; }

    private static string Cells(IEnumerable<(int X, int Y, int Z)> cells, int material = 1) => "\"cells\":[" + string.Join(",", cells.Select(c => $"[{c.X},{c.Y},{c.Z},{material}]")) + "]";
    private static IEnumerable<(int, int, int)> Block(int x0, int x1, int y0, int y1, int z0, int z1)
        => from x in Enumerable.Range(x0, x1 - x0) from y in Enumerable.Range(y0, y1 - y0) from z in Enumerable.Range(z0, z1 - z0) select (x, y, z);

    private async Task<Building> Put(string world, string more = "")
    {
        _made?.QueueFree();
        _made = new Building { Position = Open, MakeBody = BuildingWall.Of };
        _scene.AddChild(_made);
        _made.Show(BuildingFile.Parse("{\"format\":\"iron-sparrow-building\",\"version\":1,\"name\":\"T\",\"front\":\"-z\",\"world\":{\"format\":\"build-world\",\"version\":3,\"cell\":0.5,\"thin\":0.15,\"mats\":[\"wood\",\"stone\"]," + world + "}" + more + "}"));
        Listen(_made);
        await Frames(2);
        return _made;
    }

    private void Listen(Building building)
    {
        _news.Clear();
        _landed = 0;
        building.BlocksBroken += blocks => _news.AddRange(blocks);
    }

    // The middle of a cell of the file, in the world
    private static Vector3 At(Building b, float x, float y, float z) => b.ToGlobal(b.Data.Settled * (new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * 0.5f));
    private bool Solid(float x, float y, float z) => _made.IsSolidAt(At(_made, x, y, z));
    private int Fell => _news.Count(b => b.Fell);
    private static int InAir(Building b) => b.GetChildren().OfType<FallingBlocks>().Count();

    private async Task Gate()
    {
        // Two posts and a lintel
        var gate = await Put(Cells(Block(0, 1, 0, 4, 0, 1).Concat(Block(5, 6, 0, 4, 0, 1)).Concat(Block(0, 6, 4, 5, 0, 1))));
        gate.Hit(At(gate, 0, 0, 0), Vector3.Zero, 1e5f);
        await Frames(3);
        Check("A gate still stands on its other post", Fell == 0 && Solid(0, 3, 0) && Solid(2, 4, 0), $"{Fell} fell");
        gate.Hit(At(gate, 5, 1, 0), Vector3.Zero, 1e5f);
        await Frames(2);
        int air = InAir(gate);
        bool clear = !Solid(2, 4, 0) && !Solid(5, 3, 0) && Solid(5, 0, 0);
        await Until(() => InAir(gate) == 0, 200);
        Check("Without both it comes down in one piece, and shatters", Fell == 11 && air == 1 && clear && _landed == 1 && InAir(gate) == 0, $"{Fell} fell, {air} in the air, {_landed} landed");
        gate.Repair();
        await Frames(3);
        Check("Repaired, all of it is back", gate.Broken == 0 && Solid(0, 0, 0) && Solid(2, 4, 0), $"{gate.Broken} broken");
        Listen(gate);
        gate.Hit(At(gate, 5, 1, 0), Vector3.Zero, 1e5f);
        await Frames(3);
        Check("And holds as it did", Fell == 0, $"{Fell} fell");
    }

    private async Task Span()
    {
        // A floor of 12 m between two walls
        var hall = await Put(Cells(Block(0, 1, 0, 5, 0, 4).Concat(Block(23, 24, 0, 5, 0, 4)).Concat(Block(0, 24, 5, 6, 0, 4))));
        gate(11, 5);
        await Frames(3);
        Check("A hole in the middle of a wide floor brings nothing down", Fell == 0, $"{Fell} fell");
        for (int z = 0; z < 4; z++) for (int y = 0; y < 5; y++) hall.Hit(At(hall, 23, y, z), Vector3.Zero, 1e5f);
        await Frames(3);
        int stands = Enumerable.Range(0, 24).TakeWhile(x => Solid(x, 5, 2)).Count();
        Check("With one wall gone, the far part falls and what is near the other stays", stands is > 6 and < 18 && !Solid(22, 5, 1), $"{stands * 0.5f:0.0} m of 12 stand, {Fell} fell");
        void gate(int x, int y) => hall.Hit(At(hall, x, y, 1), Vector3.Zero, 1e5f);
    }

    private async Task Weight()
    {
        // Four posts of 0.5 m in a row under a roof of stone blocks, 16 m by 2 m and so many blocks thick
        async Task<(int Posts, int Frames, float Load, float Most)> Lose(int thick, int post)
        {
            var hall = await Put(Cells(Block(0, 24, 6, 6 + thick, 0, 5))[..^1] + "," + string.Join(",", new[] { 3, 9, 14, 20 }.SelectMany(x => Enumerable.Range(0, 6).Select(y => $"[{x},{y},2,{post}]"))) + "]");
            var (load, most) = hall.LoadAt(At(hall, 9, 0, 2));
            hall.Hit(At(hall, 9, 2, 2), Vector3.Zero, 1e6f);
            int frames = 0;
            for (int still = 0, was = 0; still < 60 && frames < 600; frames++) { await Frames(1); still = hall.Broken == was && InAir(hall) == 0 ? still + 1 : 0; was = hall.Broken; }
            return (new[] { 3, 9, 14, 20 }.Count(x => Solid(x, 2, 2)), frames, load, most);
        }
        var light = await Lose(1, 1);
        Check("With a light roof the other pillars hold", light.Posts == 3 && Solid(20, 6, 2), $"{light.Posts} of 3 stand, it carried {light.Load:0.0} of {light.Most:0} t");
        var heavy = await Lose(5, 0);
        Check("Under a heavy one they give way in turn, and all of it comes down", heavy.Posts == 0 && !Solid(20, 6, 2) && heavy.Frames > 60, $"{heavy.Posts} stand, it carried {heavy.Load:0.0} of {heavy.Most:0} t, over {heavy.Frames / 60f:0.0} s");
    }

    private async Task Floating()
    {
        // Made hanging in the air, over a post on the ground
        var odd = await Put(Cells(Block(0, 1, 0, 2, 0, 1).Concat(Block(4, 10, 6, 7, 0, 1))));
        odd.Hit(At(odd, 6, 6, 0), Vector3.Zero, 1e5f);
        await Frames(3);
        Check("What was built in the air stays there", Fell == 0 && Solid(5, 6, 0) && Solid(9, 6, 0), $"{Fell} fell");
    }

    private async Task Off()
    {
        var post = await Put(Cells(Block(0, 1, 0, 8, 0, 1)));
        Building.Rules.Collapse = false;
        post.Hit(At(post, 0, 2, 0), Vector3.Zero, 1e5f);
        await Frames(3);
        bool stayed = Fell == 0 && Solid(0, 7, 0);
        Building.Rules.Collapse = true;
        post.Hit(At(post, 0, 7, 0), Vector3.Zero, 1e5f);
        await Frames(3);
        Check("The option leaves them hanging; back on, the next blow brings them down", stayed && Fell == 4 && Solid(0, 1, 0) && !Solid(0, 5, 0), $"{Fell} fell");
    }

    private async Task Things()
    {
        // A crate and a baked table (top, two legs, one solid) on a wooden landing over a stone post
        const string fittings = ",\"fittings\":{\"colors\":[\"#884422\"],\"parts\":[[\"b\",0,0,2,3.7,1,0,0,0,1,0.8,0.1,0.6],[\"b\",0,0,1.7,3.35,1,0,0,0,1,0.1,0.7,0.1],[\"b\",0,0,2.3,3.35,1,0,0,0,1,0.1,0.7,0.1]],\"solids\":[[2,3.4,1,0.8,0.8,0.6,0]]}";
        var made = await Put(Cells(Block(2, 3, 0, 5, 1, 2).Concat(Block(0, 6, 5, 6, 0, 4))) + ",\"decor\":[{\"type\":\"propCrate\",\"pos\":{\"x\":0.6,\"y\":3,\"z\":1},\"yaw\":0}]", fittings);
        int Shapes() => made.GetChildren().OfType<StaticBody3D>().Sum(b => b.GetChildCount());
        made.Hit(At(made, 0, 5, 3), Vector3.Zero, 1e5f);
        await Frames(3);
        bool stood = Fell == 0;
        made.Hit(At(made, 2, 0, 1), Vector3.Zero, 1e5f);
        await Frames(4);
        var piece = made.GetChildren().OfType<FallingBlocks>().FirstOrDefault();
        string what = string.Join(", ", _news.Where(b => b.Fell && b.Part != "block").Select(b => b.Part));
        Check("A crate and a table come down with their floor", stood && _news.Count(b => b.Part == "propCrate") == 1 && _news.Count(b => b.Part == "furniture") == 1 && Shapes() == 0 && piece != null, $"{what}, {Shapes()} shapes left");
        Check("The crate's own model falls with them", piece != null && piece.GetChildren().Any(c => c is not MeshInstance3D { Mesh: ArrayMesh, Transform: var t } || t != Transform3D.Identity), $"{piece?.GetChildCount()} parts");
        await Until(() => InAir(made) == 0, 200);
        made.Repair();
        await Frames(3);
        Check("And stand on it again when it is repaired", Shapes() == made.Data.Solids.Count + 2, $"{Shapes()} shapes");
    }

    private async Task Line()
    {
        _made?.QueueFree();
        _made = null;
        var yard = _scene.FindChildren("Yard", "", true, false).OfType<Building>().First();
        int Lines() => yard.GetChildren().OfType<ParkourMovement.ZipLine>().Count();
        int had = Lines();
        var cable = yard.Data.Visuals.First(v => v.Part == "zipLine");
        yard.Hit(yard.ToGlobal(cable.At.Origin), Vector3.Zero, 1e6f);
        await Frames(3);
        int cut = Lines();
        yard.Repair();
        await Frames(3);
        Check("A cut zip line can't be ridden, a repaired one can", had > 0 && cut == had - 1 && Lines() == had, $"{had}, {cut}, {Lines()}");
    }

    private async Task Crush()
    {
        // 2 x 2 m of stone slab, 4 m up, and the player under it
        async Task<float> Under(float aside)
        {
            _player.Classes.Self.Health = 100f;
            var made = await Put(Cells(Block(6, 7, 0, 8, 1, 2).Concat(Block(0, 7, 8, 9, 0, 4))));
            (_player.GlobalPosition, _player.Velocity) = (At(made, 2 + aside, 0, 1.5f) with { Y = 0.05f }, Vector3.Zero);
            await Frames(5);
            made.Hit(At(made, 6, 0, 1), Vector3.Zero, 1e5f);
            made.Hit(At(made, 6, 6, 1), Vector3.Zero, 1e5f);
            await Frames(3);
            await Until(() => InAir(made) == 0, 200);
            await Frames(2);
            return 100f - _player.Classes.Self.Health;
        }
        _player.UseClass("Fighter");
        await Frames(5);
        float under = await Under(0f), beside = await Under(-8f);
        Check("Whoever is under it is hurt, once, and nobody beside it", under is > 20f and <= 100f && beside == 0f, $"{under:0} and {beside:0} health");
        _player.Classes.Self.Health = 100f;
        _player.UseClass("");
    }

    // No building of ours is so made that breaking what bears nothing brings the rest down
    private async Task Designs()
    {
        foreach (string name in new[] { "castle", "machine-hall", "parkour-yard", "trap-hall", "vault", "tavern" })
        {
            _made?.QueueFree();
            _made = new Building { Position = new Vector3(0f, 0f, 300f), MakeBody = BuildingWall.Of };
            _scene.AddChild(_made);
            _made.Load($"res://demo/buildings/{name}.building.json");
            Listen(_made);
            await Frames(2);
            float strain = 0f, most = 0f;
            foreach (var solid in _made.Data.Solids)
            {
                var (load, bears) = _made.LoadAt(_made.ToGlobal(solid.At.Origin with { Y = solid.At.Origin.Y - solid.Size.Y * 0.5f + 0.2f }));
                if (bears > 0f && !float.IsInfinity(bears)) (strain, most) = (Mathf.Max(strain, load / bears), Mathf.Max(most, load));
            }
            GD.Print($"  {name}: at most {most:0.0} t on a block, {strain * 100f:0}% of what it takes");
            // One block here and there, far enough apart
            var random = new Random(5);
            int hit = 0, worst = 0;
            foreach (var solid in _made.Data.Solids.OrderBy(_ => random.Next()).Take(12))
            {
                int before = Fell;
                _made.Hit(_made.ToGlobal(solid.At.Origin), Vector3.Zero, 1e5f);
                _made.FinishNow();
                hit++;
                if (Fell - before > 10) GD.Print($"  {solid.Part} {solid.Size} at {solid.At.Origin}: {string.Join(", ", _news.Skip(_news.Count - Fell + before).GroupBy(b => $"{b.Part} {b.Material}").Select(g => $"{g.Count()} {g.Key}"))}");
                worst = Math.Max(worst, Fell - before);
                await Frames(1);
            }
            Check($"Single holes don't ruin the {name}", worst < Math.Max(30, _made.Data.Solids.Sum(b => b.Size.X * b.Size.Y * b.Size.Z) / 0.125f * 0.01f), $"{hit} holes, {Fell} fell, {worst} at most from one");
        }
    }

    private async Task Tavern()
    {
        _made.Repair();
        Listen(_made);
        await Frames(3);
        // The whole ground floor's walls, a metre up
        Vector3 size = _made.Data.Size;
        var watch = Stopwatch.StartNew();
        for (float x = -size.X * 0.5f; x <= size.X * 0.5f; x += 1f) for (float z = -size.Z * 0.5f; z <= size.Z * 0.5f; z += 1f) _made.Damage(_made.ToGlobal(new Vector3(x, 1.25f, z)), 1e5f, 0.8f);
        double hits = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        _made.FinishNow();
        double ms = watch.Elapsed.TotalMilliseconds;
        int pieces = InAir(_made);
        await Frames(2);
        await Until(() => InAir(_made) == 0, 300);
        GD.Print($"PERF tavern levelled: {_news.Count - Fell} hit in {hits:0} ms, {Fell} fell as {pieces} pieces in {ms:0} ms");
        Check("Cut off at the ground floor, the tavern comes down", Fell > 5000 && InAir(_made) == 0 && ms < 1500, $"{Fell} fell, {_made.Broken} broken, {ms:0} ms");
        var up = _made.Data.Fittings.Select((f, i) => (f, i)).Where(p => p.f.At.Origin.Y > 3f).ToList();
        int left = up.Count(p => _made.IsFittingUp(p.i));
        foreach (var g in up.Where(p => _made.IsFittingUp(p.i)).GroupBy(p => (p.f.Shape, p.f.Color.ToHtml(), string.Join("x", p.f.Dims.Select(d => d.ToString("0.00"))))).Take(12)) GD.Print($"  {g.Key} x{g.Count()} at {string.Join(" ", g.Take(3).Select(p => p.f.At.Origin))}");
        Check("No furniture from upstairs is left in the air", up.Count > 50 && left == 0, $"{left} of {up.Count} shapes");
        _made.Repair();
        await Frames(3);
        Listen(_made);

        // Its cost in a fight: one block at a time
        var random = new Random(4);
        double worst = 0, total = 0;
        var solids = _made.Data.Solids;
        _made.Hit(_made.ToGlobal(solids[0].At.Origin), Vector3.Zero, 25f);
        watch.Restart();
        _made.Hit(_made.ToGlobal(solids[0].At.Origin), Vector3.Zero, 1e5f);
        _made.FinishNow();
        double first = watch.Elapsed.TotalMilliseconds;
        for (int i = 0; i < 100; i++)
        {
            var solid = solids[random.Next(solids.Count)];
            Vector3 at = _made.ToGlobal(solid.At * ((new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) - Vector3.One * 0.5f) * solid.Size));
            watch.Restart();
            _made.Hit(at, Vector3.Zero, 1e5f);
            _made.FinishNow();
            double took = watch.Elapsed.TotalMilliseconds;
            (worst, total) = (Math.Max(worst, took), total + took);
            await Frames(1);
        }
        GD.Print($"PERF tavern: first break {first:0.0} ms with its frame made at once, then {total / 100:0.00} ms on average, {worst:0.00} at worst, {Fell} fell");
        Check("Breaking blocks stays cheap", total / 100 < 8 && worst < 80, $"{total / 100:0.0} ms, {worst:0.0} at worst");
        _made.QueueFree();
        _made = null;
        await Frames(2);
    }

    private async Task Paving()
    {
        var chapter = Chapter1.Open(_player, 3);
        await Frames(30);
        chapter.Shot?.End();
        await Frames(5);
        Vector3 World(float x, float y, float z) => chapter.GlobalPosition + new Vector3(x, y, z);
        var floors = GetTree().GetNodesInGroup("stone_floors").OfType<StoneFloor>().ToList();
        Vector3 spot = World(0f, -12f, 8f);
        GodotObject Below(Vector3 from, out Vector3 at)
        {
            var hit = _scene.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from + Vector3.Up, from + Vector3.Down * 8f, 1));
            at = hit.Count > 0 ? hit["position"].AsVector3() : default;
            return hit.Count > 0 ? hit["collider"].AsGodotObject() : null;
        }
        var floor = Below(spot, out Vector3 top) as StoneFloor;
        Check("The dungeon's paving is made of flagstones", floors.Count == 10 && floor is { Broken: 0 } && Mathf.Abs(top.Y - spot.Y) < 0.01f, $"{floors.Count} floors, {floors.Sum(f => f.Count)} flagstones");
        if (floor == null) return;
        (_player.GlobalPosition, _player.Velocity) = (spot + Vector3.Up * 0.05f, Vector3.Zero);
        await Frames(10);
        int blows = 0, broke = 0;
        Vector3 said = default;
        void Heard(Vector3 at, float reach) { broke++; said = at; }
        StoneFloor.Broke += Heard;
        for (; blows < 100 && floor.Broken == 0; blows++) floor.TakeHit(45f, spot, Vector3.Down);
        Check("One takes as long as a block of stone wall", blows is > 20 and < 40, $"{blows} hammer blows");
        await Frames(40);
        Check("The player drops a metre, onto rock", _player.IsOnFloor() && Mathf.Abs(_player.GlobalPosition.Y - spot.Y + 1f) < 0.1f && broke == 1 && said.DistanceTo(spot) < 1.8f, $"{_player.GlobalPosition.Y - spot.Y:0.00} m");
        bool beside = Below(spot + new Vector3(2.4f, 0f, 0f), out Vector3 next) == floor && Mathf.Abs(next.Y - spot.Y) < 0.01f;
        Check("The flagstones beside it are whole", beside && floor.HealthAt(spot + new Vector3(2.4f, 0f, 0f)) == 1f, $"{next.Y - spot.Y:0.00}");
        // Out again
        _player.Rotation = Vector3.Zero;
        Input.ActionPress("forward");
        bool up = false;
        for (int i = 0; i < 12 && !up; i++) { Input.ActionPress("jump"); await Frames(3); Input.ActionRelease("jump"); up = await Until(() => _player.IsOnFloor() && _player.GlobalPosition.Y > spot.Y - 0.1f, 40); }
        Input.ActionRelease("forward");
        Check("And can climb out", up, $"{_player.GlobalPosition.Y - spot.Y:0.00} m");
        floor.TakeBlast(spot + Vector3.Up, 6f, 1e5f, 7f, default);
        await Frames(3);
        var post = chapter.GetChildren().OfType<Node3D>().First(n => n.SceneFilePath.EndsWith("ruin-pedestal.glb") && n.Position.IsEqualApprox(new Vector3(3f, n.Position.Y, 9f)));
        await Frames(40);
        float low = post.Position.Y;
        Check("What stood there is down in the hole", Mathf.Abs(low + 13f) < 0.02f, $"{low:0.00}");
        Check("A blast takes out many at once", floor.Broken > 8, $"{floor.Broken} of {floor.Count}");
        (_player.GlobalPosition, _player.Velocity) = (spot + new Vector3(0f, -0.95f, 0f), Vector3.Zero);
        await Frames(10);
        int mended = 0;
        void Whole() => mended++;
        StoneFloor.Mended += Whole;
        StoneFloor.Mend(chapter);
        await Frames(30);
        Check("Back at the last safe spot the floor is whole, and nobody is stuck in it", mended == 1 && floors.All(f => f.Broken == 0) && Mathf.Abs(post.Position.Y + 12f) < 0.02f && _player.GlobalPosition.Y > spot.Y - 0.05f && _player.IsOnFloor(), $"{_player.GlobalPosition.Y - spot.Y:0.00} m");
        StoneFloor.Broke -= Heard;
        StoneFloor.Mended -= Whole;
        chapter.QueueFree();
        await Frames(3);
    }

    private async Task<bool> Until(Func<bool> done, int frames)
    {
        for (int i = 0; i < frames && !done(); i++) await Frames(1);
        return done();
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}

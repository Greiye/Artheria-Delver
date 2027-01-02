using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using BuildingModule;
using Godot;
using ParkourClasses;

// Headless test of the health of blocks: what each blow does to each material, the holes it leaves, and every way the player has of making them.
// Run: godot --headless --fixed-fps 60 --path . res://tests/block_hp_test.tscn
public partial class BlockHpTest : Node
{
    private const string Head = "{\"format\":\"build-world\",\"version\":3,\"cell\":0.5,\"thin\":0.15,\"mats\":[\"wood\",\"stone\",\"iron\",\"thatch\",\"brick\"],";
    private static readonly Vector3 Open = new(20f, 0f, 28f);

    private Node3D _scene;
    private DemoPlayer _player;
    private Building _made;
    private int _failures;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        _player.Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Building.Rules = Soft();
        try
        {
            await Holes();
            await Turned();
            await Strengths();
            await Pieces();
            await Props();
            await Blasts();
            await Switches();
            await Weapons();
            await Blows();
            await Holding();
            await Tavern();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Walls as weak as furniture: most checks are about holes, not about how long one takes
    private static BuildingRules Soft() => new() { Toughness = 1f / BuildingStrength.Bearing };

    // --- building something to hit

    private static string Slab(int wide, int high, int material, int deep = 1, string paint = "")
        => "\"cells\":[" + string.Join(",", from x in Enumerable.Range(0, wide) from y in Enumerable.Range(0, high) from z in Enumerable.Range(0, deep) select $"[{x},{y},{z},{material}{(x == 0 ? paint : "")}]") + "]";

    private static string Thin(int long_, int high, int axis, int material, int up = 0)
        => "\"walls\":[" + string.Join(",", from i in Enumerable.Range(0, long_) from y in Enumerable.Range(0, high) select axis == 0 ? $"[{i},{y + up},0,0,{material}]" : $"[0,{y + up},{i},1,{material}]") + "]";

    private async Task<Building> Put(string world, Vector3 at, string front = "-z")
    {
        _made?.QueueFree();
        _made = new Building { Position = at, MakeBody = BuildingWall.Of };
        _scene.AddChild(_made);
        _made.Show(BuildingFile.Parse($"{{\"format\":\"iron-sparrow-building\",\"version\":1,\"name\":\"T\",\"front\":\"{front}\",\"world\":{Head}{world}}}}}"));
        await Frames(2);
        return _made;
    }

    private GodotObject Ray(Vector3 from, Vector3 to, out Vector3 at)
    {
        var hit = _scene.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to));
        at = hit.Count > 0 ? hit["position"].AsVector3() : to;
        return hit.Count > 0 ? hit["collider"].AsGodotObject() : null;
    }

    // The collision, measured by its shapes
    private static float Bulk(Building building) => building.GetChildren().OfType<StaticBody3D>().SelectMany(b => b.GetChildren().OfType<CollisionShape3D>())
        .Sum(s => s.Shape switch { BoxShape3D b => b.Size.X * b.Size.Y * b.Size.Z, CylinderShape3D c => Mathf.Pi * c.Radius * c.Radius * c.Height, _ => 0f });

    // What is drawn, by the area of its triangles
    private static float Skin(Building building)
    {
        float area = 0f;
        foreach (var mesh in building.GetChildren().OfType<MeshInstance3D>().Where(m => m.Mesh is ArrayMesh && m.CastShadow == GeometryInstance3D.ShadowCastingSetting.On))
        {
            var arrays = mesh.Mesh.SurfaceGetArrays(0);
            var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            for (int i = 0; i < index.Length; i += 3) area += (points[index[i + 1]] - points[index[i]]).Cross(points[index[i + 2]] - points[index[i]]).Length() * 0.5f;
        }
        return area;
    }

    private static int Blows(Building building, Vector3 at, Vector3 way, float damage, BuildingBlow blow = BuildingBlow.Blunt, int most = 200)
    {
        for (int i = 1; i <= most; i++) if (building.Hit(at, way, damage, blow)) return i;
        return 0;
    }

    // --- the checks

    private async Task Holes()
    {
        var wall = await Put(Slab(8, 6, 1), Open);
        Vector3 face = Open + new Vector3(0.25f, 1.25f, -0.25f);        // the third row up
        float bulk = Bulk(wall), skin = Skin(wall);
        Check("A block starts whole", wall.HealthAt(face, Vector3.Back) == 1f && wall.Broken == 0 && wall.Cracked == 0, $"{wall.HealthAt(face, Vector3.Back)}");
        wall.Hit(face, Vector3.Back, 96f);
        await Frames(2);
        Check("Half its health gone leaves it cracked but solid", Near(wall.HealthAt(face, Vector3.Back), 0.5f) && wall.Cracked == 1 && Near(Bulk(wall), bulk) && Ray(face + Vector3.Forward, face + Vector3.Back, out _) is BuildingWall, $"{wall.HealthAt(face, Vector3.Back):0.00} left");
        bool next = wall.HealthAt(face + Vector3.Right * 0.5f, Vector3.Back) == 1f;
        IReadOnlyList<BrokenBlock> news = null;
        wall.BlocksBroken += blocks => news = blocks;
        bool broke = wall.Hit(face, Vector3.Back, 96f);
        await Frames(2);
        Check("The other half breaks that one block and no other", broke && next && wall.Broken == 1 && wall.Cracked == 0 && Near(Bulk(wall), bulk - 0.125f), $"{bulk:0.000} m3 to {Bulk(wall):0.000}");
        Check("It says which", news is { Count: 1 } && news[0].Material == "stone" && news[0].At.DistanceTo(Open + new Vector3(0.25f, 1.25f, 0f)) < 0.01f, news == null ? "nothing" : $"{news[0]}");
        Check("One can see and shoot through the hole", Ray(face + Vector3.Forward, face + Vector3.Back, out _) == null && !wall.IsSolidAt(face, Vector3.Back), "nothing in the way");
        bool round = new[] { Vector3.Left, Vector3.Right, Vector3.Up, Vector3.Down }.All(d => Ray(face + d * 0.5f + Vector3.Forward, face + d * 0.5f + Vector3.Back, out _) is BuildingWall);
        Check("The blocks round it still stand", round, "four of them");
        Check("The hole is drawn too", Skin(wall) > skin, $"{skin:0.0} to {Skin(wall):0.0} m2");
        // All of it, in any order
        var random = new Random(3);
        foreach (var (x, y) in (from x in Enumerable.Range(0, 8) from y in Enumerable.Range(0, 6) select (x, y)).OrderBy(_ => random.Next()))
        {
            wall.Hit(Open + new Vector3(x * 0.5f - 1.75f, y * 0.5f + 0.25f, -0.25f), Vector3.Back, 1000f);
            if (random.Next(3) == 0) await Frames(1);
        }
        await Frames(2);
        Check("Every block of it can go", wall.Broken == 48 && Bulk(wall) == 0f && Skin(wall) == 0f, $"{wall.Broken} broken, {Bulk(wall):0.000} m3 left");
        wall.Repair();
        await Frames(2);
        Check("Repaired, it is as it was", wall.Broken == 0 && Near(Bulk(wall), bulk) && Near(Skin(wall), skin), $"{Bulk(wall):0.000} m3");
    }

    private async Task Turned()
    {
        int right = 0;
        foreach (string front in new[] { "-z", "+x", "+z", "-x" })
            foreach (int axis in new[] { 0, 1 })
            {
                // Blocks with a thin wall on top, so that the two could be taken for each other
                var wall = await Put(Slab(6, 4, 1, 2, ",\"#ff0000\"") + "," + Thin(4, 4, axis, 1, 4), Open, front);
                float bulk = Bulk(wall);
                bool good = true;
                foreach (var solid in wall.Data.Solids)
                {
                    Vector3 at = wall.ToGlobal(solid.At * (solid.Size * 0.5f - Vector3.One * 0.05f));
                    float before = Bulk(wall);
                    good &= wall.Hit(at, Vector3.Zero, 5000f);
                    await Frames(2);
                    float gone = before - Bulk(wall);
                    good &= Near(gone, 0.125f, 0.002f) || Near(gone, 0.0375f, 0.002f);
                }
                good &= wall.Broken == wall.Data.Solids.Count;
                if (good) right++;
            }
        Check("The right block goes whichever way the building is turned", right == 8, $"{right} of 8");
    }

    private async Task Strengths()
    {
        Building.Rules = new();
        var blows = new Dictionary<string, (int Hammer, int Fist, int Knife)>();
        foreach (var (name, material) in new[] { ("wood", 0), ("stone", 1), ("iron", 2), ("thatch", 3), ("brick", 4) })
        {
            int[] n = new int[3];
            foreach (var (i, damage, blow) in new[] { (0, 45f, BuildingBlow.Blunt), (1, 10f, BuildingBlow.Blunt), (2, 30f, BuildingBlow.Cut) })
                n[i] = Blows(await Put(Slab(3, 3, material), Open), Open + new Vector3(0f, 0.75f, -0.25f), Vector3.Back, damage, blow);
            blows[name] = (n[0], n[1], n[2]);
        }
        string all = string.Join("; ", blows.Select(b => $"{b.Key} {b.Value.Hammer}/{b.Value.Fist}/{b.Value.Knife}"));
        Check("The harder the material, the more hammer blows", blows["thatch"].Hammer < blows["wood"].Hammer && blows["wood"].Hammer < blows["brick"].Hammer && blows["brick"].Hammer < blows["stone"].Hammer && blows["stone"].Hammer < blows["iron"].Hammer, $"hammer/fist/knife: {all}");
        Check("Walls take many blows, furniture few", blows["wood"].Hammer >= 6 && blows["stone"].Hammer >= 20 && BuildingStrength.Of("wood").HealthOf(Vector3.One * 0.5f, "block") > 4f * BuildingStrength.Of("wood").HealthOf(Vector3.One * 0.5f, "propCrate"), all);
        Check("Fists and knives get through wood, never through stone", blows["wood"].Fist > 0 && blows["wood"].Knife > 0 && blows["stone"].Fist == 0 && blows["stone"].Knife == 0, all);
        Building.Rules = Soft();
    }

    private async Task Pieces()
    {
        // Three poles on end, a floor, stairs and a round tower
        var made = await Put("\"pieces\":[[1,\"pole\",0,0,1,0,0],[2,\"pole\",0,0,3,0,0],[3,\"pole\",0,0,5,0,0],[4,\"floor\",0,4,0.1,0,0.7],[5,\"stairs\",0,8,1,0,0],[6,\"roundTower\",1,14,1.5,0,0]]", Open);
        float bulk = Bulk(made);
        var pole = made.Data.Solids.First(s => s.Part == "pole");
        Vector3 middle = made.ToGlobal(pole.At.Origin);
        made.Hit(middle, Vector3.Zero, 5000f);
        await Frames(2);
        bool gap = Ray(middle + Vector3.Forward, middle + Vector3.Back, out _) == null;
        bool ends = new[] { 2f, -2f }.All(y => Ray(middle + new Vector3(0f, y, -1f), middle + new Vector3(0f, y, 1f), out _) is BuildingWall);
        Check("Of poles joined end to end, only the one that was hit goes", made.Data.Solids.Count == 4 && gap && ends && Near(bulk - Bulk(made), 0.08f, 0.002f), $"gap {gap}, both ends {ends}, {bulk - Bulk(made):0.000} m3");
        foreach (string part in new[] { "floor", "stairs", "roundTower" })
        {
            var piece = made.Data.Solids.First(s => s.Part == part);
            int blows = Blows(made, made.ToGlobal(piece.At.Origin), Vector3.Zero, 45f);
            await Frames(2);
            Check($"A {part} breaks as one piece", blows > 1 && !made.IsSolidAt(made.ToGlobal(piece.At.Origin)), $"{blows} hammer blows");
        }
        for (int i = 0; i < 2; i++) made.Hit(middle + Vector3.Up * (i * 4f - 2f), Vector3.Zero, 5000f);
        await Frames(2);
        Check("Nothing of them is left", Bulk(made) < 0.001f && Skin(made) == 0f, $"{Bulk(made):0.000} m3");
    }

    private async Task Props()
    {
        var made = await Put(Slab(8, 1, 1, 8) + ",\"decor\":[{\"type\":\"propBarrel\",\"pos\":{\"x\":1.25,\"y\":0.5,\"z\":1.25},\"yaw\":0},{\"type\":\"propCrate\",\"pos\":{\"x\":3,\"y\":0.5,\"z\":3},\"yaw\":0}]", Open);
        Vector3 barrel = made.ToGlobal(made.Data.Props[0].At.Origin) + Vector3.Up * 0.25f, crate = made.ToGlobal(made.Data.Props[1].At.Origin) + Vector3.Up * 0.3f;
        int nodes = made.GetChildren().OfType<Node3D>().Count(n => n is not StaticBody3D and not CpuParticles3D && n.Visible);
        int blows = Blows(made, barrel, Vector3.Down, 45f);
        await Frames(3);
        int left = made.GetChildren().OfType<Node3D>().Count(n => n is not StaticBody3D and not CpuParticles3D && n.Visible);
        Check("A barrel of the building breaks, model and all", blows is > 0 and < 5 && left == nodes - 1 && Ray(barrel + Vector3.Left, barrel + Vector3.Right, out _) == null && Ray(crate + Vector3.Left * 2f, crate, out _) is BuildingWall, $"{blows} blows, {nodes} to {left} nodes");
    }

    private async Task Blasts()
    {
        var wall = await Put(Slab(20, 8, 0), Open);
        Vector3 at = Open + new Vector3(0f, 2f, -0.4f);
        int broke = wall.Damage(at, 100f, 1.2f);
        await Frames(2);
        bool middle = Ray(at + Vector3.Forward, at + Vector3.Back * 2f, out _) == null, far = Ray(at + new Vector3(3f, 0f, -1f), at + new Vector3(3f, 0f, 2f), out _) is BuildingWall;
        Check("A blast makes one round hole", broke is > 4 and < 24 && middle && far && wall.Broken == broke, $"{broke} blocks");
        wall.Repair();
        await Frames(1);
        broke = wall.Damage(at, 100f, 1.2f, above: at.Y - 0.05f);
        Check("And spares what is under it, if told to", broke > 0 && wall.IsSolidAt(at + new Vector3(0.1f, -0.3f, 0.2f)), $"{broke} blocks");
    }

    private async Task Switches()
    {
        var wall = await Put(Slab(3, 3, 0), Open);
        Vector3 at = Open + new Vector3(0f, 0.75f, -0.25f);
        Building.Rules.Breakable = false;
        bool none = !wall.Hit(at, Vector3.Back, 5000f) && wall.Damage(at, 5000f, 2f) == 0 && wall.Cracked == 0;
        Building.Rules = new() { Toughness = 0.6f };
        int tough = Blows(wall, at, Vector3.Back, 45f);
        Building.Rules = Soft();
        wall = await Put(Slab(3, 3, 0), Open);
        int usual = Blows(wall, at, Vector3.Back, 45f);
        Check("The options turn it off and make it tougher", none && tough > usual * 2, $"{usual} blows, {tough} at three times that");
    }

    // With what the player carries, on the wall in front of them
    private async Task<Building> Facing(int material, float away = 1f)
    {
        foreach (var action in new[] { "attack", "aim", "forward" }) Input.ActionRelease(action);
        _player.UseClass("");
        _player.Weapons.Draw(ParkourWeapons.Weapon.None);
        _made?.QueueFree();
        _made = null;
        await Frames(2);
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open + Vector3.Up * 0.05f, Vector3.Zero);
        _player.Motor.CancelAll();
        _player.Camera.ResetPitch();
        var wall = await Put(Slab(16, 8, material), Open + Vector3.Forward * (away + 0.25f));
        await Frames(10);
        return wall;
    }

    private async Task Weapons()
    {
        foreach (var (weapon, action, material) in new[] { ("hammer", "hammer", 1), ("pistol", "pistol", 0), ("knife", "knife", 0) })
        {
            var wall = await Facing(material);
            await Tap(action);
            await Frames(25);
            int blows = 0;
            Vector3? hole = null;
            wall.BlocksBroken += b => hole = b[0].At;
            for (; blows < 25 && wall.Broken == 0; blows++) { await Tap("attack"); await Frames(50); }
            Check($"The {weapon} gets through {(material == 1 ? "stone" : "wood")}", wall.Broken > 0 && hole is { } h && Mathf.Abs(h.X - Open.X) < 0.8f, $"{blows} blows, {(hole is { } at ? $"{at.X - Open.X:0.0} m aside at {at.Y:0.0} m" : "none")}, {wall.Cracked} cracked");
        }

        // A thrown knife has to stay in a wall that lasts, as something to climb by
        var stone = await Facing(1, 5f);
        int holds = 0, broken = 0;
        foreach (int material in new[] { 1, 0 })
        {
            var wall = material == 1 ? stone : await Facing(0, 5f);
            _player.Weapons.InfiniteKnives = true;
            await Tap("knife");
            await Frames(25);
            for (int i = 0; i < 10 && wall.Broken == 0; i++)
            {
                Input.ActionPress("aim"); await Frames(12);
                await Tap("attack"); await Frames(60);
                Input.ActionRelease("aim"); await Frames(6);
                var stuck = _scene.GetTree().Root.FindChildren("*", "Node3D", true, false).OfType<ParkourWeapons.ThrownKnife>().Where(k => k.IsStuck).ToList();
                if (material == 1) holds = stuck.Count(k => k.Hold != null);
                else broken = Mathf.Max(broken, wall.Broken);
            }
        }
        Check("Knives thrown at stone hold in it as handholds", holds > 0 && stone.Broken == 0, $"{holds} held");
        Check("Knives thrown at wood break through in the end", broken > 0, $"{broken} blocks, {_made.Cracked} cracked");
    }

    private async Task Blows()
    {
        foreach (string kind in new[] { "Boxer", "Brawler", "Fighter" })
        {
            var wall = await Facing(0, 0.8f);
            _player.UseClass(kind);
            await Frames(10);
            var strike = new Strike(1.6f, 1.4f, 15f, 0.1f, 0.2f);
            int n = 0;
            for (; n < 30 && wall.Broken == 0; n++) { _player.Classes.Striker.Begin(strike); await Frames(40); }
            Check($"A {kind}'s blows get through wood", wall.Broken > 0, $"{n} blows of {strike.Damage}");
        }
        var target = await Facing(0, 0.8f);
        _player.UseClass("Fighter");
        await Frames(5);
        Area.Hit(_player.Classes.Self, _player.GlobalPosition + new Vector3(0f, 1f, -0.7f), 1.5f, new HitInfo { Damage = 100f });
        await Frames(2);
        Check("A blast of a class goes through a wall", target.Broken > 3, $"{target.Broken} blocks");
        _player.UseClass("");
    }

    // What someone hangs from may go
    private async Task Holding()
    {
        await Facing(1);
        var post = await Put("\"pieces\":[[1,\"climbPole\",2,0,1.5,0,0],[2,\"climbPole\",2,0,4.5,0,0]]", Open + Vector3.Forward * 1f);
        _player.Motor.Agility.Rating = 12;
        await Frames(5);
        Input.ActionPress("forward");
        await Frames(4);
        await Tap("jump");
        bool on = await Until(() => _player.Motor.IsOnPole, 60);
        Input.ActionRelease("forward");
        await Frames(5);
        post.Hit(_player.GlobalPosition with { X = post.GlobalPosition.X, Z = post.GlobalPosition.Z } + Vector3.Up, Vector3.Zero, 50000f);
        await Frames(3);
        bool off = !_player.Motor.IsOnPole;
        bool down = await Until(() => _player.IsOnFloor(), 120);
        Check("Whoever is on a pole that breaks falls off", on && off && down, $"on {on}, off {off}, down {down}");
    }

    private async Task Tavern()
    {
        _made?.QueueFree();
        _made = new Building { Position = new Vector3(0f, 0f, 300f), MakeBody = BuildingWall.Of };
        _scene.AddChild(_made);
        _made.Load(TavernCampaign.File);
        await Frames(3);
        float bulk = Bulk(_made), skin = Skin(_made);
        // All over it, as a long fight would
        var random = new Random(11);
        var solids = _made.Data.Solids.ToArray();
        double worst = 0, total = 0;
        int times = 0;
        for (int i = 0; i < 150; i++)
        {
            var solid = solids[random.Next(solids.Length)];
            Vector3 at = _made.ToGlobal(solid.At * ((new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) - Vector3.One * 0.5f) * solid.Size));
            // Without the runtime's own cleaning up, which takes some 140 ms here for the whole scene's memory and falls on any frame
            var pause = GC.GetTotalPauseDuration();
            var watch = Stopwatch.StartNew();
            if (i % 10 == 0) _made.Damage(at, 400f, 2f); else _made.Hit(at, Vector3.Down, 1000f);
            _made.FinishNow();
            double ms = (watch.Elapsed - (GC.GetTotalPauseDuration() - pause)).TotalMilliseconds;
            if (i > 5) { worst = Math.Max(worst, ms); total += ms; times++; }
            await Frames(1);
        }
        int shapes = _made.GetChildren().OfType<StaticBody3D>().Sum(b => b.GetChildCount());
        GD.Print($"PERF tavern: break {total / times:0.00} ms on average, {worst:0.00} ms at worst, {_made.Broken} broken, {solids.Length} solids to {shapes} shapes");
        Check("The tavern takes a beating without a hitch", _made.Broken > 200 && worst < 60, $"{total / times:0.0} ms a hit, {worst:0.0} at worst");
        _made.Repair();
        await Frames(2);
        Check("And comes back whole", Near(Bulk(_made), bulk, 0.01f) && Near(Skin(_made), skin, 0.1f), $"{Bulk(_made):0.0} m3");
    }

    // --- helpers

    private static bool Near(float a, float b, float by = 0.001f) => Mathf.Abs(a - b) <= by + Mathf.Abs(b) * 0.0001f;
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }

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

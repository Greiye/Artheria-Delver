using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Tile = BuildingModule.DeltaTextures.Tile;

// A landmark to climb limb by limb, stage by stage. Every stage stands on the one below and is narrower, so there is a ledge to rest on
// between them, and that is the checkpoint. Good holds wander up each face in a band; what is off the band is sparse and poor.
// The clock, medals and checkpoints are Trial's.
public partial class ClimbLevel : Node3D
{
    public static readonly Vector3 Site = new(600f, 0f, 0f);    // east of the campaign

    // Wide: across the footprint. Hard: 0 = big holds, 1 = small poor ones. X: the middle of it, sideways
    public sealed record Stage(float Wide, float Tall, Tile Look, Color Tint, float Hard, bool Round = false, float X = 0f);
    public sealed record Climb(Trial.Course Course, float Height, Stage[] Stages, float Lean, Action<ClimbLevel> Dress);

    private const float Row = 0.42f, Column = 0.42f, Band = 1.15f;

    private static readonly Color
        Brick = new(0.62f, 0.34f, 0.27f), Lime = new(0.72f, 0.68f, 0.58f), Rock = new(0.45f, 0.43f, 0.42f), Snow = new(0.93f, 0.95f, 1f),
        Bark = new(0.42f, 0.3f, 0.2f), Leaf = new(0.25f, 0.45f, 0.18f), White = new(0.9f, 0.9f, 0.87f), Red = new(0.7f, 0.16f, 0.13f),
        Iron = new(0.44f, 0.33f, 0.25f), Marble = new(0.88f, 0.86f, 0.8f), Slate = new(0.24f, 0.26f, 0.3f), Glass = new(0.16f, 0.22f, 0.3f),
        Grass = new(0.32f, 0.44f, 0.24f), Street = new(0.36f, 0.36f, 0.38f), Sea = new(0.1f, 0.27f, 0.36f), Gothic = new(0.52f, 0.48f, 0.42f);

    // Medal times are first guesses: about 1.15, 1.6 and 2.3 times what the test's bot takes
    public static readonly Climb[] All =
    [
        Make("Old tree", "Up the trunk to the crow's nest", 30f, 42f, 60f, 0f, Tree,
            new(5.8f, 4.6f, Tile.Bark, Bark, 0f, true), new(4f, 4.6f, Tile.Bark, Bark, 0.1f, true), new(2.4f, 4.2f, Tile.Bark, Bark, 0.2f, true)),
        Make("Rooftops", "Front wall, top floor, water tower", 38f, 53f, 76f, 0f, Rooftops,
            new(10f, 5.8f, Tile.Brick, Brick, 0.1f), new(7.4f, 5f, Tile.Brick, Brick, 0.25f), new(3.4f, 3.8f, Tile.WoodPlanks, new(0.5f, 0.38f, 0.26f), 0.3f, true)),
        Make("Church", "Porch, gable, then the bell tower", 43f, 60f, 86f, 0f, Church,
            new(9.4f, 5f, Tile.StoneBlock, Lime, 0.2f), new(6.8f, 5.4f, Tile.StoneBlock, Lime, 0.3f), new(4.6f, 6f, Tile.StoneBlock, Lime, 0.4f)),
        Make("Mountain", "Four rock steps to the snow", 60f, 84f, 120f, 0f, Mountain,
            new(13f, 5.4f, Tile.CaveRock, Rock, 0.25f), new(10f, 5.6f, Tile.CaveRock, Rock, 0.4f, false, 0.6f), new(7f, 5f, Tile.CaveRock, Rock, 0.5f, false, -0.4f), new(4.2f, 5f, Tile.Snow, Snow, 0.45f, false, 0.3f)),
        Make("Lighthouse", "Round the tower to the lamp", 44f, 62f, 89f, 0f, Lighthouse,
            new(8.2f, 5.6f, Tile.Plaster, White, 0.3f, true), new(6.2f, 5.6f, Tile.Plaster, Red, 0.4f, true), new(4.4f, 5.4f, Tile.Plaster, White, 0.5f, true)),
        Make("Empire State Building", "Setback by setback to the mast", 76f, 106f, 152f, 0f, Empire,
            new(14f, 5.6f, Tile.StoneBlock, Lime, 0.3f), new(11.2f, 5.6f, Tile.StoneBlock, Lime, 0.4f), new(8.4f, 5.8f, Tile.StoneBlock, Lime, 0.5f), new(5.8f, 5.8f, Tile.StoneBlock, Lime, 0.55f), new(3.4f, 4.6f, Tile.IronPlate, new(0.6f, 0.62f, 0.66f), 0.5f)),
        Make("Eiffel Tower", "Iron all the way: first floor, second floor, top", 68f, 94f, 135f, 0f, Eiffel,
            new(12f, 6f, Tile.RustMetal, Iron, 0.35f), new(8.6f, 6f, Tile.RustMetal, Iron, 0.45f), new(5.8f, 6f, Tile.RustMetal, Iron, 0.55f), new(3.2f, 6f, Tile.RustMetal, Iron, 0.6f)),
        Make("Leaning Tower of Pisa", "Gallery by gallery, and it leans", 51f, 71f, 102f, 4f, Pisa,
            new(10.6f, 5f, Tile.Marble, Marble, 0.4f, true), new(8.6f, 5f, Tile.Marble, Marble, 0.5f, true), new(6.6f, 5f, Tile.Marble, Marble, 0.55f, true), new(4.6f, 5f, Tile.Marble, Marble, 0.6f, true)),
        Make("Stephansdom", "The south tower, right up to the spire", 84f, 117f, 168f, 0f, Stephansdom,
            new(13.4f, 6f, Tile.StoneBlock, Gothic, 0.4f), new(10.8f, 6f, Tile.StoneBlock, Gothic, 0.5f), new(8.2f, 6f, Tile.StoneBlock, Gothic, 0.6f), new(5.8f, 6f, Tile.StoneBlock, Gothic, 0.65f), new(3.6f, 6f, Tile.StoneBlock, Gothic, 0.7f)),
    ];

    public DemoPlayer Player { get; private init; }
    public Climb Plan { get; private init; }
    public Trial Run { get; private set; }

    private readonly Dictionary<Material, List<Transform3D>> _blocks = new();
    private readonly List<(Transform3D At, Color Colour)> _holds = new();
    private Node3D _tower;      // leans as one

    private static Climb Make(string title, string hint, float gold, float silver, float bronze, float lean, Action<ClimbLevel> dress, params Stage[] stages)
    {
        var tower = Leaning(lean);
        var gates = new Trial.Gate[stages.Length];
        float top = 0f;
        for (int i = 0; i < stages.Length; i++)
        {
            var stage = stages[i];
            top += stage.Tall;
            float half = stage.Wide / 2f, ledge = i + 1 < stages.Length ? (Front(stage) + Front(stages[i + 1])) / 2f : Mathf.Max(half - 0.7f, half * 0.4f);
            Vector3 middle = Site + tower * new Vector3(stage.X, top, 0f), wide = new(half + 0.4f, 0f, half + 0.4f);
            float slope = half * Mathf.Sin(Mathf.DegToRad(lean));
            float across = i + 1 < stages.Length ? stages[i + 1].X : stage.X;
            gates[i] = new(i + 1 < stages.Length ? $"Ledge {i + 1}" : "Top", middle - wide + Vector3.Down * (0.3f + slope), middle + wide + Vector3.Up * (1f + slope), Site + tower * new Vector3(across, top + 0.12f, ledge), 0f);
        }
        var course = new Trial.Course(title, hint, 12, false, gold, silver, bronze, Site + new Vector3(stages[0].X, 0.1f, Front(stages[0]) + 2.2f), 0f, gates, 3.6f, true);
        return new(course, top, stages, lean, dress);
    }

    private static Basis Leaning(float degrees) => new(Vector3.Back, Mathf.DegToRad(-degrees));
    private static float Front(Stage stage) => stage.Wide / 2f;

    public static ClimbLevel Open(DemoPlayer player, int index)
    {
        var map = player.GetParent();
        foreach (var old in map.GetChildren().OfType<ClimbLevel>()) old.Free();
        var level = new ClimbLevel { Name = "ClimbLevel", Player = player, Plan = All[index], Position = Site };
        map.AddChild(level);
        level.Run = Trial.Begin(player, level.Plan.Course);
        level.Run.TreeExited += level.Close;        // gone somewhere else on the map
        return level;
    }

    private void Close() { if (IsInstanceValid(this) && IsInsideTree()) QueueFree(); }

    public override void _ExitTree()
    {
        if (!IsInstanceValid(Run)) return;
        Run.TreeExited -= Close;
        Run.QueueFree();
    }

    public override void _Ready()
    {
        AddChild(_tower = new Node3D { Basis = Leaning(Plan.Lean) });
        float foot = 0f;
        for (int i = 0; i < Plan.Stages.Length; i++) { Build(Plan.Stages[i], foot, i); foot += Plan.Stages[i].Tall; }
        Plan.Dress(this);
        foreach (var (material, at) in _blocks) _tower.AddChild(Many(at.Select(a => (a, Colors.White)).ToList(), material, false));
        _tower.AddChild(Many(_holds, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.8f }, true));
    }

    private static MultiMeshInstance3D Many(List<(Transform3D At, Color Colour)> boxes, Material material, bool coloured)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = coloured, Mesh = new BoxMesh { Material = material }, InstanceCount = boxes.Count };
        for (int i = 0; i < boxes.Count; i++) { many.SetInstanceTransform(i, boxes[i].At); if (coloured) many.SetInstanceColor(i, boxes[i].Colour); }
        return new MultiMeshInstance3D { Multimesh = many };
    }

    // ---------- the way up ----------
    private void Build(Stage stage, float foot, int index)
    {
        Vector3 middle = new(stage.X, foot + stage.Tall / 2f, 0f);
        if (stage.Round) Drum(middle, stage.Wide / 2f, stage.Wide / 2f, stage.Tall, stage.Look, stage.Tint, true);
        else Block(middle, new(stage.Wide, stage.Tall, stage.Wide), stage.Look, stage.Tint, true);

        var random = new RandomNumberGenerator { Seed = (ulong)(Array.IndexOf(All, Plan) * 31 + index * 7 + 5) };
        float reach = Reach(stage);
        int rows = Rows(stage);
        for (int row = 0; row < rows; row++)
        {
            float y = 0.35f + row * Row, way = PathAt(index, row);
            bool rest = row % 4 == 3, crux = stage.Hard > 0.25f && row > rows * 0.45f && row < rows * 0.7f;
            float quality = Mathf.Lerp(0.95f, 0.5f, stage.Hard) - (crux ? 0.12f : 0f);
            if (rest)
            {
                // A ledge to stand on, in short pieces so that it goes round a tower
                for (float u = way - 0.75f; u <= way + 0.76f; u += 0.25f) if (Mathf.Abs(u) < reach) Hold(stage, foot, u, y, Mathf.Lerp(0.95f, 0.75f, stage.Hard), new(0.26f, 0.045f, Mathf.Lerp(0.1f, 0.06f, stage.Hard)), 0f);
            }
            for (float u = -reach + (row % 2) * Column / 2f; u <= reach; u += Column)
            {
                bool on = Mathf.Abs(u - way) <= Band;
                if (rest && on || !on && random.Randf() > 0.55f) continue;
                float good = Mathf.Clamp(on ? quality + random.RandfRange(-0.08f, 0.08f) : 0.32f, 0.25f, 1f), size = Mathf.Lerp(0.05f, 0.15f, good);
                Hold(stage, foot, Mathf.Clamp(u + random.RandfRange(-0.07f, 0.07f), -reach, reach), y + random.RandfRange(-0.05f, 0.05f), good, new(size, size * 0.6f, size * 0.55f), random.RandfRange(-0.4f, 0.4f));
            }
        }
    }

    private static float Reach(Stage stage) => stage.Round ? Mathf.Min(2.4f, stage.Wide * 0.42f) : Mathf.Min(3f, stage.Wide / 2f - 0.35f);
    private static int Rows(Stage stage) => Mathf.FloorToInt((stage.Tall - 0.6f) / Row) + 1;

    // The middle of the band: out to one side and back, the other side on the next stage
    private float PathAt(int index, int row)
    {
        var stage = Plan.Stages[index];
        return ((index + Array.IndexOf(All, Plan)) % 2 == 0 ? 1f : -1f) * Mathf.Max(0f, Reach(stage) - Band) * Mathf.Sin(row / (float)Rows(stage) * Mathf.Pi);
    }

    // Where the good holds are at a height, in metres along the face from its middle. The test's bot goes by it
    public float WayAt(int index, float height) => PathAt(index, Mathf.Clamp(Mathf.RoundToInt((height - 0.35f) / Row), 0, Rows(Plan.Stages[index])));

    // u: metres along the face from its middle, round the tower on a round one
    private static Transform3D On(Stage stage, float foot, float u, float y)
    {
        float r = stage.Wide / 2f;
        if (!stage.Round) return new(Basis.Identity, new(stage.X + u, foot + y, r));
        return new(new Basis(Vector3.Up, u / r), new(stage.X + r * Mathf.Sin(u / r), foot + y, r * Mathf.Cos(u / r)));
    }

    private void Hold(Stage stage, float foot, float u, float y, float quality, Vector3 size, float turn)
    {
        var at = On(stage, foot, u, y);
        _holds.Add((at * new Transform3D(new Basis(Vector3.Back, turn) * Basis.FromScale(size), Vector3.Back * size.Z / 2f), new Color(0.8f, 0.25f, 0.2f).Lerp(new Color(0.3f, 0.7f, 0.35f), quality).Lerp(stage.Tint, 0.15f)));
        var mark = new Marker3D { Position = at * new Vector3(0f, 0f, 0.02f) };
        mark.SetMeta("quality", quality);
        mark.AddToGroup("climb_hold");
        _tower.AddChild(mark);
    }

    // ---------- what makes it look like the real one ----------
    private void Block(Vector3 middle, Vector3 size, Tile look, Color tint, bool solid = false, Vector3 turn = default)
    {
        var basis = Basis.FromEuler(turn);
        var material = BuildingModule.DeltaTextures.Mat(look, tint);
        if (!_blocks.TryGetValue(material, out var list)) _blocks[material] = list = new();
        list.Add(new(basis * Basis.FromScale(size), middle));
        if (solid) Body(new BoxShape3D { Size = size }, new(basis, middle), look);
    }

    private void Drum(Vector3 middle, float low, float high, float tall, Tile look, Color tint, bool solid = false, int sides = 32, float turn = 0f)
    {
        _tower.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { BottomRadius = low, TopRadius = high, Height = tall, RadialSegments = sides, Rings = 1, Material = BuildingModule.DeltaTextures.Mat(look, tint) },
            Position = middle, Rotation = new(0f, turn, 0f),
        });
        if (solid) Body(new CylinderShape3D { Radius = low, Height = tall }, new(Basis.Identity, middle), look);
    }

    private void Ball(Vector3 middle, Vector3 size, Tile look, Color tint) =>
        _tower.AddChild(new MeshInstance3D { Mesh = new SphereMesh { RadialSegments = 14, Rings = 8, Material = BuildingModule.DeltaTextures.Mat(look, tint) }, Position = middle, Scale = size });

    private void Body(Shape3D shape, Transform3D at, Tile look)
    {
        var body = new StaticBody3D { Transform = at };
        body.SetMeta("surface", look is Tile.WoodPlanks or Tile.Bark ? "wood" : look is Tile.RustMetal or Tile.IronPlate ? "metal" : "stone");
        body.AddChild(new CollisionShape3D { Shape = shape });
        _tower.AddChild(body);
    }

    private void Ground(Tile look, Color tint, float size = 110f) => Block(new(0f, -0.5f, 0f), new(size, 1f, size), look, tint, true);

    private float FootOf(int stage) => Plan.Stages.Take(stage).Sum(s => s.Tall);
    private float Top => Plan.Height;

    // Panes on all four sides, clear of the band of holds in front
    private void Windows(int stage, float wide, float tall, float apart, Color frame)
    {
        var s = Plan.Stages[stage];
        float foot = FootOf(stage), half = s.Wide / 2f;
        for (float y = 1.4f; y < s.Tall - 1f; y += tall + 0.9f)
            for (float u = -half + 0.9f; u <= half - 0.8f; u += apart)
                for (int side = 0; side < 4; side++)
                {
                    if (side == 0 && Mathf.Abs(u) < 3.2f) continue;
                    var turn = new Basis(Vector3.Up, side * Mathf.Pi / 2f);
                    Vector3 at = turn * new Vector3(u, 0f, half) + new Vector3(s.X, foot + y, 0f);
                    Block(at, new(wide + 0.2f, tall + 0.2f, 0.06f), Tile.StoneBlock, frame, false, new(0f, side * Mathf.Pi / 2f, 0f));
                    Block(at, new(wide, tall, 0.1f), Tile.IronPlate, Glass, false, new(0f, side * Mathf.Pi / 2f, 0f));
                }
    }

    // A band round the top of a stage. Flush with the ledge, and thin, so that hands still find the edge
    private void Rims(Color tint, Tile look)
    {
        for (int i = 0; i < Plan.Stages.Length; i++)
        {
            var s = Plan.Stages[i];
            float y = FootOf(i) + s.Tall - 0.1f;
            if (s.Round) Drum(new(s.X, y, 0f), s.Wide / 2f + 0.02f, s.Wide / 2f + 0.02f, 0.18f, look, tint);
            else Block(new(s.X, y, 0f), new(s.Wide + 0.04f, 0.18f, s.Wide + 0.04f), look, tint);
        }
    }

    // Blocks of a town, out of the way of the climb
    private void Town(Color tint, float low, float high)
    {
        var random = new RandomNumberGenerator { Seed = 11 };
        for (int x = -4; x <= 4; x++)
            for (int z = -4; z <= 1; z++)
            {
                if (Mathf.Abs(x) < 2 && z > -3) continue;
                float tall = random.RandfRange(low, high), wide = random.RandfRange(6.5f, 9f);
                Vector3 at = new(x * 11.5f, tall / 2f, z * 11.5f);
                Block(at, new(wide, tall, wide), Tile.Brick, tint.Lerp(Lime, random.Randf() * 0.6f), true);
                for (float y = 1.8f; y < tall - 1f; y += 2.6f) Block(at with { Y = y }, new(wide + 0.06f, 1.1f, wide * 0.8f), Tile.IronPlate, Glass);
                for (float y = 1.8f; y < tall - 1f; y += 2.6f) Block(at with { Y = y }, new(wide * 0.8f, 1.1f, wide + 0.06f), Tile.IronPlate, Glass);
            }
    }

    private static void Tree(ClimbLevel l)
    {
        l.Ground(Tile.Grass, Grass);
        var random = new RandomNumberGenerator { Seed = 3 };
        for (int i = 0; i < 9; i++)     // roots
        {
            float a = Mathf.Pi * (0.32f + i * 0.17f) + Mathf.Pi * 0.5f;
            l.Block(new(Mathf.Cos(a) * 3.4f, 0.1f, -Mathf.Sin(a) * 3.4f), new(2.6f, 0.7f, 0.6f), Tile.Bark, Bark, false, new(0f, a, -0.25f));
        }
        for (int i = 0; i < 10; i++)    // boughs behind and beside, with leaves at the ends
        {
            float a = Mathf.Pi * (-0.12f + i * 1.24f / 9f), y = 5.4f + i % 4 * 2.2f, far = 4.6f + i % 3;
            Vector3 way = new(Mathf.Cos(a), 0f, -Mathf.Sin(a)), end = way * far + Vector3.Up * (y + 1.4f);
            l.Block(way * far * 0.5f + Vector3.Up * (y + 0.5f), new(far, 0.45f, 0.45f), Tile.Bark, Bark, false, new(0f, a, 0.3f));
            for (int j = 0; j < 3; j++) l.Ball(end + new Vector3(random.RandfRange(-1f, 1f), random.RandfRange(-0.3f, 1.4f), random.RandfRange(-1f, 0.4f)), Vector3.One * random.RandfRange(2.6f, 4f), Tile.MossGround, Leaf);
        }
        for (int i = 0; i < 5; i++) l.Ball(new Vector3((i - 2) * 1.7f, l.Top + 3.6f + i % 2, -2.2f), Vector3.One * 3.6f, Tile.MossGround, Leaf);
        l.Block(new(0f, l.Top + 1.3f, -0.9f), new(0.25f, 2.6f, 0.25f), Tile.Bark, Bark);
        for (int i = 0; i < 26; i++)    // the wood around
        {
            float a = Mathf.Pi * (-0.1f + i * 1.2f / 25f), far = random.RandfRange(17f, 40f), tall = random.RandfRange(6f, 13f);
            Vector3 at = new(Mathf.Cos(a) * far, 0f, -Mathf.Sin(a) * far);
            l.Drum(at + Vector3.Up * tall * 0.3f, 0.5f, 0.35f, tall * 0.6f, Tile.Bark, Bark, true, 8);
            l.Drum(at + Vector3.Up * tall * 0.75f, tall * 0.26f, 0.05f, tall * 0.8f, Tile.MossGround, Leaf, false, 9);
        }
    }

    private static void Rooftops(ClimbLevel l)
    {
        l.Ground(Tile.CobbleFloor, Street);
        l.Town(Brick, 7f, 13f);
        l.Windows(0, 1f, 1.5f, 1.9f, Lime);
        l.Windows(1, 0.9f, 1.3f, 1.7f, Lime);
        l.Rims(Lime, Tile.StoneBlock);
        float y = l.Top;    // a cone over the back half of the tank
        l.Drum(new(0f, y + 2.9f, 0f), 2f, 0.1f, 1f, Tile.WoodDark, Slate, false, 16);
        foreach (float x in new[] { -1f, 1f }) foreach (float z in new[] { -1f, 0.95f }) l.Block(new(x * 1.05f, y + 1.2f, z), new(0.1f, 2.4f, 0.1f), Tile.RustMetal, Iron);
        for (int i = 0; i < 3; i++) l.Block(new(3.9f, 5.8f + 0.5f, -2f + i * 1.4f), new(0.8f, 1f, 0.8f), Tile.IronPlate, White);
        l.Block(new(-4.2f, 5.8f + 0.9f, -2.5f), new(0.8f, 1.8f, 0.8f), Tile.Brick, Brick);
    }

    private static void Church(ClimbLevel l)
    {
        l.Ground(Tile.Grass, Grass);
        l.Block(new(0f, 0.02f, 14f), new(4f, 0.06f, 20f), Tile.CobbleFloor, Street);
        // The nave runs back behind the tower
        l.Block(new(0f, 3f, -13f), new(9f, 6f, 17f), Tile.StoneBlock, Lime, true);
        foreach (float side in new[] { -1f, 1f }) l.Block(new(side * 2.4f, 7.5f, -13f), new(5.9f, 0.3f, 17.4f), Tile.RoofTile, Slate, false, new(0f, 0f, side * -0.65f));
        for (int i = 0; i < 5; i++) foreach (float side in new[] { -1f, 1f })
        {
            l.Block(new(side * 4.52f, 3f, -6.5f - i * 3.3f), new(0.1f, 2.8f, 1f), Tile.ClothRed, i % 2 == 0 ? new(0.2f, 0.3f, 0.65f) : new(0.65f, 0.25f, 0.2f));
            l.Block(new(side * 4.9f, 2.2f, -8.1f - i * 3.3f), new(0.9f, 4.4f, 0.6f), Tile.StoneBlock, Lime);
        }
        foreach (float side in new[] { -1f, 1f }) l.Block(new(side * 3.95f, 1.5f, 4.72f), new(1f, 3f, 0.08f), Tile.WoodDark, new(0.32f, 0.2f, 0.12f));
        l.Windows(1, 0.7f, 2.2f, 1.6f, White);
        l.Windows(2, 0.8f, 2.4f, 1.5f, White);
        l.Rims(White, Tile.StoneBlock);
        l.Spire(2.6f, 5f, Tile.RoofTile, Slate, 0.95f);
        l.Block(new(0f, l.Top + 6.3f, -0.95f), new(0.12f, 1.4f, 0.12f), Tile.Gold, new(0.85f, 0.65f, 0.2f));
        l.Block(new(0f, l.Top + 6.5f, -0.95f), new(0.7f, 0.12f, 0.12f), Tile.Gold, new(0.85f, 0.65f, 0.2f));
        for (int i = 0; i < 12; i++) l.Block(new(8f + i % 4 * 2f, 0.4f, 6f - i / 4 * 3f), new(0.6f, 0.9f, 0.18f), Tile.StoneDark, Rock);
    }

    // A pointed roof on the back of the top, leaving room to stand in front of it
    private void Spire(float wide, float tall, Tile look, Color tint, float back) => Drum(new(0f, Top + tall / 2f, -back), wide / 2f * 1.414f, 0.02f, tall, look, tint, false, 4, Mathf.Pi / 4f);

    private static void Mountain(ClimbLevel l)
    {
        l.Ground(Tile.MossGround, Grass);
        var random = new RandomNumberGenerator { Seed = 21 };
        for (int i = 0; i < l.Plan.Stages.Length; i++)
        {
            var s = l.Plan.Stages[i];
            float foot = l.FootOf(i), half = s.Wide / 2f;
            for (int j = 0; j < 14; j++)    // broken rock down both sides and the back
            {
                float side = j % 2 == 0 ? -1f : 1f, z = random.RandfRange(-half * 1.5f, half * 0.55f), size = random.RandfRange(2.2f, 4f);
                l.Block(new(s.X + side * (half + 0.4f), foot + random.RandfRange(0f, s.Tall - 2.4f), z), new(size, size, size), i == 3 || i == 2 && j > 6 ? Tile.Snow : Tile.CaveRock, i == 3 || i == 2 && j > 6 ? Snow : Rock, false, new(random.Randf() * 3f, random.Randf() * 3f, random.Randf()));
            }
        }
        for (int i = 0; i < 16; i++)        // other peaks
        {
            float a = Mathf.Pi * (-0.15f + i * 1.3f / 15f), far = random.RandfRange(28f, 50f), tall = random.RandfRange(12f, 30f);
            Vector3 at = new(Mathf.Cos(a) * far, 0f, -Mathf.Sin(a) * far);
            l.Drum(at + Vector3.Up * tall / 2f, tall * 0.55f, 0.1f, tall, Tile.CaveRock, Rock, false, 7, i);
            l.Drum(at + Vector3.Up * tall * 0.86f, tall * 0.165f, 0.1f, tall * 0.3f, Tile.Snow, Snow, false, 7, i);
        }
        l.Block(new(0.3f, l.Top + 1.1f, -1.5f), new(0.07f, 2.2f, 0.07f), Tile.WoodDark, Bark);
        l.Block(new(0.75f, l.Top + 1.9f, -1.5f), new(0.85f, 0.5f, 0.03f), Tile.ClothRed, Red);
    }

    private static void Lighthouse(ClimbLevel l)
    {
        l.Ground(Tile.WaterTeal, Sea, 160f);
        l.Drum(new(0f, 0.01f, 0f), 13f, 9.6f, 0.02f, Tile.CaveRock, Rock, false, 24);
        var random = new RandomNumberGenerator { Seed = 5 };
        for (int i = 0; i < 30; i++)
        {
            float a = i * Mathf.Tau / 30f, size = random.RandfRange(1.2f, 3f);
            l.Block(new(Mathf.Cos(a) * 13f, 0f, Mathf.Sin(a) * 13f), new(size, size * 0.8f, size), Tile.CaveRock, Rock, true, new(random.Randf(), random.Randf() * 3f, random.Randf()));
        }
        l.Rims(Slate, Tile.IronPlate);
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++)
        {
            float a = Mathf.Pi * (0.5f + j * 0.5f), r = l.Plan.Stages[i].Wide / 2f;
            l.Block(new(Mathf.Sin(a) * r, l.FootOf(i) + 2.8f, Mathf.Cos(a) * r), new(0.8f, 1.2f, 0.15f), Tile.IronPlate, Glass, false, new(0f, a, 0f));
        }
        // The lamp, with room to stand before it
        float top = l.Top;
        l.Drum(new(0f, top + 1.1f, -0.7f), 0.75f, 0.75f, 2.2f, Tile.EmissiveAmber, new(1f, 0.9f, 0.6f), true, 12);
        l.AddChild(new OmniLight3D { Position = new(0f, top + 1.6f, 0.4f), LightColor = new(1f, 0.85f, 0.55f), LightEnergy = 2f, OmniRange = 9f });
        l.Drum(new(0f, top + 2.9f, -0.5f), 1.7f, 0.1f, 1f, Tile.RoofTile, Red, false, 16);
        l.Block(new(15f, 1.6f, -6f), new(6f, 3.2f, 5f), Tile.Plaster, White, true);
        foreach (float side in new[] { -1f, 1f }) l.Block(new(15f, 3.9f, -6f + side * 1.4f), new(6.4f, 0.2f, 3.5f), Tile.RoofTile, Red, false, new(side * 0.5f, 0f, 0f));
    }

    private static void Empire(ClimbLevel l)
    {
        l.Ground(Tile.CobbleFloor, Street);
        l.Town(new(0.5f, 0.48f, 0.46f), 9f, 26f);
        for (int i = 0; i < 4; i++)
        {
            var s = l.Plan.Stages[i];
            float half = s.Wide / 2f, middle = l.FootOf(i) + s.Tall / 2f;
            // Tall strips of glass between stone piers, as on the real one
            for (float u = -half + 0.7f; u <= half - 0.6f; u += 1.1f)
                for (int side = 0; side < 4; side++)
                {
                    Vector3 at = new Basis(Vector3.Up, side * Mathf.Pi / 2f) * new Vector3(u, 0f, half - 0.02f) + Vector3.Up * middle;
                    Vector3 turn = new(0f, side * Mathf.Pi / 2f, 0f);
                    l.Block(at, new(0.55f, s.Tall - 0.8f, 0.06f), Tile.IronPlate, Glass, false, turn);
                    for (float y = 0.9f; y < s.Tall - 0.6f; y += 1.3f) l.Block(at with { Y = l.FootOf(i) + y }, new(0.55f, 0.35f, 0.07f), Tile.IronPlate, new(0.45f, 0.45f, 0.47f), false, turn);
                }
        }
        l.Rims(White, Tile.StoneBlock);
        l.Drum(new(0f, l.Top + 1.3f, -0.8f), 0.7f, 0.6f, 2.6f, Tile.IronPlate, new(0.75f, 0.77f, 0.8f), true, 12);
        l.Drum(new(0f, l.Top + 6f, -0.8f), 0.25f, 0.04f, 7f, Tile.IronPlate, new(0.7f, 0.7f, 0.74f), false, 8);
    }

    private static void Eiffel(ClimbLevel l)
    {
        l.Ground(Tile.Grass, Grass);
        l.Block(new(0f, 0.02f, 16f), new(9f, 0.06f, 22f), Tile.Sand, new(0.8f, 0.72f, 0.55f));
        Color dark = new(0.13f, 0.11f, 0.1f);
        float[] wide = [.. l.Plan.Stages.Select(s => s.Wide)];
        for (int i = 0; i < wide.Length; i++)
        {
            float half = wide[i] / 2f, tall = l.Plan.Stages[i].Tall, foot = l.FootOf(i), low = i == 0 ? half + 2.6f : half + 0.5f;
            for (int side = 0; side < 4; side++)
            {
                var turn = new Basis(Vector3.Up, side * Mathf.Pi / 2f);
                Vector3 face = new(0f, side * Mathf.Pi / 2f, 0f);
                void Bar(Vector2 from, Vector2 to, float thick, float off, Color tint)
                {
                    Vector2 mid = (from + to) / 2f, way = to - from;
                    l.Block(turn * new Vector3(mid.X, mid.Y, half + off), new(way.Length(), thick, 0.05f), Tile.RustMetal, tint, false, new Vector3(0f, face.Y, way.Angle()));
                }
                // Dark between the bars, so it reads as open ironwork
                l.Block(turn * new Vector3(0f, foot + tall / 2f, half), new(wide[i] - 0.5f, tall - 0.6f, 0.02f), Tile.IronPlate, dark, false, face);
                int cells = Mathf.Max(1, Mathf.RoundToInt(wide[i] / 2.8f));
                float cell = wide[i] / cells;
                for (int c = 0; c < cells; c++) for (int r = 0; r < 2; r++)
                {
                    float x = -half + c * cell, y = foot + r * tall / 2f, up = tall / 2f;
                    Bar(new(x, y), new(x + cell, y + up), 0.14f, 0.005f, Iron);
                    Bar(new(x + cell, y), new(x, y + up), 0.14f, 0.005f, Iron);
                    Bar(new(x, y), new(x, y + up), 0.18f, 0.01f, Iron);
                    Bar(new(x, y), new(x + cell, y), 0.16f, 0.01f, Iron);
                }
                Bar(new(half, foot), new(half, foot + tall), 0.18f, 0.01f, Iron);
            }
            // The legs, leaning in
            for (int c = 0; c < 4; c++)
            {
                float sx = c % 2 == 0 ? -1f : 1f, sz = c < 2 ? -1f : 1f;
                Vector3 from = new(sx * low, foot, sz * (i == 0 && sz > 0f ? half + 0.2f : low)), to = new(sx * half, foot + tall, sz * half), way = to - from;
                if (sz > 0f && i > 0) continue;
                l.Beam(from, to, i == 0 ? 1.3f : 0.6f, Tile.RustMetal, Iron);
            }
        }
        l.Rims(new(0.52f, 0.4f, 0.3f), Tile.RustMetal);
        l.Drum(new(0f, l.Top + 1.2f, -0.8f), 0.7f, 0.6f, 2.4f, Tile.RustMetal, Iron, true, 8);
        l.Drum(new(0f, l.Top + 5f, -0.8f), 0.3f, 0.03f, 5.4f, Tile.RustMetal, Iron, false, 6);
    }

    private void Beam(Vector3 from, Vector3 to, float thick, Tile look, Color tint)
    {
        var basis = Basis.LookingAt(to - from, Vector3.Back);
        Block((from + to) / 2f, new(thick, thick, from.DistanceTo(to)), look, tint, false, basis.GetEuler());
    }

    private static void Pisa(ClimbLevel l)
    {
        l.AddLevelGround(Tile.Grass, Grass);
        for (int i = 0; i < l.Plan.Stages.Length; i++)
        {
            // Columns and arches round every gallery but where the holds are
            var s = l.Plan.Stages[i];
            float r = s.Wide / 2f, foot = l.FootOf(i);
            int count = Mathf.RoundToInt(r * 4.4f);
            for (int j = 0; j < count; j++)
            {
                float a = j * Mathf.Tau / count;
                if (Mathf.Abs(Mathf.Wrap(a, -Mathf.Pi, Mathf.Pi)) * r < 2.9f) continue;
                Vector3 way = new(Mathf.Sin(a), 0f, Mathf.Cos(a));
                l.Drum(way * (r + 0.22f) + Vector3.Up * (foot + s.Tall / 2f - 0.2f), 0.12f, 0.1f, s.Tall - 1f, Tile.Marble, White, false, 8);
                l.Block(way * (r + 0.02f) + Vector3.Up * (foot + s.Tall / 2f - 0.5f), new(0.7f, s.Tall - 2f, 0.04f), Tile.StoneDark, Slate, false, new(0f, a + Mathf.Pi / count, 0f));
                l.Block(way * (r + 0.12f) + Vector3.Up * (foot + s.Tall - 0.45f), new(Mathf.Tau * r / count + 0.12f, 0.35f, 0.5f), Tile.Marble, Marble, false, new(0f, a, 0f));
            }
        }
        l.Rims(White, Tile.Marble);
        for (int j = 0; j < 7; j++)     // the bell chamber, open in front
        {
            float a = Mathf.Pi * (0.45f + j * 1.1f / 6f);
            l.Drum(new(Mathf.Sin(a) * 1.8f, l.Top + 1.4f, Mathf.Cos(a) * 1.8f), 0.16f, 0.14f, 2.8f, Tile.Marble, White, false, 8);
        }
        l.Drum(new(0f, l.Top + 2.95f, 0f), 2.1f, 2.1f, 0.3f, Tile.Marble, Marble, false, 24);
        l.Drum(new(0f, l.Top + 2.2f, -0.6f), 0.5f, 0.25f, 0.8f, Tile.Gold, new(0.6f, 0.45f, 0.2f), false, 12);
    }

    // Stands straight under a tower that doesn't
    private void AddLevelGround(Tile look, Color tint)
    {
        var body = new StaticBody3D { Position = new(0f, -0.5f, 0f) };
        body.SetMeta("surface", "grass");
        Vector3 size = new(110f, 1f, 110f);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = BuildingModule.DeltaTextures.Mat(look, tint) } });
        // The cathedral behind
        void Hall(Vector3 at, Vector3 wide, Tile what, Color colour, float turn = 0f) => body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = wide, Material = BuildingModule.DeltaTextures.Mat(what, colour) }, Position = at, Rotation = new(0f, 0f, turn) });
        Hall(new(-24f, 5.5f, -16f), new(12f, 10f, 26f), Tile.Marble, Marble);
        Hall(new(-24f, 13.5f, -16f), new(6f, 7f, 26f), Tile.Marble, White);
        foreach (float side in new[] { -1f, 1f }) Hall(new(-24f + side * 1.7f, 17.9f, -16f), new(4.2f, 0.25f, 26.4f), Tile.RoofTile, Slate, side * -0.6f);
        AddChild(body);
    }

    private static void Stephansdom(ClimbLevel l)
    {
        l.Ground(Tile.CobbleFloor, Street);
        l.Town(Lime, 7f, 12f);
        // The nave to one side, under its zigzag of coloured tiles
        l.Block(new(16f, 5f, -4f), new(18f, 10f, 13f), Tile.StoneBlock, Gothic, true);
        Color[] tiles = [new(0.85f, 0.75f, 0.35f), new(0.2f, 0.42f, 0.35f), new(0.9f, 0.88f, 0.8f), new(0.22f, 0.2f, 0.2f)];
        Vector3 slope = new(0.95f, 0f, 0f);
        for (int x = 0; x < 24; x++) for (int y = 0; y < 12; y++)
        {
            int zig = (y + Mathf.Abs(x % 8 - 4)) % 4;
            float up = (y + 0.5f) * 0.8f;
            l.Block(new Vector3(7.4f + x * 0.75f, 10f + up * Mathf.Sin(0.95f), 2.9f - up * Mathf.Cos(0.95f)), new(0.75f, 0.12f, 0.8f), Tile.RoofTile, tiles[zig], false, slope);
        }
        for (int i = 0; i < l.Plan.Stages.Length; i++)
        {
            var s = l.Plan.Stages[i];
            float half = s.Wide / 2f, foot = l.FootOf(i);
            // Buttresses at the corners, each with its pinnacle
            foreach (float x in new[] { -1f, 1f }) foreach (float z in new[] { -1f, 1f })
            {
                float at = half + 0.12f;
                l.Block(new(x * at, foot + s.Tall / 2f, z * (z > 0f ? half - 0.4f : at)), new(0.8f, s.Tall, 0.8f), Tile.StoneBlock, Gothic * 0.85f);
                l.Drum(new(x * at, foot + s.Tall + 1.1f, z * (z > 0f ? half - 0.4f : at)), 0.45f, 0.02f, 2.2f, Tile.StoneBlock, Gothic, false, 4, Mathf.Pi / 4f);
            }
            l.Windows(i, 0.6f, 3f, 1.5f, Gothic * 1.25f);
        }
        l.Rims(Gothic * 1.2f, Tile.StoneBlock);
        l.Spire(2f, 9f, Tile.StoneBlock, Gothic, 0.75f);
        l.Ball(new(0f, l.Top + 9.2f, -0.75f), Vector3.One * 0.5f, Tile.Gold, new(0.85f, 0.65f, 0.2f));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// A castle courtyard round part of the test map: packed earth with cobbled walks, stone walls with battlements, open sky, and Gothic arches where it joins
// another yard. The node stands in the middle of the floor. Nobody gets over the walls: they go on, unseen, above the battlements.
[GlobalClass]
public partial class CastleYard : Node3D
{
    [Export] public Vector3 Size { get; set; } = new(40f, 9f, 40f);     // inside, and how high the walls are
    [Export] public bool OpenSouth { get; set; }                        // no wall on the +Z side, to join onto another yard
    [Export] public Vector3 NorthDoor { get; set; }                     // a row of arches in the -Z wall: x from, x to, height. 8 m each
    [Export] public bool Cloister { get; set; }                         // a covered walk behind arches along the -X wall
    [Export] public Godot.Collections.Array<NodePath> Floors { get; set; } = new();  // floors of the scene to give the same ground. Paths, not nodes: a list of nodes is lost when the scene is saved before a build

    public const float Bay = 8f, Walk = 4f;     // an arch, and how deep the covered walk is
    private const float Thick = 1f, Unseen = 26f;

    private readonly Dictionary<Material, SurfaceTool> _looks = new();
    private StaticBody3D _stone;
    private float X => Size.X * 0.5f;
    private float Z => Size.Z * 0.5f;

    public override void _Ready()
    {
        foreach (var floor in Floors) GetNode<CsgBox3D>(floor).Material = YardModel.Ground;
        _stone = new StaticBody3D { CollisionMask = 0 };
        _stone.SetMeta("surface", "stone");     // for footsteps
        AddChild(_stone);
        Solid(YardModel.Ground, new(0f, -0.5f, 0f), new(Size.X, 1f, Size.Z));
        Walls();
        if (Cloister) Covered();
        foreach (var (material, tool) in _looks) AddChild(new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = material });
        _looks.Clear();
        YardModel.Foot(_stone.GetChildren().OfType<CollisionShape3D>().Select(c => c.GlobalTransform * c.Shape.GetDebugMesh().GetAabb()));
        Leaves();
    }

    private void Walls()
    {
        float h = Size.Y, out_ = Thick * 0.5f;
        foreach (float side in new[] { -1f, 1f }) Wall(new(side * (X + out_), 0f, 0f), Size.Z + 2f * Thick, false, -side);
        if (!OpenSouth) Wall(new(0f, 0f, Z + out_), Size.X, true, -1f);
        float from = NorthDoor.X, to = NorthDoor.Y;
        if (to <= from) { Wall(new(0f, 0f, -Z - out_), Size.X, true, 1f); return; }
        if (from > -X) Wall(new((from - X) * 0.5f, 0f, -Z - out_), from + X, true, 1f);
        if (to < X) Wall(new((to + X) * 0.5f, 0f, -Z - out_), X - to, true, 1f);
        for (float x = from + Bay * 0.5f; x < to; x += Bay) Arch(new(x, 0f, -Z - out_), 0f);
        Teeth(new((from + to) * 0.5f, h, -Z - out_), to - from, true);
        Block(new((from + to) * 0.5f, (h + Unseen) * 0.5f, -Z - out_), new(to - from, Unseen - h, Thick));
    }

    // One wall, its foot in the middle of it at at. in_: which way the yard is
    private void Wall(Vector3 at, float length, bool alongX, float in_)
    {
        float h = Size.Y;
        Vector3 Long(float l, float y, float t) => alongX ? new(l, y, t) : new(t, y, l);
        Vector3 Along(float l, float y, float t) => at + (alongX ? new Vector3(l, y, t) : new Vector3(t, y, l));
        Solid(YardModel.Wall, Along(0f, h * 0.5f, 0f), Long(length, h, Thick));
        Block(Along(0f, (h + Unseen) * 0.5f, 0f), Long(length, Unseen - h, Thick));
        // A sloping foot, a string course, and a flat buttress between every two bays: all flat enough to run past
        Look(YardModel.Block, Along(0f, h - 0.7f, in_ * (Thick * 0.5f + 0.02f)), Long(length, 0.22f, 0.16f));
        Look(YardModel.Block, Along(0f, 0.15f, in_ * (Thick * 0.5f + 0.01f)), Long(length, 0.3f, 0.1f));
        int bays = Mathf.Max(1, Mathf.RoundToInt(length / Bay));
        for (int i = 1; i < bays; i++) Look(YardModel.Block, Along(-length * 0.5f + i * length / bays, (h - 0.8f) * 0.5f, in_ * (Thick * 0.5f + 0.02f)), Long(0.7f, h - 0.8f, 0.14f));
        Teeth(at + Vector3.Up * h, length, alongX);
    }

    private void Teeth(Vector3 at, float length, bool alongX)
    {
        int teeth = Mathf.Max(2, Mathf.RoundToInt(length / 2.4f));
        for (int i = 0; i < teeth; i++)
        {
            float l = -length * 0.5f + (i + 0.5f) * length / teeth;
            Look(YardModel.Wall, at + (alongX ? new Vector3(l, 0.55f, 0f) : new Vector3(0f, 0.55f, l)), alongX ? new(1.3f, 1.1f, Thick) : new(Thick, 1.1f, 1.3f));
            Look(YardModel.Block, at + (alongX ? new Vector3(l, 1.14f, 0f) : new Vector3(0f, 1.14f, l)), alongX ? new(1.44f, 0.1f, Thick + 0.14f) : new(Thick + 0.14f, 0.1f, 1.44f));
        }
    }

    // One bay of the arcade, and what of it is solid: the piers and the wall above the opening
    private void Arch(Vector3 at, float yaw)
    {
        var turn = new Basis(Vector3.Up, yaw);
        var arch = YardModel.Make("arch");
        arch.Transform = new(turn, at);
        AddChild(arch);
        foreach (float side in new[] { -1f, 1f })
        {
            Block(at + turn * new Vector3(side * 3.7f, 4.5f, 0f), new(0.6f, 9f, 1f), turn);
            Block(at + turn * new Vector3(side * 2.9f, 7.2f, 0f), new(1f, 3.6f, 0.8f), turn);
        }
        Block(at + turn * new Vector3(0f, 8.3f, 0f), new(8f, 1.4f, 0.8f), turn);
    }

    // The arches stand Walk metres off the wall, with a plank roof over the way between and a fire at every other pier
    private void Covered()
    {
        float x = -X + Walk;
        int i = 0;
        for (float z = -Z + Bay * 0.5f; z < Z; z += Bay, i++)
        {
            Arch(new(x, 0f, z), Mathf.Pi * 0.5f);
            if (i > 0) Look(YardModel.Planks, new(-X + Walk * 0.5f, 8.72f, z - Bay * 0.5f), new(Walk, 0.3f, 0.3f));
            if (i % 2 == 1) YardProps.Brazier(this, new(-X + 0.7f, 0f, z - Bay * 0.5f + 4f));
        }
        Solid(YardModel.Planks, new(-X + Walk * 0.5f, 9f, 0f), new(Walk, 0.2f, Size.Z));
    }

    // Autumn leaves, thickest along the walls
    private void Leaves()
    {
        var rng = new RandomNumberGenerator { Seed = 5 };
        int count = (int)((Size.X + Size.Z) * 9f);
        var leaves = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = count,
            Mesh = new PlaneMesh { Size = new(0.13f, 0.17f), Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled } },
        };
        for (int i = 0; i < count; i++)
        {
            float off = 0.1f + rng.Randf() * rng.Randf() * 5f, along = rng.RandfRange(-1f, 1f);
            int side = rng.RandiRange(0, OpenSouth || NorthDoor.Y > NorthDoor.X ? 2 : 3);
            Vector3 at = side switch { 0 => new(-X + off, 0f, along * Z), 1 => new(X - off, 0f, along * Z), 2 => new(along * X, 0f, OpenSouth ? -Z + off : Z - off), _ => new(along * X, 0f, -Z + off) };
            var turn = Basis.FromEuler(new(rng.RandfRange(-0.25f, 0.25f), rng.Randf() * Mathf.Tau, rng.RandfRange(-0.25f, 0.25f)));
            leaves.SetInstanceTransform(i, new(turn, at + Vector3.Up * rng.RandfRange(0.02f, 0.05f)));
            leaves.SetInstanceColor(i, new Color(0.62f, 0.2f, 0.07f).Lerp(new(0.82f, 0.5f, 0.12f), rng.Randf()));
        }
        AddChild(new MultiMeshInstance3D { Name = "Leaves", Multimesh = leaves, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private void Solid(Material material, Vector3 at, Vector3 size) { Block(at, size); Look(material, at, size); }

    private void Block(Vector3 at, Vector3 size, Basis? turn = null)
        => _stone.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Transform = new(turn ?? Basis.Identity, at) });

    private void Look(Material material, Vector3 at, Vector3 size)
    {
        if (!_looks.TryGetValue(material, out var tool)) _looks[material] = tool = new SurfaceTool();
        tool.AppendFrom(new BoxMesh { Size = size }, 0, new(Basis.Identity, at));
    }
}

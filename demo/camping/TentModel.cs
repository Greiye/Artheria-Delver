using System;
using System.Collections.Generic;
using Godot;

// What a tent looks like and what one bumps into. As a preview it has no body and is all one see-through color.
public partial class TentModel : Node3D
{
    private const float Seen = 0.22f;       // of the canvas, from inside
    private const float Thick = 0.08f, Eaves = 0.14f;

    public TentKind Kind { get; init; }
    public bool Preview { get; init; }
    public StaticBody3D Body { get; private set; }

    private readonly StandardMaterial3D[] _canvas = new StandardMaterial3D[3];      // the two colors of cloth, and the poles
    private StandardMaterial3D _glass;
    private Node3D _bed;

    public override void _Ready()
    {
        _glass = new() { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        _canvas[0] = Cloth(Kind.Canvas);
        _canvas[1] = Cloth(Kind.Trim);
        _canvas[2] = (StandardMaterial3D)GD.Load<StandardMaterial3D>(OpenWorld.Folder + "/textures/beam.tres").Duplicate();
        Canvas();
        Poles();
        if (Preview) return;
        Box(new(0f, 0.01f, 0f), new(Kind.Floor.X - 0.05f, 0.02f, Kind.Floor.Y - 0.05f), Wood("earth"));
        Walls();
    }

    private static StandardMaterial3D Cloth(Color color)
    {
        var cloth = (StandardMaterial3D)GD.Load<StandardMaterial3D>(OpenWorld.Folder + "/textures/cloth_red.tres").Duplicate();
        (cloth.AlbedoColor, cloth.CullMode) = (color, BaseMaterial3D.CullModeEnum.Disabled);
        return cloth;
    }

    private Material Wood(string name) => Preview ? _glass : GD.Load<Material>($"{OpenWorld.Folder}/textures/{name}.tres");

    public void Tint(bool fits) => _glass.AlbedoColor = fits ? new(0.25f, 1f, 0.45f, 0.4f) : new(1f, 0.25f, 0.2f, 0.4f);

    // With somebody inside the canvas and its poles are see-through, so the camera behind them has something to look at
    public void SeeThrough(bool on)
    {
        foreach (var cloth in _canvas)
        {
            cloth.Transparency = on ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled;
            cloth.AlbedoColor = cloth.AlbedoColor with { A = on ? Seen : 1f };
        }
    }

    // ---------- the canvas ----------
    private readonly List<Vector3>[] _faces = [new(), new()];
    private readonly List<Vector3> _above = new();      // roof and gables, for the body

    private void Quad(int cloth, Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool above = false)
    {
        Vector3[] both = [a, b, c, a, c, d];
        _faces[cloth].AddRange(both);
        if (above) _above.AddRange(both);
    }

    private void Canvas()
    {
        float x = Kind.Floor.X * 0.5f, z = Kind.Floor.Y * 0.5f, wall = Kind.Wall, top = Kind.Top, door = Kind.Door * 0.5f;
        int strips = Kind.Pavilion ? 10 : 1;
        // Along each wall, in strips of two colors on the pavilion
        void Side(Vector3 from, Vector3 to)
        {
            for (int i = 0; i < strips; i++)
            {
                Vector3 a = from.Lerp(to, i / (float)strips), b = from.Lerp(to, (i + 1f) / strips);
                Quad(i % 2, a, b, b + Vector3.Up * wall, a + Vector3.Up * wall);
                if (Kind.Pavilion)
                {
                    // The roof comes to a point, and hangs over the wall with a scalloped edge
                    Vector3 Out(Vector3 at) => new(at.X * (1f + Eaves * 0.5f), wall - 0.05f, at.Z * (1f + Eaves * 0.5f));
                    Vector3 peak = Vector3.Up * top, left = Out(a), right = Out(b), low = (left + right) * 0.5f + Vector3.Down * 0.32f;
                    Quad(i % 2, left, right, peak, peak, true);
                    Quad((i + 1) % 2, left, low, right, right);
                }
            }
        }
        Side(new(-x, 0f, z), new(-x, 0f, -z));
        Side(new(x, 0f, -z), new(x, 0f, z));
        if (Kind.Pavilion)
        {
            Side(new(-x, 0f, -z), new(x, 0f, -z));
            strips = 4;     // the front: the same roof over a doorway
            Front(1);
        }
        else
        {
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 ridge = Vector3.Up * top, eave = new(side * x, wall, 0f), over = eave + (eave - ridge).Normalized() * Eaves;
                Vector3 front = Vector3.Back * (z + Eaves), back = Vector3.Forward * (z + Eaves);
                Quad(0, ridge + front, over + front, over + back, ridge + back, true);
                // A band of the other color along the edge
                Quad(1, over + front, over + front + Vector3.Down * 0.12f, over + back + Vector3.Down * 0.12f, over + back);
            }
            Quad(0, new(-x, 0f, -z), new(x, 0f, -z), new(x, wall, -z), new(-x, wall, -z));
            Quad(0, new(-x, wall, -z), new(x, wall, -z), new(0f, top, -z), new(0f, top, -z), true);
            Front(0);
        }

        // The front on both sides of the door, and the flaps tied back
        void Front(int trim)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                float inner = side * door;
                Quad(0, new(side * x, 0f, z), new(inner, 0f, z), new(inner, Kind.HeightAt(inner), z), new(side * x, wall, z));
                Quad(1, new(inner, 0f, z), new(inner + side * 0.3f, 0f, z + 0.18f), new(inner + side * 0.12f, Kind.HeightAt(inner) * 0.6f, z + 0.1f), new(inner, Kind.HeightAt(inner), z));
            }
            if (trim == 0) return;
            for (int i = 0; i < 10; i++)
            {
                Vector3 a = new(Mathf.Lerp(-x, x, i / 10f), 0f, z), b = new(Mathf.Lerp(-x, x, (i + 1f) / 10f), 0f, z);
                Vector3 Out(Vector3 at) => new(at.X * (1f + Eaves * 0.5f), wall - 0.05f, at.Z * (1f + Eaves * 0.5f));
                Quad(i % 2, Out(a), Out(b), Vector3.Up * top, Vector3.Up * top, true);
                Quad((i + 1) % 2, Out(a), (Out(a) + Out(b)) * 0.5f + Vector3.Down * 0.32f, Out(b), Out(b));
            }
        }

        for (int cloth = 0; cloth < 2; cloth++)
        {
            var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            foreach (var at in _faces[cloth]) { tool.SetSmoothGroup(uint.MaxValue); tool.AddVertex(at); }
            tool.GenerateNormals();
            AddChild(new MeshInstance3D { Name = $"Canvas{cloth}", Mesh = tool.Commit(), MaterialOverride = Preview ? _glass : _canvas[cloth] });
        }
    }

    private void Poles()
    {
        float x = Kind.Floor.X * 0.5f, z = Kind.Floor.Y * 0.5f;
        Material beam = Preview ? _glass : _canvas[2];
        if (Kind.Pavilion)
        {
            Pole(Vector3.Zero, Vector3.Up * (Kind.Top + 0.7f), 0.07f, beam);
            foreach (float side in new[] { -1f, 1f }) foreach (float end in new[] { -1f, 1f }) Pole(new(side * x, 0f, end * z), new(side * x, Kind.Wall, end * z), 0.05f, beam);
            var flag = new PrismMesh { Size = new(0.45f, 0.8f, 0.02f) };
            AddChild(new MeshInstance3D { Mesh = flag, MaterialOverride = Preview ? _glass : _canvas[1], Position = new(0.42f, Kind.Top + 0.45f, 0f), RotationDegrees = new(0f, 0f, -90f) });
        }
        else
        {
            Pole(new(0f, Kind.Top, z + 0.25f), new(0f, Kind.Top, -z - 0.25f), 0.035f, beam);
            foreach (float side in new[] { -1f, 1f }) Pole(new(side * Kind.Door * 0.5f, 0f, z), new(side * Kind.Door * 0.5f, Kind.HeightAt(Kind.Door * 0.5f), z), 0.03f, beam);
            Pole(new(0f, 0f, -z), new(0f, Kind.Top, -z), 0.035f, beam);
        }
        // Ropes and pegs
        foreach (float side in new[] { -1f, 1f })
            foreach (float end in new[] { -1f, 1f })
            {
                Vector3 peg = new(side * (x + 0.7f), 0f, end * (z + 0.3f));
                Pole(new(side * x, Kind.Wall, end * z), peg, 0.012f, Wood("cloth_gold"));
                Pole(peg - new Vector3(0f, 0.05f, 0f), peg + new Vector3(side * 0.05f, 0.18f, 0f), 0.025f, beam);
            }
    }

    private void Pole(Vector3 from, Vector3 to, float thick, Material of)
    {
        Vector3 way = to - from;
        var turn = Mathf.Abs(way.Normalized().Dot(Vector3.Up)) > 0.999f ? Basis.Identity : new Basis(new Quaternion(Vector3.Up, way.Normalized()));
        AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = thick, BottomRadius = thick, Height = way.Length(), RadialSegments = 6, Rings = 0 }, MaterialOverride = of, Transform = new(turn, (from + to) * 0.5f) });
    }

    private MeshInstance3D Box(Vector3 at, Vector3 size, Material of, Node3D on = null)
    {
        var box = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = of, Position = at };
        (on ?? this).AddChild(box);
        return box;
    }

    // ---------- the body ----------
    private void Walls()
    {
        float x = Kind.Floor.X * 0.5f, z = Kind.Floor.Y * 0.5f, wall = Kind.Wall, front = x - Kind.Door * 0.5f;
        AddChild(Body = new StaticBody3D { Name = "Body" });
        Body.SetMeta("surface", "straw");       // soft: an arrow sticks in it
        void Solid(Vector3 at, Vector3 size) => Body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
        foreach (float side in new[] { -1f, 1f })
        {
            Solid(new(side * x, wall * 0.5f, 0f), new(Thick, wall, z * 2f));
            Solid(new(side * (x - front * 0.5f), wall * 0.5f, z), new(front, wall, Thick));
        }
        Solid(new(0f, wall * 0.5f, -z), new(x * 2f, wall, Thick));
        if (Kind.Pavilion) Body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.07f, Height = wall }, Position = Vector3.Up * wall * 0.5f });
        Body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = [.. _above], BackfaceCollision = true } });
    }

    // ---------- the bed ----------
    public bool HasBed
    {
        get => _bed != null;
        set
        {
            if (value == HasBed) return;
            if (!value) { _bed.QueueFree(); _bed = null; return; }
            AddChild(_bed = new Node3D { Name = "Bed", Position = Kind.BedAt });
            if (Kind.BedName == "bedroll") Bedroll();
            else
            {
                var model = GD.Load<PackedScene>("res://addons/building_module/props/kaykit-bed_decorated.glb").Instantiate<Node3D>();
                model.Scale = Vector3.One * 0.5f;
                model.Position = -PackKind.Around(model).GetCenter() with { Y = 0f };
                _bed.AddChild(model);
                var body = new StaticBody3D { Name = "Body" };
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(Kind.BedSize.X, 0.45f, Kind.BedSize.Y) }, Position = Vector3.Up * 0.225f });
                _bed.AddChild(body);
            }
        }
    }

    private void Bedroll()
    {
        var size = Kind.BedSize;
        Box(new(0f, 0.05f, 0f), new(size.X, 0.07f, size.Y), Wood("cloth_gold"), _bed);
        Box(new(0f, 0.09f, 0.22f), new(size.X + 0.04f, 0.07f, size.Y * 0.72f), Wood("cloth_blue"), _bed);
        Box(new(0f, 0.12f, -size.Y * 0.4f), new(size.X * 0.8f, 0.1f, 0.26f), _canvas[0], _bed);
    }

    // Rolled up, for the pack and the stall
    public static Node3D Rolled(TentKind kind)
    {
        float wide = kind == TentKind.Small ? 0.6f : 0.9f, thick = kind == TentKind.Small ? 0.24f : 0.3f;
        var roll = new Node3D();
        void Tube(float radius, float length, float at, Material of)
            => roll.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = 12 }, MaterialOverride = of, Position = new(at, 0f, 0f), RotationDegrees = new(0f, 0f, 90f) });
        Tube(thick, wide, 0f, Cloth(kind.Canvas));
        foreach (float side in new[] { -0.3f, 0.3f }) Tube(thick * 1.05f, 0.06f, side * wide, Cloth(kind.Trim));
        Tube(0.04f, wide * 1.25f, 0f, GD.Load<Material>(OpenWorld.Folder + "/textures/beam.tres"));
        return roll;
    }
}

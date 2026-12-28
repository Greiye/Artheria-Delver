using System;
using Godot;

namespace ParkourSports;

// Board, ring and net on a post. It stands at the middle of the ring's shadow on the floor; the court is on its -Z side.
public partial class Hoop : Node3D
{
    private const float Pipe = 0.011f, BoardBehind = 0.375f, NetLong = 0.42f;
    private const int Parts = 20;

    public Vector3 Ring => GlobalPosition + Vector3.Up * ShotMath.RimHeight;
    public Vector3 Front => -GlobalBasis.Z.Normalized();        // out over the court

    public event Action<Basketball> Swished;                    // through the ring from above
    public bool Clean { get; private set; }                     // and touched nothing on the way

    private MeshInstance3D _net;
    private float _swish;
    private Vector3 _ballWas;
    private Basketball _seen;

    public override void _Ready()
    {
        var orange = new StandardMaterial3D { AlbedoColor = new(0.9f, 0.28f, 0.05f), Roughness = 0.5f, Metallic = 0.4f };
        var steel = new StandardMaterial3D { AlbedoColor = new(0.14f, 0.15f, 0.17f), Roughness = 0.6f };
        var glass = new StandardMaterial3D { AlbedoColor = new(0.86f, 0.9f, 0.94f), Roughness = 0.25f };
        var paint = new StandardMaterial3D { AlbedoColor = new(0.75f, 0.1f, 0.08f), Roughness = 0.6f };

        var rim = new StaticBody3D { CollisionLayer = Basketball.RimLayer, CollisionMask = 0, PhysicsMaterialOverride = new PhysicsMaterial { Bounce = 0.45f, Friction = 0.4f } };
        rim.SetMeta("court", "rim");
        float ring = ShotMath.RimRadius + Pipe, side = Mathf.Tau * ring / Parts;
        for (int i = 0; i < Parts; i++)
        {
            float a = Mathf.Tau * i / Parts;
            rim.AddChild(new CollisionShape3D
            {
                Shape = new CapsuleShape3D { Radius = Pipe, Height = side + Pipe * 2f },
                Transform = new Transform3D(new Basis(Vector3.Up, -a) * new Basis(Vector3.Right, Mathf.Pi * 0.5f), new Vector3(Mathf.Cos(a) * ring, ShotMath.RimHeight, Mathf.Sin(a) * ring)),
            });
        }
        rim.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = ShotMath.RimRadius, OuterRadius = ShotMath.RimRadius + Pipe * 2f, Rings = 32, RingSegments = 8 }, MaterialOverride = orange, Position = Vector3.Up * ShotMath.RimHeight });
        AddChild(rim);
        Part(rim, new(0f, ShotMath.RimHeight - 0.02f, (ring + BoardBehind) * 0.5f), new(0.12f, 0.03f, BoardBehind - ring), orange);

        var board = new StaticBody3D { CollisionLayer = 1 | Basketball.RimLayer, CollisionMask = 0, PhysicsMaterialOverride = new PhysicsMaterial { Bounce = 0.35f, Friction = 0.5f } };
        board.SetMeta("court", "board");
        AddChild(board);
        const float middle = ShotMath.RimHeight - 0.15f + 0.525f;
        Part(board, new(0f, middle, BoardBehind + 0.025f), new(1.8f, 1.05f, 0.05f), glass, true);
        // The square to aim at, and the edge
        void Frame(Vector2 size, float y, float wide, Material material)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Part(board, new(s * (size.X - wide) * 0.5f, y, BoardBehind - 0.002f), new(wide, size.Y, 0.006f), material);
                Part(board, new(0f, y + s * (size.Y - wide) * 0.5f, BoardBehind - 0.002f), new(size.X, wide, 0.006f), material);
            }
        }
        Frame(new(0.59f, 0.45f), ShotMath.RimHeight + 0.225f, 0.05f, paint);
        Frame(new(1.8f, 1.05f), middle, 0.05f, paint);

        var post = new StaticBody3D();
        post.SetMeta("court", "post");
        AddChild(post);
        Part(post, new(0f, 1.6f, 1.55f), new(0.2f, 3.2f, 0.2f), steel, true);
        Part(post, new(0f, 3.15f, 1f), new(0.12f, 0.12f, 1.2f), steel);
        Part(post, new(0f, 2.85f, 1.05f), new(0.08f, 0.08f, 1.15f), steel);

        AddChild(_net = new MeshInstance3D { Mesh = Net(), Position = Vector3.Up * ShotMath.RimHeight, MaterialOverride = new StandardMaterial3D { AlbedoColor = new(0.95f, 0.95f, 0.95f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled } });
    }

    private static void Part(Node3D on, Vector3 at, Vector3 size, Material material, bool solid = false)
    {
        on.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = material });
        if (solid) on.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
    }

    // Cords crossing on their way down, each a thin ribbon
    private static ArrayMesh Net()
    {
        const int cords = 12, rows = 5;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 Knot(int row, float turn)
        {
            float t = row / (float)rows, wide = Mathf.Lerp(ShotMath.RimRadius, 0.13f, Mathf.Sqrt(t)), a = Mathf.Tau * turn / cords;
            return new(Mathf.Cos(a) * wide, -t * NetLong, Mathf.Sin(a) * wide);
        }
        void Cord(Vector3 a, Vector3 b)
        {
            Vector3 out_ = ((a + b) with { Y = 0f }).Normalized(), across = (b - a).Cross(out_).Normalized() * 0.004f;
            foreach (var p in new[] { a - across, a + across, b + across, a - across, b + across, b - across }) tool.AddVertex(p);
        }
        for (int row = 0; row < rows; row++)
            for (int i = 0; i < cords; i++)
            {
                float turn = i + (row % 2) * 0.5f;
                Cord(Knot(row, turn), Knot(row + 1, turn + 0.5f));
                Cord(Knot(row, turn), Knot(row + 1, turn - 0.5f));
            }
        return tool.Commit();
    }

    public void Watch(Basketball ball)
    {
        _seen = ball;
        ball.Bounced += (_, _, on) => { if (on is "rim" or "board") Clean = false; };
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsInstanceValid(_seen)) return;
        Vector3 now = _seen.GlobalPosition, ring = Ring;
        if (_seen.State == BallState.Held) Clean = true;
        else if (_ballWas.Y >= ring.Y && now.Y < ring.Y && _ballWas.Y - now.Y < 1f)
        {
            Vector3 at = _ballWas.Lerp(now, (_ballWas.Y - ring.Y) / (_ballWas.Y - now.Y));
            if (((at - ring) with { Y = 0f }).Length() < ShotMath.RimRadius) { _seen.Snag(); _swish = 1f; Swished?.Invoke(_seen); }
        }
        _ballWas = now;
    }

    public override void _Process(double delta)
    {
        if (_swish <= 0f) return;
        _swish = Mathf.Max(0f, _swish - (float)delta * 1.8f);
        float kick = Mathf.Sin(_swish * 14f) * _swish;
        _net.Scale = new Vector3(1f + kick * 0.12f, 1f - kick * 0.28f, 1f + kick * 0.12f);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Rideables;

// A stop along the path: how far along, and how long it waits there
public sealed record Stop(string Name, float At, float Wait);

// A deck that goes along a path from stop to stop and back again, or round and round where the path is closed. People stand and walk on it:
// Godot carries whoever stands on an AnimatableBody3D. It waits for anyone in its way. It doesn't turn with the path.
// It belongs to the world and not to a cell, so it goes on where nobody sees it.
public partial class PathTransit : AnimatableBody3D
{
    [Export] public float Speed { get; set; } = 2f;             // m/s
    [Export] public float Eases { get; set; } = 1.2f;           // m/s², on leaving and arriving
    [Export] public float Room { get; set; } = 0.5f;            // metres kept clear in front of it
    [Export(PropertyHint.Layers3DPhysics)] public uint People { get; set; } = 1;

    public Path3D Way { get; init; }
    public Stop[] Stops { get; init; } = [];                    // in order along the path
    public Vector3 Deck { get; init; } = new(4f, 0.4f, 5f);     // what people stand on. Its top is at the origin
    public Vector3 Clear { get; init; } = new(4f, 2f, 5f);      // what must be free ahead, from the underside up

    public float Along { get; private set; }
    public Stop At { get; private set; }                        // null between two
    public Stop Next => Stops[_next];
    public bool Blocked { get; private set; }
    public Vector3 Going { get; private set; }
    public event Action<Stop> Arrived, Left;

    private PhysicsShapeQueryParameters3D _ahead;     // kept, not made anew each step
    private int _next, _step = 1;
    private float _wait, _speed;

    public override void _Ready()
    {
        SyncToPhysics = true;
        ProcessPhysicsPriority = -20;       // before the people on it
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Deck }, Position = Vector3.Down * Deck.Y * 0.5f });
        (Along, At, _wait) = (Stops[0].At, Stops[0], Stops[0].Wait);
        _next = 1;
        GlobalPosition = Place(Along);
    }

    private Vector3 Place(float along) => Way.GlobalTransform * Way.Curve.SampleBaked(along, true);

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Going = Vector3.Zero;
        if (At != null)
        {
            if ((_wait -= dt) > 0f) return;
            Left?.Invoke(At);
            At = null;
        }
        float length = Way.Curve.GetBakedLength(), left = Next.At - Along;
        if (Way.Curve.Closed && left * _step < 0f) left += _step * length;
        float way = Mathf.Sign(left), far = Mathf.Abs(left);
        Vector3 ahead = Place(Wrap(Along + way * 0.2f, length)) - Place(Along);
        Blocked = far > 0.05f && InTheWay(ahead.Normalized());
        // Stops short for somebody, and slows down so as to be still when it gets there
        _speed = Blocked ? 0f : Mathf.MoveToward(_speed, Mathf.Min(Speed, Mathf.Sqrt(2f * Eases * far) + 0.05f), Eases * dt * (_speed > 0f ? 2f : 1f));
        float go = Mathf.Min(far, _speed * dt);
        Vector3 from = Place(Along);
        Along = Wrap(Along + way * go, length);
        Vector3 to = Place(Along);
        Going = (to - from) / dt;
        GlobalPosition = to;
        if (far - go > 0.001f) return;
        (Along, At, _wait, _speed) = (Next.At, Next, Next.Wait, 0f);
        if (Way.Curve.Closed) _next = (_next + 1) % Stops.Length;
        else
        {
            if (_next + _step < 0 || _next + _step >= Stops.Length) _step = -_step;
            _next += _step;
        }
        Arrived?.Invoke(At);
    }

    private float Wrap(float along, float length) => Way.Curve.Closed ? Mathf.PosMod(along, length) : Mathf.Clamp(along, 0f, length);

    // Anyone who isn't on the deck, in the space it is about to be in
    private bool InTheWay(Vector3 way)
    {
        if (way == Vector3.Zero) return false;
        _ahead ??= new() { Shape = new BoxShape3D { Size = Clear - Vector3.One * 0.1f }, CollisionMask = People, Exclude = [GetRid()] };
        _ahead.Transform = new(GlobalBasis, GlobalPosition + Vector3.Up * (Clear.Y * 0.5f - Deck.Y) + way * Room);
        var hits = GetWorld3D().DirectSpaceState.IntersectShape(_ahead, 16);
        foreach (var hit in hits)
        {
            using var one = hit;
            if (one["collider"].AsGodotObject() is not CharacterBody3D body || IsAncestorOf(body)) continue;
            Vector3 at = GlobalBasis.Inverse() * (body.GlobalPosition - GlobalPosition);
            bool on = at.Y > -0.15f && Mathf.Abs(at.X) < Deck.X * 0.5f + 0.2f && Mathf.Abs(at.Z) < Deck.Z * 0.5f + 0.2f;
            if (!on) return true;
        }
        return false;
    }

    // A box that belongs to it, solid unless told otherwise. Position from the middle of the deck's top
    public MeshInstance3D Fit(Vector3 at, Vector3 size, Material paint, bool solid = true)
    {
        var mesh = new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = paint }, Position = at };
        AddChild(mesh);
        if (solid) AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
        return mesh;
    }
}

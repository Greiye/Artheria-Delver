using Godot;

namespace Rideables;

// The part a horse and a boat have in common: a body of its own that somebody can be on
public abstract partial class Mount : CharacterBody3D, IRideable
{
    [Export(PropertyHint.Layers3DPhysics)] public uint World { get; set; } = 1;

    public Node3D Seat { get; protected set; }
    public abstract string Pose { get; }
    public float PoseAt { get; protected set; }
    public Node3D Rider { get; private set; }
    public bool Occupied => Rider != null;
    public Vector3 Going => Velocity;
    public float Speed { get; protected set; }      // m/s along its nose

    protected Vector3 Nose => -GlobalBasis.Z with { Y = 0f };

    public virtual bool CanEnter(Node3D rider) => !Occupied;
    public virtual void Enter(Node3D rider)
    {
        Rider = rider;
        if (rider is PhysicsBody3D body) { AddCollisionExceptionWith(body); body.AddCollisionExceptionWith(this); }
    }

    public abstract void Drive(DriveInput input, float delta);
    protected abstract Vector3[] Sides { get; }
    protected virtual float FeetAt => GlobalPosition.Y;

    public virtual bool TryExit(out Vector3 spot)
    {
        spot = default;
        if (Rider == null) return false;
        var ignore = new Godot.Collections.Array<Rid> { GetRid() };
        if (Rider is CollisionObject3D body) ignore.Add(body.GetRid());
        if (!StandingRoom.Find(this, Sides, FeetAt, World, ignore, out spot)) return false;
        Leave();
        return true;
    }

    public virtual void Leave()
    {
        if (Rider is PhysicsBody3D body && IsInstanceValid(body)) { RemoveCollisionExceptionWith(body); body.RemoveCollisionExceptionWith(this); }
        Rider = null;
    }

    protected Godot.Collections.Dictionary Ray(Vector3 from, Vector3 to)
    {
        var ignore = new Godot.Collections.Array<Rid> { GetRid() };
        if (Rider is CollisionObject3D body) ignore.Add(body.GetRid());
        return GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, World, ignore));
    }
}

using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourMovement;

// For things outside that take hold of a limp body: nail a part of it to a wall, pull it on a rope, carry it through the air.
// Only while IsActive. The bodies go with the ragdoll, so keep asking IsInstanceValid.
public partial class ParkourRagdoll
{
    public bool FeelsKnocks { get; set; }               // Impact is told even when it is Lifeless

    public IEnumerable<RigidBody3D> Bodies => _parts.Select(p => p.Body);
    public RigidBody3D Limb(string name) => _parts.Find(p => p.Name == name)?.Body;
    public float Speed => IsActive ? _parts[0].Body.LinearVelocity.Length() : 0f;
    public float Friction { set { if (_skin != null) _skin.Friction = value; } }

    // The part whose length passes closest to a point, and how far off that is
    public RigidBody3D PartNear(Vector3 at, out float off)
    {
        RigidBody3D best = null;
        off = float.MaxValue;
        foreach (var part in _parts)
        {
            Vector3 half = part.Body.GlobalBasis * part.RestDirection * part.Length * 0.5f, middle = part.Body.GlobalPosition;
            float far = Geometry3D.GetClosestPointToSegment(at, middle - half, middle + half).DistanceTo(at);
            if (far < off) (best, off) = (part.Body, far);
        }
        return best;
    }

    public bool OnGround(out Vector3 floor) => FindGround(Center, out floor) && Center.Y - floor.Y < 0.6f;

    // How it lies: the way a person on their feet would face to lie down like this, and whether that is on the front
    public (Vector3 Facing, bool OnFront) Lying()
    {
        Quaternion chest = _parts[1].Body.Quaternion;
        bool onFront = (chest * Vector3.Back).Y < 0f;
        Vector3 up = (chest * Vector3.Up) with { Y = 0f } * (onFront ? 1f : -1f);
        return (up.LengthSquared() > 0.01f ? up.Normalized() : -Motor.Body.GlobalBasis.Z, onFront);
    }

    // Changes the speed of one part, and of the rest by this share of it. Without a part, of all alike
    public void Shove(Vector3 by, RigidBody3D part = null, float rest = 1f)
    {
        foreach (var p in _parts) p.Body.LinearVelocity += part == null || p.Body == part ? by : by * rest;
    }

    // Holds the middle of a part where it is now. Free what comes back to let it go
    public Node3D Pin(RigidBody3D part)
    {
        var anchor = new StaticBody3D { Position = part.GlobalPosition, CollisionLayer = 0, CollisionMask = 0 };
        _root.AddChild(anchor);
        var joint = new PinJoint3D();
        anchor.AddChild(joint);
        joint.NodeA = joint.GetPathTo(part);
        joint.NodeB = joint.GetPathTo(anchor);
        return anchor;
    }

    // Ends it with the pose easing into whatever the animation has. The host ends it for the motor: CancelAll
    public void EaseOut() { if (IsActive) Fade(); }
}

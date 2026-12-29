using System;
using Godot;

namespace ParkourMovement;

// Keeps the drawn body out of walls and furniture. Only a capsule collides while a character is on its feet, so a fist, a foot or a
// head can reach through what the capsule is stopped by: here the limb gives, or for the head and trunk the whole body does.
// Add it with LimbClearance.Add, after every modifier that places a limb. It costs a ray and a shape cast a frame with nothing near.
public partial class LimbClearance : SkeletonModifier3D
{
    public CollisionObject3D Body { get; set; }
    public Func<bool> Suspended { get; set; }       // while the hands or feet are on something on purpose
    public Func<bool> HandsBusy { get; set; }       // while only the hands are, as in a vault
    public Func<bool> Lying { get; set; }           // stretched out further than the capsule: the whole body gives, not a limb
    public Func<bool> Limp { get; set; }            // the same, any way up: the ground counts too, and the joints are left as they are
    public uint Mask { get; set; } = 3;             // the world, and the small things nobody trips over
    public float Return { get; set; } = 0.5f;       // m/s a limb goes back to the animation

    public float Most { get; private set; }         // how far something is held out of the way now, metres

    private const float Lowest = 0.15f;             // metres over the feet: below is the ground

    private static readonly string[] Names = { "Hips", "Spine1", "Neck", "Head", "HeadTop_End", "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand", "LeftLeg", "LeftFoot", "LeftToeBase", "RightLeg", "RightFoot", "RightToeBase" };

    // Balls along the bones: limb (0 the trunk, then left arm, right arm, left leg, right leg), the two bones, how far along, how thick, and whether that is the trunk or the joint in the middle of a limb
    private static readonly (int Limb, int From, int To, float At, float Thick, bool Joint)[] Balls =
    {
        (0, 0, 1, 0.3f, 0.1f, true), (0, 1, 2, 0.5f, 0.09f, true), (0, 3, 4, 0.5f, 0.09f, true), (0, 3, 4, 1f, 0.075f, true),
        (1, 5, 6, 1f, 0.045f, true), (1, 6, 7, 0.5f, 0.045f, false), (1, 6, 7, 1.15f, 0.045f, false),
        (2, 8, 9, 1f, 0.045f, true), (2, 9, 10, 0.5f, 0.045f, false), (2, 9, 10, 1.15f, 0.045f, false),
        (3, 11, 11, 0f, 0.06f, true), (3, 11, 12, 0.5f, 0.05f, false), (3, 12, 13, 1f, 0.04f, false),
        (4, 14, 14, 0f, 0.06f, true), (4, 14, 15, 0.5f, 0.05f, false), (4, 15, 16, 1f, 0.04f, false),
    };

    private readonly int[] _bones = new int[Names.Length];
    private readonly Vector3[] _push = new Vector3[5], _held = new Vector3[5];
    private readonly BoxShape3D _ball = new();     // a cube: with its middle inside a box, a sphere is told the wrong way out
    private ShapeCast3D _near, _one;
    private RayCast3D _out;
    private PhysicsShapeQueryParameters3D _query;
    private HandIK _arms, _legs;

    public static LimbClearance Add(Skeleton3D skeleton, CollisionObject3D body, Func<bool> suspended, Func<bool> handsBusy, Func<bool> lying, Func<bool> limp)
    {
        var clearance = new LimbClearance { Body = body, Suspended = suspended, HandsBusy = handsBusy, Lying = lying, Limp = limp, _arms = new HandIK(), _legs = StepFeet.LegIk() };
        skeleton.AddChild(clearance);
        skeleton.AddChild(clearance._arms);
        skeleton.AddChild(clearance._legs);
        return clearance;
    }

    public override void _Ready()
    {
        var sk = GetSkeleton();
        for (int n = 0; n < Names.Length; n++)
        {
            _bones[n] = -1;
            for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(Names[n])) { _bones[n] = i; break; }
        }
        ShapeCast3D Cast(Shape3D shape)
        {
            var cast = new ShapeCast3D { Shape = shape, TargetPosition = Vector3.Zero, CollisionMask = Mask, MaxResults = 1, Enabled = false, TopLevel = true };
            cast.AddException(Body);
            AddChild(cast);
            return cast;
        }
        _near = Cast(new BoxShape3D { Size = new Vector3(2f, 1.9f, 2f) });
        _one = Cast(_ball);
        AddChild(_out = new RayCast3D { CollisionMask = Mask, Enabled = false, TopLevel = true });
        _out.AddException(Body);
        _query = new() { Shape = _ball, CollisionMask = Mask, Exclude = new Godot.Collections.Array<Rid> { Body.GetRid() } };
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (Array.IndexOf(_bones, -1) >= 0) return;
        var sk = GetSkeleton();
        Transform3D world = sk.GlobalTransform;
        Array.Clear(_push);
        bool off = Suspended(), limp = Limp(), whole = limp || Lying(), hands = !HandsBusy();
        // Dropping past an edge, what is at the feet is in the way and not stood on. The capsule still rests on the edge by its
        // round end for a moment, so what counts is ground right underneath
        bool stands = hands && !off && Under(Body.GlobalPosition);
        float floor = limp ? float.MinValue : Body.GlobalPosition.Y + Lowest;
        // Somewhere sure to be clear: the line up the middle of the capsule, or the hips of a limp body
        Vector3 clear = limp ? world * sk.GetBoneGlobalPose(_bones[0]).Origin : Body.GlobalPosition;
        if (!off && Touches(_near, limp ? clear : clear + Vector3.Up * (stands ? Lowest + 0.95f : hands ? 0.95f : 0.6f)))
        {
            // An elbow or knee is only cleared by the body giving, so those come first. More than once, since out of one thing can be into another
            for (int pass = 0; pass < 4; pass++)
            {
                Vector3 most = Vector3.Zero;
                for (int limb = 0; limb < 5; limb++)
                    if (hands || limb is not (1 or 2)) most = Longer(most, Push(limb, _push[0], sk, world, floor, clear, limp, !whole, stands));
                _push[0] += most;
            }
            for (int limb = 1; limb < 5 && !limp; limb++)
                if (hands || limb is not (1 or 2)) _push[limb] = Push(limb, _push[0], sk, world, floor, clear, limp, false, stands);
        }
        Most = 0f;
        for (int i = 0; i < 5; i++)
        {
            // Out at once, back in its own time
            Vector3 back = _held[i].MoveToward(Vector3.Zero, (float)delta * (off ? 4f : !hands && i is (1 or 2) ? 20f : 1f) * Return);
            float along = _push[i].Length();
            _held[i] = along > 0f && back.Dot(_push[i]) < along * along ? _push[i] : back;
            Most = Mathf.Max(Most, _held[i].Length());
        }
        // The body gives, but not the hands that hold on: they stay where the hold is
        bool pinned = !hands && !off && !limp && _held[0] != Vector3.Zero;
        Vector3 left = world * sk.GetBoneGlobalPose(_bones[7]).Origin, right = world * sk.GetBoneGlobalPose(_bones[10]).Origin;
        if (_held[0] != Vector3.Zero)
        {
            Transform3D hips = sk.GetBoneGlobalPose(_bones[0]);
            hips.Origin += world.AffineInverse().Basis * _held[0];
            sk.SetBoneGlobalPose(_bones[0], hips);
        }
        _arms.Left = pinned ? new HandIK.Hand { Target = left, Weight = 1f } : Give(1, 7);
        _arms.Right = pinned ? new HandIK.Hand { Target = right, Weight = 1f } : Give(2, 10);
        _legs.Left.Shift = _held[3];
        _legs.Right.Shift = _held[4];
    }

    private static Vector3 Longer(Vector3 a, Vector3 b) => a.LengthSquared() >= b.LengthSquared() ? a : b;

    // The hand goes back, with the elbow down and away from what is in the way rather than into it
    private HandIK.Hand Give(int limb, int hand)
    {
        float far = _held[limb].Length();
        if (far < 0.001f) return default;
        float weight = Mathf.Min(far / 0.1f, 1f);
        var sk = GetSkeleton();
        return new HandIK.Hand { Target = sk.GlobalTransform * sk.GetBoneGlobalPose(_bones[hand]).Origin + _held[limb] / weight, Weight = weight, Joint = _held[limb] / far + Vector3.Down * 0.6f };
    }

    // How far a limb has to move to be clear, once it has been moved this far: the most of any ball on it
    private Vector3 Push(int limb, Vector3 moved, Skeleton3D sk, Transform3D world, float floor, Vector3 clear, bool limp, bool joints, bool standing)
    {
        Vector3 most = Vector3.Zero;
        foreach (var (of, from, to, at, thick, joint) in Balls)
        {
            if (of != limb || joints && !joint) continue;
            Vector3 a = sk.GetBoneGlobalPose(_bones[from]).Origin, b = sk.GetBoneGlobalPose(_bones[to]).Origin;
            Vector3 centre = world * (a + (b - a) * at) + moved;
            bool foot = standing && centre.Y < floor + thick;      // then the ground is only stood on
            // Right through a surface, seen from the body: back to this side of it, however thin it is
            _out.GlobalPosition = limp ? clear + moved : clear with { Y = Mathf.Max(centre.Y, floor) };
            _out.TargetPosition = centre - _out.GlobalPosition;
            _out.ForceRaycastUpdate();
            if (_out.IsColliding() && _out.GetCollisionNormal() is var normal && normal != Vector3.Zero && !(foot && normal.Y > 0.7f))
            {
                most = Longer(most, normal * ((_out.GetCollisionPoint() - centre).Dot(normal) + thick * 0.9f));
                continue;
            }
            _ball.Size = Vector3.One * thick * 1.8f;
            if (!Touches(_one, centre)) continue;
            _query.Transform = new Transform3D(Basis.Identity, centre);
            var pairs = Body.GetWorld3D().DirectSpaceState.CollideShape(_query, 4);
            for (int i = 0; i + 1 < pairs.Count; i += 2)
            {
                Vector3 push = pairs[i + 1] - pairs[i];
                if (!(foot && Mathf.Abs(push.Y) > push.Length() * 0.7f)) most = Longer(most, push);
            }
        }
        return most;
    }

    private bool Under(Vector3 feet)
    {
        _out.GlobalPosition = feet + Vector3.Up * 0.3f;
        _out.TargetPosition = Vector3.Down * 0.5f;
        _out.ForceRaycastUpdate();
        return _out.IsColliding();
    }

    private static bool Touches(ShapeCast3D cast, Vector3 at)
    {
        cast.GlobalPosition = at;
        cast.ForceShapecastUpdate();
        return cast.IsColliding();
    }
}

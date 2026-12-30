using Godot;

namespace ParkourClasses;

// Puts the body behind a steered weapon: the chest turns and leans after it, and the hips go into a swing. Looks only.
// SwordArms adds one to the skeleton ahead of its HandIK, so the hands are placed on the turned body, and says what it asks for.
public partial class SwordBody : SkeletonModifier3D
{
    public struct Ask
    {
        public float Twist;     // radians the chest turns over the hips, to the left
        public Vector2 Lean;    // radians: to the right, and forward
        public Vector3 Step;    // metres the hips go, world space
    }

    public readonly Ask[] Asks = new Ask[2];    // one for the weapon in each hand
    [Export] public float Quick { get; set; } = 14f;    // how fast the body takes them up

    public float Twist { get; private set; }    // as they are now
    public Vector2 Lean { get; private set; }
    public Vector3 Step { get; private set; }

    private readonly int[] _bones = new int[5];     // hips, three of the spine, head

    public static SwordBody On(Skeleton3D skeleton, Node before)
    {
        foreach (var child in skeleton.GetChildren()) if (child is SwordBody there) return there;
        var body = new SwordBody { Name = "SwordBody" };
        skeleton.AddChild(body);
        if (before?.GetParent() == skeleton) skeleton.MoveChild(body, before.GetIndex());
        return body;
    }

    public override void _Ready()
    {
        var sk = GetSkeleton();
        string[] names = { "Hips", "Spine", "Spine1", "Spine2", "Head" };
        for (int n = 0; n < names.Length; n++)
        {
            _bones[n] = -1;
            for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(names[n])) { _bones[n] = i; break; }
        }
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (System.Array.IndexOf(_bones, -1) >= 0) return;
        float quick = 1f - Mathf.Exp(-Quick * (float)delta);
        Twist = Mathf.Lerp(Twist, Mathf.Clamp(Asks[0].Twist + Asks[1].Twist, -0.7f, 0.7f), quick);
        Lean = Lean.Lerp(Asks[0].Lean + Asks[1].Lean, quick);
        Step = Step.Lerp(Asks[0].Step + Asks[1].Step, quick);
        if (Mathf.Abs(Twist) < 0.002f && Lean.LengthSquared() < 4e-6f && Step.LengthSquared() < 1e-6f) return;

        var sk = GetSkeleton();
        Quaternion world = sk.GlobalBasis.GetRotationQuaternion();
        Vector3 facing = (world * Vector3.Back) with { Y = 0f };    // the model faces +Z
        if (facing.LengthSquared() < 0.1f) return;                  // lying down
        facing = facing.Normalized();
        Vector3 nod = Vector3.Up.Cross(facing);                     // turning about it by a positive angle bows forward

        void Turn(int bone, Quaternion by, Vector3 move = default)
        {
            Transform3D pose = sk.GetBoneGlobalPose(_bones[bone]);
            pose.Basis = new Basis(world.Inverse() * by * world) * pose.Basis;
            pose.Origin += move;
            sk.SetBoneGlobalPose(_bones[bone], pose);
        }

        // A fifth of the turn is the hips', the rest goes up the spine, and the head stays on what it was looking at
        Turn(0, new Quaternion(Vector3.Up, Twist * 0.2f), sk.GlobalTransform.Basis.Inverse() * Step);
        var third = new Quaternion(Vector3.Up, Twist * 0.8f / 3f) * new Quaternion(nod, Lean.Y / 3f) * new Quaternion(facing, Lean.X / 3f);
        for (int n = 1; n <= 3; n++) Turn(n, third);
        Turn(4, new Quaternion(Vector3.Up, -Twist * 0.7f) * new Quaternion(nod, -Lean.Y * 0.6f) * new Quaternion(facing, -Lean.X * 0.6f));
    }
}

using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// Hair, coat tails and soft tissue that swing on their own, on Godot's spring bones. It finds them by the names of their
// bones: chains start at Hair_*_0 and Coat_*_0, and LeftChest and RightChest are one bone each. A model without them is left alone.
public partial class SoftParts : Node3D
{
    // Per second, in the model's own units. Running speed counts as movement, so anything much softer streams straight back
    public const float HairStiffness = 3f, CoatStiffness = 1.6f, ChestStiffness = 30f;

    // Call it after every other modifier is on the skeleton: it has to swing from the final pose
    public static void On(Skeleton3D skeleton)
    {
        var parts = new SoftParts { Name = "SoftParts", _skeleton = skeleton };
        List<int> hair = new(), coat = new(), chest = new();
        for (int i = 0; i < skeleton.GetBoneCount(); i++)
        {
            string name = skeleton.GetBoneName(i);
            if (name.StartsWith("Hair_") && name.EndsWith("_0")) hair.Add(i);
            else if (name.StartsWith("Coat_") && name.EndsWith("_0")) coat.Add(i);
            else if (name is "LeftChest" or "RightChest") chest.Add(i);
        }
        if (coat.Count > 0)
        {
            var springs = Springs(skeleton, "CoatSprings", coat, CoatStiffness, 0.4f, 1.8f, 0.025f, 0.15f);
            foreach (string side in new[] { "Left", "Right" })
            {
                Capsule(springs, skeleton, side + "UpLeg", side + "Leg", 0.13f);
                Capsule(springs, skeleton, side + "Leg", side + "Foot", 0.09f);
            }
        }
        if (hair.Count > 0) Capsule(Springs(skeleton, "HairSprings", hair, HairStiffness, 0.4f, 0.15f, 0.01f, 0.065f), skeleton, "Head", "HeadTop_End", 0.125f);
        if (chest.Count > 0) Springs(skeleton, "ChestSprings", chest, ChestStiffness, 0.7f, 0f, 0.02f, 0.12f);
        skeleton.AddChild(parts);
    }

    // Put somewhere else in one go, as on a restart: hang still there instead of streaming across the map
    public override void _Process(double delta)
    {
        Vector3 at = _skeleton.GlobalPosition;
        if (_was is { } was && was.DistanceTo(at) > Mathf.Max(1f, 60f * (float)delta))
            foreach (var node in _skeleton.GetChildren()) if (node is SpringBoneSimulator3D springs) springs.Reset();
        _was = at;
    }

    private Skeleton3D _skeleton;
    private Vector3? _was;

    private static SpringBoneSimulator3D Springs(Skeleton3D skeleton, string name, List<int> roots, float stiffness, float drag, float gravity, float radius, float tip)
    {
        var springs = new SpringBoneSimulator3D { Name = name };
        skeleton.AddChild(springs);
        springs.SettingCount = roots.Count;
        for (int i = 0; i < roots.Count; i++)
        {
            int end = roots[i];
            while (skeleton.GetBoneChildren(end) is { Length: > 0 } next) end = next[0];
            springs.SetRootBone(i, roots[i]);
            springs.SetEndBone(i, end);
            springs.SetExtendEndBone(i, true);
            springs.SetEndBoneLength(i, tip);
            springs.SetStiffness(i, stiffness);
            springs.SetDrag(i, drag);
            springs.SetGravity(i, gravity);
            springs.SetRadius(i, radius);
            springs.SetEnableAllChildCollisions(i, true);
        }
        return springs;
    }

    // Keeps the chains out of the limb between two joints
    private static void Capsule(SpringBoneSimulator3D springs, Skeleton3D skeleton, string from, string to, float radius)
    {
        int Bone(string ending) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        int bone = Bone(from), next = Bone(to);
        if (bone < 0 || next < 0) return;
        Transform3D rest = skeleton.GetBoneGlobalRest(bone);
        Vector3 a = rest.Origin, b = skeleton.GetBoneGlobalRest(next).Origin, along = (b - a).Normalized();
        var turned = new Quaternion(Vector3.Up, Mathf.Abs(along.Y) > 0.999f ? Vector3.Up : along);     // a capsule is the same either way up
        springs.AddChild(new SpringBoneCollisionCapsule3D
        {
            BoneName = skeleton.GetBoneName(bone), Radius = radius, Height = Mathf.Max(a.DistanceTo(b), 2f * radius),
            PositionOffset = rest.AffineInverse() * ((a + b) * 0.5f),
            RotationOffset = rest.Basis.GetRotationQuaternion().Inverse() * turned,
        });
    }
}

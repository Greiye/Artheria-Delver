using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// A suit of plate over a Mixamo-style skeleton: a rigid piece a bone, each fitted to the length of its limb. For looks only.
// The model (parkour_weapons/models/plate-armor) stands with its arms down, facing +Z, its left at +X, and has the left side's pieces.
public static class PlateArmor
{
    // Piece, the bone it goes with, the two joints it is fitted between (bones, and where they are in the model), and how much wider than the model
    private static readonly (string Piece, string Bone, string From, string To, Vector3 At, Vector3 End, float Wide)[] Suit =
    [
        ("chest", "Spine2", "Hips", "Neck", new(0f, 0.98f, 0f), new(0f, 1.5f, 0f), 1.08f),
        ("hips", "Hips", "Hips", "Neck", new(0f, 0.98f, 0f), new(0f, 1.5f, 0f), 1.12f),
        ("head", "Head", "Head", "HeadTop_End", new(0f, 1.62f, 0f), new(0f, 1.88f, 0f), 1.25f),
        ("tasset", "LeftUpLeg", "Hips", "Neck", new(0f, 0.98f, 0f), new(0f, 1.5f, 0f), 1.12f),
        ("arm", "LeftArm", "LeftArm", "LeftForeArm", new(0.28f, 1.42f, 0f), new(0.31f, 1.13f, 0f), 1.15f),
        ("forearm", "LeftForeArm", "LeftForeArm", "LeftHand", new(0.31f, 1.13f, 0f), new(0.316f, 0.87f, 0f), 1.2f),
        ("hand", "LeftHand", "LeftForeArm", "LeftHand", new(0.31f, 1.13f, 0f), new(0.316f, 0.87f, 0f), 1.35f),
        ("thigh", "LeftUpLeg", "LeftUpLeg", "LeftLeg", new(0.1f, 0.95f, 0f), new(0.108f, 0.52f, 0f), 1.3f),
        ("shin", "LeftLeg", "LeftLeg", "LeftFoot", new(0.108f, 0.52f, 0f), new(0.11f, 0.09f, 0f), 1.15f),
        ("foot", "LeftFoot", "LeftLeg", "LeftFoot", new(0.108f, 0.52f, 0f), new(0.11f, 0.09f, 0f), 1.2f),
    ];

    public static void Wear(Skeleton3D skeleton)
    {
        foreach (var piece in Suit)
        {
            Fit(skeleton, piece, false);
            if (piece.Bone.StartsWith("Left")) Fit(skeleton, piece, true);
        }
    }

    private static void Fit(Skeleton3D skeleton, (string Piece, string Bone, string From, string To, Vector3 At, Vector3 End, float Wide) piece, bool right)
    {
        int Bone(string ending)
        {
            if (right) ending = ending.Replace("Left", "Right");
            for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return i;
            return -1;
        }
        int bone = Bone(piece.Bone), first = Bone(piece.From), last = Bone(piece.To);
        if (bone < 0 || first < 0 || last < 0) { GD.PushWarning($"Plate armor: no bones for {piece.Piece}"); return; }
        Vector3 from = skeleton.GetBoneGlobalRest(first).Origin, to = skeleton.GetBoneGlobalRest(last).Origin, side = right ? new(-1f, 1f, 1f) : Vector3.One, at = piece.At * side, end = piece.End * side;
        float size = from.DistanceTo(to) / at.DistanceTo(end);
        Basis turn = Along(to - from) * Basis.FromScale(new(size * piece.Wide, size, size * piece.Wide)) * Along(end - at).Transposed();
        var holder = new BoneAttachment3D { Name = "Plate_" + piece.Piece + (right ? "_r" : ""), BoneName = skeleton.GetBoneName(bone) };
        skeleton.AddChild(holder);
        var made = WeaponModels.Part("plate-armor", Basis.Identity, piece.Piece);
        made.Transform = skeleton.GetBoneGlobalRest(bone).AffineInverse() * new Transform3D(turn, from - turn * at) * new Transform3D(Basis.FromScale(side), Vector3.Zero);
        holder.AddChild(made);
    }

    // Y along the limb, Z to the front
    private static Basis Along(Vector3 way)
    {
        Vector3 y = way.Normalized(), z = (Vector3.Back - y * Vector3.Back.Dot(y)).Normalized();
        return new Basis(y.Cross(z), y, z);
    }
}

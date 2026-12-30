using System.Collections.Generic;
using Godot;

namespace Swimming;

// A wave down a row of bones, on top of whatever clip is playing: a tail, a fin, long hair. The bones are Prefix0, Prefix1 and on.
public partial class SpineWave : SkeletonModifier3D
{
    public string Prefix { get; init; } = "Tail_";
    public Vector3 About { get; init; } = Vector3.Right;    // the axis it swings about, in the skeleton's space at rest
    public float Reach { get; set; } = 10f;                 // degrees at the last bone
    public float Beat { get; set; } = 1f;                   // a second
    public float Lag { get; init; } = 0.55f;                // radians from one bone to the next

    private readonly List<(int Bone, Vector3 Axis)> _row = new();
    private float _at, _reach;

    public override void _Ready()
    {
        var skeleton = GetSkeleton();
        for (int i = 0, bone; (bone = skeleton.FindBone(Prefix + i)) >= 0; i++)
            _row.Add((bone, (skeleton.GetBoneGlobalRest(bone).Basis.Orthonormalized().Inverse() * About).Normalized()));
    }

    public override void _Process(double delta)
    {
        _at += (float)delta * Beat * Mathf.Tau;
        _reach = Mathf.Lerp(_reach, Reach, 1f - Mathf.Exp(-4f * (float)delta));
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        var skeleton = GetSkeleton();
        for (int i = 0; i < _row.Count; i++)
        {
            float swing = Mathf.DegToRad(_reach) * (i + 1f) / _row.Count * Mathf.Sin(_at - i * Lag);
            skeleton.SetBonePoseRotation(_row[i].Bone, skeleton.GetBonePoseRotation(_row[i].Bone) * new Quaternion(_row[i].Axis, swing));
        }
    }
}

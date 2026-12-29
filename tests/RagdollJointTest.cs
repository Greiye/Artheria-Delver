using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Hard falls, read off the drawn skeleton: no joint may look bent past what a person's does. Measured from the bones alone, not by the ragdoll's own rules
// Run: godot --headless --fixed-fps 60 --path . res://tests/ragdoll_joint_test.tscn
public partial class RagdollJointTest : Node
{
    private static readonly Vector3 Open = new(20f, 60.05f, 20f);      // a floor of its own, high above the map, clear of whatever is put in the hall

    private int _failures;
    private DemoPlayer _player;
    private Skeleton3D _skeleton;
    private readonly Dictionary<string, (float Least, float Most)> _seen = [];
    private readonly Dictionary<string, int> _bones = [];

    private ParkourMotor Motor => _player.Motor;

    public override async void _Ready()
    {
        GD.Seed(7);
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        var floor = new StaticBody3D { Position = Open + Vector3.Down * 0.55f };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(60f, 1f, 60f) } });
        AddChild(floor);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _player.Enemies = false;
        Motor.ClumsyMovement = Motor.FallDamage = false;
        _skeleton = _player.Weapons.Skeleton;
        try { await Falls(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Falls()
    {
        var forced = new List<(string Joint, float Degrees)>();
        void Note(string joint, float degrees) => forced.Add((joint, degrees));
        Motor.Ragdoll.JointForced += Note;
        _skeleton.SkeletonUpdated += Look;
        for (int i = 0; i < 12; i++)
        {
            Motor.CancelAll();
            (_player.GlobalPosition, _player.Rotation, _player.Velocity) = (Open + Vector3.Up * (2f + i % 4 * 2f), Vector3.Zero, Vector3.Zero);
            Input.ActionPress(i % 3 == 1 ? "jump" : "walk");        // every third one with the limbs spread
            await Frames(2);
            Motor.StayDown = true;
            _player.Velocity = new Vector3(i % 5 * 2f - 4f, 0f, i % 2 == 0 ? -7f : 6f);
            Motor.StartRagdoll(new Vector3(9f * (i % 2 * 2 - 1), i % 3 * 4f - 4f, i % 4 * 4f - 6f));
            await Frames(170);
            Input.ActionRelease("jump");
            Input.ActionRelease("walk");
        }
        _skeleton.SkeletonUpdated -= Look;
        Motor.Ragdoll.JointForced -= Note;
        Motor.StayDown = false;

        // A few degrees over the usual range of motion: the bones are drawn between two turns of the physics
        Within("Knee bend", -5f, 145f);
        Within("Knee sideways", -12f, 12f);
        Within("Elbow bend", -5f, 150f);
        Within("Elbow sideways", -12f, 12f);
        Within("Arm behind the chest", -90f, 55f);
        Within("Raised arm behind the chest", -90f, 30f);
        Within("Hip forward", -25f, 128f);
        Within("Hip sideways", -30f, 50f);
        Within("Back forward", -25f, 65f);
        Within("Back sideways", -30f, 30f);
        Within("Back twist", -35f, 35f);
        Within("Neck forward", -55f, 50f);
        Within("Neck sideways", -40f, 40f);
        Within("Neck twist", -70f, 70f);
        Within("Ankle down", -25f, 55f);
        Check("Falls move the limbs about", _seen["Knee bend"].Most > 60f && _seen["Elbow bend"].Most > 50f && _seen["Ankle down"] is var a && a.Most - a.Least > 10f);
        Check("Joints forced past their range are told", forced.Count > 0 && forced.All(f => f.Degrees > 0f && f.Joint != ""),
            $"{forced.Count}: {string.Join(", ", forced.OrderByDescending(f => f.Degrees).Take(5).Select(f => $"{f.Joint} {f.Degrees:0}"))}");
    }

    private void Look()
    {
        if (!Motor.IsRagdolling) return;
        Quaternion hips = Turn("Hips"), chest = Turn("Spine1");
        Trunk("Back", hips.Inverse() * chest);
        Trunk("Neck", chest.Inverse() * Turn("Head"));
        foreach (string s in new[] { "Left", "Right" })
        {
            float side = s == "Left" ? 1f : -1f;
            Vector3 arm = chest.Inverse() * Turn(s + "Arm") * Along(s + "Arm", s + "ForeArm");
            float behind = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(-arm.Z, -1f, 1f)));
            See("Arm behind the chest", behind);
            if (arm.Y > 0f) See("Raised arm behind the chest", behind);
            Quaternion elbow = Turn(s + "Arm").Inverse() * Turn(s + "ForeArm");
            Vector3 upper = Along(s + "Arm", s + "ForeArm"), fore = elbow * Along(s + "ForeArm", s + "Hand"), axis = new Vector3(-0.8f, -side * 0.6f, 0f).Normalized();
            Hinge("Elbow", axis, Along(s + "ForeArm", s + "Hand"), fore);
            Vector3 thigh = hips.Inverse() * Turn(s + "UpLeg") * Along(s + "UpLeg", s + "Leg");
            See("Hip forward", Mathf.RadToDeg(Mathf.Atan2(thigh.Z, -thigh.Y)) is var f && Mathf.Abs(thigh.X) > 0.75f ? 0f : f);
            See("Hip sideways", Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(thigh.X * side, -1f, 1f))));
            Hinge("Knee", Vector3.Right, Along(s + "Leg", s + "Foot"), Turn(s + "UpLeg").Inverse() * Turn(s + "Leg") * Along(s + "Leg", s + "Foot"));
            Vector3 rest = Along(s + "Foot", s + "ToeBase"), foot = Turn(s + "Leg").Inverse() * Turn(s + "Foot") * rest;
            See("Ankle down", Mathf.RadToDeg(Mathf.Atan2(-foot.Y, foot.Z) - Mathf.Atan2(-rest.Y, rest.Z)));
        }
    }

    private void Trunk(string name, Quaternion turn)
    {
        Vector3 up = turn * Vector3.Up;
        See(name + " forward", Mathf.RadToDeg(Mathf.Atan2(up.Z, up.Y)));
        See(name + " sideways", Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(up.X, -1f, 1f))));
        if (turn.W < 0f) turn = -turn;
        See(name + " twist", Mathf.RadToDeg(2f * Mathf.Atan2(turn.Y, turn.W)));
    }

    // Round the axis from where it is at rest, and out of the plane it bends in
    private void Hinge(string name, Vector3 axis, Vector3 rest, Vector3 now)
    {
        Vector3 a = (rest - axis * rest.Dot(axis)).Normalized(), b = (now - axis * now.Dot(axis)).Normalized();
        float bend = Mathf.RadToDeg(a.SignedAngleTo(b, axis));
        See(name + " bend", bend < -120f ? bend + 360f : bend);
        See(name + " sideways", Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(now.Dot(axis), -1f, 1f)) - Mathf.Asin(Mathf.Clamp(rest.Dot(axis), -1f, 1f))));
    }

    private void See(string what, float degrees)
        => _seen[what] = _seen.TryGetValue(what, out var was) ? (Mathf.Min(was.Least, degrees), Mathf.Max(was.Most, degrees)) : (degrees, degrees);

    private void Within(string what, float least, float most)
        => Check($"{what} stays human", _seen[what].Least >= least && _seen[what].Most <= most, $"{_seen[what].Least:0} to {_seen[what].Most:0} of {least:0} to {most:0} degrees");

    private int Bone(string ending)
    {
        if (_bones.TryGetValue(ending, out int bone)) return bone;
        for (int i = 0; i < _skeleton.GetBoneCount(); i++) if (_skeleton.GetBoneName(i).EndsWith(ending)) return _bones[ending] = i;
        throw new Exception($"No bone {ending}");
    }

    private Vector3 Along(string from, string to) => (_skeleton.GetBoneGlobalRest(Bone(to)).Origin - _skeleton.GetBoneGlobalRest(Bone(from)).Origin).Normalized();

    // From the rest pose, in the model's space
    private Quaternion Turn(string bone)
        => (_skeleton.GetBoneGlobalPose(Bone(bone)).Basis.GetRotationQuaternion() * _skeleton.GetBoneGlobalRest(Bone(bone)).Basis.GetRotationQuaternion().Inverse()).Normalized();

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool passed, string detail = "")
    {
        GD.Print($"{(passed ? "PASS" : "FAIL")}  {name}{(detail == "" ? "" : $"  ({detail})")}");
        if (!passed) _failures++;
    }
}

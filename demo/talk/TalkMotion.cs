using System.Collections.Generic;
using Godot;

// Moves the head and forearms on top of whatever animation is playing, while somebody talks or listens. From Artheria-Python's
// talk_motion.gd, for Mixamo skeletons. Lives on the skeleton; person is the node that faces the way they face.
public partial class TalkMotion : SkeletonModifier3D
{
    private const float TurnLimit = 55f, NodTime = 0.9f;

    // Degrees per mood: how the head is held (nod down, tilt) and how the arms are, 0 to 1, and how far apart
    private readonly record struct Hold(float Nod, float Tilt, float Left, float Right, float Open);
    private static readonly Dictionary<string, Hold> Holds = new()
    {
        ["neutral"] = new(0f, 0f, 0f, 0.8f, 10f),
        ["pleased"] = new(-4f, 3f, 0.8f, 0.8f, 22f),
        ["worried"] = new(6f, -4f, 0.9f, 0.9f, -14f),
        ["suspicious"] = new(0f, 7f, 0f, 0f, 0f),
        ["angry"] = new(5f, 0f, 0f, 1f, 0f),
        ["surprised"] = new(-6f, 0f, 1f, 1f, 26f),
        ["thinking"] = new(3f, -7f, 0.7f, 0f, -6f),
    };
    public static IEnumerable<string> Moods => Holds.Keys;

    public Node3D Person { get; init; }
    public string Mood { get; private set; } = "neutral";
    public bool Speaking { get; private set; }

    private Vector3? _look;
    private Hold _hold = Holds["neutral"];
    private bool _flip;
    private float _beat, _nodding, _clock, _yaw, _nod, _tilt, _open;
    private readonly float[] _arms = new float[2];
    private readonly int[] _upper = new int[2], _fore = new int[2];
    private int _neck, _head;

    public static TalkMotion On(Node3D person, Skeleton3D skeleton)
    {
        var motion = new TalkMotion { Name = "TalkMotion", Person = person };
        skeleton.AddChild(motion);
        (motion._neck, motion._head) = (Bone(skeleton, "Neck"), Bone(skeleton, "Head"));
        string[] sides = ["Left", "Right"];
        for (int i = 0; i < 2; i++) (motion._upper[i], motion._fore[i]) = (Bone(skeleton, sides[i] + "Arm"), Bone(skeleton, sides[i] + "ForeArm"));
        return motion;
    }

    // Whatever the importer put in front of a Mixamo name
    public static int Bone(Skeleton3D skeleton, string name)
    {
        for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(name)) return i;
        return -1;
    }

    // Between the eyes, world space
    public Vector3 Face
    {
        get
        {
            var skeleton = GetSkeleton();
            return skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(_head).Origin + Person.GlobalBasis.Orthonormalized() * new Vector3(0f, 0.09f, -0.08f);
        }
    }

    // A new line. The arms take turns, so the same gesture doesn't come twice in a row
    public void Speak(string mood, Vector3 toward)
    {
        (_look, Mood, Speaking, _flip) = (toward, Holds.ContainsKey(mood) ? mood : "neutral", true, !_flip);
        _hold = Holds[Mood];
    }

    public void Listen(Vector3 toward) => (_look, Speaking) = (toward, false);

    // Every spoken letter. Vowels carry the beat
    public void Beat(char letter) { if ("aeiouAEIOU".Contains(letter)) _beat = Mathf.Min(_beat + 0.35f, 1f); }

    // The line is over: the hands go down, the eyes stay on the other one
    public void Rest() => Speaking = false;

    // A small yes from whoever listens
    public void Agree() => _nodding = NodTime;

    public void Stop() => (_look, Speaking, Mood, _hold) = (null, false, "neutral", Holds["neutral"]);

    private bool Still => _look == null && _nodding <= 0f && Mathf.Abs(_yaw) + Mathf.Abs(_nod) + Mathf.Abs(_tilt) + _arms[0] + _arms[1] < 0.02f;

    // The person's own left, up and forward, as the original has them along its axes. People here face -Z
    private Basis Frame => Person.GlobalBasis.Orthonormalized() * new Basis(Vector3.Up, Mathf.Pi);

    public override void _Process(double delta)
    {
        Active = !Still;
        if (!Active) return;
        float dt = (float)delta;
        _clock += dt;
        _beat = Mathf.MoveToward(_beat, 0f, dt * 3f);
        _nodding = Mathf.Max(_nodding - dt, 0f);
        float turn = 0f;
        if (_look is { } at)
        {
            Vector3 way = Frame.Inverse() * (at - Person.GlobalPosition);
            turn = Mathf.Clamp(Mathf.RadToDeg(Mathf.Atan2(way.X, way.Z)), -TurnLimit, TurnLimit);
        }
        float soft = 1f - Mathf.Exp(-dt * 5f);
        _yaw = Mathf.Lerp(_yaw, turn, soft);
        _nod = Mathf.Lerp(_nod, _hold.Nod + (Speaking ? 5f * _beat : 0f), 1f - Mathf.Exp(-dt * 9f));
        _tilt = Mathf.Lerp(_tilt, _hold.Tilt + (Speaking ? 2f * Mathf.Sin(_clock * 1.7f) : 0f), soft);
        _open = Mathf.Lerp(_open, _hold.Open, soft);
        for (int side = 0; side < 2; side++)
            _arms[side] = Mathf.Lerp(_arms[side], !Speaking ? 0f : (side == 0) != _flip ? _hold.Left : _hold.Right, soft);
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (GetSkeleton() is not { } skeleton || _head < 0) return;
        float nod = _nod + Mathf.Sin(_nodding / NodTime * Mathf.Tau * 1.5f) * 6f * Mathf.Min(_nodding * 3f, 1f), yaw = Mathf.DegToRad(_yaw);
        Turn(skeleton, _neck, Vector3.Up, _yaw * 0.45f);
        Turn(skeleton, _head, Vector3.Up, _yaw * 0.55f);
        Turn(skeleton, _head, Vector3.Right.Rotated(Vector3.Up, yaw), nod);
        Turn(skeleton, _head, Vector3.Back.Rotated(Vector3.Up, yaw), _tilt);
        for (int side = 0; side < 2; side++)
        {
            float lift = _arms[side];
            if (lift < 0.01f) continue;
            Turn(skeleton, _upper[side], Vector3.Right, -34f * lift);
            Turn(skeleton, _fore[side], Vector3.Right, -(30f + 8f * _beat + 4f * Mathf.Sin(_clock * 2.3f + side)) * lift);
            Turn(skeleton, _fore[side], Vector3.Up, _open * (side == 0 ? 1f : -1f) * lift);
        }
    }

    // About an axis of the person (up, their left, or the way they face), taking everything after it along
    private void Turn(Skeleton3D skeleton, int bone, Vector3 axis, float degrees)
    {
        if (bone < 0) return;
        var pose = skeleton.GetBoneGlobalPose(bone);
        Vector3 here = (skeleton.GlobalBasis.Orthonormalized().Inverse() * (Frame * axis)).Normalized();
        pose.Basis = new Basis(here, Mathf.DegToRad(degrees)) * pose.Basis;
        skeleton.SetBoneGlobalPose(bone, pose);
    }
}

using System.Collections.Generic;
using Godot;

// Moves the head and forearms on top of whatever animation is playing, while somebody talks or listens. From Artheria-Python's
// talk_motion.gd, for Mixamo skeletons. Lives on the skeleton; person is the node that faces the way they face.
public partial class TalkMotion : SkeletonModifier3D
{
    private const float TurnLimit = 55f, NodTime = 0.9f, Early = 0.18f, Shortest = 0.45f, Longest = 1.1f;     // a hand sets off a little before its word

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
    // With the words of this line: what comes, and what the arms and the head are at. Arms and head go their own way, so "do not go" is both
    private readonly Queue<(float At, TalkGesture Gesture)> _coming = new();
    private float _said, _armsAt, _headAt, _lift, _out, _bend, _in, _gestureNod, _shake;
    private readonly float[] _acting = new float[2];
    public TalkGesture Hands { get; private set; }
    public TalkGesture HeadSays { get; private set; }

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
    public void Speak(string mood, Vector3 toward, IEnumerable<(float At, TalkGesture Gesture)> gestures = null)
    {
        Quiet();
        foreach (var one in gestures ?? []) _coming.Enqueue(one);
        (_look, Mood, Speaking, _flip) = (toward, Holds.ContainsKey(mood) ? mood : "neutral", true, !_flip);
        _hold = Holds[Mood];
    }

    public void Listen(Vector3 toward) { (_look, Speaking) = (toward, false); Quiet(); }

    private void Quiet()
    {
        _coming.Clear();
        (_said, Hands, HeadSays) = (0f, null, null);
    }

    // The next word with a gesture. One that comes too soon after another is let go, so the hands don't flap
    private void Act(float dt)
    {
        _said += dt;
        while (_coming.TryPeek(out var next) && next.At - Early <= _said)
        {
            _coming.Dequeue();
            var g = next.Gesture;
            if (g.Arms && (Hands == null || _said - _armsAt >= Shortest)) (Hands, _armsAt) = (g, _said);
            if ((g.Nod != 0f || g.Shake != 0f) && (HeadSays == null || _said - _headAt >= Shortest)) (HeadSays, _headAt) = (g, _said);
        }
        if (_said - _armsAt > Longest) Hands = null;
        if (_said - _headAt > Longest) HeadSays = null;
        float quick = 1f - Mathf.Exp(-dt * 11f), slow = 1f - Mathf.Exp(-dt * 5f);
        for (int side = 0; side < 2; side++)
        {
            bool acts = Hands != null && (Hands.Both || (side == 1) != _flip);
            _acting[side] = Mathf.Lerp(_acting[side], acts ? 1f : 0f, acts ? quick : slow);
        }
        if (Hands is { } h) (_lift, _out, _bend, _in) = (Mathf.Lerp(_lift, h.Lift, quick), Mathf.Lerp(_out, h.Out, quick), Mathf.Lerp(_bend, h.Bend, quick), Mathf.Lerp(_in, h.In, quick));
        _gestureNod = Mathf.Lerp(_gestureNod, HeadSays?.Nod ?? 0f, HeadSays == null ? slow : quick);
        _shake = Mathf.Lerp(_shake, HeadSays?.Shake ?? 0f, HeadSays == null ? slow : quick);
    }

    // Every spoken letter. Vowels carry the beat
    public void Beat(char letter) { if ("aeiouAEIOU".Contains(letter)) _beat = Mathf.Min(_beat + 0.35f, 1f); }

    // The line is over: the hands go down, the eyes stay on the other one
    public void Rest() => Speaking = false;

    // A small yes from whoever listens
    public void Agree() => _nodding = NodTime;

    public void Stop() { (_look, Speaking, Mood, _hold) = (null, false, "neutral", Holds["neutral"]); Quiet(); }

    private bool Still => _look == null && _coming.Count == 0 && _nodding <= 0f && Mathf.Abs(_yaw) + Mathf.Abs(_nod) + Mathf.Abs(_tilt) + _arms[0] + _arms[1] + _acting[0] + _acting[1] < 0.02f;

    // The person's own left, up and forward, as the original has them along its axes. People here face -Z
    private Basis Frame => Person.GlobalBasis.Orthonormalized() * new Basis(Vector3.Up, Mathf.Pi);

    public override void _Process(double delta)
    {
        Active = !Still;
        if (!Active) return;
        float dt = (float)delta;
        _clock += dt;
        Act(dt);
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
        float nod = _nod + _gestureNod + Mathf.Sin(_nodding / NodTime * Mathf.Tau * 1.5f) * 6f * Mathf.Min(_nodding * 3f, 1f), yaw = Mathf.DegToRad(_yaw);
        Turn(skeleton, _neck, Vector3.Up, _yaw * 0.45f);
        Turn(skeleton, _head, Vector3.Up, _yaw * 0.55f + _shake * Mathf.Sin((_said - _headAt) * 13f));
        Turn(skeleton, _head, Vector3.Right.Rotated(Vector3.Up, yaw), nod);
        Turn(skeleton, _head, Vector3.Back.Rotated(Vector3.Up, yaw), _tilt);
        for (int side = 0; side < 2; side++)
        {
            // A gesture takes over from how the mood holds the arm. Out and in are the other way round on the other side
            float acts = _acting[side], lift = _arms[side] * (1f - acts), own = side == 0 ? 1f : -1f;
            if (lift + acts < 0.01f) continue;
            Turn(skeleton, _upper[side], Vector3.Right, -34f * lift - _lift * acts);
            Turn(skeleton, _upper[side], Vector3.Up, own * _out * acts);
            Turn(skeleton, _fore[side], Vector3.Right, -(30f + 8f * _beat + 4f * Mathf.Sin(_clock * 2.3f + side)) * lift - (_bend + 6f * _beat) * acts);
            Turn(skeleton, _fore[side], Vector3.Up, own * (_open * lift - _in * acts));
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

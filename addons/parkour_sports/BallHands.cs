using Godot;
using ParkourMovement;

namespace ParkourSports;

// Where the ball is while the player has it, and the arms that put it there. Add it after everything else that writes to the same HandIK.
public partial class BallHands : Node
{
    public BasketballKit Kit { get; set; }
    public HandIK Ik { get; set; }
    public Skeleton3D Skeleton { get; set; }

    private const float Radius = ShotMath.Radius, Top = 0.92f, Low = 0.62f;
    private readonly int[] _palm = new int[2];
    private readonly float[] _weight = new float[2];
    private readonly HandIK.Hand[] _last = new HandIK.Hand[2];
    private float _blend = 1f, _low;
    private Vector3 _from;
    private bool _found;

    public override void _Ready() => ProcessPriority = 2;

    // From wherever the ball is now into the next hold on it, without a jump
    public void Begin() => (_blend, _from) = (0f, Kit.Ball.GlobalPosition - Feet);

    private Vector3 Feet => Kit.Host.Self.Body.GlobalPosition;

    private Vector3 Bone(int side)
    {
        if (!_found)
        {
            for (int i = 0; i < Skeleton.GetBoneCount(); i++)
            {
                if (Skeleton.GetBoneName(i).EndsWith("LeftHand")) _palm[0] = i;
                if (Skeleton.GetBoneName(i).EndsWith("RightHand")) _palm[1] = i;
            }
            _found = true;
        }
        return Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_palm[side]).Origin;
    }

    public override void _Process(double delta)
    {
        if (Kit?.Ball == null) return;
        float dt = (float)delta;
        Vector3 ahead = Kit.Front?.Invoke() ?? Kit.Host.Self.Facing, right = ahead.Cross(Vector3.Up);
        float[] want = [0f, 0f];
        if (Kit.HasBall)
        {
            Vector3 at = Place(ahead, right, want);
            if (_blend < 1f)
            {
                _blend = Mathf.Min(1f, _blend + dt * 6f);
                at = (Feet + _from).Lerp(at, Mathf.SmoothStep(0f, 1f, _blend));
            }
            Kit.Ball.Carry(at);
        }
        else if (Kit.Play == BallPlay.Leap) Reach(want, ahead, right);
        else if (Kit.Play == BallPlay.Dunk && Kit.Airborne)
        {
            // Hanging on the ring
            want[1] = 1f;
            _last[1] = HandIK.Palm(Kit.Hoop.Ring + Kit.Hoop.Front * (ShotMath.RimRadius + 0.02f) + Vector3.Up * 0.04f, 1f, (ahead + Vector3.Up * 0.3f).Normalized(), Vector3.Down, true);
        }
        for (int side = 0; side < 2; side++)
        {
            _weight[side] = Mathf.MoveToward(_weight[side], want[side], dt * (want[side] > 0f ? 12f : 7f));
            if (_weight[side] <= 0f) continue;
            var hand = _last[side];
            (hand.Weight, hand.AimWeight, hand.Reach) = (_weight[side], _weight[side], 0.08f);
            if (side == 0) Ik.Left = hand; else Ik.Right = hand;
        }
    }

    private void Reach(float[] want, Vector3 ahead, Vector3 right)
    {
        for (int side = 0; side < 2; side++)
        {
            want[side] = 1f;
            _last[side] = HandIK.Palm(Feet + Vector3.Up * 2.15f + ahead * 0.2f + right * (side == 0 ? -0.14f : 0.14f), 1f, Vector3.Up, ahead, side == 1);
        }
    }

    private Vector3 Place(Vector3 ahead, Vector3 right, float[] want)
    {
        Vector3 feet = Feet;
        _low = Mathf.MoveToward(_low, Kit.Protecting ? 1f : 0f, (float)GetProcessDeltaTime() * 5f);
        switch (Kit.Play)
        {
            case BallPlay.Shoot or BallPlay.Layup:
                return InClip(ahead, right);
            case BallPlay.Dunk:
            {
                // Up from the hip to over the ring
                float t = Mathf.SmoothStep(0f, 1f, Kit.Airborne ? Mathf.Clamp(((feet.Y - Kit.Hoop.GlobalPosition.Y) / 0.95f), 0f, 1f) : 0f);
                Vector3 at = feet + (ahead * 0.35f + right * 0.15f + Vector3.Up * 1.15f).Lerp(ahead * 0.3f + right * 0.12f + Vector3.Up * 2.3f, t);
                Grip(1, at - ahead * Radius * 0.6f - Vector3.Up * Radius * (1f - t * 1.4f), (Vector3.Up + ahead * t).Normalized(), ahead, want);
                if (t < 0.4f) Grip(0, at - right * Radius, (Vector3.Up + ahead).Normalized(), right, want);
                return at;
            }
            case BallPlay.Leap:
            {
                Reach(want, ahead, right);
                return feet + Vector3.Up * 2.2f + ahead * 0.3f;
            }
            case BallPlay.Dribble:
                return Dribble(feet, ahead, right, want);
            default:
            {
                Vector3 at = feet + ahead * 0.36f + Vector3.Up * Mathf.Lerp(1.12f, 0.95f, _low) + right * _low * (Kit.Hand == 1 ? 0.22f : -0.22f);
                Grip(0, at - right * (Radius + 0.01f), (ahead + Vector3.Up * 0.5f).Normalized(), right, want);
                Grip(1, at + right * (Radius + 0.01f), (ahead + Vector3.Up * 0.5f).Normalized(), -right, want);
                return at;
            }
        }
    }

    // The clip has the arms: the ball sits on the shooting hand, with the other at its side for as long as that is near
    private Vector3 InClip(Vector3 ahead, Vector3 right)
    {
        Vector3 shooting = Bone(1), guide = Bone(0), between = guide - shooting;
        Vector3 toward = between.Length() < 0.6f ? between.Normalized() * 0.1f : Vector3.Zero;
        return shooting + toward + ahead * 0.06f + Vector3.Up * 0.12f;
    }

    private void Grip(int side, Vector3 at, Vector3 fingers, Vector3 facing, float[] want)
    {
        want[side] = 1f;
        // The target is the wrist, and the palm is a little further on
        _last[side] = HandIK.Palm(at - fingers * 0.08f - facing * 0.02f, 1f, fingers, facing, side == 1);
    }

    private Vector3 Dribble(Vector3 feet, Vector3 ahead, Vector3 right, float[] want)
    {
        float top = Mathf.Lerp(Top, Low, _low), along = Mathf.Clamp(((CharacterBody3D)Kit.Host.Self.Body).Velocity.Length() * 0.05f, 0f, 0.3f);
        Vector3 Beside(int hand, float height) => feet + right * (hand == 1 ? 0.36f : -0.36f) + ahead * (0.26f + along) + Vector3.Up * height;
        float phase = Kit.Phase;
        int hand = Kit.Hand;
        Vector3 ball;
        float wrist;
        if (phase < BasketballKit.InHand)
        {
            // Taken up, and pushed down again
            float t = phase / BasketballKit.InHand, y = top + 0.1f * Mathf.Sin(Mathf.Pi * t);
            ball = Beside(hand, y);
            wrist = y;
        }
        else
        {
            float u = (phase - BasketballKit.InHand) / (1f - BasketballKit.InHand), s = 1f - Mathf.Abs(1f - 2f * u);
            ball = Beside(hand, 0f).Lerp(Beside(Kit.Next, 0f), u) + Vector3.Up * Mathf.Lerp(Radius, top, 1f - (0.6f * s + 0.4f * s * s));
            if (Kit.Next != hand) ball += ahead * Mathf.Sin(Mathf.Pi * u) * (Kit.Move == DribbleMove.Behind ? -0.75f - along : 0.12f);
            wrist = top - 0.12f * Mathf.Sin(Mathf.Pi * Mathf.Min(1f, s * 1.2f));
            if (u > 0.5f) hand = Kit.Next;
        }
        Vector3 over = Beside(hand, 0f) with { Y = feet.Y + wrist + Radius };
        if (phase < BasketballKit.InHand) over = ball + Vector3.Up * Radius;
        bool behind = Kit.Next != Kit.Hand && Kit.Move == DribbleMove.Behind && phase >= BasketballKit.InHand;
        if (!behind) Grip(hand, over, (ahead - Vector3.Up * 0.15f).Normalized(), Vector3.Down, want);
        return ball;
    }
}

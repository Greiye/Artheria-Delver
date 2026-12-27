using System;
using Godot;

namespace ParkourClasses;

// Sword-rider, pure core: where the sword is, what the right stick just did,
// and how a landing reads. No scene, no input polling — the WIP bay feeds it
// stick samples and physics facts, so every rule here is unit-testable.
//
// The sword is NOT summonable: BackSlot -> Deploying -> Riding -> Dismissing
// -> BackSlot, exactly like a weapon drawn from and sheathed to the back.
// A bail leaves it Dropped in the world; walking over it sheathes it again.
public enum RiderSwordState { BackSlot, Deploying, Riding, Dismissing, Dropped }
public enum SwordTrick { None, Ollie, Kickflip }

public sealed class SwordRiderCore
{
    public const float DeploySeconds = 0.35f;   // at Agility 8, scaled by maneuver time
    public const float HoverHeight = 0.15f;     // metres the blade floats under the feet
    public const float BladeLength = 1.1f;      // normal-size sword; size variants are future work
    public const float TopSpeedAt8 = 8.5f;      // m/s, just above the Agility-8 sprint (7.19)

    public RiderSwordState State { get; private set; } = RiderSwordState.BackSlot;
    public float Transition { get; private set; }   // 0..1 through deploy/dismiss
    public bool Riding => State == RiderSwordState.Riding;
    public bool Busy => State is RiderSwordState.Deploying or RiderSwordState.Dismissing;

    private float _transitionTime;

    // Stance toggle. Returns false when the press means nothing (mid-transition,
    // or the sword is on the ground somewhere and must be fetched first).
    public bool Toggle(float deploySeconds)
    {
        switch (State)
        {
            case RiderSwordState.BackSlot:
                State = RiderSwordState.Deploying;
                break;
            case RiderSwordState.Riding:
                State = RiderSwordState.Dismissing;
                break;
            default:
                return false;
        }
        _transitionTime = Math.Max(0.05f, deploySeconds);
        Transition = 0f;
        return true;
    }

    // Advance deploy/dismiss. Parkour-cancellable: Cancel() abandons a deploy
    // back to the back slot (the draw never finished) — dismiss always lands.
    public void Tick(float dt)
    {
        if (!Busy) return;
        Transition = Math.Min(1f, Transition + dt / _transitionTime);
        if (Transition < 1f) return;
        State = State == RiderSwordState.Deploying ? RiderSwordState.Riding : RiderSwordState.BackSlot;
        Transition = 0f;
    }

    public bool Cancel()
    {
        if (State != RiderSwordState.Deploying) return false;
        State = RiderSwordState.BackSlot;
        Transition = 0f;
        return true;
    }

    // A bail: the sword stays in the world where it fell.
    public void Bail()
    {
        if (State is RiderSwordState.Riding or RiderSwordState.Deploying)
        {
            State = RiderSwordState.Dropped;
            Transition = 0f;
        }
    }

    // Walk-over retrieval: auto-sheathe to the back slot, no prompt.
    public bool Retrieve()
    {
        if (State != RiderSwordState.Dropped) return false;
        State = RiderSwordState.BackSlot;
        return true;
    }

    // Station reset / leaving the bay: the one soft-lock guard that may move
    // the sword without hands (WIP only, unreachable sword).
    public void ForceBackSlot()
    {
        State = RiderSwordState.BackSlot;
        Transition = 0f;
    }

    // Top ride speed, Agility-scaled off the movement table's pace curve.
    public static float TopSpeed(int agility)
        => TopSpeedAt8 * ParkourMovement.AgilityTable.Get(agility).MoveSpeed
           / ParkourMovement.AgilityTable.Get(ParkourMovement.AgilityTable.Normal).MoveSpeed;

    // Deploy/dismiss duration, Agility-scaled like mantle/roll timing.
    public static float DeployTime(int agility)
        => DeploySeconds * ParkourMovement.AgilityTable.Get(agility).ManeuverTime
           / ParkourMovement.AgilityTable.Get(ParkourMovement.AgilityTable.Normal).ManeuverTime;

    // Landing read for ollie/kickflip: blade roll error at touchdown (radians,
    // 0 = flat) and whether the catch happened inside the generous WIP window.
    public static LandingQuality JudgeLanding(float rollError, bool caughtInWindow)
    {
        float error = Math.Abs(rollError);
        if (!caughtInWindow || error > 1.9f) return LandingQuality.Bail;
        return error <= 0.55f ? LandingQuality.Clean : LandingQuality.Sketchy;
    }
}

// Flick-It, reduced to the two tricks that exist: flick the right stick up
// for an ollie, up-and-to-a-corner for a kickflip. Feed one sample per physics
// frame (x right, y down, as joypad axes report); a flick is a fast move from
// near centre to the rim, and the stick must re-centre before the next one.
// Sideways/down flicks are deliberately nothing: no shuvit, no heelflip yet.
public sealed class FlickDetector
{
    private const float Centre = 0.35f, Rim = 0.72f, CornerX = 0.42f, UpY = -0.55f;
    private bool _armed = true;

    public SwordTrick Feed(Vector2 stick)
    {
        float magnitude = stick.Length();
        if (magnitude < Centre) { _armed = true; return SwordTrick.None; }
        if (!_armed || magnitude < Rim) return SwordTrick.None;
        _armed = false;
        if (stick.Y > UpY) return SwordTrick.None;          // not an upward flick
        return Math.Abs(stick.X) >= CornerX ? SwordTrick.Kickflip : SwordTrick.Ollie;
    }

    public void Reset() => _armed = true;
}

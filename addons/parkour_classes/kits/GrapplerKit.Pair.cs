using Godot;

namespace ParkourClasses;

// Down from a height between two people, a hand on each head. It harms nobody: they are held until let go of.
// Everyone is lined up round one spot, picked so that the two hardly have to move: the Grappler steers to it on the way down,
// and each Hold draws its own victim to a mark on one side of it.
public partial class GrapplerKit
{
    public const float PairAngle = 0.8f;            // radians to each side of straight ahead
    private const float PairReach = 3f;             // metres the Grappler can cover on the way down
    private const float PairDepth = 1.2f, PairApart = 0.5f, PairWide = 3f;   // one further off than the other, and side by side at least and at most
    private const float PairFrom = 2.3f;            // metres above their floor at which they are taken
    private const float PairStun = 0.6f;            // finding their feet once let go

    private enum Pairing { None, Dropping, Holding }
    private Pairing _pairing;
    private readonly Hold _other = new();           // the one on the right. Hold has the one on the left
    private Combatant _left, _right;

    public (Combatant Left, Combatant Right)? Pair => _pairing != Pairing.None && Hold.Victim != null && _other.Victim != null ? (Hold.Victim, _other.Victim) : null;

    public override bool KeepsView => _pairing != Pairing.None;

    private static Vector3 Level(Vector3 v) => v with { Y = 0f };
    private bool Pairable(Combatant foe) => Hold.CanTake(foe) && foe.Floored <= 0f && !foe.Crawling && Self.Body.GlobalPosition.Y - foe.Body.GlobalPosition.Y > HighEnough * 0.5f;
    private Vector3 SpotFor(Combatant a, Combatant b)
        => (a.Body.GlobalPosition + b.Body.GlobalPosition) * 0.5f - Self.Facing * Mathf.Cos(PairAngle) * (Self.Radius + a.Radius + Hold.PairDistance);

    // The nearest two below that stand side by side as the Grappler sees them, with floor between
    private bool FindPair(out Combatant left, out Combatant right)
    {
        (left, right) = (null, null);
        float best = PairReach;
        Vector3 ahead = Self.Facing, side = ahead.Cross(Vector3.Up), at = Self.Body.GlobalPosition;
        foreach (var a in Host.Foes(30f))
        {
            if (!Pairable(a)) continue;
            foreach (var b in Host.Foes(30f))
            {
                Vector3 between = b.Body.GlobalPosition - a.Body.GlobalPosition;
                if (between.Dot(side) is < PairApart or > PairWide || Mathf.Abs(between.Dot(ahead)) > PairDepth || Mathf.Abs(between.Y) > 0.4f || !Pairable(b)) continue;
                Vector3 spot = SpotFor(a, b);
                float far = Level(spot - at).Length();
                if (far >= best || !Area.Ray(Self, spot + Vector3.Up, spot + Vector3.Down * 0.5f, out _, out _, out _)) continue;
                (left, right, best) = (a, b, far);
            }
        }
        return left != null;
    }

    private bool DropOnPair()
    {
        if (!FindPair(out var left, out var right) || !Pressed("grap_grab")) return false;
        (_pairing, _left, _right) = (Pairing.Dropping, left, right);
        Performed?.Invoke("heads_drop", 1.2f);
        return true;
    }

    private void PairTick(float dt)
    {
        Host.StayInCombat();
        Self.Guarding = false;
        _other.EscapeTime = Hold.EscapeTime;
        bool held = Pair != null;
        // Either of them gone or loose, and the other is let go as well
        if (!Host.KitHasButtons || (!held && (Hold.Victim != null || _other.Victim != null)) || !IsUsable(_left) || !IsUsable(_right)) { EndPair(); return; }
        if (_pairing == Pairing.Holding)
        {
            if (!held || (Hold.HeldFor > 0.2f && Pressed("grap_drop"))) EndPair();
            return;
        }

        Vector3 to = SpotFor(_left, _right) - Self.Body.GlobalPosition;
        if (!Self.Body.IsOnFloor())
        {
            Self.Body.Velocity = Self.Body.Velocity with { X = 0f, Z = 0f };
            Self.Body.MoveAndCollide(Level(to).LimitLength(5f * dt));
            if (!held && -to.Y < PairFrom && Level(to).Length() < 0.6f) TakePair();
            return;
        }
        if (!held) { EndPair(); Host.Recover(0.5f); return; }     // came down beside them
        _pairing = Pairing.Holding;
        Hold.Floor = _other.Floor = null;
        Performed?.Invoke("heads_land", 0.8f);
        Host.Recover(0.5f);
    }

    private static bool IsUsable(Combatant foe) => GodotObject.IsInstanceValid(foe) && !foe.IsQueuedForDeletion() && foe is { IsAlive: true, Downed: false };

    private void TakePair()
    {
        if (!Hold.CanTake(_left) || !_other.CanTake(_right)) { EndPair(); return; }
        _left.Body.AddCollisionExceptionWith(_right.Body);
        _right.Body.AddCollisionExceptionWith(_left.Body);
        Seize(_left, BodyPart.Head);
        _other.Take(_right, BodyPart.Head);
        (Hold.Aside, _other.Aside) = (PairAngle, -PairAngle);
        (Hold.Floor, _other.Floor) = (_left.Body.GlobalPosition.Y, _right.Body.GlobalPosition.Y);
    }

    private void EndPair()
    {
        if (_pairing == Pairing.None) return;
        _pairing = Pairing.None;
        foreach (var foe in new[] { Hold.Victim, _other.Victim }) if (IsUsable(foe)) foe.Stunned = Mathf.Max(foe.Stunned, PairStun);
        Hold.Release();
        _other.Release();
        if (GodotObject.IsInstanceValid(_left) && GodotObject.IsInstanceValid(_right))
        {
            _left.Body.RemoveCollisionExceptionWith(_right.Body);
            _right.Body.RemoveCollisionExceptionWith(_left.Body);
        }
        (_left, _right) = (null, null);
    }
}

using Godot;

namespace ParkourClasses;

// Where a fist or foot met someone, and which way the skin faces there
public readonly record struct Touch(BodyZone Zone, Vector3 At, Vector3 Normal);

// The body as a steered limb meets it: a head, a trunk and two legs, where they are just now. The head is where a slip or a duck has taken it.
public partial class Combatant
{
    private const float HeadRound = 0.125f, TrunkRound = 0.17f, LegRound = 0.09f;

    public Vector3 HeadAt => PointOn(BodyZone.Head) + HeadShift;

    internal void Escape(HitInfo hit) => Struck?.Invoke(hit, HitResult.Evaded, 0f);

    public Combatant Slips { get; set; }            // whose cut under way is sure to miss, and for how many seconds: the body is out of its line
    public float SlipsFor { get; set; }

    // Metres of air between that line and the skin, with the body moved over and the head shifted by this much. Under 0 it is through them
    internal float Clearance(Vector3 from, Vector3 to, Vector3 moved, Vector3 head)
    {
        var frame = Frame();
        frame.Origin += moved;
        Vector3 brow = frame * Wounds.Middle(BodyZone.Head) + head;
        float Gap(Vector3 low, Vector3 high, float round) => BladePose.Gap(from, to, low, high, out _, out _) - round * Size;
        return Mathf.Min(Mathf.Min(Gap(brow, brow + frame.Basis.Y * 0.04f, HeadRound), Gap(frame * new Vector3(0f, 0.98f, 0f), frame * new Vector3(0f, 1.34f, 0f) + head * 0.65f, TrunkRound)),
            Mathf.Min(Gap(frame * new Vector3(-0.12f, 0.08f, 0f), frame * new Vector3(-0.1f, 0.88f, 0f), LegRound), Gap(frame * new Vector3(0.12f, 0.08f, 0f), frame * new Vector3(0.1f, 0.88f, 0f), LegRound)));
    }

    // The nearest of them that a line this thick reaches into
    public bool Touched(Vector3 from, Vector3 to, float thick, out Touch touch)
    {
        var frame = Frame();
        touch = default;
        float deepest = 0f;
        Try(BodyZone.Head, HeadAt, HeadAt + frame.Basis.Y * 0.04f, HeadRound, ref touch);
        Try(BodyZone.Torso, frame * new Vector3(0f, 0.98f, 0f), frame * new Vector3(0f, 1.34f, 0f) + HeadShift * 0.65f, TrunkRound, ref touch);
        Try(BodyZone.LeftLeg, frame * new Vector3(-0.12f, 0.08f, 0f), frame * new Vector3(-0.1f, 0.88f, 0f), LegRound, ref touch);
        Try(BodyZone.RightLeg, frame * new Vector3(0.12f, 0.08f, 0f), frame * new Vector3(0.1f, 0.88f, 0f), LegRound, ref touch);
        return deepest > 0f;

        void Try(BodyZone zone, Vector3 low, Vector3 high, float round, ref Touch best)
        {
            round *= Size;
            float deep = round + thick - BladePose.Gap(from, to, low, high, out float mine, out float theirs);
            if (deep <= deepest) return;
            deepest = deep;
            Vector3 middle = low.Lerp(high, theirs), way = from.Lerp(to, mine) - middle;
            way = way.LengthSquared() > 1e-6f ? way.Normalized() : Facing;
            best = new(zone, middle + way * round, way);
        }
    }
}

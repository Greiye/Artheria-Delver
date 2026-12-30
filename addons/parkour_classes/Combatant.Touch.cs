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

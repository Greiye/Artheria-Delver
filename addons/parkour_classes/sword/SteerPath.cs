using System;
using Godot;

namespace ParkourClasses;

// How something steered is held and how it strikes, in the body's own space as BladePose has it (right is +X, ahead -Z, feet at the origin).
// A pose's -Z runs along the thing, and SteeredWeapon.Guard and Tip say which part of that line counts. A sword has one, a forearm or a
// shin another. The left one of a pair is the mirror image, so write them for the right.
public abstract class SteerPath
{
    // Knocked silly, or its holder busy with something else
    public abstract Transform3D Slack { get; }

    // Held at this spot of the stick: (1, 0) is out to its own side, (0, 1) up, zero let go of. flipped is a memory of the holder's for shapes
    // that have two ways to lie there. middle: metres from the origin to the part put in the way
    public abstract Transform3D Rest(Vector2 spot, ref bool flipped, float middle);

    // The share of its holder's head moving aside that something held goes along with
    public virtual float WithHead => 0f;

    // During a strike that began at this spot, t from 0 to 1. Zero is straight ahead
    public abstract Transform3D Strike(Vector2 from, float t);

    public static readonly SteerPath Blade = new BladePath();

    private sealed class BladePath : SteerPath
    {
        public override Transform3D Slack => BladePose.Slack;
        public override Transform3D Rest(Vector2 spot, ref bool flipped, float middle) => BladePose.At(spot, ref flipped, middle);
        public override Transform3D Strike(Vector2 from, float t) => BladePose.Cut(from, t);
    }
}

// Part of the body that is steered like a weapon, for SteeredWeapon.Body
public sealed record SteeredLimb
{
    public float Thick { get; init; } = 0.07f;                  // metres from the line to the skin
    public float Thin { get; init; } = 0.07f;                   // and up from the fist or foot, along the forearm or shin
    public float StrikesFrom { get; init; } = 0.8f;             // the share of the line, from its end, that hurts: the fist and not the elbow
    public float At(float along) => along >= StrikesFrom ? Thick : Thin;
    public bool StopsWeapons { get; init; }                     // blunt ones. An edge always goes through to whoever it is part of
    public bool Leg { get; init; }                              // only stops kicks, and an edge it kicks into cuts it
    public bool AnswersBlows { get; init; }                     // in the way of blows that nobody steers, too
}

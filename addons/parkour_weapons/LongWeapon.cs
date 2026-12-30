using System;
using Godot;

namespace ParkourWeapons;

// One move of a weapon held in both hands. Path is where the weapon is as it strikes, t from 0 to 1, in the body's own space: right is +X,
// ahead is -Z, metres, feet at the origin. The weapon lies along the pose's -Z with its grip at the origin, as BladePose has a sword.
public sealed record LongMove(string Name, Func<float, Transform3D> Path, float Damage = 1f, float Time = 1f)
{
    public bool Cuts { get; init; }
    public bool Point { get; init; }            // a thrust
    public bool Low { get; init; }              // at the legs, wherever the aim is
    public bool BothEnds { get; init; }         // the near end strikes too
    public bool Spins { get; init; }            // it turns in the hands, not with the wrists
    public Vector2? Hands { get; init; }        // where the hands are meanwhile, as LongWeapon.Hands

    internal float Meet(IDamageable target, float damage, Vector3 point, Vector3 way, Vector3 along)
        => !Cuts ? target.TakeBlow(damage, point, way) : Point ? target.TakeHit(damage, point, way) : target.TakeCut(damage, point, way, along);
}

// A weapon that takes both hands: a staff, a long club, a spear. It goes on the back whenever the hands are needed.
public sealed class LongWeapon
{
    public LongMove[] Moves { get; set; }
    public Transform3D Ready { get; set; }      // held between blows
    public Vector2 Hands { get; set; }          // the right hand and the left, metres ahead of the grip
    public float Tip { get; set; }              // from the grip to the far end
    public float Butt { get; set; }             // and to the near one
}

// How a staff is held, the right hand behind and the left leading, so that its near end goes past the hip and not through it
public static class StaffPose
{
    public static readonly Vector2 Hands = new(-0.2f, 0.22f), Close = new(-0.06f, 0.08f);

    private static Transform3D Held(Vector3 grip, Vector3 way, Vector3 thumb) => new(Basis.LookingAt(way.Normalized(), thumb), grip);

    // Slanting across the body, the far end up and to the left
    public static readonly Transform3D Ready = Held(new(0.1f, 1.14f, -0.36f), new(-0.42f, 0.8f, -0.42f), Vector3.Back);

    // A long club, both hands at its near end
    public static readonly Transform3D Club = Held(new(0.08f, 1.04f, -0.34f), new(-0.14f, 0.62f, -0.76f), Vector3.Back);

    // From beside the hip straight out
    public static Transform3D Thrust(float t)
    {
        float s = Mathf.Sin(Mathf.Min(1f, t * 1.15f) * Mathf.Pi * 0.5f);
        Vector3 grip = new Vector3(0.24f, 1.08f, -0.06f).Lerp(new(0.1f, 1.24f, -0.6f), s);
        return Held(grip, new Vector3(0f, 1.3f, -2.6f) - grip, Vector3.Up);
    }

    // Round from the right at the height of the shins
    public static Transform3D Sweep(float t)
    {
        float turn = Mathf.DegToRad(Mathf.Lerp(100f, -85f, t)), ahead = Mathf.Cos(turn);
        return Held(new(Mathf.Sin(turn) * 0.16f + 0.04f, 0.88f, -0.3f - 0.14f * Mathf.Max(0f, ahead)), new(Mathf.Sin(turn), -0.52f, -Mathf.Max(ahead, -0.15f)), Vector3.Up);
    }

    // A wheel in front, leaning to the right: over the top and down, one and a half times
    public static Transform3D Spin(float t)
    {
        float turn = Mathf.DegToRad(Mathf.Lerp(100f, -440f, t));
        Vector3 up = new Vector3(0.38f, 1f, 0f).Normalized();
        Vector3 way = Vector3.Forward * Mathf.Cos(turn) + up * Mathf.Sin(turn), thumb = Vector3.Back * Mathf.Sin(turn) + up * Mathf.Cos(turn);
        return Held(new(0.08f, 1.24f, -0.5f), way, thumb);
    }

    // Down from over the right shoulder
    public static Transform3D Chop(float t)
    {
        float turn = Mathf.DegToRad(Mathf.Lerp(115f, -28f, t * t * (3f - 2f * t)));
        Vector3 up = new Vector3(0.3f, 1f, 0f).Normalized();
        Vector3 way = Vector3.Forward * Mathf.Cos(turn) + up * Mathf.Sin(turn), thumb = Vector3.Back * Mathf.Sin(turn) + up * Mathf.Cos(turn);
        return Held(new Vector3(0.14f, 1.3f, -0.26f).Lerp(new(0.06f, 1.12f, -0.5f), t), way, thumb);
    }
}

// Both arms on something long
public static class TwoHands
{
    // How the hand is turned: the wrist gives part of the way toward the weapon, and the weapon turns in the hand for the rest
    public static Basis Hand(Transform3D held, Vector3 shoulder, float follow = 0.45f)
    {
        Vector3 way = -held.Basis.Z, thumb = held.Basis.Y, forearm = (held.Origin - shoulder).Normalized();
        Vector3 aim = forearm.Slerp(way, forearm.Dot(way) < -0.98f ? 0f : follow).Normalized();
        Vector3 up = thumb - aim * thumb.Dot(aim);
        up = up.LengthSquared() > 0.01f ? up.Normalized() : aim.Cross(held.Basis.X).Normalized();
        return new Basis(aim.Cross(up), up, -aim);
    }
}

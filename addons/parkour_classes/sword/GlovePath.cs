using System;
using Godot;

namespace ParkourClasses;

// A boxer's arm, for the steered limbs (SteerPath): the pose's origin is the fist and its -Z the forearm, elbow to knuckles.
// Everything is the right arm's. The body goes in behind a punch, so the fist gets further than the arm is long: ClassController.LimbLean
// and the give in the shoulder (GloveArms) make up the difference.
public sealed class GlovePath : SteerPath
{
    public static readonly SteeredWeapon Kind = new("gloves", "Gloves", -0.24f, 0.05f, false, null)
    {
        Path = new GlovePath(PunchKind.Jab, false), Locks = false, Body = new SteeredLimb { Thick = 0.07f, Thin = 0.045f, StrikesFrom = 0.8f },
    };

    private readonly PunchKind _punch;
    private readonly float _height;         // metres off the floor that it lands at
    public PunchKind Punch => _punch;
    public bool IsLow => _height < 1.4f;
    private GlovePath(PunchKind punch, bool low) => (_punch, _height) = (punch, low ? 1.18f : 1.6f);

    private static readonly GlovePath[] High = Make(false), Low = Make(true);
    private static GlovePath[] Make(bool low) => Array.ConvertAll(Enum.GetValues<PunchKind>(), k => new GlovePath(k, low));
    public static GlovePath Of(PunchKind punch, bool low) => (low ? Low : High)[(int)punch];

    // The spot on the stick that goes with it, as a steered weapon has them
    public static Vector2 From(PunchKind punch) => punch switch { PunchKind.Hook or PunchKind.Haymaker => Vector2.Right, PunchKind.Overhand => new Vector2(0f, 1f), PunchKind.Uppercut or PunchKind.Hookercut => new Vector2(0f, -1f), _ => Vector2.Zero };

    private static Transform3D Arm(Vector3 fist, Vector3 way) => new(Basis.LookingAt(way.Normalized(), Mathf.Abs(way.Normalized().Y) > 0.95f ? Vector3.Back : Vector3.Up), fist);

    public override float WithHead => 0.85f;
    public override Transform3D Slack => Arm(new(0.22f, 1.05f, -0.28f), new(-0.1f, -0.2f, -1f));

    // At the cheek, and from there out beside the ear, up before the brow, down over the ribs, or across to the other side
    public override Transform3D Rest(Vector2 spot, ref bool flipped, float middle)
    {
        Vector3 fist = new(0.145f, 1.53f, -0.38f), way = new(-0.65f, 0.85f, -0.3f);
        float up = Mathf.Max(spot.Y, 0f), down = Mathf.Max(-spot.Y, 0f), out_ = Mathf.Max(spot.X, 0f), across = Mathf.Max(-spot.X, 0f);
        fist += new Vector3(0.15f, 0.07f, 0.2f) * out_ + new Vector3(-0.03f, 0.13f, 0.02f) * up + new Vector3(0.02f, -0.35f, 0.02f) * down + new Vector3(-0.12f, 0f, 0.02f) * across;
        way += new Vector3(0.1f, 0.1f, 0.35f) * out_ + new Vector3(-0.35f, -0.1f, 0f) * up + new Vector3(-0.15f, -0.35f, -0.1f) * down;
        return Arm(fist, way);
    }

    public override Transform3D Strike(Vector2 from, float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        float ease = Mathf.SmoothStep(0f, 1f, t);
        switch (_punch)
        {
            case PunchKind.Overhand:
            {
                // Up beside the head, over the top of a guard and down
                Vector3 up = new(0.24f, 1.74f, -0.02f), over = new(0.16f, 2.02f, -0.62f), down = new(0f, _height - 0.04f, -0.9f);
                Vector3 fist = up.Lerp(over, ease).Lerp(over.Lerp(down, ease), ease);
                return Arm(fist, new Vector3(-0.1f, 0.7f, -0.6f).Lerp(new(-0.1f, -0.45f, -0.9f), ease));
            }
            case PunchKind.Hook or PunchKind.Haymaker:
            {
                // Round the body, elbow bent, from beside the shoulder to past the middle
                float angle = Mathf.DegToRad(Mathf.Lerp(88f, -38f, ease));
                Vector3 out_ = new(Mathf.Sin(angle), 0f, -Mathf.Cos(angle)), on = new(-Mathf.Cos(angle), 0f, -Mathf.Sin(angle));
                Vector3 fist = out_ * Mathf.Lerp(0.5f, 0.84f, Mathf.SmoothStep(0f, 0.55f, t)) + new Vector3(0f, Mathf.Lerp(Mathf.Min(_height, 1.42f), _height, Mathf.SmoothStep(0f, 0.4f, t)), 0f);
                return Arm(fist, out_ * 0.6f + on * 0.8f);
            }
            case PunchKind.Uppercut or PunchKind.Hookercut:
            {
                // Down by the hip, forward under a guard, then up between it and the chest
                float top = _height + 0.06f, rise = Mathf.Lerp(Mathf.Min(1.02f, _height - 0.25f), top, ease);
                Vector3 fist = new(Mathf.Lerp(0.2f, 0.02f, Mathf.SmoothStep(0f, 0.4f, t)), rise, -0.2f - (IsLow ? 0.46f : 0.38f) * Mathf.SmoothStep(0f, 0.5f, t) - (IsLow ? 0.18f : 0.26f) * Mathf.SmoothStep(0.5f, 0.9f, t));
                return Arm(fist, new Vector3(0f, 0.3f, -0.9f).Lerp(new(-0.05f, 0.95f, -0.35f), ease));
            }
            default:
            {
                Vector3 fist = new Vector3(0.16f, Mathf.Min(1.44f, _height + 0.1f), -0.2f).Lerp(new(0f, _height, -0.92f), ease);
                return Arm(fist, new Vector3(0f, _height, -1.6f) - new Vector3(0.18f, 1.3f, 0f));
            }
        }
    }
}

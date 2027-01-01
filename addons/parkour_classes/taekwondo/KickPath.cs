using Godot;

namespace ParkourClasses;

public enum LegKick { Front, Round, Axe }

// A leg as something steered (SteerPath): the pose begins at the knee and its -Z runs down the shin. The stick places the knee, and the kick goes
// from there: ahead from the middle or below, round from a side, down on them from above. Written for the right leg.
public sealed class KickPath : SteerPath
{
    public const float Thigh = 0.42f, Shin = 0.43f, Foot = 0.52f;      // metres, the last from the knee to the ball of the foot
    private const float Long = (Thigh + Shin) * 0.985f, HipsGoIn = 0.13f, HipRises = 0.1f;
    private static readonly Basis Hanging = Basis.LookingAt(Vector3.Down, Vector3.Forward);       // before what is made with it
    private static readonly Vector3 Hip = new(0.1f, 0.94f, 0f);

    public static readonly KickPath Leg = new();
    public static bool Captured { get; set; } = true;       // the roundhouse and the front kick are a real athlete's. Off: the plain arcs they were before

    public static LegKick KindFrom(Vector2 spot) => spot.Length() <= 0.35f ? LegKick.Front : Mathf.Abs(spot.X) >= 0.4f ? LegKick.Round : spot.Y > 0f ? LegKick.Axe : LegKick.Front;

    // Metres off the ground that it goes for
    public static float Height(Vector2 spot) => KindFrom(spot) switch
    {
        LegKick.Round => Mathf.Lerp(0.42f, 1.64f, (Mathf.Clamp(spot.Y * 1.4f, -1f, 1f) + 1f) * 0.5f),
        LegKick.Axe => 1.5f,
        _ => spot.Y < -0.35f ? 0.5f : 1.08f,
    };

    public static string Name(Vector2 spot)
    {
        float height = Height(spot);
        string how = height > 1.35f ? "High " : height < 0.7f ? "Low " : "";
        return KindFrom(spot) switch { LegKick.Axe => "Axe kick", LegKick.Round => how == "" ? "Roundhouse" : how + "roundhouse", _ => how == "" ? "Front kick" : how + "front kick" };
    }

    // The numbers of the Taekwondo fighter's fixed kicks. Their wind-up is the wind-up and most of the swing here. opening: on someone who has just left themselves open
    public static SwordWork Work(Vector2 from, bool left, bool chambered, bool opening = false)
    {
        var kind = KindFrom(from);
        float height = Height(from);
        bool high = height > 1.35f, low = height < 0.7f;
        var (damage, poise, pushes, windUp, recover, stamina) = kind switch
        {
            LegKick.Axe => (20f, 22f, 2f, 0.38f, 0.6f, 9f),
            LegKick.Round => (13f, 12f, 3f, 0.22f, 0.38f, 9f),
            _ => (8f, 6f, 1.5f, 0.14f, 0.25f, 5f),
        };
        if (kind != LegKick.Axe) (damage, poise) = (damage * (high ? 1.25f : low ? 0.85f : 1f), poise * (high || low ? 1f : 1.5f));
        return new()
        {
            Deals = damage * (opening ? 1.3f : 1f), Poise = poise, Pushes = pushes, WindUp = windUp * (chambered ? 0.5f : 1f) * (opening ? 0.6f : 1f), Swing = 0.2f, Recover = recover, Stamina = stamina, Grows = true,
            Coming = (high ? StrikeHeight.High : low ? StrikeHeight.Low : StrikeHeight.Middle, kind == LegKick.Round),
            Shape = blow => blow with { Kick = true, Slow = low ? 1.5f : 0f, LeftHand = left },
        };
    }

    // Metres between two bodies at which it lands at its best
    public static float Best(Vector2 spot) => KindFrom(spot) == LegKick.Axe ? 0.9f : Captured ? KickCapture.Reach(KindFrom(spot), Height(spot)) + (Height(spot) > 1.35f ? 0.16f : Height(spot) < 0.7f ? 0.03f : 0.12f) : HipsGoIn + Across(Height(spot)) + (Height(spot) is < 0.7f or > 1.35f ? 0.03f : 0.12f);      // a leg and a head are thinner than a trunk

    // How far ahead a straight leg gets at this height
    private static float Across(float height) => Mathf.Sqrt(Mathf.Max(0.04f, Long * Long - Mathf.Pow(height - HipAt(height).Y, 2f)));
    private static Vector3 HipAt(float height) => Hip + new Vector3(0f, HipRises * Mathf.SmoothStep(0.9f, 1.5f, height), -HipsGoIn);

    private static readonly Transform3D Standing = Along(Hip + new Vector3(0.02f, -0.41f, -0.03f), Vector3.Down);
    public override Transform3D Slack => Standing;

    public override Transform3D Rest(Vector2 spot, ref bool flipped, float middle)
    {
        float far = Mathf.Min(1f, spot.Length());
        if (far < 0.05f) return Standing;
        float aside = Mathf.Clamp(spot.X, 0f, 1f), up = Mathf.Clamp((spot.Y - 0.4f) / 0.5f, 0f, 1f) * (1f - Mathf.Clamp(aside / 0.6f, 0f, 1f));
        Vector3 thigh = (new Vector3(0.1f + 0.38f * aside, Mathf.Lerp(0.78f, 1.3f, (spot.Y + 1f) * 0.5f), -0.42f + 0.2f * aside) - Hip).Normalized();
        Vector3 hangs = new(0f, -1f, 0.2f), folded = new(0.2f, -0.2f, 0.9f), raised = new(0f, 0.8f, -0.6f);
        Vector3 shin = hangs.Lerp(folded, Mathf.Clamp(aside * 1.4f, 0f, 1f)).Lerp(raised, up).Normalized();
        return Standing.InterpolateWith(Along(Hip + thigh * Thigh, shin), Mathf.SmoothStep(0.1f, 0.6f, far));
    }

    public override Transform3D Strike(Vector2 from, float t)
    {
        float height = Height(from);
        Vector3 hip = HipAt(height);
        var kind = KindFrom(from);
        if (Captured && KickCapture.Has(kind))
        {
            var (joint, thigh, shin) = KickCapture.Leg(kind, height, t);
            return Along(joint + thigh * Thigh, shin);
        }
        switch (kind)
        {
            case LegKick.Round:
            {
                // The knee leads, and the leg is straight as it comes to the front
                float turn = Mathf.DegToRad(Mathf.Lerp(100f, -40f, t)), out_ = Across(height) * Mathf.Lerp(0.62f, 1f, Mathf.SmoothStep(0f, 0.55f, t));
                Vector3 way = new(Mathf.Sin(turn), 0f, -Mathf.Cos(turn));
                return Bent(hip, new Vector3(hip.X, height, hip.Z) + way * out_, new Vector3(-Mathf.Cos(turn), 0.25f, -Mathf.Sin(turn)));
            }
            case LegKick.Axe:
            {
                float lift = Mathf.DegToRad(Mathf.Lerp(76f, -18f, t));
                return Bent(hip, hip + new Vector3(-0.05f, Mathf.Sin(lift), -Mathf.Cos(lift)).Normalized() * Long, new Vector3(0f, Mathf.Cos(lift), Mathf.Sin(lift)));
            }
            default:
            {
                Vector3 back = new(0.1f, Mathf.Max(0.35f, height - 0.4f), -0.3f), there = new(0.03f, height, hip.Z - Across(height));
                return Bent(hip, back.Lerp(there, t), new Vector3(0f, 1f, -0.4f));
            }
        }
    }

    // The knee, for an ankle there and a knee that points this way
    private static Transform3D Bent(Vector3 hip, Vector3 ankle, Vector3 points)
    {
        Vector3 way = (ankle - hip).LimitLength(Long);
        float far = way.Length(), along = (Thigh * Thigh - Shin * Shin + far * far) / (2f * far);
        way /= far;
        points = (points - way * points.Dot(way)).Normalized();
        Vector3 knee = hip + way * along + points * Mathf.Sqrt(Mathf.Max(0f, Thigh * Thigh - along * along));
        return Along(knee, hip + way * far - knee);
    }

    // The shortest way round from hanging straight down, so that two of them blend without a twist
    private static Transform3D Along(Vector3 knee, Vector3 shin) => new((new Basis(new Quaternion(Vector3.Down, shin.Normalized()).Normalized()) * Hanging).Orthonormalized(), knee);
}

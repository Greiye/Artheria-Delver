using Godot;

namespace ParkourClasses;

// The roundhouse and the front kick as a karate athlete threw them (tools/kick_capture.py), for KickPath and KickLegs. In the body's own space, for the
// right leg: right is +X, ahead -Z. Six kicks each at the trunk, and six roundhouses at the head; between those is a blend, and for any other height the
// whole leg is tipped. There is no axe kick among them.
public static partial class KickCapture
{
    public static bool Has(LegKick kind) => kind != LegKick.Axe;
    public static float StepsAhead(LegKick kind) => kind == LegKick.Round ? 0.2f : 0.1f;       // the standing foot, metres before the body's own spot

    private static float[] Low(LegKick kind) => kind == LegKick.Round ? Middle : Front;
    private static float Share(LegKick kind, float height) => kind != LegKick.Round ? 0f : Mathf.Clamp((height - Reached(Middle)) / (Reached(High) - Reached(Middle)), 0f, 1f);
    private static float Reached(float[] kick) => Ankle(kick, HitsAt).Y;
    private static Vector3 Ankle(float[] kick, float t) => At(kick, t, 0) + At(kick, t, 3) * KickPath.Thigh + At(kick, t, 6) * KickPath.Shin;

    // The hip, and which way the thigh and the shin go
    public static (Vector3 Hip, Vector3 Thigh, Vector3 Shin) Leg(LegKick kind, float height, float t)
    {
        var (hip, thigh, shin) = Blend(kind, height, t);
        var hit = Blend(kind, height, HitsAt);
        Vector3 there = hit.Thigh * KickPath.Thigh + hit.Shin * KickPath.Shin;
        float long_ = there.Length(), tip = Mathf.Asin(Mathf.Clamp((height - hit.Hip.Y) / long_, -0.95f, 0.95f)) - Mathf.Asin(there.Y / long_);
        var turn = new Quaternion(Vector3.Right, tip * Mathf.SmoothStep(-0.2f, 0.35f, t));
        return (hip + Vector3.Forward * StepsAhead(kind), turn * thigh, turn * shin);
    }

    public static float Reach(LegKick kind, float height) { var (hip, thigh, shin) = Leg(kind, height, HitsAt); return -(hip + thigh * KickPath.Thigh + shin * KickPath.Shin).Z; }

    // How the hips and the chest are turned from standing square to them
    public static (Quaternion Hips, Quaternion Chest) Body(LegKick kind, float height, float t)
    {
        float share = Share(kind, height);
        var low = Low(kind);
        return (Turn(low, t, 9).Slerp(Turn(High, t, 9), share), Turn(low, t, 13).Slerp(Turn(High, t, 13), share));
    }

    private static (Vector3 Hip, Vector3 Thigh, Vector3 Shin) Blend(LegKick kind, float height, float t)
    {
        float share = Share(kind, height);
        var low = Low(kind);
        return (At(low, t, 0).Lerp(At(High, t, 0), share), At(low, t, 3).Slerp(At(High, t, 3), share).Normalized(), At(low, t, 6).Slerp(At(High, t, 6), share).Normalized());
    }

    private static (int Row, int Next, float Part) Rows(float[] kick, float t)
    {
        int last = kick.Length / Wide - 1;
        float at = Mathf.Clamp(t, 0f, 1f) * last;
        int row = Mathf.Min((int)at, last - 1);
        return (row * Wide, (row + 1) * Wide, at - row);
    }

    private static Vector3 At(float[] kick, float t, int column)
    {
        var (a, b, part) = Rows(kick, t);
        Vector3 Read(int row) => new(kick[row + column], kick[row + column + 1], kick[row + column + 2]);
        return Read(a).Lerp(Read(b), part);
    }

    private static Quaternion Turn(float[] kick, float t, int column)
    {
        var (a, b, part) = Rows(kick, t);
        Quaternion Read(int row) => new Quaternion(kick[row + column], kick[row + column + 1], kick[row + column + 2], kick[row + column + 3]).Normalized();
        return Read(a).Slerp(Read(b), part);
    }
}

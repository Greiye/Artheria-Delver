using Godot;

namespace ParkourClasses;

// A roundhouse as a karate athlete threw it (tools/kick_capture.py), for KickPath and KickLegs. In the body's own space, for the right leg:
// right is +X, ahead -Z. Twelve kicks, half at the trunk and half at the head; what lies between is a blend, and below it the whole leg is tipped down.
public static partial class RoundCapture
{
    public const float StepsAhead = 0.2f;       // the standing foot, metres before the body's own spot

    private static float Share(float height) => Mathf.Clamp((height - Reached(Middle)) / (Reached(High) - Reached(Middle)), 0f, 1f);
    private static float Reached(float[] kick) => Ankle(kick, HitsAt).Y;
    private static Vector3 Ankle(float[] kick, float t) => At(kick, t, 0) + At(kick, t, 3) * KickPath.Thigh + At(kick, t, 6) * KickPath.Shin;

    // The hip, and which way the thigh and the shin go
    public static (Vector3 Hip, Vector3 Thigh, Vector3 Shin) Leg(float height, float t)
    {
        var (hip, thigh, shin) = Blend(height, t);
        var hit = Blend(height, HitsAt);
        Vector3 there = hit.Thigh * KickPath.Thigh + hit.Shin * KickPath.Shin;
        float long_ = there.Length(), tip = Mathf.Asin(Mathf.Clamp((height - hit.Hip.Y) / long_, -0.95f, 0.95f)) - Mathf.Asin(there.Y / long_);
        var turn = new Quaternion(Vector3.Right, tip * Mathf.SmoothStep(-0.2f, 0.35f, t));
        return (hip + Vector3.Forward * StepsAhead, turn * thigh, turn * shin);
    }

    public static float Reach(float height) { var (hip, thigh, shin) = Leg(height, HitsAt); return -(hip + thigh * KickPath.Thigh + shin * KickPath.Shin).Z; }

    // How the hips and the chest are turned from standing square to them
    public static (Quaternion Hips, Quaternion Chest) Body(float height, float t)
    {
        float share = Share(height);
        return (Turn(Middle, t, 9).Slerp(Turn(High, t, 9), share), Turn(Middle, t, 13).Slerp(Turn(High, t, 13), share));
    }

    private static (Vector3 Hip, Vector3 Thigh, Vector3 Shin) Blend(float height, float t)
    {
        float share = Share(height);
        return (At(Middle, t, 0).Lerp(At(High, t, 0), share), At(Middle, t, 3).Slerp(At(High, t, 3), share).Normalized(), At(Middle, t, 6).Slerp(At(High, t, 6), share).Normalized());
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

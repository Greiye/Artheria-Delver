using System;
using Godot;

namespace ParkourSports;

public enum ShotCall { Excellent, SlightlyEarly, SlightlyLate, Early, Late }

// The numbers behind a shot, without a scene: the arc that drops a ball on a point, how good a release was, and how far off that puts it.
public static class ShotMath
{
    public const float Gravity = 9.8f, Radius = 0.12f, RimHeight = 3.05f, RimRadius = 0.225f, ThreeLine = 6.75f;

    // Radians up. The least effort plus a little, as players are taught, and never flat
    public static float Angle(Vector3 from, Vector3 to, float least = 52f)
    {
        Vector3 flat = (to - from) with { Y = 0f };
        float rise = Mathf.Atan2(to.Y - from.Y, flat.Length());
        return Mathf.Clamp(Mathf.Pi * 0.25f + rise * 0.5f + Mathf.DegToRad(6f), Mathf.DegToRad(least), Mathf.DegToRad(82f));
    }

    // Leaves at this angle and comes through the point. step: the physics step it is to be flown with, which falls half a step short otherwise
    public static Vector3 Launch(Vector3 from, Vector3 to, float angle, float gravity = Gravity, float step = 0f)
    {
        Vector3 flat = (to - from) with { Y = 0f };
        float x = Mathf.Max(flat.Length(), 0.05f), y = to.Y - from.Y, under = x * Mathf.Tan(angle) - y;
        if (under < 0.02f) { angle = Mathf.Atan2(y, x) + 0.1f; under = x * Mathf.Tan(angle) - y; }
        float speed = Mathf.Sqrt(gravity * x * x / (2f * Mathf.Pow(Mathf.Cos(angle), 2f) * under));
        return flat.Normalized() * speed * Mathf.Cos(angle) + Vector3.Up * (speed * Mathf.Sin(angle) + gravity * step * 0.5f);
    }

    // From where a player of this throwing power shoots without strain, metres
    public static float Range(float throwPower) => 7.4f * throwPower;

    // Seconds either side of the ideal release that still drop. Narrower from far out, and gone well past the range
    public static float Window(float distance, float range)
        => Mathf.Lerp(0.065f, 0.036f, Mathf.Clamp((distance - 1.5f) / 5.5f, 0f, 1f)) * Mathf.Clamp(1f - (distance - range) / 4f, 0f, 1f);

    public static ShotCall Judge(float offset, float window)
    {
        float past = Mathf.Abs(offset) - window;
        return past <= 0f ? ShotCall.Excellent : past < 0.06f ? offset < 0f ? ShotCall.SlightlyEarly : ShotCall.SlightlyLate : offset < 0f ? ShotCall.Early : ShotCall.Late;
    }

    // Metres past the middle of the ring, or short of it: early is short, late is long
    public static float Miss(float offset, float window, float distance, float range)
    {
        float past = Mathf.Max(0f, Mathf.Abs(offset) - window);
        return Mathf.Clamp(Mathf.Sign(offset) * past * 3.2f, -0.9f, 0.9f) - Mathf.Max(0f, distance - range - 3f) * 0.5f;
    }

    public static int Points(float distance) => distance >= ThreeLine ? 3 : 2;

    public static string Text(ShotCall call) => call switch
    {
        ShotCall.Excellent => "Excellent", ShotCall.SlightlyEarly => "Slightly early", ShotCall.SlightlyLate => "Slightly late", ShotCall.Early => "Early", _ => "Late",
    };
}

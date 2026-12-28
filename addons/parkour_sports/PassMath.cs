using Godot;

namespace ParkourSports;

public static class PassMath
{
    // Flat and quick, dropping no more than it must
    public static Vector3 Straight(Vector3 from, Vector3 to, float speed)
    {
        float time = Mathf.Max(from.DistanceTo(to) / speed, 0.02f);
        return (to - from) / time + Vector3.Up * ShotMath.Gravity * time * 0.5f;
    }

    // Down two thirds of the way there, and up into the hands
    public static Vector3 OffTheFloor(Vector3 from, Vector3 to, float speed, float floor)
    {
        Vector3 at = from.Lerp(to, 0.62f) with { Y = floor + ShotMath.Radius };
        return Straight(from, at, speed);
    }
}

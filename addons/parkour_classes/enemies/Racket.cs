using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// Something loud. Whoever is near enough and has nobody to fight goes to look, two of a squad at most.
public static class Racket
{
    public const float Smash = 14f, Bump = 8f, Blow = 10f;       // metres heard with nothing in between
    private const float Muffled = 0.6f, Storey = 3f, Every = 0.4f;
    private const int Lookers = 2;

    internal static readonly List<EnemyBrain> Ears = new();
    private static double _blowAt;

    public static void Make(Vector3 at, float reach)
    {
        if (Ears.Count == 0) return;
        foreach (var squad in Ears.Where(e => Heard(e, at, reach) > 0f).GroupBy(e => e.Squad).ToList())
            foreach (var one in squad.OrderBy(e => e.Self.GlobalPosition.DistanceSquaredTo(at)).Take(Lookers)) one.Hear(at, Heard(one, at, reach));
    }

    // Blows come thick and fast, so only one in a while counts
    internal static void Fight(Vector3 at)
    {
        double frame = Engine.GetPhysicsFrames() / (double)Engine.PhysicsTicksPerSecond;
        if (frame - _blowAt < Every && frame >= _blowAt) return;
        _blowAt = frame;
        Make(at, Blow);
    }

    // From 0, nothing, to 1, right beside it
    private static float Heard(EnemyBrain who, Vector3 at, float reach)
    {
        if (!who.Listens) return 0f;
        Vector3 head = who.Self.Body.GlobalPosition + Vector3.Up * 1.5f, from = at + Vector3.Up * 0.5f;
        float far = head.DistanceTo(from);
        if (far > reach || Mathf.Abs(head.Y - from.Y) > Storey) return 0f;
        if (Area.Ray(who.Self, head, from, out var wall, out _, out _) && wall.DistanceTo(from) > 1f) reach *= Muffled;
        return Mathf.Max(0f, 1f - far / reach);
    }
}

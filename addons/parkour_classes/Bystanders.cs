using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Someone or something with no part in any fight that the player's blows still land on: they leave marks there and do no harm.
public interface IBystander
{
    Vector3 Feet { get; }
    float Wide { get; }                 // metres from its middle that a blow without a blade or a fist of its own may land
    bool Hard { get; }                  // a blade doesn't go through
    bool Met(Vector3 from, Vector3 to, float thick, out Vector3 at);        // where this line touches it first
    void Mark(HitInfo hit);             // At is where, or null for anywhere on hit.On
}

public static class Bystanders
{
    private static readonly List<IBystander> _all = new();
    public static IReadOnlyList<IBystander> All => _all;
    public static void Add(IBystander who) { if (!_all.Contains(who)) _all.Add(who); }
    public static void Remove(IBystander who) => _all.Remove(who);

    // Only what the player does, and nothing where there is no fighting
    private static bool Counts(Combatant by) => _all.Count > 0 && by is { IsPlayer: true } && Combatant.Peace?.Invoke(by.Body.GlobalPosition) != true;
    private static bool Open(IBystander who) => Combatant.Peace?.Invoke(who.Feet) != true;

    // The first of them that a line touches, leaving out those in done
    public static IBystander OnLine(Combatant by, Vector3 from, Vector3 to, float thick, ICollection<IBystander> done, out Vector3 at)
    {
        at = to;
        if (!Counts(by)) return null;
        IBystander first = null;
        float least = float.MaxValue;
        foreach (var who in _all)
        {
            if (done?.Contains(who) == true || !Open(who) || !who.Met(from, to, thick, out var there) || from.DistanceSquaredTo(there) is var far && far >= least) continue;
            (first, least, at) = (who, far, there);
        }
        return first;
    }

    // A blow that reaches whatever is in front
    public static void Swept(Combatant by, Strike strike, HitInfo hit, uint walls)
    {
        if (strike.Cry || strike.Only != null || strike.Damage <= 0f || !Counts(by)) return;
        Vector3 from = by.Body.GlobalPosition;
        float high = by.Coming.Height switch { StrikeHeight.High => 1.6f, StrikeHeight.Low => 0.5f, _ => 1.2f };
        foreach (var who in _all.ToArray())
        {
            if (!Open(who) || !CombatRules.InReach(from, by.Facing, strike.Range, strike.Arc, who.Feet with { Y = from.Y }, who.Wide)) continue;
            Vector3 way = who.Hard ? by.Facing : ((who.Feet - from) with { Y = 0f }).Normalized(), chest = from + Vector3.Up * high;
            if (!who.Met(chest, chest + way * (strike.Range + 0.3f), 0.15f, out var at) || Area.Ray(by, chest, at - way * 0.4f, out _, out _, out _, walls)) continue;
            who.Mark(hit with { Direction = way, Path = way, At = at });
        }
    }

    public static void Blast(Combatant by, Vector3 at, float radius, HitInfo hit, float arc, Vector3 facing)
    {
        if (!Counts(by)) return;
        foreach (var who in _all.ToArray())
        {
            Vector3 middle = who.Feet + Vector3.Up, way = (who.Feet - at) with { Y = 0f };
            if (!Open(who) || arc < 6.2f && way.LengthSquared() > 0.04f && facing.AngleTo(way) > arc * 0.5f) continue;
            if (!who.Met(at, at.MoveToward(middle with { Y = Mathf.Clamp(at.Y, who.Feet.Y + 0.3f, who.Feet.Y + 1.5f) }, radius), 0.1f, out var there)) continue;
            who.Mark(hit with { Direction = way.LengthSquared() > 0.01f ? way.Normalized() : Vector3.Back, At = there, Path = null });
        }
    }
}

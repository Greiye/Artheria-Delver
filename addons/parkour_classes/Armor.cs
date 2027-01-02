using System.Linq;
using Godot;

namespace ParkourClasses;

// Armor that is worn and stops part of a blow. How it looks is PlateArmor's
public sealed record Armor(string Id, string Name, string Model, bool OnHead, float Through)
{
    // Metres it takes off what an edge and a point would go in, and the share of a blunt blow that comes through
    public float Edge { get; init; }
    public float Point { get; init; }
    public float Blunt { get; init; } = 1f;
    public float Visor { get; init; } = 1f;        // the share of what its wearer would notice to either side, and hear close by, that a closed helmet leaves
    public float Burden { get; init; } = 1f;       // how much longer climbs, vaults and rolls take in it. The host applies it

    public static readonly Armor[] All =
    [
        new("plate_suit", "Plate armor", "plate-armor", false, 0.55f) { Burden = 1.15f, Edge = 1f, Point = 0.3f, Blunt = 0.7f },
        new("leather_suit", "Leather armor", "leather-armor", false, 0.8f) { Edge = 0.03f, Point = 0.06f, Blunt = 0.85f },
        new("plate_helmet", "Plate helmet", "plate-armor", true, 0.5f) { Edge = 1f, Point = 0.3f, Blunt = 0.65f, Visor = 0.6f },
        new("open_helmet", "Open helmet", "helmet", true, 0.7f) { Edge = 1f, Point = 0.15f, Blunt = 0.8f },
    ];

    public bool Covers(BodyZone zone) => zone == BodyZone.Head == OnHead;
}

public partial class Combatant
{
    public Armor[] Worn { get; set; } = [];
    public Wear Wear { get; set; }          // null: nothing of theirs wears out

    // Steel to the elbow: a forearm held in the way stops an edge, and blows that nobody steers, as a blade does. Not a shot
    public bool Bracers { get; set; }

    public static bool Gaps { get; set; } = true;
    public float Visor => Worn.Where(a => a.OnHead).Select(a => a.Visor).DefaultIfEmpty(1f).Min();

    // Where a point gets past plate and an edge doesn't: under the arm, and through the slit of a closed helmet
    private bool FindsGap(Vector3 at, BodyZone on)
    {
        Vector3 into = Within(at, on == BodyZone.Head);
        return on == BodyZone.Head ? Visor < 1f && into.Y is > 1.635f and < 1.695f && into.Z < -0.04f && Mathf.Abs(into.X) < 0.075f : into.Y is > 1.3f and < 1.43f && Mathf.Abs(into.X) is > 0.15f and < 0.25f;
    }

    // The share of a blow's damage that gets through what is worn there. Over several parts it is their average
    private float ThroughArmor(BodyZone[] on, bool blunt) => Worn.Length == 0 ? 1f : on.Average(zone => Worn.Where(a => a.Covers(zone)).Aggregate(1f, (all, a) => all * (Wear?.Through(a.Id, blunt ? a.Blunt : a.Through) ?? (blunt ? a.Blunt : a.Through))));

    // What of a cut or a stab gets past the armor there. One that doesn't draws no blood. Between helmet and collar there is a gap
    private HitInfo PastArmor(HitInfo hit, BodyZone[] on)
    {
        if (Worn.Length == 0 || hit.Depth <= 0f || on.Length != 1 || (on[0] is BodyZone.Head or BodyZone.Torso && hit.At is { } at && Within(at, on[0] == BodyZone.Head).Y is > 1.47f and < 1.57f)) return hit;
        bool edge = hit.Along != null && hit.Depth < Depths.Stab;
        if (Gaps && !edge && hit.At is { } point && FindsGap(point, on[0])) return hit;
        float left = hit.Depth - Worn.Where(a => a.Covers(on[0])).Sum(a => edge ? a.Edge : a.Point);
        return left > 0.0001f ? hit with { Depth = left } : hit with { Depth = 0f, Cuts = false };
    }
}

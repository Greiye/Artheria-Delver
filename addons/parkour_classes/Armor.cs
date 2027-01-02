using System.Linq;

namespace ParkourClasses;

// Armor that is worn and stops part of a blow. How it looks is PlateArmor's
public sealed record Armor(string Id, string Name, string Model, bool OnHead, float Through)
{
    public float Burden { get; init; } = 1f;       // how much longer climbs, vaults and rolls take in it. The host applies it

    public static readonly Armor[] All =
    [
        new("plate_suit", "Plate armor", "plate-armor", false, 0.55f) { Burden = 1.15f },
        new("leather_suit", "Leather armor", "leather-armor", false, 0.8f),
        new("plate_helmet", "Plate helmet", "plate-armor", true, 0.5f),
        new("open_helmet", "Open helmet", "helmet", true, 0.7f),
    ];

    public bool Covers(BodyZone zone) => zone == BodyZone.Head == OnHead;
}

public partial class Combatant
{
    public Armor[] Worn { get; set; } = [];

    // Steel to the elbow: a forearm held in the way stops an edge, and blows that nobody steers, as a blade does. Not a shot
    public bool Bracers { get; set; }

    // The share of a blow's damage that gets through what is worn there. Over several parts it is their average
    private float ThroughArmor(BodyZone[] on) => Worn.Length == 0 ? 1f : on.Average(zone => Worn.Where(a => a.Covers(zone)).Aggregate(1f, (all, a) => all * a.Through));
}

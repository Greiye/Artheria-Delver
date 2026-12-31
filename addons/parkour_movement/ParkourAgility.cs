using System;
using Godot;

namespace ParkourMovement;

// Resource holding a character's agility rating (1..20, 8 = normal).
[GlobalClass]
public partial class ParkourAgility : Resource
{
    [Export(PropertyHint.Range, "1,20,1")] public int Rating { get; set; } = AgilityTable.Normal;

    // Points on top of it, as from a skill tree, which stay when the rating changes
    public int Learned { get; set; }
    public int Whole => Math.Clamp(Rating + Learned, AgilityTable.Min, AgilityTable.Max);

    public AgilityRow Row => AgilityTable.Get(Whole);
}

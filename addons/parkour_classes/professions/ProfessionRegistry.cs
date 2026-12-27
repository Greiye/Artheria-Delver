using System;
using System.Linq;

namespace ParkourClasses;

// Professions: the WIP-bay layer over the class-kit seam. There is no separate
// profession system in the repo, so a profession is a ClassKit labelled as a
// profession in data/UI, usable only inside the training-range WIP bay (never
// wired into the dungeon). Each profession is its own independent module:
// Sword-rider (professions/sword_rider) and Literal Trickster
// (professions/trickster) share no trick/combo code.
public sealed record Profession(string Name, string Blurb, string Tag, string[] Moves);

public static class ProfessionRegistry
{
    public const string Experiment = "EXPERIMENT";
    public const string Promising = "PROMISING";
    public const string Parked = "PARKED";

    public static readonly Profession[] All =
    [
        new("Sword-rider",
            "Ride your magical sword like a board. Drawn from the back slot, never summoned. Ollie and kickflip only, for now.",
            Experiment, ["Deploy / dismiss (back slot)", "Ride, carve, mana-pulse", "Ollie", "Kickflip"]),
        new("Literal Trickster",
            "Tricking, literally: one move, the butterfly kick, for expression. Combat comes later, if it earns it.",
            Experiment, ["Butterfly kick"]),
    ];

    public static Profession Of(string name) => All.FirstOrDefault(p => p.Name == name);
    public static bool IsProfession(string name) => Of(name) != null;

    // The kit behind a profession name, or null. DemoPlayer.KitNamed delegates
    // here so professions register in exactly one place.
    public static ClassKit Make(string name) => name switch
    {
        "Sword-rider" => new SwordRiderKit(),
        "Literal Trickster" => new LiteralTricksterKit(),
        _ => null,
    };
}

// Landing quality shared wording for both WIP modules (readout text only, no
// scoring — that is deferred). Judged per module; this is only the vocabulary.
public enum LandingQuality { Clean, Sketchy, Bail }

public static class LandingText
{
    public static string Of(LandingQuality quality, string move) => quality switch
    {
        LandingQuality.Clean => $"{move}: clean",
        LandingQuality.Sketchy => $"{move}: sketchy",
        _ => $"{move}: bail",
    };
}

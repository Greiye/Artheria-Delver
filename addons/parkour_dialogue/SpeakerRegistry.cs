using System.Collections.Generic;
using Godot;

namespace ParkourDialogue;

// Speaker id (stable key in .dialogue content) -> display name/colour.
// Renaming a character is an edit here, not a find-replace across content.
public static class SpeakerRegistry
{
    public readonly record struct Speaker(string Name, Color Colour);

    private static readonly Dictionary<string, Speaker> Known = new()
    {
        ["mira"] = new("Mira", new Color(0.85f, 0.65f, 0.35f)),
        ["bram"] = new("Big Bram", new Color(0.75f, 0.4f, 0.35f)),
        ["shopkeeper"] = new("Weapon seller", new Color(0.9f, 0.45f, 0.35f)),
        ["barkeeper"] = new("Barkeeper", new Color(0.75f, 0.7f, 0.5f)),
        ["thug"] = new("Thug", new Color(0.8f, 0.35f, 0.3f)),
        ["dealbreaker"] = new("The Dealbreaker", new Color(0.7f, 0.72f, 0.78f)),
        ["dealmaker"] = new("The Dealmaker", new Color(0.55f, 0.85f, 0.45f)),
        ["orc"] = new("Orc guard", new Color(0.94f, 0.63f, 0.35f)),
        ["infernling"] = new("Infernling trader", new Color(1f, 0.5f, 0.43f)),
        ["halfling"] = new("Halfling cook", new Color(1f, 0.85f, 0.42f)),
        ["beastman"] = new("Beastman hunter", new Color(0.85f, 0.71f, 0.54f)),
        ["giant"] = new("Old giant", new Color(0.62f, 0.77f, 1f)),
        ["catfolk"] = new("Felidae toll keeper", new Color(0.95f, 0.75f, 0.47f)),
        ["elf"] = new("Elven pilgrim", new Color(0.56f, 0.94f, 0.77f)),
        ["dealer"] = new("Vehicle dealer", new Color(0.93f, 0.72f, 0.4f)),
        ["coffeekeeper"] = new("Coffee maker", new Color(0.55f, 0.72f, 0.95f)),
        ["patron"] = new("Patron", new Color(0.7f, 0.75f, 0.8f)),
    };

    public static Speaker Get(string id) =>
        Known.TryGetValue(id.ToLowerInvariant(), out var s) ? s : new Speaker(id, Colors.White);
}

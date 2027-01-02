using Godot;

namespace SpellOrbs;

// A spell that flies, as settings alone: what it is made of, how it flies, what it does and what it costs. Whoever casts it reads these.
public sealed record MissileSpell(string Name, Color Color)
{
    public float Mana { get; init; }
    public float Speed { get; init; }               // m/s
    public float Turn { get; init; }                // radians a second toward whoever it was aimed at. 0: straight
    public float Damage { get; init; }
    public float Poise { get; init; }
    public float Shove { get; init; }               // m/s
    public float Size { get; init; }                // radius in metres

    public const float Range = 30f, AimCone = 15f;  // metres, and degrees off the middle of the view it finds its target in

    public static readonly MissileSpell Magic = new("Magic Missile", new(0.7f, 0.45f, 1f)) { Mana = 15f, Speed = 26f, Turn = 2.5f, Damage = 14f, Poise = 10f, Shove = 2.5f, Size = 0.09f };
}

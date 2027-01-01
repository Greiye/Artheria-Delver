using System;
using ParkourMovement;

namespace ParkourClasses;

// What practice adds to one skill: less of its stamina, or more of its speed, damage or force
public enum Gain { Stamina, Speed, Damage, Force }

// Skills that get better one at a time, for a skill tree to fill in. Without Gains (enemies, the training hall) every blow is as it is written
public partial class Combatant
{
    public const string Steered = "Steered";        // the directional attack, which belongs to no class

    // By the skill's class and its own button: the share to add, 0.03 for 3%. (Steered, X) is the directional attack
    public Func<(string Class, PadSlot Home), Gain, float> Gains { get; set; }
    public (string Class, PadSlot Home)? Using { get; set; }        // the skill whose button was taken up last: what is spent and struck now is its

    internal float Gained(Gain gain) => Using is { } skill && Gains != null ? Gains(skill, gain) : 0f;
    internal float SteeredGain(Gain gain, ClassController.Blow blow = ClassController.Blow.Every) => (Gains?.Invoke((Steered, PadSlot.X), gain) ?? 0f) + (SteerSkill?.Invoke(blow, gain) ?? 0f);
    public Func<ClassController.Blow, Gain, float> SteerSkill { get; set; }      // what the class's own skills add to this blow

    internal Strike Better(Strike strike)
    {
        if (Gains == null || Using == null) return strike;
        float quick = 1f + Gained(Gain.Speed), force = 1f + Gained(Gain.Force);
        if (quick == 1f && force == 1f && Gained(Gain.Damage) == 0f) return strike;
        return strike with
        {
            WindUp = strike.Timed ? strike.WindUp : strike.WindUp / quick, Recover = strike.Timed ? strike.Recover : strike.Recover / quick,
            Damage = strike.Damage * (1f + Gained(Gain.Damage)), Poise = strike.Poise * force, Knockback = strike.Knockback * force,
        };
    }

    // A shot or a blast, likewise
    internal HitInfo Better(HitInfo hit)
    {
        if (Gains == null || Using == null) return hit;
        float force = 1f + Gained(Gain.Force);
        return hit with { Damage = hit.Damage * (1f + Gained(Gain.Damage)), Poise = hit.Poise * force, Knockback = hit.Knockback * force };
    }
}

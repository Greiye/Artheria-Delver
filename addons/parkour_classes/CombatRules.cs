using Godot;

namespace ParkourClasses;

public enum HitResult { None, Evaded, Blocked, Hit }

public sealed record HitInfo
{
    public Combatant Source { get; init; }          // null for a knife or bullet with no known owner
    public Vector3 Direction { get; init; }         // horizontal, attacker to target
    public float Damage { get; init; }
    public float Knockback { get; init; } = 1.5f;   // m/s, fading
    public float Stun { get; init; }
    public float BackstabMult { get; init; } = 1f;
    public bool Unblockable { get; init; }
    public bool Riposte { get; init; }              // begun right after a parry: a guard only held in its way doesn't stop it, a parry does

    public float Poise { get; init; }               // how much balance it knocks out of them. Out of balance, they stagger
    public bool Ranged { get; init; }               // an arrow or a bolt: parrying it does nothing to whoever sent it
    public bool Returns { get; init; }              // flies home by itself, so it can't be sent back
    public bool NeverKills { get; init; }           // leaves at least 1 health
    public float Recover { get; init; }             // seconds the attacker needs afterward, longer when parried
    public bool Swept { get; init; }                // a steered sword's: it has already got past any blade in its way
    public bool Touched { get; init; }              // a steered fist or foot really met that part, wherever a slip had moved it to
    public bool OnBlade { get; init; }              // and this one didn't: a steered blade stopped it

    public StrikeHeight? Height { get; init; }      // where it comes in, for whoever ducks. Null is nothing to be ducked, such as a blast
    public bool Round { get; init; }                // from the side
    public bool Kick { get; init; }                 // with a foot, which some guards don't stand up to

    public float Drain { get; init; }               // breath knocked out of them, half as much through a guard. Goes under one that a feint drew

    // Where on the body. A point that was touched counts for more or less by the part it is on; parts named by the move share its
    // damage as written. With neither it is the torso.
    public Vector3? At { get; init; }
    public BodyZone[] On { get; init; }
    public bool Cuts { get; init; }                 // can leave them bleeding
    public bool Boxing { get; init; }               // a boxer's punch: four zones only, guard arms take no wound
    public bool BodyShot { get; init; }             // boxing height: lower torso rather than head
    public bool LeftHand { get; init; }             // which hand threw it, for the anatomical side
    public Vector3? Along { get; init; }            // the way the edge went through them, for the mark it leaves. None: a point

    // What it may reach under the skin: the way it really went, up or down too, and how many metres into them it goes. 0 is a blunt blow
    public Vector3? Path { get; init; }
    public float Depth { get; init; }
    public float Crush { get; init; }               // a blunt blow: how hard for its damage. 0 is none, or nothing that bruises
    public AimSpot? Spot { get; init; }             // the smaller mark it was meant for, Middle for none of them. Null leaves it to where it went

    // Seconds of each, when it isn't blocked
    public float Slow { get; init; }
    public float Root { get; init; }
    public float Burn { get; init; }
    public float Shock { get; init; }               // muscles locked. Goes on to everyone wet close by

    // Shares, 0 to 1
    public float Wet { get; init; }
    public float Chill { get; init; }               // at 1 in all they freeze
    public float Wind { get; init; }                // cold air: chills the wet, and does nothing to the dry
    public float Fright { get; init; }

    public float Floor { get; init; }               // knocked onto the back
}

// How deep each sort of weapon goes, metres
public static class Depths
{
    public const float Card = 0.03f, Slash = 0.04f, Stab = 0.15f, ThrownKnife = 0.12f, Thrust = 0.3f, Arrow = 0.3f, Bullet = 1f;
}

// The arithmetic of a hit, with no nodes involved.
public static class CombatRules
{
    // Water stops a swing. Only a point goes through it at full strength; harm that is nobody's blow doesn't mind
    public const float WetSwing = 0.5f;
    public static float UnderWater(HitInfo hit) => hit.Source == null || (hit.Cuts && hit.Along == null && !hit.Kick) ? 1f : WetSwing;

    public const float Flinch = 0.2f, ShrugOff = 0.3f;     // seconds
    public const float SlippedRecover = 1.5f;               // times as long to get a slipped fist back, and it blocks nothing on the way
    public const float KnockdownCarry = 4.5f;               // m/s at least when a punch floors someone, which slides them about 0.55 m
    public const float PoisePool = 100f, PoiseRegrowth = 5f, StaggerTime = 1.4f, EnemyStaggerTime = 2.5f, ParryPoise = 40f, ParryStun = 0.35f;
    public const float BlockedPoise = 0.6f, RestAfter = 2f, RestedRegrowth = 12f;      // of a blocked blow's; seconds unhurt, and a second after that
    public const float PushPasses = 2.5f, PushFells = 5f, PushPoise = 35f, PushStun = 0.6f;    // m/s, m/s: one person knocked into another
    public const float FeintCost = 8f;      // all that takes back a blow already begun
    public const float SlowPace = 0.5f, HastePace = 1.25f, HasteBlows = 1.15f, PerLevel = 0.05f, Rally = 1.5f, RallyPerLevel = 0.17f, BurnDamage = 2f, BurnEvery = 0.5f;     // PerLevel: more of each for every level of a song past the first

    // The light flinch at any hit that hurts. The heavy are stunned for less, and not at all by a small stun.
    public static float StunOn(float weight, float stun, float damage)
    {
        stun /= weight;
        if (weight < 1f && damage > 0f) return Mathf.Max(stun, Flinch);
        return weight > 1f && stun < ShrugOff ? 0f : stun;
    }

    public const float BlockedDamage = 0.2f, BlockStamina = 0.9f, MarkedMult = 1.15f, BuffedMult = 1.25f, ExposedMult = 1.5f;

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    private static float Side(Vector3 attacker, Vector3 target, Vector3 targetFacing)
        => Flat(attacker - target).Normalized().Dot(Flat(targetFacing).Normalized());

    public static bool IsBehind(Vector3 attacker, Vector3 target, Vector3 targetFacing) => Side(attacker, target, targetFacing) < -0.35f;

    public static bool GuardCovers(Vector3 attacker, Vector3 target, Vector3 targetFacing) => Side(attacker, target, targetFacing) > 0.1f;

    // Range is measured to the target's edge, and the arc (full width, radians) is widened by its size.
    public static bool InReach(Vector3 from, Vector3 facing, float range, float arc, Vector3 target, float targetRadius)
    {
        Vector3 to = Flat(target - from);
        float distance = to.Length();
        if (distance > range + targetRadius) return false;
        if (arc >= 6.2f || distance < 0.01f) return true;
        return Flat(facing).AngleTo(to) <= arc * 0.5f + Mathf.Atan2(targetRadius, distance);
    }

    public static float Damage(HitInfo hit, bool behind, bool blocked, bool sourceBuffed, bool targetMarked, float leak = BlockedDamage)
        => Mathf.Round(hit.Damage * (behind ? hit.BackstabMult : 1f) * (targetMarked ? MarkedMult : 1f) * (sourceBuffed ? BuffedMult : 1f) * (blocked ? leak : 1f));
}

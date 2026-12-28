using System;
using Godot;

namespace ParkourClasses;

// Boxing Full Spectrum layers (Michael build, 2026-12-26), after Fight
// Night Champion's Full Spectrum Punch Control + Round 3 lean/parry:
// right stick is a clock, angle picks the punch, left half is the left
// hand and right half the right. Body/power modifiers, lean rig with a
// moving head, counter window, per-arm stamina, stepping punches, fakes,
// clinch/push-away, stance switch, directional guard. Pure rules + small
// state classes so tests pin the numbers. Numbers are first guesses.
public static class BoxingFullSpectrum
{
    public const float CounterWindowSeconds = 0.6f;
    public const float CounterDamageMult = 1.5f;
    public const float CounterSpeedMult = 0.75f;    // windup scale in window
    public const float PowerDamageMult = 1.8f;
    public const float PowerStaminaMult = 2.5f;
    public const float PowerMissRecoverMult = 1.8f;
    public const float BodyDamageMult = 0.65f;
    public const float BodyDrain = 16f;             // enemy stamina per body shot
    public const float MissStaminaMult = 1.6f;
    public const float LeanLoadBonus = 0.3f;        // +30% punching off a lean
    public const float LeanIntoMult = 1.4f;         // leaning into a punch hurts
    public const float WeakGuardLeak = 0.55f;       // held guard leaks this share
    public const float FakeSeconds = 0.22f;

    // Clock sectors. Stick up is 12 o'clock; angle clockwise from up.
    // |angle| <22.5 straight, 22.5-67.5 overhand, 67.5-112.5 hook,
    // 112.5-157.5 hookercut, >157.5 uppercut. Side picks the hand;
    // southpaw (stance switch) swaps which hand leads each sector.
    public static (PunchKind Kind, bool Left) ClockPunch(Vector2 stick, bool southpaw = false)
    {
        if (stick.Length() < CombatControls.FlickThreshold) return (PunchKind.None, true);
        float angle = Mathf.Abs(Mathf.RadToDeg(Mathf.Atan2(stick.X, -stick.Y)));
        bool left = stick.X < 0f ^ southpaw;
        var kind = angle switch
        {
            < 22.5f => left ? PunchKind.Jab : PunchKind.Cross,
            < 67.5f => PunchKind.Overhand,
            < 112.5f => PunchKind.Hook,
            < 157.5f => PunchKind.Hookercut,
            _ => PunchKind.Uppercut,
        };
        return (kind, left);
    }

    // Flick detection on the clock: centre-ish to rim in one sector.
    public static (PunchKind Kind, bool Left) ClockFlick(Vector2 from, Vector2 to, bool southpaw = false)
    {
        if (from.Length() > 0.45f || to.Length() < CombatControls.FlickThreshold) return (PunchKind.None, true);
        return ClockPunch(to, southpaw);
    }

    // Punch table: windup s, recover s, damage, stamina, range m, clip.
    // Overhand/hookercut reuse CMU hook/uppercut clips blended by lean
    // (host adds BodyLean turn/fore at throw time).
    public static (float WindUp, float Recover, float Damage, float Stamina, float Range, string Clip) Table(PunchKind p) => p switch
    {
        PunchKind.Jab => (0.09f, 0.17f, 6f, 4f, 1.45f, "box_jab"),
        PunchKind.Cross => (0.13f, 0.25f, 12f, 7f, 1.45f, "box_cross"),
        PunchKind.Overhand => (0.20f, 0.34f, 17f, 11f, 1.35f, "box_hook"),
        PunchKind.Hook => (0.16f, 0.28f, 14f, 9f, 1.25f, "box_hook"),
        PunchKind.Hookercut => (0.17f, 0.30f, 15f, 10f, 1.20f, "box_uppercut"),
        PunchKind.Uppercut => (0.18f, 0.32f, 16f, 10f, 1.15f, "box_uppercut"),
        PunchKind.Haymaker => (0.38f, 0.45f, 24f, 16f, 1.30f, "box_hook"),
        _ => (0f, 0f, 0f, 0f, 0f, null),
    };

    public readonly record struct Mods(bool Body, bool Power, bool Counter, float LeanLoad, bool Stepping);

    public static float StaminaCost(PunchKind p, Mods m, bool missed = false)
        => Table(p).Stamina * (m.Power ? PowerStaminaMult : 1f) * (missed ? MissStaminaMult : 1f);

    // Build the strike: modifiers change target/cost/recovery, counter and
    // lean-load change damage/speed, stepping extends range into a step-in.
    public static Strike StrikeFor(PunchKind p, bool left, Mods m)
    {
        var (wind, rec, dmg, _, range, clip) = Table(p);
        float damage = dmg * (m.Body ? BodyDamageMult : 1f) * (m.Power ? PowerDamageMult : 1f)
            * (m.Counter ? CounterDamageMult : 1f) * (1f + LeanLoadBonus * Mathf.Clamp(m.LeanLoad, 0f, 1f));
        return new Strike(range + (m.Stepping ? 0.55f : 0f), p is PunchKind.Hook or PunchKind.Overhand ? 2f : 1.3f,
            damage, wind * (m.Counter ? CounterSpeedMult : 1f) * (m.Power ? 1.25f : 1f),
            rec * (m.Power ? PowerMissRecoverMult : 1f))
        {
            Left = left,
            Across = p is PunchKind.Hook or PunchKind.Overhand or PunchKind.Hookercut,
            Knockback = m.Power ? 4.5f : 2f,
            Poise = damage,
            Drain = m.Body ? BodyDrain * (m.Power ? 1.5f : 1f) : 0f,
            On = m.Body ? [BodyZone.Torso] : [BodyZone.Head], Boxing = true, BodyShot = m.Body,
            Clip = clip, Lands = 1f / 3f, Aimed = true, Weapon = "Fists",
            Floor = p == PunchKind.Uppercut && m.Power ? 0.9f : 0f,
        };
    }

    // Stepping punch: moving toward foe + punch while just out of range.
    public static bool IsStepping(float distance, float range, float towardSpeed)
        => towardSpeed > 0.5f && distance > range && distance <= range + 0.7f;

    // ---- Lean rig -------------------------------------------------------
    // Hold lean + left stick: upper body only, feet planted. Stick x slips
    // sideways, stick up (forward, y<0) leans in (body shots), stick down
    // ducks/pulls back. Returns spine lean; Head() gives head offset so
    // the head hitbox genuinely moves off line.
    public static BodyLean LeanFromStick(Vector2 stick)
    {
        Vector2 s = stick.LimitLength(1f);
        float side = s.X, fore = -s.Y;              // fore >0 leaning in
        return new BodyLean(0.62f * side, fore > 0f ? 0.45f * fore : 0.55f * fore,
            0.55f * side, 0.16f * Mathf.Abs(side) + (fore < 0f ? 0.10f * -fore : 0f));
    }

    // Lean loads the opposite hand: lean right, left hook springs harder.
    public static float LeanLoad(Vector2 leanStick, bool leftHand)
    {
        float side = leanStick.LimitLength(1f).X;
        return Mathf.Clamp(leftHand ? side : -side, 0f, 1f);
    }

    // A straight punch misses a slipped head; a hook still finds it unless
    // ducked. Round punches need the duck (stick down) to slip.
    public static bool LeanSlips(Vector2 leanStick, bool round)
    {
        Vector2 s = leanStick.LimitLength(1f);
        return round ? s.Y > 0.55f : Mathf.Abs(s.X) > 0.45f || s.Y > 0.45f;
    }

    // Leaning toward the incoming side = leaning into it.
    public static float LeanDamageMult(Vector2 leanStick, bool incomingFromLeft)
    {
        float side = leanStick.LimitLength(1f).X;
        bool into = incomingFromLeft ? side < -0.45f : side > 0.45f;
        return into ? LeanIntoMult : 1f;
    }

    // ---- Guard ----------------------------------------------------------
    public enum GuardKind { None, Parry, Weak, Directional }

    // Tap block as punch lands = parry; hold = weak guard; stick while
    // blocking picks the guarded side/height (directional guard).
    public static GuardKind Guard(float sinceBlockPress, bool held, Vector2 stick)
    {
        if (CombatControls.InParryWindow(sinceBlockPress)) return GuardKind.Parry;
        if (!held) return GuardKind.None;
        return stick.Length() > 0.45f ? GuardKind.Directional : GuardKind.Weak;
    }

    // Directional guard covers its side and height; weak guard covers all
    // but leaks. Parry covers everything from the front.
    public static bool GuardCovers(GuardKind g, Vector2 stick, bool punchLeft, bool punchBody)
    {
        return g switch
        {
            GuardKind.Parry => true,
            GuardKind.Weak => true,
            GuardKind.Directional => (stick.X < 0f) == punchLeft && (stick.Y > 0.3f) == punchBody,
            _ => false,
        };
    }

    public static float GuardLeak(GuardKind g) => g switch
    {
        GuardKind.Parry => 0f,
        GuardKind.Directional => 0.15f,
        GuardKind.Weak => WeakGuardLeak,
        _ => 1f,
    };

    // ---- Clinch / push-away / stance ------------------------------------
    public static bool CanClinch(float distance) => distance <= 1.1f;
    public static (float StaminaBack, float PushSpeed) ClinchBreak(bool pushAway)
        => pushAway ? (4f, 3.2f) : (10f, 1.2f);   // clinch rests, push makes space
}

// Counter window: opened by a lean-miss or parry, 0.6 s of bonus.
public sealed class CounterWindow
{
    public float Left { get; private set; }
    public bool Open => Left > 0f;
    public void OpenNow() => Left = BoxingFullSpectrum.CounterWindowSeconds;
    public void Tick(float dt) => Left = Mathf.Max(0f, Left - dt);
    public bool Consume() { bool was = Open; Left = 0f; return was; }
}

// Per-arm stamina: current pool per hand + shared max that drains slowly
// (body shots / overuse) and only recovers out of combat. Tired arm is
// slower; a miss costs extra.
public sealed class ArmStamina
{
    public float Left { get; private set; } = 100f;
    public float Right { get; private set; } = 100f;
    public float Max { get; private set; } = 100f;
    public float Pool(bool left) => left ? Left : Right;
    public bool Tired(bool left) => Pool(left) < 25f;
    public float SpeedMult(bool left) => Tired(left) ? 1.45f : 1f;   // windup scale

    public bool Spend(bool left, float cost, bool missed = false)
    {
        float total = cost * (missed ? BoxingFullSpectrum.MissStaminaMult : 1f);
        if (Pool(left) < total * 0.5f) return false;
        if (left) Left = Mathf.Max(0f, Left - total); else Right = Mathf.Max(0f, Right - total);
        Max = Mathf.Max(40f, Max - total * 0.04f);
        return true;
    }

    public void BodyHit(float drain) => Max = Mathf.Max(40f, Max - drain * 0.25f);

    public void Tick(float dt, bool inCombat)
    {
        float regen = 22f * dt;
        Left = Mathf.Min(Max, Left + regen);
        Right = Mathf.Min(Max, Right + regen);
        if (!inCombat) Max = Mathf.Min(100f, Max + 3f * dt);
    }
}

// Fake: start a punch, cancel inside the window; foes who bite guard up.
public sealed class FakePunch
{
    public float Left { get; private set; }
    public PunchKind Kind { get; private set; }
    public bool Active => Left > 0f;
    public void Start(PunchKind kind) { Kind = kind; Left = BoxingFullSpectrum.FakeSeconds; }
    public bool Cancel() { bool was = Active; Left = 0f; return was; }
    public void Tick(float dt) => Left = Mathf.Max(0f, Left - dt);
}

// Enemy boxing brain (pure decision): throws leanable/parryable punches
// (telegraphed windups), guards the sector the player favours, reacts to
// body shots by dropping guard / clinching when winded.
public static class EnemyBoxing
{
    public enum Move { Jab, Cross, Hook, BodyShot, GuardHigh, GuardBody, LeanSlip, Clinch, Retreat, Counter, BreakClinch }

    public static Move Decide(float distance, float ownStamina, float healthShare,
        int playerHeadPunches, int playerBodyPunches, float roll)
    {
        if (ownStamina < 18f && distance <= 1.2f) return Move.Clinch;
        if (healthShare < 0.25f && roll < 0.4f) return Move.Retreat;
        if (distance > 1.7f) return roll < 0.7f ? Move.Jab : Move.Cross;   // stepping in
        // Guard the level the player keeps attacking.
        if (playerBodyPunches > playerHeadPunches + 2 && roll < 0.45f) return Move.GuardBody;
        if (playerHeadPunches > playerBodyPunches + 2 && roll < 0.45f) return Move.GuardHigh;
        return roll switch
        {
            < 0.30f => Move.Jab,
            < 0.55f => Move.Cross,
            < 0.75f => Move.Hook,
            < 0.88f => Move.BodyShot,
            _ => Move.LeanSlip,
        };
    }

    // Full decision with the fight state the brain tracks: a clinch held
    // too long breaks, a guard/parry that just worked counters, a
    // crippled head gets covered and gives ground.
    public static Move Decide2(float distance, float ownStamina, float healthShare,
        int playerHeadPunches, int playerBodyPunches, float roll,
        float clinchSeconds = 0f, bool counterOpen = false, bool headCrippled = false)
    {
        if (ClinchRules.ShouldBreak(clinchSeconds, distance)) return Move.BreakClinch;
        if (counterOpen && distance <= 1.6f) return Move.Counter;
        if (headCrippled && roll < 0.6f) return distance <= 1.3f ? Move.GuardHigh : Move.Retreat;
        return Decide(distance, ownStamina, healthShare, playerHeadPunches, playerBodyPunches, roll);
    }

    // The pad line that plays a move on the legacy kit buttons. BodyShot
    // also needs the stick held back; BreakClinch/Retreat are movement.
    public static string ButtonsFor(Move m) => m switch
    {
        Move.Jab or Move.Counter => "X",
        Move.Cross => "Y",
        Move.Hook => "B",
        Move.BodyShot => "X",
        Move.GuardHigh or Move.GuardBody => "LT*0.5",
        Move.LeanSlip => "RB",
        Move.Clinch => "LB*0.6",
        _ => "",
    };

    // Enemy punches are readable: slower windup than the player's same punch.
    public static float TelegraphWindUp(PunchKind p) => BoxingFullSpectrum.Table(p).WindUp * 1.6f + 0.08f;
}

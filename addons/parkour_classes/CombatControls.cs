using System.Collections.Generic;
using System;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Combat controls batch (Michael defaults, 2026-12-26): pure rules, no
// scene state, so tests pin the numbers. Numbers are first guesses for
// his run: jab fast/low stamina, hook slow/high, haymaker slowest.
public enum SwingDir { Overhead, Right, Left, Rising, Thrust, RightLow, LeftLow, Low }
public enum PunchKind { None, Jab, Cross, Hook, Uppercut, Haymaker, Overhand, Hookercut }

public static class CombatControls
{
    public const float RadialHold = 0.25f;      // hold this long: wheel; tap: last mode
    public const float StepIn = 0.4f;           // metres of step-in while attacking
    public const float RootScale = 0.08f;       // move scale while a blow is coming
    public const float RecoverScale = 0.15f;    // move scale in recovery (dodge cancels)
    public const float SoftLockCone = 70f;      // degrees either side of facing
    public const float SoftLockRange = 6f;
    public const float ParryWindow = 0.18f;     // seconds
    public const float CounterMult = 1.5f;
    public const float StringWindow = 0.9f;     // seconds to keep a 1-2-3 string alive
    public const float FlickThreshold = 0.65f;  // stick travel that counts as a flick

    // Tap = last mode, hold = wheel, release selects. Returns wheel open?
    public static bool RadialTick(ref float held, bool pressed, float dt, out bool tapped)
    {
        tapped = false;
        if (pressed)
        {
            if (held < 0f) held = 0f;
            held += dt;
            return held >= RadialHold;
        }
        if (held >= 0f && held < RadialHold) tapped = true;
        held = -1f;
        return false;
    }

    public static int RadialIndex(Vector2 stick, int count, int fallback)
    {
        if (count <= 0 || stick.Length() < 0.5f) return fallback;
        return Mathf.PosMod(Mathf.RoundToInt(Mathf.Atan2(stick.X, -stick.Y) / Mathf.Tau * count), count);
    }

    // Root motion: feet plant while attacking, small step-in only.
    public static float RootMoveScale(bool busy, bool landed, bool recovering)
        => busy && !landed ? RootScale : busy || recovering ? RecoverScale : 1f;

    // Displacement cap over an attack: step-in plus planted drift.
    public static float AttackDisplacement(float seconds, float speed, bool busy, bool landed)
        => StepIn + seconds * speed * RootMoveScale(busy, landed, false);

    // R2 + right stick direction = swing direction, every weapon.
    // Stick up = overhead, down = rising, centre = thrust, sides = cuts.
    public static SwingDir Directional(Vector2 stick)
    {
        if (stick.Length() < 0.35f) return SwingDir.Thrust;
        float a = Mathf.Atan2(stick.X, -stick.Y); // 0 up, clockwise
        int oct = Mathf.PosMod(Mathf.RoundToInt(a / (Mathf.Tau / 8f)), 8);
        return oct switch
        {
            0 => SwingDir.Overhead, 1 => SwingDir.Right, 2 => SwingDir.Right,
            3 => SwingDir.RightLow, 4 => SwingDir.Rising, 5 => SwingDir.LeftLow,
            6 => SwingDir.Left, _ => SwingDir.Left,
        };
    }

    // Weapon stats differ, controls don't: reach m, windup s, recover s, damage.
    public static (float Reach, float WindUp, float Recover, float Damage) WeaponStats(Weapon w) => w switch
    {
        Weapon.Knife => (1.25f, 0.10f, 0.20f, 14f),
        Weapon.Hammer => (1.55f, 0.26f, 0.42f, 26f),
        Weapon.Sword => (1.65f, 0.14f, 0.24f, 18f),
        Weapon.Pistol => (1.15f, 0.12f, 0.22f, 10f), // pistol-whip
        _ => (1.30f, 0.11f, 0.20f, 9f),              // fists
    };

    public static Strike DirectionalStrike(Weapon w, SwingDir dir)
    {
        var (reach, wind, rec, dmg) = WeaponStats(w);
        float mult = dir switch { SwingDir.Overhead => 1.25f, SwingDir.Rising => 1.15f, SwingDir.Thrust => 0.9f, _ => 1f };
        float pace = dir switch { SwingDir.Overhead => 1.2f, SwingDir.Thrust => 0.8f, _ => 1f };
        return new Strike(reach, dir == SwingDir.Thrust ? 0.7f : 2.0f, dmg * mult, wind * pace, rec)
        {
            Left = dir is SwingDir.Left or SwingDir.LeftLow,
            Across = dir is SwingDir.Right or SwingDir.Left or SwingDir.RightLow or SwingDir.LeftLow,
            Blade = w is Weapon.Knife or Weapon.Sword,
            Knockback = w == Weapon.Hammer ? 4f : 2f,
            Weapon = w.ToString(),
        };
    }

    // Fight Night total punch control: flick direction picks the punch.
    // Flick up-left jab, up-right cross, side hook, down-then-up uppercut
    // (down flick), hold back then flick = haymaker (caller passes held).
    public static PunchKind Flick(Vector2 from, Vector2 to, bool haymakerHeld = false)
    {
        Vector2 d = to - from;
        if (d.Length() < FlickThreshold * 0.5f || to.Length() < FlickThreshold) return PunchKind.None;
        if (haymakerHeld) return PunchKind.Haymaker;
        if (d.Y > 0.35f) return PunchKind.Uppercut;            // flick down: dip then rise
        if (Mathf.Abs(d.X) > 0.45f && Mathf.Abs(d.Y) < 0.3f) return PunchKind.Hook;
        return d.X < 0f ? PunchKind.Jab : PunchKind.Cross;     // flick up-left / up-right
    }

    // Frame timing + stamina per punch. Jab fast, hook slow, haymaker slowest.
    public static (float WindUp, float Recover, float Damage, float Stamina, string Clip) PunchStats(PunchKind p) => p switch
    {
        PunchKind.Jab => (0.09f, 0.17f, 6f, 4f, "box_jab"),
        PunchKind.Cross => (0.13f, 0.25f, 12f, 7f, "box_cross"),
        PunchKind.Hook => (0.16f, 0.28f, 14f, 9f, "box_hook"),
        PunchKind.Uppercut => (0.18f, 0.32f, 15f, 10f, "box_uppercut"),
        PunchKind.Haymaker => (0.38f, 0.45f, 24f, 16f, "box_hook"),
        _ => (0f, 0f, 0f, 0f, null),
    };

    public static Strike PunchStrike(PunchKind p)
    {
        var (wind, rec, dmg, _, clip) = PunchStats(p);
        return new Strike(1.4f, p == PunchKind.Hook ? 2f : 1.3f, dmg, wind, rec)
        {
            Left = p is PunchKind.Jab or PunchKind.Hook,
            Knockback = p == PunchKind.Haymaker ? 5f : 2f,
            Poise = dmg,
            Clip = clip, Lands = 1f / 3f, Aimed = true, Weapon = "Fists",
        };
    }

    // RB + left stick lean: head dodge vector, clamped to a lean not a step.
    public static Vector2 Lean(Vector2 stick) => stick.LimitLength(1f) * 0.45f;

    public static bool InParryWindow(float sinceParryPress) => sinceParryPress >= 0f && sinceParryPress <= ParryWindow;

    // Counter-hit: struck while their own blow is still coming.
    public static float CounterDamage(float damage, bool targetAttacking) => targetAttacking ? damage * CounterMult : damage;

    // Launcher: uppercut/haymaker pop a foe up for a juggle.
    public static bool Launches(PunchKind p) => p is PunchKind.Uppercut or PunchKind.Haymaker;
    public static float JuggleKeepUp(float vy) => Mathf.Max(vy, 2.2f);
}

// Tekken string: 1-2-3 within the window, third hit earns the bonus.
public sealed class PunchString
{
    public int Count { get; private set; }
    private float _left;
    public int Hit(float dtSinceLast)
    {
        _left -= dtSinceLast;
        Count = _left > 0f ? Math.Min(Count + 1, 3) : 1;
        _left = CombatControls.StringWindow;
        return Count;
    }
    public float DamageMult => Count >= 3 ? 1.3f : Count == 2 ? 1.1f : 1f;
    public void Reset() { Count = 0; _left = 0f; }
}

// Soft lock-on: nearest foe in the front cone, no hard camera lock.
public static class SoftLock
{
    public static Combatant Pick(Combatant self)
    {
        Combatant best = null;
        float bestScore = float.MaxValue;
        foreach (var foe in Combatant.All)
        {
            if (foe == self || foe.Team == self.Team || !foe.IsAlive) continue;
            Vector3 to = (foe.Body.GlobalPosition - self.Body.GlobalPosition) with { Y = 0f };
            float dist = to.Length();
            if (dist > CombatControls.SoftLockRange || dist < 0.01f) continue;
            float angle = Mathf.RadToDeg(self.Facing.AngleTo(to / dist));
            if (angle > CombatControls.SoftLockCone) continue;
            float score = dist + angle * 0.03f;
            if (score < bestScore) (best, bestScore) = (foe, score);
        }
        return best;
    }
}

// Full-spectrum gesture grammar (docs/full-spectrum-control.md is the spec).
public enum GestureKind { None, FlickUp, FlickDown, SweepLeft, SweepRight, ArcLeft, ArcRight, Circle, HoldRelease }
public enum KickKind { None, Front, Roundhouse, Crescent, Axe, Back, Hook }

public static class Gesture
{
    public const float Deadzone = 0.25f;
    public const float FlickTravel = 0.65f;
    public const float MaxGestureTime = 0.45f;

    // Classify a sampled stick path (oldest first, -1..1, up = -Y).
    // Angle = direction, curvature = arc vs sweep, speed = power.
    public static (GestureKind Kind, float Power, float Height) Classify(IReadOnlyList<Vector2> path, float seconds)
    {
        if (path == null || path.Count < 2 || seconds <= 0f) return (GestureKind.None, 0f, 0.5f);
        Vector2 start = path[0], end = path[^1];
        Vector2 d = end - start;
        float travel = 0f, turn = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            travel += path[i].DistanceTo(path[i - 1]);
            if (i > 1)
            {
                Vector2 a = path[i - 1] - path[i - 2], b = path[i] - path[i - 1];
                if (a.Length() > 0.05f && b.Length() > 0.05f) turn += a.AngleTo(b);
            }
        }
        float power = Mathf.Clamp(travel / Mathf.Max(seconds, 0.05f) / 6f, 0.3f, 1.6f);
        float height = Mathf.Clamp(0.5f - end.Y * 0.5f, 0f, 1f); // stick high = strike high
        if (Mathf.Abs(turn) > 4.2f) return (GestureKind.Circle, power, height);
        if (d.Length() < FlickTravel * 0.6f && travel < FlickTravel) return (GestureKind.None, power, height);
        bool arc = Mathf.Abs(turn) > 1.1f;
        if (Mathf.Abs(d.Y) >= Mathf.Abs(d.X))
            return (d.Y < 0f ? GestureKind.FlickUp : GestureKind.FlickDown, power, height);
        if (arc) return (d.X > 0f ? GestureKind.ArcRight : GestureKind.ArcLeft, power, height);
        return (d.X > 0f ? GestureKind.SweepRight : GestureKind.SweepLeft, power, height);
    }

    public static KickKind KickFor(GestureKind g) => g switch
    {
        GestureKind.FlickUp => KickKind.Front,
        GestureKind.SweepLeft or GestureKind.SweepRight => KickKind.Roundhouse,
        GestureKind.ArcLeft or GestureKind.ArcRight => KickKind.Crescent,
        GestureKind.FlickDown => KickKind.Axe,
        GestureKind.Circle => KickKind.Hook,
        GestureKind.HoldRelease => KickKind.Back,
        _ => KickKind.None,
    };

    public static Strike KickStrike(KickKind k, float power, float height)
    {
        var (reach, wind, rec, dmg, clip) = k switch
        {
            KickKind.Front => (1.9f, 0.10f, 0.18f, 8f, "front_kick"),
            KickKind.Roundhouse => (2.1f, 0.18f, 0.28f, 13f, "round_kick"),
            KickKind.Crescent => (2.0f, 0.20f, 0.30f, 12f, "round_kick"),
            KickKind.Axe => (1.9f, 0.24f, 0.34f, 16f, "front_kick"),
            KickKind.Back => (2.3f, 0.32f, 0.38f, 20f, "spin_back_kick"),
            KickKind.Hook => (2.1f, 0.36f, 0.44f, 20f, "spin_hook_kick"),
            _ => (1.5f, 0.15f, 0.25f, 6f, "front_kick"),
        };
        return new Strike(reach, 1.9f, dmg * power, wind / Mathf.Max(power, 0.6f), rec)
        {
            Knockback = 3f * power, Poise = dmg, Clip = clip, Weapon = "Fists",
            Low = height < 0.33f ? 0f : height > 0.66f ? 1.3f : 0.7f,
            On = height > 0.66f ? [BodyZone.Head] : null,
        };
    }

    // Generalized: same gesture, any weapon/style. Power scales damage,
    // height picks zone, gesture picks swing family.
    public static Strike FullSpectrum(Weapon w, GestureKind g, float power, float height)
    {
        var dir = g switch
        {
            GestureKind.FlickUp => SwingDir.Overhead,
            GestureKind.FlickDown => SwingDir.Rising,
            GestureKind.SweepRight or GestureKind.ArcRight => SwingDir.Right,
            GestureKind.SweepLeft or GestureKind.ArcLeft => SwingDir.Left,
            GestureKind.Circle => SwingDir.RightLow,
            _ => SwingDir.Thrust,
        };
        var s = CombatControls.DirectionalStrike(w, dir);
        return s with
        {
            Damage = s.Damage * power,
            WindUp = s.WindUp / Mathf.Max(power, 0.6f),
            On = height > 0.66f ? [BodyZone.Head] : height < 0.33f ? [BodyZone.LeftLeg] : null,
        };
    }
}

// Slide QTE: window during slide, A = roll, B = run, miss = slow end.
public enum SlideQte { None, Roll, Run, Miss }
public static class SlideQteRules
{
    public const float WindowStart = 0.30f, WindowEnd = 0.75f;
    public static bool InWindow(float slideTime) => slideTime >= WindowStart && slideTime <= WindowEnd;
    public static SlideQte Judge(float slideTime, bool inputA, bool inputB)
        => !InWindow(slideTime) ? SlideQte.None : inputA ? SlideQte.Roll : inputB ? SlideQte.Run : SlideQte.None;
    public static float MomentumKeep(SlideQte q) => q switch
    {
        SlideQte.Roll => 0.9f, SlideQte.Run => 1.0f, SlideQte.Miss => 0.45f, _ => 1f,
    };
}

// QTE parkour set: one timing grammar. Window [Start,End] s from trigger,
// Perfect = middle 40%. Success/miss effects per kind in spec doc.
public enum QteKind { Slide, WallRunBoost, LedgeMantle, LedgeDrop, FallRoll, VaultThrow, GrappleRelease, SlideRiseStrike, GolemCoreRip, Catch }
public enum QteResult { None, Early, Perfect, Good, Miss }
public static class QteRules
{
    public static (float Start, float End) Window(QteKind k) => k switch
    {
        QteKind.Slide => (0.30f, 0.75f),
        QteKind.WallRunBoost => (0.55f, 0.95f),
        QteKind.LedgeMantle or QteKind.LedgeDrop => (0.10f, 0.55f),
        QteKind.FallRoll => (0.05f, 0.45f),          // before touchdown
        QteKind.VaultThrow => (0.15f, 0.60f),
        QteKind.GrappleRelease => (0.40f, 0.85f),
        QteKind.SlideRiseStrike => (0.30f, 0.75f),
        QteKind.GolemCoreRip => (0.20f, 0.70f),
        QteKind.Catch => (0.10f, 0.50f),
        _ => (0.2f, 0.6f),
    };
    public static QteResult Judge(QteKind k, float t, bool pressed)
    {
        var (a, b) = Window(k);
        if (!pressed) return t > b ? QteResult.Miss : QteResult.None;
        if (t < a) return QteResult.Early;
        if (t > b) return QteResult.Miss;
        float mid = (a + b) / 2f, half = (b - a) * 0.2f;
        return Mathf.Abs(t - mid) <= half ? QteResult.Perfect : QteResult.Good;
    }
    // Momentum multiplier by result, shared by boost/roll/release QTEs.
    public static float Momentum(QteResult r) => r switch
    {
        QteResult.Perfect => 1.25f, QteResult.Good => 1.05f,
        QteResult.Miss => 0.6f, _ => 1f,
    };
    public static string Prompt(QteKind k) => k switch
    {
        QteKind.Slide => "[Jump] Roll    [Dash] Run",
        QteKind.WallRunBoost => "[Jump] Boost off wall",
        QteKind.LedgeMantle => "[Jump] Mantle fast",
        QteKind.LedgeDrop => "[Slide] Drop catch",
        QteKind.FallRoll => "[Slide] Roll the fall",
        QteKind.VaultThrow => "[Grapple] Throw / disarm",
        QteKind.GrappleRelease => "[Jump] Release boost",
        QteKind.SlideRiseStrike => "[Attack] Rise strike",
        QteKind.GolemCoreRip => "[E] Rip the core",
        QteKind.Catch => "[Attack] Catch",
        _ => "",
    };
}

// Per-style gesture mapping (Full-Spectrum Control). Style name -> move.
public static class StyleGestures
{
    public static string MoveFor(string style, GestureKind g) => (style, g) switch
    {
        ("Luchador", GestureKind.Circle) => "Spin throw",
        ("Luchador", GestureKind.FlickDown) => "Slam",
        ("Luchador", GestureKind.FlickUp) => "Suplex lift",
        ("Luchador", GestureKind.SweepLeft or GestureKind.SweepRight) => "Arm drag",
        ("Staff", GestureKind.FlickUp) => "Thrust",
        ("Staff", GestureKind.Circle) => "Spin guard",
        ("Staff", GestureKind.SweepLeft or GestureKind.SweepRight) => "Sweep",
        ("Staff", GestureKind.FlickDown) => "Ground slam",
        ("Ranger", GestureKind.HoldRelease) => "Full draw release",
        ("Ranger", GestureKind.FlickUp) => "Quick shot",
        ("Sorcerer" or "Wizard", GestureKind.Circle) => "Rune: ring",
        ("Sorcerer" or "Wizard", GestureKind.ArcLeft or GestureKind.ArcRight) => "Rune: arc",
        ("Sorcerer" or "Wizard", GestureKind.FlickUp) => "Rune: bolt",
        ("Taekwondo", _) => Gesture.KickFor(g) + " kick",
        ("Boxer", GestureKind.FlickUp) => "Jab/Cross",
        ("Boxer", GestureKind.SweepLeft or GestureKind.SweepRight) => "Hook",
        ("Boxer", GestureKind.FlickDown) => "Uppercut",
        (_, GestureKind.FlickUp) => "Overhead",
        (_, GestureKind.FlickDown) => "Rising",
        (_, GestureKind.SweepLeft or GestureKind.ArcLeft) => "Left cut",
        (_, GestureKind.SweepRight or GestureKind.ArcRight) => "Right cut",
        (_, GestureKind.Circle) => "Spin cut",
        _ => "Thrust",
    };
    // Magic rune draw: spec + stub (no rune system yet).
    public static bool RuneStub(string style) => style is "Sorcerer" or "Wizard";
}

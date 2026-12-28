using System;

namespace ParkourClasses;

// Literal Trickster, pure core: the butterfly kick and nothing else. Body
// goes horizontal, spins flat like a helicopter blade, legs scissor, lands
// running. Expression only — no hitbox; combat is a later decision. The WIP
// bay feeds it launch/steer/landing facts; every rule here is unit-testable.
public sealed class TricksterCore
{
    public const float AirtimeAt8 = 0.7f;    // seconds, at Agility 8
    public const float TravelAt8 = 3.0f;     // metres carried through the spin
    public const float SpinTurns = 1f;       // one full flat rotation

    public bool Spinning { get; private set; }
    public float Phase { get; private set; }        // 0..1 through the kick
    public float SpinRate { get; private set; } = 1f;   // air-steered, 0.7..1.3

    // Airtime, Agility-scaled like other maneuver durations (faster hands,
    // quicker spin) but floored so the move always reads.
    public static float Airtime(int agility)
        => Math.Max(0.45f, AirtimeAt8 * ParkourMovement.AgilityTable.Get(agility).ManeuverTime
           / ParkourMovement.AgilityTable.Get(ParkourMovement.AgilityTable.Normal).ManeuverTime);

    public static float TravelSpeed(int agility) => TravelAt8 / Airtime(agility);

    public bool Launch()
    {
        if (Spinning) return false;
        Spinning = true;
        Phase = 0f;
        SpinRate = 1f;
        return true;
    }

    // steer: left-stick x, -1..1. Pushing with the spin speeds it, against
    // slows it; releasing returns to the natural rate (spot the landing).
    // Returns true on the frame the rotation completes.
    public bool Tick(float dt, int agility, float steer)
    {
        if (!Spinning) return false;
        float goal = 1f + Math.Clamp(steer, -1f, 1f) * 0.3f;
        SpinRate += (goal - SpinRate) * Math.Min(1f, dt * 8f);
        Phase += dt * SpinRate / Airtime(agility);
        if (Phase < 1f) return false;
        Phase = 1f;
        Spinning = false;
        return true;
    }

    // How horizontal the body is at this phase: 0 upright, 1 flat. Rises fast,
    // holds through the spin, comes back for the landing.
    public float Flatness => !Spinning && Phase == 0f ? 0f
        : (float)Math.Sin(Math.Clamp(Phase, 0f, 1f) * Math.PI);

    // Rotation about the vertical axis, radians, for the procedural pose.
    public float SpinAngle => Phase * SpinTurns * MathF.Tau;

    // Landing read from how much rotation was left when the feet touched:
    // phaseError is |1 - phase| at touchdown.
    public static LandingQuality JudgeLanding(float phaseError)
        => phaseError <= 0.12f ? LandingQuality.Clean
         : phaseError <= 0.3f ? LandingQuality.Sketchy
         : LandingQuality.Bail;

    public void Reset()
    {
        Spinning = false;
        Phase = 0f;
        SpinRate = 1f;
    }
}

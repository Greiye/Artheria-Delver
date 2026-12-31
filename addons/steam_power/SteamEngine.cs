using System;

namespace SteamPower;

public sealed record EngineTuning
{
    public float Swept { get; init; } = 0.0227f;        // m³ of steam a turn at full stroke: two cylinders 170 x 250 mm, both ends of each
    public float Efficient { get; init; } = 0.85f;      // the rest is friction
    public float Chokes { get; init; } = 75f;           // rad/s of the crank at which the ports let half the pressure through
    public float Drag { get; init; } = 40f;             // Nm to turn it over with no steam on
    public float WhistleFlow { get; init; } = 0.03f;    // kg/s
    public int Beats { get; init; } = 2;                // chuffs heard a turn

    public EngineTuning Scaled(float by) => this with { Swept = Swept * by, Drag = Drag * by, WhistleFlow = WhistleFlow * MathF.Sqrt(by) };
}

// Cylinders on a crank. It pulls hardest standing still and needs no gears or clutch: the crank stays joined to the wheels.
// Two controls: Regulator lets steam in, Reverser says which way and for how much of the stroke.
public sealed class SteamEngine
{
    public const float FullGear = 0.75f, Notched = 0.15f;      // share of the stroke that takes steam

    public EngineTuning Tuning { get; }
    public Boiler Boiler { get; }
    public float Regulator { get; set; }                // 0..1
    public float Reverser { get; set; }                 // -1 full back, 0 middle, 1 full forward
    public bool Whistling { get; set; }
    public float Health { get; set; } = 1f;             // worn pistons and valves let steam past. Over 1 with better ones: more pull for less steam

    public float Turned { get; private set; }           // radians the crank stands at, for the rods and the flywheel
    public float Chest { get; private set; }            // bar in the valve chest
    public float Effort { get; private set; }           // 0..1, how loud the exhaust is
    public float Flow { get; private set; }             // kg/s of steam used
    public bool Sounding => Whistling && Boiler.HasSteam;
    public event Action<float> Chuffed;                 // the exhaust beat, with Effort

    private float _drawn, _beat;

    public SteamEngine(Boiler boiler, EngineTuning tuning = null) => (Boiler, Tuning) = (boiler, tuning ?? new());

    // Nm at the crank turning at so many rad/s. Call it as often as the drive is worked out; Settle once a physics step.
    public float Turn(float dt, float spin)
    {
        float gear = Math.Clamp(Reverser, -1f, 1f), cut = Math.Abs(gear) * FullGear, fast = Math.Abs(spin) / Tuning.Chokes;
        Chest = Boiler.HasSteam ? Boiler.Pressure * Math.Clamp(Regulator, 0f, 1f) / (1f + fast * fast) : 0f;
        float torque = 0f;
        Effort = 0f;
        if (cut > 0.02f && Chest > 0.05f)
        {
            // Mean pressure over a stroke that takes steam for `cut` of it and lets it expand for the rest
            float share = cut * (1f + MathF.Log(1f / cut));
            float mean = Math.Max(0f, (Chest + 1f) * share - 1f) * 1e5f;
            torque = mean * Tuning.Swept / MathF.Tau * Tuning.Efficient * Health * MathF.Sign(gear);
            float used = Math.Abs(spin) / MathF.Tau * Tuning.Swept * cut * Boiler.Density(Chest) * Math.Max(0.7f, 2f - Health);
            // A little gets past the pistons even when they stand
            _drawn += (used + 0.004f * Chest / Boiler.Tuning.Working * Tuning.Swept / 0.0227f) * dt;
            Effort = Math.Clamp(Chest * cut / (Boiler.Tuning.Working * FullGear), 0f, 1f);
        }
        torque -= Math.Clamp(spin * 20f, -1f, 1f) * Tuning.Drag;

        Turned = (Turned + spin * dt) % MathF.Tau;
        _beat += Math.Abs(spin) * dt * Tuning.Beats / MathF.Tau;
        if (_beat >= 1f) { _beat %= 1f; if (Effort > 0.01f) Chuffed?.Invoke(Effort); }
        return torque;
    }

    // Once a step: what was used comes out of the boiler, and the exhaust draws on the fire
    public void Settle(float dt)
    {
        if (Sounding) _drawn += Tuning.WhistleFlow * dt;
        Flow = _drawn / dt;
        Boiler.Step(dt, _drawn, Flow / (Boiler.Tuning.Heat / 2000f));
        _drawn = 0f;
    }
}

// Anything steam drives. A host shows its gauges and pulls its whistle without knowing what it is
public interface ISteamDriven
{
    SteamEngine Engine { get; }
    float RoadSpeed { get; }        // m/s, backwards below 0
}

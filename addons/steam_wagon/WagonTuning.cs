using Godot;
using SteamPower;

namespace SteamWagon;

// Numbers of a wagon. SI: kilograms, metres, newtons. Lengths are from its origin.
public sealed record WagonTuning
{
    public BoilerTuning Boiler { get; init; } = new();
    public EngineTuning Engine { get; init; } = new();

    public float AxleAt { get; init; } = 1.7f;                          // in front of the origin and behind it
    public float TrackFront { get; init; } = 0.78f;                     // a wheel's middle from the middle line
    public float TrackRear { get; init; } = 0.8f;
    public float Nose { get; init; } = 2.8f;                            // how far it reaches in front
    public float Width { get; init; } = 1.7f;

    public float Mass { get; init; } = 4200f;
    public float MassHeight { get; init; } = 0.95f;
    public float FrontWeight { get; init; } = 0.46f;                    // share on the front wheels
    public Vector3 Inertia { get; init; } = new(9500f, 10500f, 2600f);  // kg m²: pitching, turning, rolling
    public float DragArea { get; init; } = 4f;

    public float FrontSpring { get; init; } = 130000f;                  // leaf springs, a wheel
    public float RearSpring { get; init; } = 160000f;
    public float Damping { get; init; } = 13000f;
    public float AntiRoll { get; init; } = 60000f;
    public float BumpTravel { get; init; } = 0.12f;

    public float FrontRadius { get; init; } = 0.42f;
    public float RearRadius { get; init; } = 0.52f;
    public float FrontInertia { get; init; } = 11f;
    public float RearInertia { get; init; } = 42f;                      // with its half of the flywheel
    public float Grip { get; init; } = 0.72f;                           // solid tyres
    public float SlipAngle { get; init; } = 0.12f;                      // where they grip best
    public float SlipRatio { get; init; } = 0.1f;
    public float Relaxation { get; init; } = 0.25f;
    public float Rolls { get; init; } = 0.022f;                         // rolling resistance, share of the load

    public float Chain { get; init; } = 2f;                             // turns of the crank to one of the wheels
    public float FrontDrive { get; init; }                              // share of the pull on the front wheels
    public float DiffLock { get; init; } = 0.5f;
    public float BrakeTorque { get; init; } = 14000f;                   // all four, Nm
    public float FrontBrakes { get; init; } = 0.45f;
    public float SteerDegrees { get; init; } = 38f;
    public float SteerSpeed { get; init; } = 1.6f;                      // full locks a second: a worm and chains

    public float Cruise { get; init; } = 6.5f;                          // m/s the driver holds it to
    public float Top { get; init; } = 11.1f;                            // with full steam on. The governor
    public float Back { get; init; } = 3f;
}

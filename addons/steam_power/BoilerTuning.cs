namespace SteamPower;

// How big a boiler is. Nothing here knows what it drives. Kilograms, bar over the air outside, kilowatts.
public sealed record BoilerTuning
{
    public float WaterFull { get; init; } = 120f;       // in the boiler when it is full
    public float TankFull { get; init; } = 150f;        // carried to top it up with
    public float FireFull { get; init; } = 10f;         // coal burning in a good fire
    public float BunkerFull { get; init; } = 40f;       // coal carried
    public float Working { get; init; } = 12f;          // the fireman keeps it here
    public float Blows { get; init; } = 13f;            // the safety valve lifts, and shuts again half a bar lower
    public float Heat { get; init; } = 300f;            // kW into the water from a full fire with the blast on it
    public float Loses { get; init; } = 6f;             // kW through the lagging at working pressure
    public float SafetyFlow { get; init; } = 0.25f;     // kg/s the safety valve lets out
    public float FeedFlow { get; init; } = 0.35f;       // kg/s from the tank
    public float Appetite { get; init; } = 2f;          // coal and water go this many times faster than they really would
    public float Kindles { get; init; } = 5f;           // and a cold boiler comes into steam so much faster, up to a third of Working

    // The same boiler for something lighter: 0.2 has a fifth of everything but the pressure
    public BoilerTuning Scaled(float by) => this with
    {
        WaterFull = WaterFull * by, TankFull = TankFull * by, FireFull = FireFull * by, BunkerFull = BunkerFull * by,
        Heat = Heat * by, Loses = Loses * by, SafetyFlow = SafetyFlow * by, FeedFlow = FeedFlow * by,
    };
}

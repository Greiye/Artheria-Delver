using System;

namespace SteamPower;

// A fire, water and the steam over it. Heat in and steam out decide the pressure; nothing is scripted. No nodes: step it from anything.
public sealed class Boiler
{
    private const float Latent = 2000f, WaterHeat = 4.2f, CoalHeat = 30000f, Efficient = 0.6f, Cold = 15f;     // kJ/kg, kJ/kg K, kJ/kg, share, °C
    public const float LowWater = 0.3f, PlugAt = 0.15f;      // shares of a full boiler: too low to be safe, and where the plug over the fire melts

    public BoilerTuning Tuning { get; }
    public float Water { get; private set; }                // kg in the boiler
    public float Tank { get; private set; }
    public float Fire { get; private set; }                 // kg burning
    public float Bunker { get; private set; }
    public float Heat { get; private set; }                 // °C of the water
    public bool PlugMelted { get; private set; }            // ran dry: the fire is drowned, and stays out until there is water again
    public bool Blowing { get; private set; }               // the safety valve
    public float Glow { get; private set; }                 // 0..1, how bright the fire is
    public bool Stokes { get; set; } = true;                // a fireman sees to coal and water. Off: call Shovel and Feed

    // 1 is sound. Damage and wear lower them, and Draws and Feeds may be more with better parts
    public float Tightness { get; set; } = 1f;              // tubes and seams: leaks steam
    public float Draws { get; set; } = 1f;                  // grate and chimney: a dull fire
    public float Feeds { get; set; } = 1f;                  // the pump: too little and it runs dry
    public float TankHolds { get; set; } = 1f;              // a bigger tank than the one it was made with

    public event Action<bool> Blew;                         // the safety valve lifts or shuts
    public event Action Stoked, Melted;

    private float _shovel;

    public Boiler(BoilerTuning tuning = null)
    {
        Tuning = tuning ?? new();
        (Water, Tank, Fire, Bunker, Heat) = (Tuning.WaterFull * 0.8f, Tuning.TankFull, Tuning.FireFull * 0.8f, Tuning.BunkerFull, HeatAt(Tuning.Working));
    }

    // Steam over boiling water: close to (t / 100)^4 bar between 100 and 220 °C
    public float Pressure => Heat <= 100f ? 0f : MathF.Pow(Heat / 100f, 4f) - 1f;
    public static float HeatAt(float bar) => 100f * MathF.Pow(bar + 1f, 0.25f);
    public static float Density(float bar) => 0.52f * (bar + 1f);     // kg/m³ of steam
    public float Level => Water / Tuning.WaterFull;
    public float TankLevel => Tank / TankMost;
    public float TankMost => Tuning.TankFull * TankHolds;
    public float BunkerLevel => Bunker / Tuning.BunkerFull;
    public bool Lit => Fire > 0.01f;
    public bool HasSteam => Pressure > 1f;

    // drawn: kg of steam the engine and the whistle took in this step. blast: 0..1, how hard the exhaust pulls on the fire
    public void Step(float dt, float drawn, float blast)
    {
        var t = Tuning;
        if (Stokes) Tend(dt);

        // The damper shuts as the pressure comes up, so a parked engine sits just under its safety valve
        float damper = Math.Clamp((t.Blows - Pressure) / (t.Blows - t.Working + 0.5f), 0.04f, 1f);
        float draught = (0.35f + 0.65f * Math.Clamp(blast, 0f, 1f)) * damper * Draws;
        float kilowatts = t.Heat * Math.Min(Fire / (t.FireFull * 0.8f), 1f) * draught;
        Glow = Lit ? 0.25f + 0.75f * Math.Clamp(kilowatts / t.Heat, 0f, 1f) : 0f;
        Fire = Math.Max(0f, Fire - kilowatts * dt / (CoalHeat * Efficient) * t.Appetite);

        float bar = Pressure;
        if (!Blowing && bar > t.Blows) { Blowing = true; Blew?.Invoke(true); }
        else if (Blowing && bar < t.Blows - 0.5f) { Blowing = false; Blew?.Invoke(false); }
        float out_ = drawn + (Blowing ? t.SafetyFlow * dt : 0f) + (1f - Tightness) * t.SafetyFlow * bar / t.Working * dt;
        out_ = bar <= 0f ? 0f : Math.Min(out_, Water);

        if (bar < t.Working / 3f) kilowatts *= t.Kindles;       // after the coal is paid for
        float loses = t.Loses * Math.Max(0f, Heat - Cold) / 175f;
        Heat += ((kilowatts - loses) * dt - out_ * Latent) / (Math.Max(Water, t.WaterFull * 0.1f) * WaterHeat);
        Heat = Math.Clamp(Heat, Cold, HeatAt(t.Blows + 3f));
        Water = Math.Max(0f, Water - out_ * t.Appetite);
        if (Level < PlugAt && Lit)
        {
            (Fire, PlugMelted) = (0f, true);
            Melted?.Invoke();
        }
    }

    private void Tend(float dt)
    {
        if (Level < 0.8f) Feed(Tuning.FeedFlow * Feeds * dt);
        _shovel -= dt;
        if (_shovel > 0f || PlugMelted || !Lit || Fire > Tuning.FireFull * 0.75f || Bunker <= 0f) return;
        _shovel = 2.5f;
        Shovel();
    }

    // A shovelful on the fire
    public bool Shovel()
    {
        float much = Math.Min(Math.Min(Tuning.FireFull * 0.12f, Bunker), Tuning.FireFull - Fire);
        if (much <= 0f || PlugMelted) return false;
        Bunker -= much;
        Fire += much;
        Stoked?.Invoke();
        return true;
    }

    // From the tank into the boiler. Cold water costs pressure
    public void Feed(float much)
    {
        much = Math.Min(Math.Min(much, Tank), Tuning.WaterFull - Water);
        if (much <= 0f) return;
        Tank -= much;
        // Paid for at the true rate: the appetite is only in what is used up
        float mixes = much / Tuning.Appetite;
        Heat = (Heat * Water + Cold * mixes) / (Water + mixes);
        Water += much;
    }

    public void TakeWater(float much) => Tank = Math.Clamp(Tank + much, 0f, TankMost);
    public void TakeCoal(float much) => Bunker = Math.Clamp(Bunker + much, 0f, Tuning.BunkerFull);

    // Lights a dead fire. The plug is put back with it, once there is water over it
    public bool Light()
    {
        if (Lit) return true;
        if (Level < LowWater) Feed(Tuning.WaterFull);
        if (Level < LowWater || Bunker <= 0f) return false;
        PlugMelted = false;
        Fire = 0.02f;
        for (int i = 0; i < 4; i++) Shovel();
        return true;
    }

    public void Douse() => Fire = 0f;

    // For a save file, and for putting one in a certain state
    public record struct State(float Water, float Tank, float Fire, float Bunker, float Heat, bool PlugMelted);
    public State Save() => new(Water, Tank, Fire, Bunker, Heat, PlugMelted);
    public void Load(State s) => (Water, Tank, Fire, Bunker, Heat, PlugMelted) = (s.Water, s.Tank, s.Fire, s.Bunker, s.Heat, s.PlugMelted);
}

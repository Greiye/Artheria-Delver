using System;
using Godot;

namespace ParkourClasses;

// What someone can't bear, and how they are made. None of it is anyone's yet: character creation is to hand these out
[Flags] public enum FearTrait { None = 0, Heights = 1, Water = 2, Fire = 4, Brave = 8, Timid = 16 }

// Fear has no bar and no number on the screen: it shows in the hands, and in enemies that run
public static class FearRules
{
    public static bool Players { get; set; } = true;
    public static bool Enemies { get; set; } = true;        // off, nobody runs away either
    public static float Shake { get; set; } = 0.5f;         // the most a player's blade and aim shake from it
    public static float Strength { get; set; } = 1f;        // times all that frightens
    public static void Reset() => (Players, Enemies, Shake, Strength) = (true, true, 0.5f, 1f);

    // Shares of the whole: at 1 an enemy has had enough
    public const float Hurt = 0.5f, FriendFell = 0.2f, LeaderFell = 0.4f, OnFire = 0.15f, Hitting = 0.08f, Parrying = 0.12f, FoeFell = 0.25f;     // the first is of all the health there is
    public const float BadlyHurt = 0.3f, PerSecondHurt = 0.04f;                         // below this share of health, so much a second
    public const float PerSecondEach = 0.015f, OutnumberedMost = 0.5f;                  // for each more of them than of us, and no further than this
    public const float PerSecondDread = 0.05f, PerSecondTrait = 0.08f, TraitMost = 0.8f;
    public const float Calming = 0.08f, CalmingInFight = 0.01f, Fight = 8f;             // a second; seconds since the last blow that still are a fight
    public const float Shows = 0.25f, Near = 12f, Drop = 5f;                            // fear before it shows, metres others count within, metres down that are high
}

public partial class Combatant
{
    public float Fear { get; private set; }             // 0 to 1
    public FearTrait Fears { get; set; }
    public bool Fearless { get; set; }                  // machines, and leaders
    public float Dread { get; set; }                    // how far its being near frightens the others, 0 to 1
    public bool Routed { get; private set; }            // has had enough: no longer an enemy, only somebody running
    public bool Left { get; private set; }              // and got away
    public event Action Broke, GotAway;

    // How little frightens them. FearResist is 1 at a Willpower of 8
    public float Nerve => Stats.FearResist * ((Fears & FearTrait.Brave) != 0 ? 1.6f : 1f) * ((Fears & FearTrait.Timid) != 0 ? 0.6f : 1f) * (Tough ? 1.6f : 1f);
    private bool CanFear => !Fearless && IsAlive && !Endless && (IsPlayer ? FearRules.Players : FearRules.Enemies);

    private const float Every = 0.5f;
    private float _fearIn = GD.Randf() * Every, _sinceBlow = 100f;

    // How much the hands shake, 0 to 1, from fear, cold or fire
    public float Shaking
    {
        get
        {
            float fear = Mathf.Clamp((Fear - FearRules.Shows) / (1f - FearRules.Shows), 0f, 1f) * (IsPlayer ? FearRules.Shake : 1f);
            return Mathf.Max(fear, Mathf.Max(Chilled * 0.3f, Burning > 0f ? 0.35f : 0f));
        }
    }

    // The same for HandSway.Grip: shakes, but short of the hands slipping
    public float Trembles => IsAlive && Frozen <= 0f ? (1f - 0.72f * Shaking) * (Dazed > 0f ? DazedGrip : 1f) : 1f;

    public void Frighten(float much, float most = 1f)
    {
        if (much <= 0f || Fear >= most || !CanFear) return;
        Fear = Mathf.Min(most, Fear + much * FearRules.Strength / Nerve);
    }

    public void Hearten(float much) { if (!Routed) Fear = Mathf.Max(0f, Fear - much); }

    // No turning back once it runs
    public void Rout()
    {
        if (Routed || !IsAlive || IsPlayer) return;
        (Routed, Guarding, Fear) = (true, false, 1f);
        Broke?.Invoke();
    }

    // Out of sight and out of the fight. For everyone who counts who is left it is as good as beaten
    public void GetAway()
    {
        if (!Routed || !IsAlive) return;
        (Left, Health) = (true, 0f);
        GotAway?.Invoke();
    }

    // Everyone near sees them go down
    private void Falls()
    {
        for (int i = 0; i < _all.Count; i++)
        {
            var one = _all[i];
            if (one == this || !one.IsAlive || one.GlobalPosition.DistanceTo(GlobalPosition) > FearRules.Near) continue;
            if (one.Team != Team) one.Hearten(FearRules.FoeFell);
            else if (one._sinceBlow < FearRules.Fight || _sinceBlow < FearRules.Fight) one.Frighten(Dread > 0f || Tough ? FearRules.LeaderFell : FearRules.FriendFell);
        }
    }

    private void TickFear(float dt)
    {
        _sinceBlow += dt;
        if ((_fearIn -= dt) > 0f) return;
        _fearIn += Every;
        if (Routed) return;
        if (!CanFear) { Fear = 0f; return; }
        bool fights = _sinceBlow < FearRules.Fight;
        float was = Fear;
        if (fights)
        {
            int more = -1;
            float dread = 0f;
            for (int i = 0; i < _all.Count; i++)
            {
                var one = _all[i];
                if (!one.IsAlive || one.Downed || one.Routed || one.Yielded > 0f || one.GlobalPosition.DistanceSquaredTo(GlobalPosition) > FearRules.Near * FearRules.Near) continue;
                if (one.Team == Team) more--;
                else if (one._sinceBlow < FearRules.Fight) { more++; dread = Mathf.Max(dread, one.Dread); }
            }
            Frighten((more + 1) * FearRules.PerSecondEach * Every, FearRules.OutnumberedMost);
            Frighten(dread > 0f ? FearRules.PerSecondDread * Every : 0f, dread);
            if (Health < MaxHealth * FearRules.BadlyHurt) Frighten(FearRules.PerSecondHurt * Every);
        }
        if (Afraid()) Frighten(FearRules.PerSecondTrait * Every, FearRules.TraitMost);
        if (Fear <= was) Hearten((fights ? FearRules.CalmingInFight : FearRules.Calming) * Every);
    }

    // Something they can't bear is right here
    private bool Afraid()
    {
        if (Fears == FearTrait.None || Body == null) return false;
        if ((Fears & FearTrait.Water) != 0 && (Swims || Wading < 0.7f)) return true;
        if ((Fears & FearTrait.Fire) != 0 && Burning > 0f) return true;
        if ((Fears & FearTrait.Heights) == 0) return false;
        Vector3 at = Body.GlobalPosition + Facing * 0.9f + Vector3.Up * 0.3f;
        return !Area.Ray(this, Body.GlobalPosition + Vector3.Up * 0.3f, at, out _, out _, out _) && !Area.Ray(this, at, at + Vector3.Down * FearRules.Drop, out _, out _, out _);
    }
}

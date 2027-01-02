using System;
using Godot;

namespace ParkourClasses;

public enum Care { None, Bandage, Wrap }

// A bandage going round a limb by hand: the stick, or the mouse, is led round the part and every full turn lays a layer. Steady turns lie
// flat; hurried ones lie loose and count for less, and turning back takes a layer off again. No screen in here: WoundCareScreen draws it
public sealed class Winding
{
    public const float SteadyTurn = 0.45f, SloppyTurn = 0.2f;      // seconds a turn: this long or longer is neat, this short is as loose as it gets
    public const float Loose = 0.4f;                               // what the loosest layer is worth

    public int Needed { get; }
    public float Angle { get; private set; }            // radians wound so far, one way
    public float Turns => Mathf.Abs(Angle) / Mathf.Tau;
    public int Layers => Mathf.Min(Needed, (int)Turns);
    public bool Done => Layers >= Needed;
    public float Progress => Mathf.Clamp(Turns / Needed, 0f, 1f);
    public float[] Neatness { get; }                    // of each layer laid, 0 to 1
    public float Pace { get; private set; }             // seconds the turn being made would take at this speed. 0 while the hand is still
    private float? _last;
    private float _turnTime;

    public Winding(int needed) => (Needed, Neatness) = (Math.Max(1, needed), new float[Math.Max(1, needed)]);

    // How good the whole of it is: each layer laid by how neatly, those not laid by nothing
    public float Quality
    {
        get
        {
            float sum = 0f;
            for (int i = 0; i < Layers; i++) sum += Neatness[i];
            return sum / Needed;
        }
    }

    // Where the hand is from the middle of the limb. Null, or too near the middle to tell: it has let go
    public void Feed(Vector2? hand, float dt)
    {
        if (Done) return;
        if (hand is not { } at || at.Length() < 0.5f) { (_last, Pace) = (null, 0f); return; }
        float now = at.Angle();
        if (_last is { } was)
        {
            float step = Mathf.AngleDifference(was, now);
            int before = Layers;
            // The first move sets which way round it goes
            float way = Angle == 0f ? Mathf.Sign(step) : Mathf.Sign(Angle);
            Angle = way * Mathf.Max(0f, Mathf.Abs(Angle) + step * way);
            _turnTime += dt;
            Pace = Mathf.Abs(step) > 0.0001f ? Mathf.Tau / Mathf.Abs(step) * dt : 0f;
            if (Layers > before)
            {
                Neatness[before] = Mathf.Lerp(Loose, 1f, Mathf.Clamp((_turnTime - SloppyTurn) / (SteadyTurn - SloppyTurn), 0f, 1f));
                _turnTime = 0f;
            }
            else if (Layers < before) _turnTime = 0f;
        }
        _last = now;
    }
}

// What seeing to a part by hand takes and gives
public static class WoundCare
{
    public const int LightTurns = 3, HeavyTurns = 5, WrapTurns = 4;
    public const float BandageHeals = 10f, WrapHeals = 20f;         // of the health overall, for a neat one

    // What this part wants next: a bandage while it bleeds, a wrap while it is hurt or broken and not yet well wrapped
    public static Care Wants(Wounds wounds, BodyZone zone) => wounds.Bleed(zone) > 0 ? Care.Bandage
        : (wounds.Health(zone) < 0.995f || wounds.Broken(zone)) && wounds.Wrapped(zone) < 0.9f ? Care.Wrap : Care.None;

    public static int Turns(Wounds wounds, BodyZone zone) => Wants(wounds, zone) switch { Care.Bandage => wounds.Bleed(zone) >= 2 ? HeavyTurns : LightTurns, Care.Wrap => WrapTurns, _ => 0 };

    public static string Condition(Wounds wounds, BodyZone zone)
    {
        string bleed = wounds.Bleed(zone) switch { 2 => "Bleeding heavily. ", 1 => "Bleeding. ", _ => "" };
        string bone = wounds.Broken(zone) ? "Bone broken. " : "";
        string hurt = wounds.Crippled(zone) ? "Of no use as it is. " : wounds.Health(zone) < 0.5f ? "Badly hurt. " : wounds.Health(zone) < 0.995f ? "Bruised. " : "";
        string cover = wounds.Bleed(zone) > 0 ? "No bandage applied." : wounds.Wrapped(zone) > 0f ? $"Wrapped{(wounds.Wrapped(zone) < 0.6f ? ", loosely" : "")}." : wounds.Dressed(zone) > 0f ? "Bandaged." : bone + hurt != "" ? "Not wrapped." : "";
        string all = bleed + bone + hurt + cover;
        return all == "" ? "Nothing wrong." : all;
    }

    // Done, or given up part of the way: what was wound is what it is worth. False if there was nothing to see to
    public static bool Apply(Combatant who, BodyZone zone, Winding winding)
    {
        var care = Wants(who.Wounds, zone);
        if (care == Care.None || winding.Layers == 0) return false;
        float quality = winding.Quality;
        if (care == Care.Bandage) { who.Wounds.Bandage(zone, quality); who.Heal(BandageHeals * quality); }
        else { float before = who.Wounds.Wrapped(zone); who.Wounds.Wrap(zone, quality); who.Heal(WrapHeals * Mathf.Max(0f, quality - before)); }
        return true;
    }

    // 0 to 100: how much of them is as it should be
    public static int Cure(Wounds wounds)
    {
        float sum = 0f;
        foreach (var zone in Wounds.All) sum += wounds.Health(zone) * (wounds.Bleed(zone) > 0 ? 0.5f : 1f);
        return Mathf.RoundToInt(sum / Wounds.Count * 100f);
    }
}

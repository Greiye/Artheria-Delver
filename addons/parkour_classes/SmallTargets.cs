using System;
using Godot;

namespace ParkourClasses;

// What the pause menu changes about hands, feet, eyes, jaw and the weapon held
public sealed class SmallRules
{
    public bool Disarm = true, Blinding = true, Silence = true, Cripple = true;
    public float Time = 1f;             // of blood in the eye and a dazed jaw
    public float Size = 1f;
    public float Enemies = 0.1f;        // how often they go for one of yours
    public bool Any => Disarm || Blinding || Silence || Cripple;
}

// A smaller mark on a part of the body. The middle of the torso is the chest
public enum AimSpot { Middle, Belly, Eyes, Jaw, Hand, Weapon, Foot }

public enum Small { LeftHand, RightHand, LeftFoot, RightFoot, LeftEye, RightEye, Jaw }

// The state of those on one body: out of use for a moment, or until it heals. No nodes involved
public sealed class SmallTargets
{
    public static SmallRules Rules { get; set; } = new();
    public const int Count = 7;
    public const float LimpTime = 4f, BloodTime = 8f, DazedTime = 3f, MendTime = 45f;
    public const float HardDamage = 14f, HardPoise = 30f;       // from here on a blow is a hard one
    private static readonly string[] Names = ["left hand", "right hand", "left foot", "right foot", "left eye", "right eye", "jaw"];

    public event Action<string> Worsened;
    private readonly float[] _left = new float[Count], _mend = new float[Count], _hitAgo = [9f, 9f, 9f, 9f, 9f, 9f, 9f];
    private readonly bool[] _gone = new bool[Count];

    public static string Word(Small part, bool gone) => part switch { Small.LeftEye or Small.RightEye => gone ? "blind" : "bloody", Small.Jaw => gone ? "broken" : "dazed", _ => gone ? "crippled" : "hurt" };
    public static string Name(Small part) => Names[(int)part];
    public bool Gone(Small part) => _gone[(int)part];                                       // until it heals
    public float Left(Small part) => _left[(int)part];                                      // seconds
    public bool Out(Small part) => _gone[(int)part] || _left[(int)part] > 0f;
    public bool JustHit(Small part) => _hitAgo[(int)part] < 0.4f;
    public bool Hurt => Array.Exists(_gone, g => g) || Array.Exists(_left, l => l > 0f);

    // Whether what is at the end of that arm or leg is of no use
    public bool Useless(BodyZone limb) => limb switch { BodyZone.LeftArm => Gone(Small.LeftHand), BodyZone.RightArm => Gone(Small.RightHand), BodyZone.LeftLeg => Gone(Small.LeftFoot), BodyZone.RightLeg => Gone(Small.RightFoot), _ => false };
    public bool FootGone => Gone(Small.LeftFoot) || Gone(Small.RightFoot);
    public bool HandGone => Gone(Small.LeftHand) || Gone(Small.RightHand);
    public float Pace => _left[(int)Small.LeftFoot] > 0f || _left[(int)Small.RightFoot] > 0f ? 0.7f : 1f;
    public int BlindEyes => (Out(Small.LeftEye) ? 1 : 0) + (Out(Small.RightEye) ? 1 : 0);
    public bool Silenced => Out(Small.Jaw);

    // False when this sort is switched off
    public bool Hit(Small part, bool hard)
    {
        bool eye = part is Small.LeftEye or Small.RightEye, jaw = part == Small.Jaw, hand = part is Small.LeftHand or Small.RightHand;
        if (!(eye ? Rules.Blinding : jaw ? Rules.Silence : hand ? Rules.Cripple || Rules.Disarm : Rules.Cripple)) return false;
        int i = (int)part;
        _hitAgo[i] = 0f;
        if (hard && (Rules.Cripple || !hand))
        {
            if (!_gone[i]) Worsened?.Invoke(eye ? $"Blind in the {Names[i]}" : jaw ? "Broken jaw" : $"Crippled {Names[i]}");
            (_gone[i], _mend[i]) = (true, 0f);
        }
        else if (!_gone[i] && !hand)
        {
            float seconds = eye ? BloodTime * Rules.Time : jaw ? DazedTime * Rules.Time : LimpTime;
            if (seconds > 0f) Worsened?.Invoke(eye ? $"Blood in the {Names[i]}" : jaw ? "Can't speak" : $"Hurt {Names[i]}");
            _left[i] = Mathf.Max(_left[i], seconds);
        }
        return true;
    }

    public void Tick(float dt) { for (int i = 0; i < Count; i++) { _left[i] = Mathf.Max(0f, _left[i] - dt); _hitAgo[i] += dt; } }

    public void Mend(float dt) { for (int i = 0; i < Count; i++) if (_gone[i] && (_mend[i] += dt * Wounds.Rules.Healing) >= MendTime) _gone[i] = false; }

    // With a kit. In a dungeon it cleans and splints, but doesn't give back an eye
    public void Dress(bool only)
    {
        Array.Clear(_left);
        for (int i = 0; i < Count; i++) if (!only || i is not ((int)Small.LeftEye or (int)Small.RightEye)) _gone[i] = false;
    }

    public void Reset() { Array.Clear(_left); Array.Clear(_gone); Array.Fill(_hitAgo, 9f); }

    // Anything a kit would see to in a dungeon
    public bool Dressable => Array.Exists(_left, l => l > 0f) || HandGone || FootGone || Gone(Small.Jaw);

    // The part of the body it belongs to, and which of the two on that side
    public static BodyZone ZoneOf(Small part) => part switch { Small.LeftHand => BodyZone.LeftArm, Small.RightHand => BodyZone.RightArm, Small.LeftFoot => BodyZone.LeftLeg, Small.RightFoot => BodyZone.RightLeg, _ => BodyZone.Head };
    public static Small? On(BodyZone zone, AimSpot spot, bool leftEye = false) => (spot, zone) switch
    {
        (AimSpot.Hand, BodyZone.LeftArm) => Small.LeftHand, (AimSpot.Hand, BodyZone.RightArm) => Small.RightHand,
        (AimSpot.Foot, BodyZone.LeftLeg) => Small.LeftFoot, (AimSpot.Foot, BodyZone.RightLeg) => Small.RightFoot,
        (AimSpot.Jaw, _) => Small.Jaw, (AimSpot.Eyes, _) => leftEye ? Small.LeftEye : Small.RightEye, _ => null,
    };

    public static Small[] Those(AimSpot spot) => spot switch
    {
        AimSpot.Eyes => [Small.LeftEye, Small.RightEye], AimSpot.Jaw => [Small.Jaw], AimSpot.Hand => [Small.LeftHand, Small.RightHand], AimSpot.Weapon => [Small.RightHand],
        AimSpot.Foot => [Small.LeftFoot, Small.RightFoot], _ => [],
    };

    public static string Name(BodyZone zone, AimSpot spot) => spot switch
    {
        AimSpot.Belly => "belly", AimSpot.Eyes => "eyes", AimSpot.Jaw => "jaw", AimSpot.Weapon => "weapon",
        AimSpot.Hand or AimSpot.Foot => Name(On(zone, spot) ?? Small.Jaw), _ => zone == BodyZone.Torso ? "chest" : Wounds.Name(zone),
    };

    // One of them, now and then, for whoever aims at nothing in particular
    public static (BodyZone, AimSpot)? Pick()
    {
        if (!Rules.Any || Rules.Enemies <= 0f || Organs.Roll() >= Rules.Enemies) return null;
        return Mathf.Min(5, (int)(Organs.Roll() * 6f)) switch
        {
            0 => (BodyZone.RightArm, AimSpot.Weapon), 1 => (BodyZone.RightArm, AimSpot.Hand), 2 => (BodyZone.LeftLeg, AimSpot.Foot),
            3 => (BodyZone.RightLeg, AimSpot.Foot), 4 => (BodyZone.Head, AimSpot.Eyes), _ => (BodyZone.Head, AimSpot.Jaw),
        };
    }
}

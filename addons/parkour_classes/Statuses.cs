using System;
using Godot;

namespace ParkourClasses;

// What is going on with a body for a while, good or bad. A new one is a line here and a row in Statuses.Rules.
public enum Condition { Marked, Buffed, Slowed, Rooted, Hasted, Rallied, LightFooted, Firm, Asleep, Burning, Wet, Chilled, Frozen, Shocked }

// Fades is how much of it goes in a second: 1 for those counted in seconds, less for those that go from 0 to 1.
// The others are what is left of each ability with all of it on them, 1 being everything: speed on foot, breath coming back, quickness of blows.
public sealed record StatusRule(float Fades = 1f)
{
    public float Pace { get; init; } = 1f;
    public float Breath { get; init; } = 1f;
    public float Tempo { get; init; } = 1f;
}

// The same idea as AgentAi.Conditions, a name that weakens some abilities until it is over, for everyone who fights and for every frame:
// numbers in an array, nothing allocated. What sets each off and how they work on one another is in Combatant.Statuses.cs.
public sealed class Statuses
{
    public static readonly StatusRule[] Rules = Make();

    private readonly float[] _left = new float[Rules.Length];
    private float _pace = 1f, _breath = 1f, _tempo = 1f;
    private bool _stale;

    private static StatusRule[] Make()
    {
        var rules = new StatusRule[Enum.GetValues<Condition>().Length];
        Array.Fill(rules, new StatusRule());
        rules[(int)Condition.Wet] = new(0.05f);                                                    // dry again in 20 s
        rules[(int)Condition.Chilled] = new(0.08f) { Pace = 0.5f, Breath = 0.4f, Tempo = 0.75f };  // warm again in 12
        rules[(int)Condition.Frozen] = new() { Pace = 0f, Breath = 0f };
        return rules;
    }

    public float this[Condition status]
    {
        get => _left[(int)status];
        set => (_left[(int)status], _stale) = (Mathf.Max(0f, value), true);
    }

    public bool Has(Condition status) => _left[(int)status] > 0f;
    public float Pace { get { Weigh(); return _pace; } }
    public float Breath { get { Weigh(); return _breath; } }
    public float Tempo { get { Weigh(); return _tempo; } }

    public void Tick(float dt)
    {
        for (int i = 0; i < _left.Length; i++) if (_left[i] > 0f) (_left[i], _stale) = (Mathf.Max(0f, _left[i] - Rules[i].Fades * dt), true);
    }

    public void Clear() { Array.Clear(_left); _stale = true; }

    private void Weigh()
    {
        if (!_stale) return;
        (_stale, _pace, _breath, _tempo) = (false, 1f, 1f, 1f);
        for (int i = 0; i < _left.Length; i++)
        {
            float much = Mathf.Min(1f, _left[i]);
            if (much <= 0f) continue;
            _pace *= Mathf.Lerp(1f, Rules[i].Pace, much);
            _breath *= Mathf.Lerp(1f, Rules[i].Breath, much);
            _tempo *= Mathf.Lerp(1f, Rules[i].Tempo, much);
        }
        if (_left[(int)Condition.Frozen] > 0f) (_pace, _breath) = (0f, 0f);       // to the last moment of it
    }
}

using Godot;

namespace ParkourClasses;

// A dodge made for the cut it is a dodge from. The blade's way through is known from the moment it is wound up, so the class's DodgeStyle is
// asked for ways out, each is tried against it, and the body does the cheapest that works.
public partial class ClassController
{
    private const float Every = 1f / 60f, AgainstStick = 0.25f;                  // the step it is worked out in, and what going the wrong way for the stick costs
    private DodgeTry _slip;
    private Sword _from;
    private float _slipAt = -1f, _slipRise, _slipHold, _slipBack;

    public DodgeTry? Dodging => _slipAt >= 0f ? _slip : null;           // the one under way
    public float DodgeSeconds => _slipHold + _slipBack;
    public float DodgeClears { get; private set; }                      // metres it was to miss by

    private float Leaning(float t) => Mathf.SmoothStep(0f, _slipRise, t) * (1f - Mathf.SmoothStep(_slipHold, _slipHold + _slipBack, t));
    private BodyLean BladeLean => _slipAt < 0f ? default : _slip.Lean * Leaning(_slipAt);

    // Toward wish if it can, from the first blade that would land. False when none would, or it is too late for this style
    internal bool DodgeBlade(DodgeStyle style, Vector3 wish)
    {
        if (style == null || _slipAt >= 0f || CutComing(out float from, out float until) is not { } sword) return false;
        Vector3 ahead = Self.Facing, away = (Self.Body.GlobalPosition - sword.Fighter.Body.GlobalPosition) with { Y = 0f };
        float rise = Mathf.Clamp(from - 0.02f, style.Rise, 0.24f), best = float.MaxValue;
        bool steered = wish.LengthSquared() > 0.01f;
        (_slipRise, _slipHold, _slipBack) = (rise, Mathf.Max(until, rise), style.Back);
        DodgeTry? found = null;
        foreach (var way in style.Tries(away.Length(), ahead))
        {
            float cost = way.Cost + (steered && way.Side != 0f ? AgainstStick * (1f - ahead.Cross(Vector3.Up).Dot(wish) * way.Side) : 0f);
            if (cost >= best || (way.Step > 0f && !Motor.CanStep(way.Way, way.Step))) continue;
            float clears = Clears(sword, way, from, until, style.Margin);
            if (clears < style.Margin) continue;
            (found, best, DodgeClears) = (way, cost, clears);
        }
        if (found is not { } go) return false;
        if (go.Step > 0.01f && !Motor.TryDodgeStep(go.Way, go.Step, rise * 1.1f, true)) return false;
        (_slip, _slipAt, _from) = (go, 0f, sword);
        sword.Committed = true;
        (Self.Slips, Self.SlipsFor) = (sword.Fighter, sword.CutsFor + 0.03f);
        if (Kit.DodgeClip(go) is { } clip) Perform(clip, DodgeSeconds);
        return true;
    }

    private void TickBlade(float dt)
    {
        if (_slipAt < 0f) return;
        bool before = _slipAt < _slipHold;
        _slipAt += dt;
        // Gone by, rather than a feint or knocked aside
        if (before && _slipAt >= _slipHold && IsInstanceValid(_from) && _from.State is SwordState.Swing or SwordState.Recover) Kit?.BladePassed();
        if (_slipAt >= DodgeSeconds || !Able || !InCombat) _slipAt = -1f;
    }

    // The first cut on its way that would land if nothing was done, and how long from now it is where the body is
    private Sword CutComing(out float from, out float until)
    {
        (from, until) = (float.MaxValue, 0f);
        Sword first = null;
        foreach (var foe in Foes(3.5f))
        {
            if (foe.Sword is not { CutsFor: > 0f } sword) continue;
            float a = -1f, b = 0f;
            for (float t = 0f; t <= sword.CutsFor; t += Every)
                if (sword.Foretell(t, out var hilt, out var tip) && Self.Clearance(hilt, tip, Vector3.Zero, default) < 0.03f) { if (a < 0f) a = t; b = t; }
            if (a < 0f || a >= from) continue;
            (first, from, until) = (sword, a, b);
        }
        return first;
    }

    private float Clears(Sword sword, DodgeTry way, float from, float until, float enough)
    {
        float least = float.MaxValue;
        // Before it is where the body was and after, too: a step can walk into it
        for (float t = Mathf.Max(0f, from - 0.08f); t <= Mathf.Min(sword.CutsFor, until + 0.12f) && least >= enough; t += Every)
        {
            if (!sword.Foretell(t, out var hilt, out var tip)) continue;
            float p = Mathf.Min(1f, t / (_slipRise * 1.1f)), half = Mathf.Min(p, 1f - p), gone = 0.4f * half + 2.4f * half * half * half;    // the motor's eased step
            least = Mathf.Min(least, Self.Clearance(hilt, tip, way.Way * way.Step * (p < 0.5f ? gone : 1f - gone), (way.Lean * Leaning(t)).Head(Self.Facing)));
        }
        return least;
    }
}

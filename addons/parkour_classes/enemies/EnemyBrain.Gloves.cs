using Godot;

namespace ParkourClasses;

// Where an enemy boxer has its gloves against someone whose own are real: at its cheeks, and with its guard up where it takes the next punch to be coming.
public sealed partial class EnemyBrain
{
    private const float ReadsPunch = 0.6f;          // the chance that it sees in time where one comes from
    private const float GloveRange = 1.3f;          // metres between the two bodies it punches from, a step included
    private Vector2 _gloves, _takesFor, _feared;
    private bool _punchComing;

    private void Glove(float dt)
    {
        if (_host.Kit is not BoxerKit kit) return;
        // Once for each punch it makes up its mind
        Vector2? from = Foe is { Limb: { Drawn: true } right } ? Threat(right) ?? Threat(right.Pair) : null;
        if (from is { } way && !_punchComing) _takesFor = GD.Randf() < ReadsPunch ? way : new(GD.RandRange(-1, 1), GD.RandRange(-1, 0));
        _punchComing = from != null;
        if (from is { } seen && Self.Fooled <= 0f) _feared = seen;
        Vector2 goal = Self.Guarding && _punchComing ? _takesFor : Vector2.Zero;
        // Taken in by a feint, the guard goes all the way to the punch that isn't coming and stays: up before the brow for a straight one
        if (Self.Fooled > 0f) goal = _feared == Vector2.Zero ? new Vector2(0f, 1f) : _feared;
        _gloves = _gloves.Lerp(goal, 1f - Mathf.Exp(-dt / Mathf.Max(Tuning.Reaction * 0.5f, 0.05f)));
        kit.Guard(_gloves, false);
    }

    // The side and height it would have to be met at, from this one's own point of view
    private static Vector2? Threat(Sword hand)
    {
        var path = hand.Cocked?.Path ?? (hand.State is SwordState.WindUp or SwordState.Swing ? hand.Work.Path : null);
        if (path is not GlovePath { } punch) return null;
        return new(punch.Punch == PunchKind.Hook ? hand.Left ? 1f : -1f : 0f, punch.IsLow || punch.Punch == PunchKind.Uppercut ? -1f : 0f);
    }
}

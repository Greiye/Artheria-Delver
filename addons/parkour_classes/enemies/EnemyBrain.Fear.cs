using Godot;

namespace ParkourClasses;

// When it has had enough: it runs from everyone who could hurt it, for somewhere they can't see, and is gone. With nowhere to go it gives up.
public sealed partial class EnemyBrain
{
    private const float Unseen = 1.5f, AtLeast = 3f, FarOff = 25f, Cornered = 3.5f, CorneredFor = 5f, Look = 0.6f, Steady = 1.3f;     // seconds, seconds, metres, metres, seconds; the nerve that keeps its head on fire
    private Vector3 _escape;
    private float _fled, _hiddenFor, _trapped, _pick, _flail;

    private bool Routs
    {
        get
        {
            if (Self.Routed) return true;
            if (!Tuning.Flees || !FearRules.Enemies || _squad.Leader != null || Self.Fear < 1f || Self.Crawling) return false;
            Self.Rout();
            Mind?.Breaks(this);
            Forget();
            (_fled, _hiddenFor, _trapped, _pick) = (0f, 0f, 0f, 0f);
            return true;
        }
    }

    // A flame that is nearly out isn't worth it
    private bool Panics => Tuning.Panics && !Self.Fearless && !Self.Routed && _squad.Leader == null && Self.Burning > 0.4f && Self.Nerve < Steady && !Self.Crawling;

    private void Flail(float dt)
    {
        _hands.Stop();
        (Doing, HasTurn, _next, _guard) = ("on fire", false, null, 0f);
        if ((_flail -= dt) <= 0f || _escape == Vector3.Zero) (_flail, _escape) = ((float)GD.RandRange(0.3, 0.7), Self.Facing.Rotated(Vector3.Up, (float)GD.RandRange(-1.6, 1.6)));
        (Wish, Face, Run) = (_escape, _escape, true);
    }

    private void Flee(float dt)
    {
        _hands.Stop();
        (Doing, HasTurn, _next, _guard) = ("running away", false, null, 0f);
        _fled += dt;
        Combatant near = null;
        bool seen = false;
        float far = float.MaxValue;
        foreach (var foe in Combatant.All)
        {
            if (foe.Team == Self.Team || !foe.IsAlive || foe.Body == null) continue;
            if (Far(foe) < far) (near, far) = (foe, Far(foe));
            seen |= Far(foe) < FarOff && !Behind(Here, foe);
        }
        _hiddenFor = seen ? 0f : _hiddenFor + dt;
        if (near == null || (_fled > AtLeast && _hiddenFor > Unseen)) { Self.GetAway(); return; }
        // Someone who keeps up with it counts as well as a corner
        _trapped = far < Cornered ? _trapped + dt : Mathf.Max(0f, _trapped - dt * 0.5f);
        if (_trapped > CorneredFor) { _trapped = 0f; Self.Yielded = Combatant.Surrender; return; }
        if ((_pick -= dt) <= 0f) (_pick, _escape) = (Look, WayOut(near));
        (Wish, Face, Run) = (_escape, _escape, true);
    }

    // Something solid between them, at the chest and at the head
    private bool Behind(Vector3 at, Combatant foe)
    {
        Vector3 eyes = foe.Body.GlobalPosition + Vector3.Up * 1.6f;
        return Area.Ray(Self, eyes, at + Vector3.Up * 1.1f, out _, out _, out _) && Area.Ray(Self, eyes, at + Vector3.Up * 1.7f, out _, out _, out _);
    }

    // Out of sight soon is best, then away from them, then where there is room to run, and rather straight on
    private Vector3 WayOut(Combatant from)
    {
        Vector3 off = Flat(Here - from.Body.GlobalPosition).Normalized(), best = off;
        float most = float.MinValue;
        for (int i = 0; i < 12; i++)
        {
            Vector3 way = Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * i / 12f), chest = Here + Vector3.Up * 1.25f;
            Area.Ray(Self, chest, chest + way * 12f, out var end, out _, out _);
            float room = Mathf.Max(0f, end.DistanceTo(chest) - 0.6f);
            if (room < 1f || !Edges.Floor(Self, Here + way * Mathf.Min(room, 1.5f)) || Shunned(way)) continue;
            float score = off.Dot(way) * 4f + room * 0.25f + _escape.Dot(way);
            for (float s = 3f; s <= room; s += 3f) if (Edges.Floor(Self, Here + way * s) && Behind(Here + way * s, from)) { score += 6f - s * 0.3f; break; }
            if (score > most) (most, best) = (score, way);
        }
        return best;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

public enum RouteMove { Walk, Jump, Climb, Burrow }

// Places to stand in a level and the moves between them, put there by hand. Whoever is not the player gets about by it: companions,
// pets and the odd enemy who can climb. Positions are global.
public sealed class Route
{
    public sealed record Link(int From, int To, RouteMove Move)
    {
        public Func<bool> Open { get; init; }       // null: always
    }

    public List<Vector3> Stops { get; } = new();
    public List<Link> Links { get; } = new();

    public int Stop(Vector3 at) { Stops.Add(at); return Stops.Count - 1; }

    public void Join(int from, int to, RouteMove move = RouteMove.Walk, bool back = true, Func<bool> open = null)
    {
        Links.Add(new(from, to, move) { Open = open });
        if (back) Links.Add(new(to, from, move) { Open = open });
    }

    // Height counts for more: the stop on the ledge overhead is not the nearest
    public int Nearest(Vector3 at)
    {
        int best = -1;
        float least = float.MaxValue;
        for (int i = 0; i < Stops.Count; i++)
        {
            Vector3 off = Stops[i] - at;
            float far = new Vector2(off.X, off.Z).Length() + 3f * Mathf.Abs(off.Y);
            if (far < least) (best, least) = (i, far);
        }
        return best;
    }

    // The shortest way, by moves this one can make. Null if there is none, empty if it is there already
    public List<Link> Way(int from, int to, Func<Link, bool> can)
    {
        if (from < 0 || to < 0) return null;
        var far = new float[Stops.Count];
        var came = new Link[Stops.Count];
        var done = new bool[Stops.Count];
        Array.Fill(far, float.MaxValue);
        far[from] = 0f;
        while (true)
        {
            int at = -1;
            for (int i = 0; i < far.Length; i++) if (!done[i] && far[i] < float.MaxValue && (at < 0 || far[i] < far[at])) at = i;
            if (at < 0) return null;
            if (at == to) break;
            done[at] = true;
            foreach (var link in Links)
            {
                if (link.From != at || !can(link)) continue;
                float sum = far[at] + Stops[at].DistanceTo(Stops[link.To]) + (link.Move == RouteMove.Walk ? 0f : 1.5f);
                if (sum < far[link.To]) (far[link.To], came[link.To]) = (sum, link);
            }
        }
        var way = new List<Link>();
        for (int at = to; at != from; at = came[at].From) way.Insert(0, came[at]);
        return way;
    }
}

// Takes one body along a route. It carries the body over the moves itself; the walking in between is left to whoever owns the body.
public sealed class RouteRunner(Node3D body, Route route)
{
    public Route Route { get; } = route;
    public float MaxJump { get; init; } = 5f;           // metres
    public float ClimbSpeed { get; init; } = 1.9f;
    public bool Climbs { get; init; } = true;
    public bool Burrows { get; init; }                  // goes out of sight at one end and comes out at the other
    public float Pause { get; init; }                   // seconds it takes a look before each move

    public Route.Link On { get; private set; }          // the move it is in the middle of
    public bool OverTop { get; private set; }           // the last bit of a climb
    public Vector3? Next { get; private set; }          // where to walk to. Null: straight on
    public Vector3 Heading { get; private set; }
    public event Action<Route.Link> Began, Ended;

    public const float Reach = 1.55f, Pull = 1.1f;      // how far below the edge the feet are when the pull up begins, and how long that takes
    private const float Near = 0.75f, Step = 0.5f;
    private float _gone, _whole, _wait, _look;
    private Vector3 _from, _to;

    private bool Can(Route.Link link) => link.Open?.Invoke() != false && link.Move switch
    {
        RouteMove.Jump => Route.Stops[link.From].DistanceTo(Route.Stops[link.To]) <= MaxJump,
        RouteMove.Climb => Climbs,
        RouteMove.Burrow => Burrows,
        _ => true,
    };

    public List<Route.Link> WayTo(Vector3 goal) => Route.Way(Route.Nearest(body.GlobalPosition), Route.Nearest(goal), Can);

    // True while it is moving the body
    public bool Tick(float dt, Vector3 goal, bool free)
    {
        if (On != null) return Carry(dt);
        if (!free) { Next = null; return false; }
        if ((_look -= dt) <= 0f) { _look = 0.15f; Plan(goal); }
        if (_start == null) { _wait = Pause; return false; }
        Vector3 off = Route.Stops[_start.From] - body.GlobalPosition;
        if (new Vector2(off.X, off.Z).Length() > Near || Mathf.Abs(off.Y) > 0.7f) { _wait = Pause; return false; }
        if ((_wait -= dt) > 0f) return false;
        Begin(_start);
        return true;
    }

    private Route.Link _start;

    private void Plan(Vector3 goal)
    {
        (Next, _start) = (null, null);
        var way = WayTo(goal);
        if (way == null || (way.Count < 2 && way.All(l => l.Move == RouteMove.Walk))) return;       // nothing in between: straight there
        if (way[0].Move != RouteMove.Walk) _start = way[0];
        Next = Route.Stops[_start == null ? way[0].To : way[0].From];
    }

    private void Begin(Route.Link link)
    {
        (On, OverTop, _gone, Next, _start, _look) = (link, false, 0f, null, null, 0f);
        (_from, _to) = (body.GlobalPosition, Route.Stops[link.To]);
        Vector3 flat = (_to - (link.Move == RouteMove.Climb ? Route.Stops[link.From] : _from)) with { Y = 0f };
        if (flat.LengthSquared() > 0.01f) Heading = flat.Normalized();
        float rise = _to.Y - _from.Y;
        _whole = link.Move switch
        {
            RouteMove.Climb => Mathf.Max(0f, rise - Reach) / ClimbSpeed + Pull,
            RouteMove.Burrow => 0.8f + _from.DistanceTo(_to) / 6f,
            // Up no higher than the fall back needs, whichever end is lower
            _ => Mathf.Max(flat.Length() / 7f, 0.45f + 0.12f * Mathf.Abs(rise)),
        };
        Began?.Invoke(link);
    }

    private bool Carry(float dt)
    {
        _gone += dt;
        float t = Mathf.Min(_gone / _whole, 1f);
        if (On.Move == RouteMove.Climb)
        {
            float edge = _to.Y - Reach, left = _whole - _gone;
            OverTop = left <= Pull;
            float over = Mathf.Clamp(1f - left / Pull, 0f, 1f);
            // Up against the wall first: the stop is a step back from it, where walking gets to
            Vector3 flat = _from.Lerp(Route.Stops[On.From] + Heading * Step, Mathf.Min(_gone / 0.25f, 1f)).Lerp(_to, Mathf.SmoothStep(0.45f, 1f, over));
            float high = OverTop ? Mathf.Lerp(Mathf.Max(edge, _from.Y), _to.Y, Mathf.SmoothStep(0f, 0.75f, over)) : Mathf.Min(_from.Y + ClimbSpeed * _gone, edge);
            body.GlobalPosition = flat with { Y = high };
        }
        else if (On.Move == RouteMove.Burrow) { if (t >= 0.5f) body.GlobalPosition = _to; }
        else body.GlobalPosition = _from.Lerp(_to, t) + Vector3.Up * (9.8f * _whole * _whole * 0.5f * t * (1f - t));
        if (t < 1f) return true;
        var done = On;
        (On, OverTop) = (null, false);
        Ended?.Invoke(done);
        return true;
    }

    // Knocked off, taken hold of, or put somewhere else
    public void LetGo()
    {
        if (On is not { } link) return;
        (On, OverTop) = (null, false);
        Ended?.Invoke(link);
    }
}

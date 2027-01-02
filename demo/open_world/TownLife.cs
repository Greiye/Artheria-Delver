using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// People about town: at most Most of them, at the hand-placed spots nearest the player that belong to the segment. They come and go only
// where nobody sees it, and walk the rest of the way by the TownWays. No spot is made up here.
public partial class TownLife : Node3D
{
    public const int Most = 24;
    public const float Within = 50f, LetGo = 60f, FleesFrom = 15f, SafeAt = 26f, Unnoticed = 6f;       // metres
    public const float CalmsAfter = 5f, Between = 3f;                                               // seconds

    public Func<Vector3> Around { get; init; }                                          // the player
    public Func<IEnumerable<(Vector3 At, Vector3 Going, float Wide)>> Movers { get; init; }
    public Func<IEnumerable<Vector3>> Fights { get; init; } = () => [];
    public Func<Vector3, float> Floor { get; init; }                                    // how high the ground is, global
    public Node3D Map { get; init; }                                                    // TownSpots and TownWays below it
    public Segment Now { get; private set; }

    public sealed class Person
    {
        public Townsfolk Body;
        public TownSpot Spot;           // null: on the way out, or not here
        public TownWay Last;
        public bool Flees;
    }
    public List<Person> People { get; } = new();
    public IEnumerable<Person> About => People.Where(p => !p.Body.Parked);

    private TownSpot[] _spots;
    private readonly List<TownWay> _ways = new();
    private readonly Dictionary<TownWay, List<TownWay>> _next = new();
    private readonly RandomNumberGenerator _dice = new() { Seed = 11 };
    private readonly Dictionary<TownWay, double> _used = new();
    private double _clock;
    private float _until, _calm;

    private static readonly Color[] Shirts = [new(0.55f, 0.28f, 0.2f), new(0.28f, 0.38f, 0.3f), new(0.62f, 0.52f, 0.34f), new(0.3f, 0.34f, 0.48f), new(0.45f, 0.4f, 0.36f), new(0.5f, 0.42f, 0.2f), new(0.38f, 0.24f, 0.34f)];
    private static readonly Color[] Breeches = [new(0.2f, 0.13f, 0.08f), new(0.26f, 0.24f, 0.22f), new(0.3f, 0.22f, 0.14f)];

    public override void _Ready()
    {
        _spots = Map.FindChildren("*", "Marker3D", true, false).OfType<TownSpot>().ToArray();
        _ways.AddRange(Map.FindChildren("*", "Marker3D", true, false).OfType<TownWay>());
        foreach (var way in _ways) _next[way] = new();
        foreach (var way in _ways) foreach (string name in way.To.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var other = _ways.First(w => w.Name == name);
            _next[way].Add(other);
            _next[other].Add(way);
        }
        AddChild(new BlobShadows { Name = "Blobs" });
        for (int i = 0; i < Most; i++)
        {
            var body = new Townsfolk { Town = true, MakesRoomFor = Movers, Floor = Floor, Shirt = Shirts[i % Shirts.Length], Pants = Breeches[i % Breeches.Length], Size = 0.92f + 0.12f * ((i * 7) % 10) / 10f };
            AddChild(body);
            body.Park();
            People.Add(new() { Body = body });
        }
    }

    // The story moves on. At once: only behind a black screen
    public void Set(Segment now, bool atOnce = false)
    {
        Now = now;
        if (atOnce) foreach (var person in People) Rest(person);
        Arrange(atOnce);
    }

    private void Rest(Person person) { person.Body.Park(); (person.Spot, person.Last, person.Flees) = (null, null, false); }

    public override void _PhysicsProcess(double delta)
    {
        _clock += delta;
        Run((float)delta);
        if ((_until -= (float)delta) > 0f) return;
        _until = 0.2f;
        Arrange(false);
    }

    private void Arrange(bool atOnce)
    {
        Vector3 me = Around();
        bool Suits(TownSpot spot, float within) => !spot.Held && spot.Used.Contains(Now) && spot.GlobalPosition.DistanceTo(me) < within;
        foreach (var person in About.ToArray())
        {
            if (person.Flees) continue;
            if (Shunned?.Invoke() == true && Shun(person, me)) continue;
            if (person.Spot != null && !Suits(person.Spot, LetGo)) person.Spot = null;
            if (person.Spot != null) { Stroll(person); continue; }
            // Off to somewhere out of sight, and gone once there
            if (Unseen(person.Body.GlobalPosition)) Rest(person);
            else if (!person.Body.Walking) Leave(person);
        }
        var taken = People.Where(p => p.Spot != null).Select(p => p.Spot).ToHashSet();
        foreach (var spot in _spots.Where(s => !taken.Contains(s) && Suits(s, Within)).OrderBy(s => s.GlobalPosition.DistanceSquaredTo(me)))
        {
            var person = People.FirstOrDefault(p => p.Body.Parked);
            if (person == null) break;
            Vector3 at = spot.GlobalPosition;
            if (atOnce || Unseen(at)) { person.Body.Into(at, Facing(spot), spot.Does, spot.Seat); person.Spot = spot; continue; }
            // It would be seen: walks there from the nearest corner that isn't
            var from = _ways.Where(w => Unseen(w.GlobalPosition) && _clock - _used.GetValueOrDefault(w, -Between) >= Between).OrderBy(w => w.GlobalPosition.DistanceSquaredTo(at)).FirstOrDefault();
            if (from == null) continue;
            _used[from] = _clock;
            person.Body.Into(from.GlobalPosition, Facing(from), "stand", 0f);
            person.Spot = spot;
            person.Body.Go(Path(from.GlobalPosition, at), Facing(spot), spot.Does, spot.Seat);
        }
    }

    public TownSpot SpotAt(Vector3 global) => _spots.FirstOrDefault(s => s.GlobalPosition.DistanceTo(global) < 0.5f);

    private static Vector3 Facing(Node3D at) => -at.GlobalBasis.Z;

    // Someone covered in blood or mud comes close: whoever is on their feet steps back and keeps an eye on them
    public Func<bool> Shunned { get; set; }
    public const float ShunWithin = 2.2f, ShunStep = 1.6f;
    private bool Shun(Person person, Vector3 them)
    {
        Vector3 off = (person.Body.Place - them) with { Y = 0f };
        if (off.Length() > ShunWithin || person.Body.Walking || person.Spot is { Does: "sit" }) return false;
        off = off.LengthSquared() < 0.0001f ? Vector3.Forward : off.Normalized();
        person.Body.Go([person.Body.Place + off * ShunStep], -off, "stand", 0f);
        return true;
    }

    // From one corner to the next, not straight back
    private void Stroll(Person person)
    {
        if (person.Spot.Does != "walk" || person.Body.Walking) return;
        var here = person.Last ?? Nearest(person.Body.Place);
        var on = _next[here].Where(w => w.GlobalPosition.DistanceTo(person.Spot.GlobalPosition) < 45f).ToArray();
        if (on.Length == 0) return;
        var to = on[_dice.RandiRange(0, on.Length - 1)];
        person.Last = to;
        person.Body.Go([to.GlobalPosition], Facing(to), "stand", 0f);
    }

    private void Leave(Person person)
    {
        var hidden = _ways.Where(w => Unseen(w.GlobalPosition)).OrderBy(w => w.GlobalPosition.DistanceSquaredTo(person.Body.Place)).Take(3).ToArray();
        var away = (hidden.Length > 0 ? hidden[_dice.RandiRange(0, hidden.Length - 1)] : null)
            ?? _ways.MaxBy(w => w.GlobalPosition.DistanceSquaredTo(Around()));
        person.Body.Go(Path(person.Body.Place, away.GlobalPosition), Facing(away), "stand", 0f);
    }

    private void Run(float dt)
    {
        var fights = Fights().ToArray();
        _calm = fights.Length > 0 ? 0f : _calm + dt;
        foreach (var person in About)
        {
            Vector3 at = person.Body.Place;
            if (fights.Length > 0 && fights.Any(f => f.DistanceTo(at) < (person.Flees && !person.Body.Walking ? SafeAt : FleesFrom)) && (!person.Flees || !person.Body.Walking))
            {
                // To the corner that is furthest from it and not past it
                Vector3 fight = fights.MinBy(f => f.DistanceSquaredTo(at)), off = (at - fight).Normalized();
                var to = _ways.MaxBy(w => { Vector3 way = w.GlobalPosition - at; return Mathf.Min(w.GlobalPosition.DistanceTo(fight), 45f) - way.Length() * 0.3f + way.Normalized().Dot(off) * 20f; });
                var path = Path(at, to.GlobalPosition);
                // The nearest corner may lie toward it
                while (path.Count > 1 && (path[0] - at).Dot(off) < 0f && (path[1] - at).Dot(off) > 0f) path.RemoveAt(0);
                person.Body.Go(path, off, "stand", 0f, true);
                (person.Flees, person.Last) = (true, null);
            }
            else if (person.Flees && _calm > CalmsAfter)
            {
                person.Flees = false;
                if (person.Spot is { } spot) person.Body.Go(Path(at, spot.GlobalPosition), Facing(spot), spot.Does, spot.Seat);
            }
        }
    }

    private TownWay Nearest(Vector3 at) => _ways.MinBy(w => w.GlobalPosition.DistanceSquaredTo(at));

    // By the corners, the fewest metres. The last of it straight to the spot
    public List<Vector3> Path(Vector3 from, Vector3 to)
    {
        TownWay start = Nearest(from), end = Nearest(to);
        var far = new Dictionary<TownWay, float> { [start] = 0f };
        var before = new Dictionary<TownWay, TownWay>();
        var open = new List<TownWay> { start };
        while (open.Count > 0)
        {
            var at = open.MinBy(w => far[w]);
            if (at == end) break;
            open.Remove(at);
            foreach (var next in _next[at])
            {
                float there = far[at] + at.GlobalPosition.DistanceTo(next.GlobalPosition);
                if (far.TryGetValue(next, out float was) && was <= there) continue;
                (far[next], before[next]) = (there, at);
                if (!open.Contains(next)) open.Add(next);
            }
        }
        var path = new List<Vector3> { to, end.GlobalPosition };
        for (var at = end; before.TryGetValue(at, out at);) path.Add(at.GlobalPosition);
        path.Reverse();
        return path;
    }

    // Out of the picture, or behind something, a whole person of it
    public bool Unseen(Vector3 feet)
    {
        if (GetViewport().GetCamera3D() is not { } camera) return true;
        Vector3 eye = camera.GlobalPosition;
        if (eye.DistanceTo(feet) < Unnoticed) return false;
        Vector3 right = camera.GlobalBasis.X * 0.7f;
        Vector3[] parts = [feet + Vector3.Up * 0.1f, feet + Vector3.Up, feet + Vector3.Up * 1.9f, feet + Vector3.Up + right, feet + Vector3.Up - right];
        if (!parts.Any(camera.IsPositionInFrustum)) return true;
        var space = GetWorld3D().DirectSpaceState;
        _sight.From = eye;
        foreach (var part in parts)
        {
            _sight.To = part;
            using var hit = space.IntersectRay(_sight);
            if (hit.Count == 0 || hit["position"].AsVector3().DistanceTo(part) <= 0.5f) return false;
        }
        return true;
    }
    private readonly PhysicsRayQueryParameters3D _sight = new() { CollisionMask = 1 };      // kept, not made anew each time

}

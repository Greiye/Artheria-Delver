using System;
using System.Collections.Generic;
using Godot;

namespace BuildingModule;

// What holds what up in a building. Every block, piece and thing is a part here, and knows which others it touches. How far it is
// from support counts only sideways and hanging steps: standing on something costs nothing. A part falls when that way has grown
// both longer than Span and clearly longer than it was as built, so nothing falls for how it was designed. Whatever hung in the
// air from the start stays there.
// Weight goes down the same way: a part carries itself and all that stands on it. When a pillar goes, what it carried moves to others, and
// one that now carries more than it can is crushed in turn. Only what stood on the lost parts, and what takes it over, is worked out again.
// Plain data without nodes: it is worked out once, off the main thread, at the first blow.
internal sealed class BuildingFrame
{
    public const float Span = 4f, Slack = 2f;       // m
    private const float Touch = 0.03f, Edge = 0.1f, Room = 1f;

    // Blocks hold up everything. Things (props and baked furniture) only other things, lines nothing
    public enum Kind : byte { Block, Thing, Line }

    // Box only if it is not a block of a grid: those are many, and made again when they fall
    public readonly record struct Part(Vector3I Key, Kind Kind, int Look, Vector3I Cell, BuildingBox Box);

    public readonly Part[] Parts;
    private readonly Aabb[] _bounds;
    private readonly int[] _nearFrom, _near;            // those that part i touches are _near[_nearFrom[i].._nearFrom[i + 1]]
    private readonly float[] _was, _now;
    private readonly float[] _weight, _bears, _load;    // tonnes: its own, the most it can carry, and what it carries, itself included
    private readonly int[] _on;             // which part it stands on or hangs from, -1 for the ground
    private readonly bool[] _gone, _tilted;
    private readonly Dictionary<Vector3I, int> _byKey;
    private readonly PriorityQueue<int, float> _queue = new();

    // Tonnes a m3 weighs, and tonnes a m2 of it can carry
    private static readonly Dictionary<string, (float Weight, float Bears)> Materials = new()
    {
        ["thatch"] = (0.2f, 8f), ["plaster"] = (1f, 40f), ["wood"] = (0.6f, 60f), ["core"] = (0.7f, 80f), ["brick"] = (1.8f, 80f), ["stone"] = (2.3f, 100f), ["marble"] = (2.6f, 120f), ["iron"] = (4f, 400f),
    };
    private const float Spare = 1.4f;         // times what it carried as built, that anything can carry

    // Everything a building is made of, each with its box: only kept for the pieces
    public BuildingFrame(int most, IEnumerable<(Part Part, BuildingBox Box)> parts)
    {
        var list = new List<Part>(most);
        var bounds = new List<Aabb>(most);
        var (weight, bears) = (new List<float>(most), new List<float>(most));
        foreach (var (part, box) in parts)
        {
            Aabb around = box.At * new Aabb(box.Size * -0.5f, box.Size);
            var (heavy, strong) = Materials.GetValueOrDefault(box.Material, (2.3f, 100f));
            list.Add(part);
            bounds.Add(around);
            weight.Add(part.Kind == Kind.Block ? box.Size.X * box.Size.Y * box.Size.Z * heavy : 0.02f);
            bears.Add(part.Kind == Kind.Block ? around.Size.X * around.Size.Z * strong : float.PositiveInfinity);
        }
        (Parts, _bounds, _weight, _bears) = (list.ToArray(), bounds.ToArray(), weight.ToArray(), bears.ToArray());
        int n = Parts.Length;
        (_was, _now, _on, _gone, _tilted, _load, _byKey) = (new float[n], new float[n], new int[n], new bool[n], new bool[n], new float[n], new(n));
        var rooms = new Dictionary<Vector3I, int>(n);
        var others = new List<(int Part, int Next)>(n * 2);        // the parts of a room, as a chain
        var first = new Vector3I[n];
        var pairs = new List<(int, int)>(n * 6);
        _nearFrom = new int[n + 1];
        for (int i = 0; i < n; i++)
        {
            _byKey.TryAdd(Parts[i].Key, i);
            _now[i] = float.PositiveInfinity;
            _on[i] = -1;
            _tilted[i] = Parts[i].Box is { } box && !Straight(box.At.Basis);
            var (from, to) = Rooms(_bounds[i]);
            first[i] = from;
            for (int x = from.X; x <= to.X; x++) for (int y = from.Y; y <= to.Y; y++) for (int z = from.Z; z <= to.Z; z++)
            {
                var room = new Vector3I(x, y, z);
                int chain = rooms.GetValueOrDefault(room, -1);
                rooms[room] = others.Count;
                others.Add((i, chain));
                for (; chain >= 0; chain = others[chain].Next)
                {
                    int j = others[chain].Part;
                    // Two that share several rooms are looked at in the first one only
                    if (!Touching(i, j) || first[j].Max(from) != room) continue;
                    pairs.Add((i, j));
                    _nearFrom[i + 1]++;
                    _nearFrom[j + 1]++;
                }
            }
        }
        for (int i = 0; i < n; i++) _nearFrom[i + 1] += _nearFrom[i];
        _near = new int[pairs.Count * 2];
        var filled = new int[n];
        foreach (var (i, j) in pairs)
        {
            _near[_nearFrom[i] + filled[i]++] = j;
            _near[_nearFrom[j] + filled[j]++] = i;
        }
        for (int i = 0; i < n; i++) if (_bounds[i].Position.Y < 0.06f) Reach(i, 0f, -1);
        Spread();
        foreach (var kind in new[] { Kind.Block, Kind.Thing, Kind.Line })
        {
            for (int i = 0; i < n; i++) if (Parts[i].Kind == kind && float.IsInfinity(_now[i])) Reach(i, 0f, -1);
            Spread();
        }
        Array.Copy(_now, _was, n);
        for (int i = 0; i < n; i++) Carry(i, _weight[i]);
        for (int i = 0; i < n; i++) _bears[i] = Mathf.Max(_bears[i], _load[i] * Spare);
    }

    private ReadOnlySpan<int> Near(int part) => _near.AsSpan(_nearFrom[part], _nearFrom[part + 1] - _nearFrom[part]);

    // Puts weight on a part, and on all that carry it
    private void Carry(int part, float weight)
    {
        for (; part >= 0; part = _on[part]) _load[part] += weight;
    }

    private static (Vector3I From, Vector3I To) Rooms(Aabb box) => ((Vector3I)((box.Position - Vector3.One * Touch) / Room).Floor(), (Vector3I)((box.End + Vector3.One * Touch) / Room).Floor());

    // Along a side or an edge, as the rows of a stepped roof do, not just at a corner
    private bool Touching(int a, int b)
    {
        Vector3 over = _bounds[a].End.Min(_bounds[b].End) - _bounds[a].Position.Max(_bounds[b].Position) + Vector3.One * Touch * 2f;
        if (over.X <= 0f || over.Y <= 0f || over.Z <= 0f) return false;
        if (Parts[a].Kind != Kind.Block || Parts[b].Kind != Kind.Block) return true;
        if (!_tilted[a] && !_tilted[b]) return over.X > Edge || over.Y > Edge || over.Z > Edge;
        return Meet(Square(a), Square(b));
    }

    private BuildingBox Square(int part) => Parts[part].Box ?? new(new(Basis.Identity, _bounds[part].GetCenter()), _bounds[part].Size, default, default, "", "");

    private static bool Straight(Basis basis)
    {
        for (int i = 0; i < 3; i++) if (basis[i].Abs()[(int)basis[i].Abs().MaxAxisIndex()] < 0.9999f) return false;
        return true;
    }

    // Two boxes at any angle: they are apart if they are along one of these lines
    private static bool Meet(BuildingBox a, BuildingBox b)
    {
        Vector3 apart = b.At.Origin - a.At.Origin, ha = a.Size * 0.5f + Vector3.One * Touch, hb = b.Size * 0.5f + Vector3.One * Touch;
        bool Apart(Vector3 line)
        {
            if (line.LengthSquared() < 1e-6f) return false;
            float reach = 0f;
            for (int i = 0; i < 3; i++) reach += ha[i] * Mathf.Abs(a.At.Basis[i].Dot(line)) + hb[i] * Mathf.Abs(b.At.Basis[i].Dot(line));
            return Mathf.Abs(apart.Dot(line)) > reach;
        }
        for (int i = 0; i < 3; i++)
        {
            if (Apart(a.At.Basis[i]) || Apart(b.At.Basis[i])) return false;
            for (int j = 0; j < 3; j++) if (Apart(a.At.Basis[i].Cross(b.At.Basis[j]))) return false;
        }
        return true;
    }

    private void Reach(int part, float far, int on)
    {
        if (far >= _now[part]) return;
        (_now[part], _on[part]) = (far, on);
        _queue.Enqueue(part, far);
    }

    private void Spread()
    {
        while (_queue.TryDequeue(out int part, out float far))
        {
            if (far > _now[part]) continue;
            foreach (int next in Near(part)) if (!_gone[next]) Reach(next, far + Step(part, next), part);
        }
    }

    // How much further from support `next` is for being held by `by`
    private float Step(int by, int next)
    {
        var (holder, held) = (Parts[by].Kind, Parts[next].Kind);
        if (holder == Kind.Line || holder == Kind.Thing && held != Kind.Thing) return float.PositiveInfinity;
        if (held != Kind.Block) return 0.01f;
        Vector3 way = _bounds[next].GetCenter() - _bounds[by].GetCenter();
        float far = way.Length(), aside = new Vector2(way.X, way.Z).Length();
        return way.Y <= far * 0.5f ? far : Over(by, next) ? 0f : aside;
    }

    // Whether the upper one rests on the lower, rather than only on its edge
    private bool Over(int low, int high)
    {
        Vector3 over = _bounds[low].End.Min(_bounds[high].End) - _bounds[low].Position.Max(_bounds[high].Position);
        return over.X > 0.02f && over.Z > 0.02f;
    }

    // Takes parts away, and returns those that come down for it: one list for each lump that hangs together. Crushed are those that
    // now carry more than they can. They still stand: they are for the caller to take away next, a moment later
    public List<List<Part>> Remove(IEnumerable<Vector3I> keys, List<Part> crushed)
    {
        var next = new List<int>();
        foreach (var key in keys) if (_byKey.TryGetValue(key, out int i) && !_gone[i]) { _gone[i] = true; next.Add(i); }
        var fell = new HashSet<int>();
        var strained = new HashSet<int>();
        while (next.Count > 0)
        {
            // What they carried is off those below them
            foreach (int part in next)
                if (_on[part] >= 0 && !_gone[_on[part]]) Carry(_on[part], -_load[part]);
            // Everything that stood on them, however far up, has to find another way
            var lost = new List<int>();
            for (int at = 0; at < next.Count + lost.Count; at++)
            {
                int part = at < next.Count ? next[at] : lost[at - next.Count];
                foreach (int other in Near(part))
                {
                    if (_gone[other] || _on[other] != part || float.IsInfinity(_now[other])) continue;
                    (_now[other], _load[other]) = (float.PositiveInfinity, 0f);
                    lost.Add(other);
                }
            }
            foreach (int part in lost) _on[part] = -1;
            foreach (int part in lost)
                foreach (int other in Near(part))
                    if (!_gone[other] && !float.IsInfinity(_now[other])) Reach(part, _now[other] + Step(other, part), other);
            Spread();
            next.Clear();
            foreach (int part in lost)
            {
                Carry(part, _weight[part]);
                if (_now[part] > Span && _now[part] > _was[part] + Slack) { _gone[part] = true; fell.Add(part); next.Add(part); }
                strained.Add(part);
            }
        }
        // Whoever has got more to carry is one of these or below them
        var seen = new HashSet<int>();
        foreach (int from in strained)
            for (int part = from; part >= 0 && seen.Add(part); part = _on[part])
                if (!_gone[part] && _load[part] > _bears[part]) crushed.Add(Parts[part]);
        var lumps = new List<List<Part>>();
        var stack = new Stack<int>();
        foreach (int first in fell)
        {
            if (_now[first] < 0f) continue;
            var lump = new List<Part>();
            _now[first] = -1f;                  // counted
            stack.Push(first);
            while (stack.TryPop(out int part))
            {
                lump.Add(Parts[part]);
                foreach (int other in Near(part)) if (_now[other] >= 0f && fell.Contains(other)) { _now[other] = -1f; stack.Push(other); }
            }
            lumps.Add(lump);
        }
        return lumps;
    }

    // Tonnes on the part with this key, and how many it can take
    public (float Load, float Most) LoadOf(Vector3I key) => _byKey.TryGetValue(key, out int i) && !_gone[i] ? (_load[i], _bears[i]) : default;
}

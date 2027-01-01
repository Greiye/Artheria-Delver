using System;
using System.Collections.Generic;
using System.Linq;

namespace SkillTree;

// Where the tree's nodes stand and which ways lead from one to the next. The directional attack in the middle with what improves it, the attributes round that,
// and outside them the disciplines side by side, each in clusters on three roads that go all the way round. A cluster is a few skills with their gains beside
// them in a ring, and a big skill in its middle. All of it is worked out, so whatever is added or left out finds its place.
public sealed class SkillTreeLayout
{
    public LinkDef[] Links { get; }
    public ClusterDef[] Clusters { get; }

    private const float Core = 215f, Hub = 520f, Inner = 850f, Road = 1180f, Gap = 440f;       // how far out: the core's gains, the attributes, their road, the first of the three
    private const float Beside = 64f, Stalk = 60f;                                              // between neighbours on a ring, and from the road to it
    private const int Roads = 3, PerWedge = 36;

    private readonly List<LinkDef> _links = new();
    private readonly List<ClusterDef> _clusters = new();
    private readonly ILookup<string, NodeDef> _gains;

    public SkillTreeLayout(DisciplineDef[] disciplines, NodeDef[] gains, NodeDef[] attributes)
    {
        _gains = gains.ToLookup(g => g.For);
        var spare = Alternate(attributes);

        // Which skills share a cluster: one wedge of the wheel has one on each road, and a big discipline two wedges
        var plots = new List<(string Discipline, List<NodeDef> Skills)[]>();
        // A few skills with nothing to improve in them, like a language, stay together, and three of a kind share a wedge: one on each road
        bool Small(DisciplineDef d) => d.Nodes.Length <= 8 && d.Nodes.All(n => !_gains[n.Id].Any());
        foreach (var d in disciplines.Where(d => !Small(d)))
        {
            int all = d.Nodes.Sum(n => 1 + _gains[n.Id].Count()), wedges = Math.Max(1, (int)MathF.Round(all / (float)PerWedge));
            // What is learned in turn stands in that order, a level or two on each road
            var parts = d.Nodes.Any(n => n.InTurn) ? [d.Nodes[..7].ToList(), d.Nodes[7..13].ToList(), d.Nodes[13..].ToList()] : Share(d.Nodes, wedges * Roads);
            for (int w = 0; w < wedges; w++) plots.Add([.. Enumerable.Range(0, Roads).Select(r => (d.Name, parts[r * wedges + w]))]);
        }

        foreach (var three in disciplines.Where(Small).GroupBy(d => d.Type).SelectMany(t => t.Chunk(Roads)))
            plots.Add([.. Enumerable.Range(0, Roads).Select(r => r < three.Length ? (three[r].Name, three[r].Nodes.ToList()) : (three[0].Name, new List<NodeDef>()))]);

        // The three roads
        float turn = MathF.Tau / plots.Count, start = -MathF.PI / 2f + turn / 2f;
        NodeDef[,] stops = new NodeDef[Roads, plots.Count], outer = new NodeDef[Roads, plots.Count];
        for (int r = 0; r < Roads; r++)
            for (int w = 0; w < plots.Count; w++)
            {
                var (name, skills) = plots[w][r];
                float angle = start + w * turn, far = Road + r * Gap;
                // The stop on the road improves the skill that the cluster begins with. Where there is nothing to improve it is an attribute
                var first = skills.FirstOrDefault(s => s.Kind != NodeKind.Major && _gains[s.Id].Any()) ?? skills.FirstOrDefault(s => _gains[s.Id].Any());
                var stop = first == null ? spare.Dequeue() : _gains[first.Id].First();
                Put(stop, angle, far);
                stops[r, w] = stop;
                outer[r, w] = Cluster(name, skills, first, stop, angle, far);
            }
        for (int r = 0; r < Roads; r++)
            for (int w = 0; w < plots.Count; w++)
            {
                _links.Add(new(stops[r, w], stops[r, (w + 1) % plots.Count], (0f, 0f)));
                if (r + 1 < Roads && w % 3 != r) _links.Add(new(outer[r, w], stops[r + 1, w]));        // on through a cluster to the next road, though not everywhere
            }

        // The middle: what improves the directional attack, then a cluster for each attribute and the road round them
        var core = SkillTreeData.Core.Root;
        // The four different ones in turn, so that no two of a kind stand together
        var steered = _gains[core.Id].GroupBy(g => g.Gain).SelectMany(g => g.Select((n, i) => (n, i))).OrderBy(t => t.i).Select(t => t.n).ToArray();
        for (int i = 0; i < steered.Length; i++)
        {
            var n = steered[i];
            Put(n, -MathF.PI / 2f + (i + 0.5f) * MathF.Tau / steered.Length, Core);
            _links.Add(new(core, n));
        }
        for (int i = 0; i < steered.Length; i++) _links.Add(new(steered[i], steered[(i + 1) % steered.Length], (0f, 0f)));

        var left = spare.GroupBy(a => a.For).ToArray();
        var ring = new List<NodeDef>();
        for (int k = 0; k < left.Length; k++)
        {
            var own = left[k].ToArray();
            float angle = -MathF.PI / 2f + (k + 0.5f) * MathF.Tau / left.Length, step = MathF.Tau / left.Length / 3f;
            for (int i = 0; i < 3; i++) { Put(own[i], angle + (i - 1) * step, Inner); ring.Add(own[i]); }
            var round = own[3..^1];
            var (x, y) = At(angle, Hub);
            float radius = Around(round.Length);
            for (int i = 0; i < round.Length; i++) (round[i].X, round[i].Y) = Off(x, y, angle + i * MathF.Tau / round.Length, radius);
            (own[^1].X, own[^1].Y) = (x, y);
            Ring(round, (x, y));
            _links.Add(new(own[^1], round[0]));
            _links.Add(new(own[^1], round[round.Length / 2]));
            _links.Add(new(own[1], round[0]));
            var near = round.OrderBy(Out).First();
            _links.Add(new(near, steered.MinBy(s => Apart(s, near))));
            _clusters.Add(new(SkillTreeData.Attributes.Name, x, y, radius, [.. round, own[^1]]));
        }
        for (int i = 0; i < ring.Count; i++) _links.Add(new(ring[i], ring[(i + 1) % ring.Count], (0f, 0f)));
        for (int w = 0; w < plots.Count; w += 2) _links.Add(new(ring.MinBy(n => Apart(n, stops[0, w])), stops[0, w]));

        Links = [.. _links];
        Clusters = [.. _clusters];
    }

    // One of each attribute in turn, so the roads take as many of every kind
    private static Queue<NodeDef> Alternate(NodeDef[] attributes) => new(attributes.GroupBy(a => a.For).SelectMany(g => g.Select((a, i) => (a, i))).OrderBy(t => t.i).Select(t => t.a));

    // As many skills with their gains in each part as in the next, big ones apart, and the first of them on the nearest road
    private List<NodeDef>[] Share(NodeDef[] skills, int parts)
    {
        var all = Enumerable.Range(0, parts).Select(_ => new List<NodeDef>()).ToArray();
        int Size(List<NodeDef> part) => part.Sum(n => 1 + _gains[n.Id].Count());
        all[0].Add(skills[0]);
        foreach (var big in skills.Skip(1).Where(n => n.Kind == NodeKind.Major)) all.MinBy(p => (p.Count(n => n.Kind == NodeKind.Major), Size(p))).Add(big);
        foreach (var n in skills.Skip(1).Where(n => n.Kind != NodeKind.Major).OrderByDescending(n => _gains[n.Id].Count())) all.MinBy(Size).Add(n);
        return all;
    }

    // Gives its outermost node
    private NodeDef Cluster(string name, List<NodeDef> skills, NodeDef first, NodeDef stop, float angle, float far)
    {
        if (skills.Count == 0) return stop;
        var middle = skills.Count > 1 ? skills.FirstOrDefault(n => n.Kind == NodeKind.Major && n != first) : null;
        first ??= skills.First(n => n != middle);
        var spokes = new List<NodeDef>();
        // Round the ring: the first skill and its gains, then each other between its own
        var round = new List<NodeDef> { first };
        round.AddRange(_gains[first.Id].Where(g => g != stop));
        foreach (var n in skills.Where(n => n != first))
        {
            var own = _gains[n.Id].ToArray();
            if (n == middle) { round.AddRange(own); spokes.AddRange(own); continue; }
            round.AddRange(own[..(own.Length / 2)]);
            round.Add(n);
            round.AddRange(own[(own.Length / 2)..]);
        }
        float radius = Around(round.Count), toward = angle + MathF.PI;
        var (x, y) = At(angle, far + Stalk + radius);
        for (int i = 0; i < round.Count; i++) (round[i].X, round[i].Y) = Off(x, y, toward + i * MathF.Tau / round.Count, radius);
        _links.Add(new(stop, first));
        if (middle != null)
        {
            (middle.X, middle.Y) = (x, y);
            foreach (var n in spokes.DefaultIfEmpty(round[round.Count / 2])) _links.Add(new(middle, n));
        }
        if (round.Count > 2) Ring(round, (x, y));
        else if (round.Count == 2 && middle == null) _links.Add(new(round[0], round[1]));
        else if (round.Count == 2) foreach (var n in round) if (!_links.Exists(l => l.From == middle && l.To == n)) _links.Add(new(middle, n));
        _clusters.Add(new(name, x, y, radius, [.. round, .. middle == null ? [] : new[] { middle }]));
        return round.MaxBy(Out);
    }

    // Closed or open on one side, round or with corners, by what stands in it
    private void Ring(IList<NodeDef> round, (float X, float Y) middle)
    {
        int look = round.Count + (round[0].Name.Length % 3);
        for (int i = 0; i < round.Count; i++)
            if (look % 4 != 3 || i != round.Count / 2 || round.Count < 6) _links.Add(new(round[i], round[(i + 1) % round.Count], look % 3 == 0 ? null : middle));
    }

    private static float Around(int count) => count <= 2 ? Beside : Math.Max(Beside + 4f, Beside / (2f * MathF.Sin(MathF.PI / count)));
    private static (float, float) At(float angle, float far) => (MathF.Cos(angle) * far, MathF.Sin(angle) * far);
    private static (float, float) Off(float x, float y, float angle, float far) => (x + MathF.Cos(angle) * far, y + MathF.Sin(angle) * far);
    private static void Put(NodeDef n, float angle, float far) => (n.X, n.Y) = At(angle, far);
    private static float Out(NodeDef n) => MathF.Sqrt(n.X * n.X + n.Y * n.Y);
    private static float Apart(NodeDef a, NodeDef b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}

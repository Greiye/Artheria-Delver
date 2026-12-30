using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// Where an agent stands round the target, in degrees from where that faces
public sealed record Stand(string Id, double Angle);

// Where it should be: "front", "back" or "side", at what angle, and in which row
public sealed record RingPlace(string Role, double Angle, int Row);

// Places round a target, so a group surrounds it instead of heaping up on one side: one holds the front, one works round to the back, the
// rest spread along both sides. When somebody leaves, the next call closes the gap.
//
// Config: { perSide, sticky }. A side takes `perSide` agents (2, which leaves 60 degrees between neighbours); more stand in a second row.
// `sticky` is how many degrees worse the holder of the front or back may be before another takes over (45).
//
// Angles are degrees from where the target faces: 0 is ahead of it, 180 behind, and one way round is positive, the other negative.
public sealed class Ring
{
    private readonly Mind _mind;
    private readonly double _perSide, _sticky;
    private OrderedDictionary<string, Roles> _targets = new();

    public Ring(JsonObject config = null, Mind mind = null) =>
        (_mind, _perSide, _sticky) = (mind ?? Mind.Neutral, Math.Max(1, Data.Number(config, "perSide", 2)), Data.Number(config, "sticky", 45));

    // Name everyone who is on this target, and where each stands now
    public IReadOnlyDictionary<string, RingPlace> Place(string target, IEnumerable<Stand> agents)
    {
        if (!_targets.TryGetValue(target, out var roles)) _targets[target] = roles = NewRoles();
        var pool = agents.Select(a => new Stand(a.Id, Wrap(a.Angle))).OrderBy(a => a.Angle).ThenBy(a => a.Id, StringComparer.Ordinal).ToList();
        var held = roles.Assign(pool.Select(a => new Candidate(a.Id, new() { ["front"] = 180 - Math.Abs(a.Angle), ["back"] = Math.Abs(a.Angle) })),
            new Dictionary<string, double> { ["back"] = pool.Count > 1 ? 1 : 0 });
        var places = new Dictionary<string, RingPlace>();
        var rest = new List<Stand>();
        foreach (var a in pool)
            if (held[a.Id] == "side") rest.Add(a);
            else places[a.Id] = new(held[a.Id], held[a.Id] == "front" ? 0 : a.Angle < 0 ? -180 : 180, 0);
        // Half on either side, as they already stand. The odd one out goes to the side it is on
        int left = rest.Count / 2;
        if (rest.Count % 2 == 1 && rest[left].Angle < 0) left++;
        Spread(rest.Take(left).Reverse().ToList(), -1, places);
        Spread(rest.Skip(left).ToList(), 1, places);
        return places;
    }

    // Nobody is on this target any more
    public void Forget(string target) => _targets.Remove(target);

    // From front to back along one side
    private void Spread(List<Stand> side, int sign, Dictionary<string, RingPlace> places)
    {
        var first = side.Count <= _perSide ? side : side.Where((_, i) => i % 2 == 0).Take((int)_perSide).ToList();
        var rows = new[] { first, side.Except(first).ToList() };
        for (int r = 0; r < 2; r++)
            for (int i = 0; i < rows[r].Count; i++) places[rows[r][i].Id] = new("side", sign * 180.0 * (i + 1) / (rows[r].Count + 1), r);
    }

    private Roles NewRoles() => new(new() { ["slots"] = new JsonArray(new JsonObject { ["role"] = "front", ["max"] = 1.0 }, new JsonObject { ["role"] = "back", ["max"] = 1.0 }), ["fallback"] = "side", ["sticky"] = _sticky }, _mind);

    private static double Wrap(double a) => double.IsFinite(a) ? ((a + 180) % 360 + 360) % 360 - 180 : 0;

    public JsonObject ToJson() => new() { ["targets"] = Data.Map(_targets, r => r.ToJson()) };

    public void Restore(JsonNode d)
    {
        _targets = new();
        var targets = Data.Object(d, "targets");
        foreach (var (target, _) in targets)
        {
            var roles = NewRoles();
            roles.Restore(Data.Object(targets, target));
            _targets[target] = roles;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// How worn the things its owner carries are, by the item's id: 1 is as new, 0 as bad as it gets. Nothing ever breaks:
// a dull edge cuts a little less and worn armor stops a little less, until they are seen to. Whoever has none (Combatant.Wear) wears nothing out.
public sealed class Wear
{
    public static bool On { get; set; } = true;
    public const float PerCut = 0.004f, PerBlock = 0.006f, PerWall = 0.012f;    // off an edge: a cut that lands, one that steel stops, one into stone
    public const float PerBlow = 0.01f;         // off a piece of armor for a blow that lands on it
    public const float Dull = 0.8f;             // the share of its damage a wholly dull edge still does
    public const float Worn = 0.75f;            // the share of what it stopped that wholly worn armor still stops
    public const float Tells = 0.5f;            // below this its owner is told, once

    private readonly Dictionary<string, float> _left = new();
    public event Action<string> Low;            // that one has just gone under Tells

    public float Of(string id) => On && id != null && _left.TryGetValue(id, out float left) ? left : 1f;
    public bool Any => On && _left.Values.Any(left => left < 0.995f);
    public IEnumerable<(string Id, float Left)> All => _left.Select(one => (one.Key, one.Value));

    public void Use(string id, float by)
    {
        if (!On || id == null || by <= 0f) return;
        float was = Of(id), now = _left[id] = Mathf.Max(0f, was - by);
        if (was >= Tells && now < Tells) Low?.Invoke(id);
    }

    public float Edge(string id) => Mathf.Lerp(Dull, 1f, Of(id));
    // What gets through a piece that lets that share through when new
    public float Through(string id, float share) => 1f - (1f - share) * Mathf.Lerp(Worn, 1f, Of(id));
    public void Mend() => _left.Clear();
}

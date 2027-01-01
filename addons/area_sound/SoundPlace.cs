using System;
using System.Collections.Generic;
using Godot;

namespace AreaSound;

// What a place sounds like. Bed: what is always there, looped. Music: pieces that fit it, one of them played now and then; none is a place without music.
// Echo: 0 is out in the open, 1 a great cave. The name tells places apart, so the same field by day and by night is two.
public sealed record SoundPlace(string Name, string Bed = null, float BedDb = 0f, float Echo = 0f, params string[] Music);

// A box put there by hand, standing on this node, that says what the place inside sounds like now. Where two overlap the smaller one is meant
public partial class SoundArea : Node3D
{
    private static readonly List<SoundArea> All = new();

    public Vector3 Size { get; init; }
    public float Below { get; init; } = 2f;                 // how far under the node it reaches, m
    public Func<SoundPlace> Sounds { get; init; }           // null from it is as if the box weren't there

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public static SoundPlace At(Vector3 at)
    {
        SoundPlace found = null;
        float least = float.MaxValue;
        foreach (var area in All)
        {
            Vector3 off = at - area.GlobalPosition;
            float room = area.Size.X * area.Size.Y * area.Size.Z;
            if (room >= least || Mathf.Abs(off.X) > area.Size.X * 0.5f || Mathf.Abs(off.Z) > area.Size.Z * 0.5f || off.Y < -area.Below || off.Y > area.Size.Y) continue;
            if (area.Sounds() is { } sounds) (found, least) = (sounds, room);
        }
        return found;
    }
}

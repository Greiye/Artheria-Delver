using System;
using System.Collections.Generic;
using Godot;

namespace Swimming;

// The water at a point. Surface: how high it stands there, world metres. Slow: the share of walking speed left to whoever wades in it.
// Flow: where it carries things, m/s. Dive: whether one can swim down into it; nobody dives in lava.
public readonly record struct WaterSample(float Surface, float Slow, Vector3 Flow, bool Dive = true);

// The one place that knows where there is water. Whatever has some adds a source and takes it away again when it goes.
public static class Waters
{
    private static readonly List<Func<Vector3, WaterSample?>> Sources = new();

    public static void Add(Func<Vector3, WaterSample?> source) { if (!Sources.Contains(source)) Sources.Add(source); }
    public static void Remove(Func<Vector3, WaterSample?> source) => Sources.Remove(source);

    // Null where it is dry
    public static WaterSample? At(Vector3 point)
    {
        foreach (var source in Sources) if (source(point) is { } sample) return sample;
        return null;
    }
}

// A box of water, for hand-built places. The surface can be over the roof: a flooded tunnel is one with no air in it
public sealed record WaterBox(Aabb Room, float Surface, Vector3 Flow = default)
{
    public WaterSample? At(Vector3 point) => point.Y < Surface && Room.HasPoint(point) ? new(Surface, 0.55f, Flow) : null;
}

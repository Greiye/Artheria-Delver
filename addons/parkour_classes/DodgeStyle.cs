using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

public enum DodgeShape { Slip, Under, Back, Aside }

// One way out of a cut's way. Right is +1. Lean is how far the upper body goes at its furthest, Step metres of footwork the way Way points
public readonly record struct DodgeTry(DodgeShape Shape, float Side, BodyLean Lean, Vector3 Way, float Step, float Cost);

// How a fighting style gets out of the way of a blade: what it tries, the ones it likes best costing least. Which one it is then is up to the
// blade (ClassController.DodgeBlade): the cheapest that this very cut misses by Margin.
public sealed class DodgeStyle
{
    public float Margin { get; private init; }              // metres of air left between the blade and the skin
    public float Rise { get; private init; }                // seconds the quickest one takes to get there
    public float Back { get; private init; }                // seconds to come back out of the lean
    public delegate IEnumerable<DodgeTry> Ways(float apart, Vector3 ahead);
    public Ways Tries { get; private init; }

    // As little as it takes, and hands still in range: the head and shoulders off the line of a thrust or a cut from above, under a flat one,
    // back from the rest
    public static readonly DodgeStyle Boxer = new() { Margin = 0.03f, Rise = 0.09f, Back = 0.26f, Tries = Boxing };
    // Off the line on the feet, upright, with air to spare, and about a kick away at the end of it
    public static readonly DodgeStyle Taekwondo = new() { Margin = 0.15f, Rise = 0.2f, Back = 0.1f, Tries = Stepping };

    private const float KickAway = 1.4f;

    private static IEnumerable<DodgeTry> Boxing(float apart, Vector3 ahead)
    {
        Vector3 right = ahead.Cross(Vector3.Up);
        foreach (float side in Sides)
        {
            foreach (float much in Shares)
                for (float step = 0f; step < 0.41f; step += 0.08f)
                    yield return new(DodgeShape.Slip, side, new BodyLean(0.66f * side, 0.22f, 0.7f * side, 0.12f) * much, right * side, step, 0.4f * much + step);
            foreach (float sink in Sinks)
                yield return new(DodgeShape.Under, side, new BodyLean(0.22f * side, 0.62f, 0.2f * side, sink), right * side, 0f, 0.35f + sink);
        }
        foreach (float much in Shares)
            for (float step = 0f; step < 0.71f; step += 0.1f)
                yield return new(DodgeShape.Back, 0f, new BodyLean(0f, -0.42f, 0f, 0.05f) * much, -ahead, step, 0.35f + 0.4f * much + step);
    }

    private static IEnumerable<DodgeTry> Stepping(float apart, Vector3 ahead)
    {
        foreach (float side in Sides)
            for (int turn = 0; turn <= 90; turn += 15)
            {
                Vector3 way = ahead.Rotated(Vector3.Up, -side * Mathf.DegToRad(90f + turn));
                for (float step = 0.7f; step < 1.31f; step += 0.1f)
                    yield return new(DodgeShape.Aside, turn == 90 ? 0f : side, default, way, step, step + turn / 180f + 0.5f * Mathf.Abs((way * step - ahead * apart).Length() - KickAway));
            }
    }

    private static readonly float[] Sides = [1f, -1f], Shares = [0.55f, 0.7f, 0.85f, 1f], Sinks = [0.22f, 0.3f, 0.38f, 0.46f];
}

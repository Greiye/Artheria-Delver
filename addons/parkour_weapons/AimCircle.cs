using Godot;

namespace ParkourWeapons;

// Where a shot may land, drawn at its true size: a circle, or a dot when it can only land on the point aimed at.
// Or something building up, as a ring that fills from the top.
public partial class AimCircle : Control
{
    public float Radius { get; private set; }       // pixels. 0 is the dot
    public Vector2 At { get; private set; }
    public float Fill { get; private set; } = -1f;  // 0 to 1. Below 0 it is only a circle

    private static readonly Color Line = new(1f, 1f, 1f, 0.8f), Edge = new(0f, 0f, 0f, 0.35f), Full = new(1f, 0.78f, 0.25f);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    // Redrawn only when it has changed by enough to see
    public void Set(Vector2 at, float radius)
    {
        if (At.DistanceSquaredTo(at) < 0.06f && Mathf.Abs(Radius - radius) < 0.25f && (radius > 0f) == (Radius > 0f)) return;
        (At, Radius) = (at, radius);
        QueueRedraw();
    }

    public void Set(Vector2 at, float radius, float fill)
    {
        if (Mathf.Abs(Fill - fill) > 0.004f || fill >= 1f != Fill >= 1f) { Fill = fill; QueueRedraw(); }
        Set(at, radius);
    }

    public override void _Draw()
    {
        if (Radius <= 0f) { DrawRect(new Rect2(At - Vector2.One * 2f, Vector2.One * 4f), Line); return; }
        int points = Mathf.Clamp((int)(Radius * 0.8f), 16, 64);
        if (Fill >= 0f)
        {
            // Full is told by its width too, not only by its color
            DrawArc(At, Radius, 0f, Mathf.Tau, points, Edge, 6f, true);
            if (Fill > 0f) DrawArc(At, Radius, -Mathf.Pi * 0.5f, Mathf.Tau * Mathf.Min(Fill, 1f) - Mathf.Pi * 0.5f, points, Fill >= 1f ? Full : Line, Fill >= 1f ? 6f : 3f, true);
            return;
        }
        DrawArc(At, Radius, 0f, Mathf.Tau, points, Edge, 3.5f, true);
        DrawArc(At, Radius, 0f, Mathf.Tau, points, Line, 1.5f, true);
    }
}

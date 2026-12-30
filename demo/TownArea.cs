using System;
using System.Collections.Generic;
using Godot;

// Where the town layout holds: a box, put there by hand, standing on this node. What the buttons then do is in DemoPlayer.Town.cs.
public partial class TownArea : Node3D
{
    private static readonly List<TownArea> All = new();

    public Vector3 Size { get; init; }
    public Func<bool> Peaceful { get; init; }        // null is always

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public static bool Holds(Vector3 at)
    {
        foreach (var area in All)
        {
            Vector3 off = at - area.GlobalPosition;
            if (Mathf.Abs(off.X) <= area.Size.X * 0.5f && Mathf.Abs(off.Z) <= area.Size.Z * 0.5f && off.Y >= -2f && off.Y <= area.Size.Y && area.Peaceful?.Invoke() != false) return true;
        }
        return false;
    }
}

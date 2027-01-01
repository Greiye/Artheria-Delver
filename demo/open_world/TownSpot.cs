using System;
using System.Linq;
using Godot;

// Somewhere to be about town, put there by hand. Looks along -Z.
public partial class TownSpot : Marker3D
{
    [Export(PropertyHint.Enum, "stand,browse,talk,sit,walk")] public string Does { get; set; } = "stand";
    [Export] public string When { get; set; } = "Market";       // the segments it is used in, with spaces between
    [Export] public float Seat { get; set; } = 0.48f;           // how high, for sitting

    public bool Held { get; set; }                              // by the player: nobody else is sent there

    public Segment[] Used => _used ??= When.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<Segment>).ToArray();
    private Segment[] _used;
}

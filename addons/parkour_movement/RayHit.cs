using Godot;

namespace ParkourMovement;

// The names in what a ray cast answers. A bare string there makes a Variant that Godot keeps track of until the garbage collector comes by.
// Hundreds a frame in a big fight, and its list of them stalls the game for a moment each time it has to grow
public static class RayHit
{
    public static readonly Variant Position = "position", Normal = "normal", Collider = "collider";
}

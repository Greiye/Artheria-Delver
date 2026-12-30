using Godot;

namespace ParkourWeapons;

// A shape that shots and thrown knives can hit but nobody bumps into. What is hit is whoever it belongs to
public partial class HitPart : AnimatableBody3D
{
    public const uint Layer = 1u << 12;      // physics layer 13

    public Node3D Whose { get; init; }

    public HitPart() => (CollisionLayer, CollisionMask, SyncToPhysics) = (0, 0, false);

    public bool On { get => CollisionLayer != 0; set => CollisionLayer = value ? Layer : 0; }
}

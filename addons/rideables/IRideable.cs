using Godot;

namespace Rideables;

// What the rider presses
public readonly record struct DriveInput(Vector2 Stick, bool Fast, float ViewYaw);     // Stick: x right, y back, as Godot gives it

// Anything one gets on: a horse, a boat, a bench on a ferry. It owns the movement until TryExit or Leave.
public interface IRideable
{
    Node3D Seat { get; }                // where the hips go, facing -Z
    string Pose { get; }                // the rider's clip
    float PoseAt { get; }               // 0..1 through it
    bool Occupied { get; }
    Vector3 Going { get; }              // m/s
    bool CanEnter(Node3D rider);
    void Enter(Node3D rider);
    void Drive(DriveInput input, float delta);
    bool TryExit(out Vector3 spot);     // where the feet go. False: nowhere to stand, and nobody has got off
    void Leave();                       // off without asking, for a death or a cutscene
}

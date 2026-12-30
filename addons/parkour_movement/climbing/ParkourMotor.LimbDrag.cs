using Godot;

namespace ParkourMovement;

// A limb steered from outside, such as by the mouse: name the limb, keep telling it where to go, and set it back to -1 to put it down.
// It goes through the same steps as a limb held by its button.
public partial class ParkourMotor
{
    [ExportGroup("Limb climbing")]
    [Export] public float DragSpeed { get; set; } = 3.5f;   // m/s a dragged limb follows at

    public int DragLimb { get; set; } = -1;
    public Vector3 DragTo { get; set; }

    private void FollowDrag(float dt)
    {
        if (FreeLimb >= 0 && FreeLimb == DragLimb) _limbAim = _limbAim.MoveToward(DragTo, DragSpeed * dt);
    }
}

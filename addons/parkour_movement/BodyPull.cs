using Godot;

namespace ParkourMovement;

// The other half of a hand that sticks to a surface: when the arm is too short for the hold, the body comes to the hand.
// One clip then fits a low wall and a high one. The host adds Offset to the model's position; the motor's body stays where it is.
public class BodyPull
{
    public HandIK Ik { get; set; }
    public float Most { get; set; } = 0.45f;    // metres
    public float Quick { get; set; } = 32f;     // how fast it follows, per second
    public Vector3 Offset { get; private set; } // world space

    private Vector3 _body;

    // body: where the motor has it now. on: whether anything is being held
    public Vector3 Step(Vector3 body, bool on, float dt)
    {
        Vector3 goal = Vector3.Zero;
        if (on)
        {
            Vector3 left = Need(Ik.Left, Ik.LeftRoot, body), right = Need(Ik.Right, Ik.RightRoot, body);
            float both = Mathf.Max(Ik.Left.Weight + Ik.Right.Weight, 1f);
            goal = ((left * Ik.Left.Weight + right * Ik.Right.Weight) / both).LimitLength(Most);
        }
        _body = body;
        return Offset = Offset.Lerp(goal, 1f - Mathf.Exp(-(on ? Quick : 0.5f * Quick) * dt));
    }

    // From the shoulder as the animation alone has it, moved on with the body since it was last drawn
    private Vector3 Need(HandIK.Hand hand, Vector3 root, Vector3 body)
    {
        if (hand.Weight <= 0f) return Vector3.Zero;
        Vector3 to = hand.Target - (root - Offset + body - _body);
        float over = to.Length() - Ik.Length;
        return over > 0f ? to.Normalized() * over : Vector3.Zero;
    }
}

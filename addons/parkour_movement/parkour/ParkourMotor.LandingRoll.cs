using Godot;

namespace ParkourMovement;

// The landing roll as something to time: with RollByHand nobody rolls by themselves. A ring closes in on where the feet will come down (FlipCue), and pressing the
// roll in the last moments before they do is a roll. By the time left and not by the height, so it feels the same from any drop.
public partial class ParkourMotor
{
    public enum RollPress { None, Early, Good, Perfect }

    [ExportGroup("Landing roll")]
    [Export] public bool RollByHand { get; set; }
    [Export] public float RollCueTime { get; set; } = 0.6f;         // seconds before touching down that the ring appears
    [Export] public float RollGoodTime { get; set; } = 0.25f;       // from here a press rolls, and saves RollSaves of the damage
    [Export] public float RollPerfectTime { get; set; } = 0.1f;     // from here it saves all of it

    public event System.Action<RollPress> RollJudged;               // on landing, for a fall that asked for one
    public RollPress Pressed { get; private set; }                  // in this fall
    private bool _rollAsked;
    private RollPress _landedWith;

    private void TimeRoll(bool onFloor)
    {
        if (!RollByHand || IsFlipping) return;
        if (onFloor) { LandingCue = 0f; IsLandingWindow = false; return; }
        LandingCue = 0f;
        IsLandingWindow = false;
        float vy = Body.Velocity.Y;
        if (vy >= 0f || InMove || IsDashing || !Allows(Maneuver.Roll)) { (Pressed, _rollAsked) = (RollPress.None, false); return; }
        Vector3 feet = Body.GlobalPosition, flat = Flat(Body.Velocity);
        float left = float.MaxValue;
        Vector3 at = feet, ground = feet;
        // Where it comes down is not what is right below, at a run over an edge
        for (int i = 0; i < 2; i++)
        {
            if (!Cast(at + Vector3.Up * 0.2f, at + Vector3.Down * 9f, out ground, out _)) return;
            left = (vy + Mathf.Sqrt(vy * vy + 2f * Gravity * Mathf.Max(feet.Y - ground.Y, 0f))) / Gravity;
            at = feet + flat * left;
        }
        if (left > RollCueTime || left * Gravity - vy < RollMinFallSpeed) return;
        _rollAsked = true;
        if (Pressed == RollPress.None && InputMap.HasAction(RollAction) && Input.IsActionJustPressed(RollAction))
        {
            Pressed = left <= RollPerfectTime ? RollPress.Perfect : left <= RollGoodTime ? RollPress.Good : RollPress.Early;
            if (Pressed == RollPress.Early) FlipBotched?.Invoke(); else FlipTimed?.Invoke();
        }
        if (Pressed != RollPress.None) return;
        LandingCue = Mathf.Clamp(1f - left / RollCueTime, 0.01f, 1f);
        IsLandingWindow = left <= RollGoodTime;
        LandingPoint = new Vector3(at.X, ground.Y, at.Z);
    }

    // The feet are down. True when it is a roll
    private bool TakeRollPress()
    {
        _landedWith = Pressed;
        if (_rollAsked) RollJudged?.Invoke(Pressed);
        (Pressed, _rollAsked) = (RollPress.None, false);
        return _landedWith is RollPress.Good or RollPress.Perfect;
    }

    private float RollSaved => !IsRolling ? 0f : RollByHand && _landedWith == RollPress.Perfect ? 1f : RollSaves;
}

using Godot;
using ParkourClasses;

// Fire, water, cold, lightning and fear on the player: what is heard of them, and what the hands and the buttons do about it
public partial class DemoPlayer
{
    private void ReadyStatuses()
    {
        StatusLook.On(Classes.Self);
        HearStatuses(Classes.Self);
        Motor.Rolled += Classes.Self.Smother;
        Classes.Self.Afflicted += what =>
        {
            if (what == Condition.Frozen) Flash("Frozen: press anything to break free");
            // The hands open: off the wall, the bar or the ledge
            if (what is Condition.Shocked or Condition.Frozen && (Motor.IsHolding || Motor.IsOnLedge || Motor.IsLimbClimbing)) Motor.CancelAll();
        };
    }

    private void HearStatuses(Combatant who) => who.Afflicted += what =>
    {
        if (!IsInstanceValid(who.Body)) return;
        var (name, volume, pitch) = what switch
        {
            Condition.Burning => ("spell_fire", -8f, 1.1f), Condition.Frozen => ("spell_frost", 0f, 0.8f), Condition.Shocked => ("spell_burst", -6f, 1.8f), _ => ("", 0f, 1f),
        };
        if (name != "") HitSounds.Play(name, who.Body.GlobalPosition + Vector3.Up, volume, pitch);
    };

    private bool _pushed;

    private void TickStatuses()
    {
        var self = Classes.Self;
        Camera.Tremble = Mathf.Max(self.Shaking, self.Dazed > 0f ? 0.8f : 0f);
        if (self.Frozen <= 0f) return;
        // Any button counts once for each press
        bool down = Input.IsAnythingPressed();
        if (down && !_pushed) self.Struggle();
        _pushed = down;
    }
}

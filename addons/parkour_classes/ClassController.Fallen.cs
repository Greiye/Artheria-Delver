using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Someone out cold at your feet: hold attack to kill. (On their knees, where Combatant.KneelsDown has them do that: hold attack to kill,
// hold heavy to knock out.) While you look at them those buttons do nothing else, so mashing attack never decides it. A standing foe
// you face more squarely comes first
public partial class ClassController
{
    [Export] public float HoldToEnd { get; set; } = 0.6f;       // seconds
    public const PadSlot KillSlot = PadSlot.X, KnockOutSlot = PadSlot.Y;
    public const float EndReach = 2.2f;
    private const float EndTurn = 65f, EndPace = 5f;

    public Combatant Fallen { get; private set; }               // who it is up to you now
    public PadSlot? Ending { get; private set; }                // the button held down on them
    public float EndingDone => Ending == null ? 0f : Mathf.Clamp(_endHeld / HoldToEnd, 0f, 1f);
    public event Action<Combatant, bool> Ended;                 // true: killed
    private float _endHeld;

    // Before anything else hears the buttons
    public void LookForFallen()
    {
        var was = Fallen;
        Fallen = Kit != null && !BladeHeld && Self.IsAlive && Able && !Limp && Motor.FreeToAct && Self.Body.IsOnFloor() && Striker is not { IsBusy: true, HasLanded: false }
            && (Self.Body.Velocity with { Y = 0f }).Length() < EndPace ? FindFallen() : null;
        if (Fallen != was) (Ending, _endHeld) = (null, 0f);
    }

    private Combatant FindFallen()
    {
        Combatant best = null;
        float least = EndTurn;
        var all = Combatant.All;
        for (int i = 0; i < all.Count; i++)
            if (all[i] is { HeldBy: null } foe && (foe.Downed || foe.Finishable) && foe.Team != Self.Team && IsInstanceValid(foe.Body) && !foe.Body.IsQueuedForDeletion() && Distance(foe) < EndReach && Turned(foe.Body.GlobalPosition) is var turned && turned < least) (best, least) = (foe, turned);
        if (best != null) foreach (var foe in Foes(EndReach + 0.4f)) if (foe.Yielded <= 0f && foe.Floored <= 0f && Turned(foe.Body.GlobalPosition) < least) return null;
        return best;
    }

    private void TickFallen(float dt)
    {
        LookForFallen();
        if (Fallen == null) return;
        foreach (var slot in new[] { KillSlot, KnockOutSlot })
        {
            if (slot == KnockOutSlot && Fallen.Finishable) continue;
            ForgetButton(slot);
            if (Pad == null ? Input.IsActionJustPressed(PadLayout.ActionOf(slot)) : Pad.IsPressed(slot)) (Ending, _endHeld) = (slot, 0f);
        }
        if (Ending is not { } on) return;
        if (!(Pad == null ? Input.IsActionPressed(PadLayout.ActionOf(on)) : Pad.IsHeld(on))) { (Ending, _endHeld) = (null, 0f); return; }
        if ((_endHeld += dt) < HoldToEnd) return;
        var foe = Fallen;
        (Fallen, Ending, _endHeld) = (null, null, 0f);
        End(foe, on == KillSlot);
    }

    // A press on them is not a jump or a dash as well
    private void HushFallen()
    {
        if (Fallen == null || Pad != null) return;
        StringName none = ButtonMap.Id(Unused);
        if (Input.IsActionPressed(PadLayout.ActionOf(KillSlot))) Motor.DashAction = Motor.FlipAction = Motor.FreerunAction = none;
        if (!Fallen.Finishable && Input.IsActionPressed(PadLayout.ActionOf(KnockOutSlot))) Motor.JumpAction = Motor.FlipAction = Motor.FreerunAction = none;
    }

    private static readonly Strike KnockOut = new(-1f, 1f, 6f, 0.24f, 0.4f) { Clip = "elbow_strike" };

    private void End(Combatant foe, bool kill)
    {
        Vector3 way = Flat(foe.Body.GlobalPosition).Normalized();
        var blow = kill ? Kit.FinishingBlow with { Range = -1f, WindUp = 0.28f, Recover = 0.45f } : KnockOut;
        Striker.Begin(blow with
        {
            OnHit = null,
            OnSwing = () =>
            {
                if (!IsInstanceValid(foe) || !(foe.Downed || foe.Finishable)) return;
                var end = new HitInfo { Source = Self, Direction = way, Damage = kill ? 20f : 6f, Knockback = kill ? 2f : 0.5f, Cuts = kill && blow.Blade };
                if (foe.Finishable) foe.Finish(end); else foe.EndDowned(kill, end);
                if (kill) CombatFx.Burst(Self.Body.GetParent(), foe.Body.GlobalPosition + Vector3.Up, CombatFx.Blood, 16, 2.5f, 0.07f, way);
                Say(kill ? "Killed" : "Knocked out");
                Ended?.Invoke(foe, kill);
            },
        });
    }
}

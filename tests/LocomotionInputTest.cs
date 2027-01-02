using Godot;
using ParkourMovement;

public partial class LocomotionInputTest : Node
{
    private int _failures;

    public override void _Ready()
    {
        var state = new LocomotionInputState();

        state.Update(0.1f, true, true, false, 0.15f, 0.25f, 1.2f);
        Check("A one-frame press does not snap into a vault", !state.IsVaultPrimed && !state.IsPlyoCharging);

        state.Update(0.08f, true, true, false, 0.15f, 0.25f, 1.2f);
        Check("A held prime queues vault stance", state.IsVaultPrimed && !state.IsPlyoCharging);

        state.Update(0.12f, true, true, false, 0.15f, 0.25f, 1.2f);
        Check("A long prime becomes a charge", !state.IsVaultPrimed && state.IsPlyoCharging);

        state.Update(0.1f, true, false, false, 0.15f, 0.25f, 1.2f);
        Check("Charge release is buffered with its factor", state.TryConsumePlyoRelease(out float charge) && Mathf.IsEqualApprox(charge, 0.25f));
        Check("A charge release is consumed once", !state.TryConsumePlyoRelease(out _));

        state.Update(0.01f, true, false, true, 0.15f, 0.25f, 1.2f);
        Check("The spin modifier is held", state.SpinModifierHeld);
        state.Update(0.21f, true, false, false, 0.15f, 0.25f, 1.2f);
        Check("And let go", !state.SpinModifierHeld);

        state.Update(0.5f, true, true, false, 0.15f, 0.25f, 1.2f);
        Check("Held long it still vaults", state.WantsVault && state.IsPlyoCharging);
        state.SpendPrime();
        state.Update(0.1f, false, true, false, 0.15f, 0.25f, 1.2f);
        state.Update(0.5f, true, true, false, 0.15f, 0.25f, 1.2f);
        Check("After a vault, holding on vaults again but builds no jump", state.WantsVault && !state.IsPlyoCharging);
        state.Update(0.1f, true, false, false, 0.15f, 0.25f, 1.2f);
        Check("And letting go doesn't jump", !state.TryConsumePlyoRelease(out _));

        state.Update(0.1f, false, true, false, 0.15f, 0.25f, 1.2f);
        Check("Prime does not persist when grounded eligibility ends", !state.IsVaultPrimed && !state.IsPlyoCharging);

        state.BufferRoll(0.12f);
        state.Update(0.1f, false, false, false, 0.15f, 0.25f, 1.2f);
        Check("Roll input remains buffered inside its window", state.IsRollBuffered);
        state.Update(0.03f, false, false, false, 0.15f, 0.25f, 1.2f);
        Check("Roll input expires after its window", !state.IsRollBuffered);
        state.BufferRoll(0.2f);
        Check("Buffered roll is consumed once", state.TryConsumeRoll() && !state.TryConsumeRoll());

        Check("Default RT prime uses the right trigger", HasAxis("prime_stance", JoyAxis.TriggerRight));
        Check("The spin modifier is RB, and Flow is gone", !InputMap.HasAction("flow") && HasButton("spin_modifier", JoyButton.RightShoulder));
        Check("B rolls while A retains slide", HasButton("roll", JoyButton.B) && !HasButton("slide", JoyButton.B) && HasButton("slide", JoyButton.A));
        Check("RT prime no longer doubles as sprint",
            HasAxis("prime_stance", JoyAxis.TriggerRight) && !HasAxis("sprint_toggle", JoyAxis.TriggerRight)
            && HasButton("sprint_toggle", JoyButton.LeftStick));
        Check("Freerun is D-pad right, up is the health kit, and D-pad down is the camera menu's",
            HasButton("freerun", JoyButton.DpadRight) && !HasButton("freerun", JoyButton.B)
            && !HasButton("camera_mod", JoyButton.DpadDown));
        Check("D-pad left ragdolls; slow motion stays on keyboard X",
            HasButton("ragdoll", JoyButton.DpadLeft) && !HasButton("ragdoll", JoyButton.LeftShoulder)
            && HasKey("slowmo", Key.X) && !HasButton("slowmo", JoyButton.DpadLeft));
        Check("P/T HUD toggles and N precision key are registered",
            HasKey("hud_controller", Key.F1) && HasKey("hud_all", Key.T) && HasKey("precision_mode", Key.N));

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static bool HasButton(StringName action, JoyButton button)
    {
        if (!InputMap.HasAction(action)) return false;
        foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
            if (inputEvent is InputEventJoypadButton pad && pad.ButtonIndex == button) return true;
        return false;
    }

    private static bool HasAxis(StringName action, JoyAxis axis)
    {
        if (!InputMap.HasAction(action)) return false;
        foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
            if (inputEvent is InputEventJoypadMotion motion && motion.Axis == axis && motion.AxisValue > 0f) return true;
        return false;
    }

    private static bool HasKey(StringName action, Key key)
    {
        if (!InputMap.HasAction(action)) return false;
        foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
            if (inputEvent is InputEventKey keyboard && keyboard.PhysicalKeycode == key) return true;
        return false;
    }

    private void Check(string name, bool passed)
    {
        GD.Print($"{(passed ? "PASS" : "FAIL")} {name}");
        if (!passed) _failures++;
    }
}

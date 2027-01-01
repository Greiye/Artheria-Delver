using System;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The Grapple Line and the Climbing Gloves: worn, not held. Picking one on the items page of the wheel puts it on or takes it off, and
// so does the pause menu, for a class has no wheel. With the line on and the weapons away, the triggers are its own in the air.
public partial class DemoPlayer
{
    public const string RopeSwingAction = "rope_swing", RopePullAction = "rope_pull";
    private const string LineId = "gear_line", GlovesId = "gear_gloves";

    public bool WearsLine { get => Motor.RopeWorn; set { Motor.RopeWorn = value; NameGear(); } }
    public bool WearsGloves { get => Motor.GripsAnyWall; set { Motor.GripsAnyWall = value; NameGear(); } }
    public RopeLine Line { get; private set; }

    // Whose the triggers are now
    public bool LineHasRight => Motor.RopeReady && (Motor.IsRoping || (!IsOnFloor() && Motor.FreeToAct && !Motor.IsPlyoCharging));
    public bool LineHasLeft => Motor.RopeReady && (LineHasRight || Motor.PullTarget != null);

    private void SetUpRope()
    {
        PadLayout.Register(RopeSwingAction, axis: JoyAxis.TriggerRight, mouse: MouseButton.Left, use: ParkourMovement.ButtonUse.Rope);
        PadLayout.Register(RopePullAction, axis: JoyAxis.TriggerLeft, mouse: MouseButton.Right, use: ParkourMovement.ButtonUse.Rope);
        NameGear();
        AddChild(Line = new RopeLine { Player = this });
        var taken = Classes.Taken;
        Classes.Taken = slot => (slot == PadSlot.RT && LineHasRight) || (slot == PadSlot.LT && LineHasLeft) || (Classes.HandTaken && slot is PadSlot.LT or PadSlot.RT or PadSlot.X) || taken?.Invoke(slot) == true;
        Motor.RopeCaught += () =>
        {
            Animator.Sounds?.Play("whoosh", -2f, 1.3f);
            Animator.Sounds?.Play("grab", -2f, 1.5f, "bar_grab");
            Camera.Knock(Motor.IsRopePulling ? 0.35f : 0.55f);
        };
        Motor.RopeReleased += quality =>
        {
            Animator.Sounds?.Play("whoosh", -6f + 6f * quality, 0.85f + 0.4f * quality);
            if (quality > 0.75f) Flash("Clean release");
        };
        Motor.RopeLaunched += () => { Animator.Sounds?.Play("whoosh", 1f, 1.1f); Flash("Launch"); };
    }

    // The wheel says which are on
    private void NameGear()
    {
        if (_orbItems == null) return;
        _orbItems[^3] = new WeaponItem { Id = TorchId, Name = Torch is { Carried: true } ? "Torch: out" : "Torch", Slot = Weapon.None };
        _orbItems[^2] = new WeaponItem { Id = LineId, Name = WearsLine ? "Grapple Line: on" : "Grapple Line", Slot = Weapon.None };
        _orbItems[^1] = new WeaponItem { Id = GlovesId, Name = WearsGloves ? "Climbing Gloves: on" : "Climbing Gloves", Slot = Weapon.None };
    }

    // True when it was something to wear, which leaves the hands as they are
    private bool ChooseGear(WeaponItem item)
    {
        if (ChooseTorch(item)) return true;
        if (item?.Id == LineId) { WearsLine = !WearsLine; Flash(WearsLine ? "Grapple Line on" : "Grapple Line off"); return true; }
        if (item?.Id == GlovesId) { WearsGloves = !WearsGloves; Flash(WearsGloves ? "Climbing Gloves on" : "Climbing Gloves off"); return true; }
        return false;
    }

    private void ReadRope()
    {
        Motor.RopeAllowed = Weapons.Current == Weapon.None && Orbs.Held == SpellOrbs.OrbKind.None && !Classes.InCombat && Classes.Self.IsAlive && Classes.Self.HeldBy == null
            && !Wheel.IsOpen && PropHands.Held == null && WipVelocity == null;
        (Motor.RopeEye, Motor.RopeAim) = (Camera.Camera.GlobalPosition, -Camera.Camera.GlobalBasis.Z);
        if (LineHasRight) Motor.PrimeStanceEnabled = false;
    }

    private string RopeText(PadSlot slot) => slot switch
    {
        PadSlot.RT when LineHasRight => Motor.IsRoping ? "Let go to release" : "Swing (hold)",
        PadSlot.LT when LineHasLeft && Motor.PullTarget != null => "Pull to the ring",
        PadSlot.Y when Motor.IsRopePulling => "Launch on arrival",
        _ => null,
    };
}

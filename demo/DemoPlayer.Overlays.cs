using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The two overlays the player can switch on: the gamepad with what each button does right now, and the body with its injuries.
public partial class DemoPlayer
{
    public const string InjuryHudAction = "hud_injuries";
    public PadOverlay PadView { get; private set; }
    public BodyOverlay BodyView { get; private set; }
    private bool _padShown, _bodyShown;

    public bool PadShown { get => _padShown; set { _padShown = value; ShowOverlays(); } }
    public bool InjuriesShown { get => _bodyShown; set { _bodyShown = value; ShowOverlays(); } }

    private void SetUpOverlays()
    {
        if (!InputMap.HasAction(InjuryHudAction))
        {
            InputMap.AddAction(InjuryHudAction, 0.5f);
            InputMap.ActionAddEvent(InjuryHudAction, new InputEventKey { PhysicalKeycode = Key.F2, Device = -1 });
        }
        var layer = Hud.GetParent();
        layer.AddChild(PadView = new PadOverlay { Panel = Pad, HostNow = OtherButtonsNow, Instead = () => InteractPrompt == "" ? null : (InteractAction, InteractPrompt[(InteractPrompt.IndexOf(']') + 2)..]) });
        layer.AddChild(BodyView = new BodyOverlay { Of = Classes.Self });
        // Over the health bars at the bottom right, and at the left, over the help
        const float up = 16f + PadPanel.BarsHigh + 6f;
        PadView.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        (PadView.OffsetLeft, PadView.OffsetTop, PadView.OffsetRight, PadView.OffsetBottom) = (-16f - PadOverlay.Wide, -up - PadOverlay.High, -16f, -up);
        BodyView.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        (BodyView.OffsetLeft, BodyView.OffsetTop, BodyView.OffsetRight, BodyView.OffsetBottom) = (16f, -96f - BodyOverlay.High, 16f + BodyOverlay.Wide, -96f);
        ShowOverlays();
    }

    private void ReadOverlayKeys()
    {
        if (Input.IsActionJustPressed(ButtonMap.Id("hud_controller"))) PadShown = !PadShown;
        if (Input.IsActionJustPressed(ButtonMap.Id(InjuryHudAction))) InjuriesShown = !InjuriesShown;
    }

    // Switched on they are there in the minimal UI too, but not in clips
    private void ShowOverlays()
    {
        if (PadView == null) return;
        bool may = _allHudVisible && !Ui.Recording && Ui.Effective != UiMode.Hidden;
        PadView.SetDisplayed(may && _padShown);
        BodyView.SetDisplayed(may && _bodyShown);
        PadView.Modulate = BodyView.Modulate = new Color(1f, 1f, 1f, Ui.Effective == UiMode.Minimal ? Mathf.Max(Ui.Opacity, 0.6f) : 1f);
        // They say the same as the panel's list and its little figure, only better
        Pad.ListShown = !PadView.Visible;
        Pad.FigureShown = !BodyView.Visible;
        Pad.Raised = PadView.Visible ? PadOverlay.High + 6f : 0f;
    }

    // What the sticks, the D-pad and the rest do as things stand. The class's own slots are the panel's to tell
    private IEnumerable<(string, string)> OtherButtonsNow()
    {
        yield return ("pause", "Menu");
        yield return ("camera_view", "View, restart (hold)");
        yield return (CaptureTool.CaptureTool.RecordAction, "Record");
        if (!Classes.Self.IsAlive) yield break;

        bool music = Classes.Kit is BardKit { Playing: true }, boxes = Classes.InCombat && Classes.Kit is BoxerKit { FullSpectrumHost: true };
        bool zooms = (Classes.Kit == null || Classes.Kit is ParkourKit) && !music;
        yield return ("forward", Motor.IsRagdolling || Motor.IsLimbClimbing ? "Reach, steer" : Motor.IsOnLedge || Motor.IsHolding ? "Shimmy, climb, swing" : Classes.InCombat ? "Move, aim dodges" : "Move");
        yield return ("look_up", Wheel.IsOpen ? "Pick a weapon" : Classes.Steering ? "Steer the blade" : boxes ? "Punches, head" : zooms && Input.IsActionPressed(ButtonMap.Id("camera_mod")) ? "Zoom" : !IsOnFloor() && Motor.SpinModifierHeld ? "Turn in the air" : Classes.FacesTarget ? "Body part, flick: target" : "Look");
        bool fights = Classes.Kit is { NonCombat: false };
        if (fights) yield return (ClassController.LockAction, Classes.LockPutsAway ? "Weapons away" : "Lock on");
        if (!music)
        {
            if (Motor.FreerunAction != ClassController.Unused) yield return ("freerun", "Mode");
            if (boxes) yield return ("boxing_stance", "Stance");
            yield return (HealAction, Kits.Infinite || Kits.Count > 0 ? "Heal (hold)" : "");
            if (Motor.IsRagdolling) yield return ("ragdoll", "Let go: get up");
            else if (Motor.RagdollAction != ClassController.Unused) yield return ("ragdoll", "Go limp (hold)");
        }
        if (zooms) yield return ("camera_mod", "Zoom (hold)");
        if (fights) yield return (ClassController.SwordAction, Classes.Sword.Drawn ? "Sword away" : "Sword");
        else if (Classes.Kit == null) yield return ("weapon_next", "Weapon, wheel (hold)");
    }
}

using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The two overlays: the gamepad with what each button does right now, there unless switched off, and the body with its injuries, which is switched on.
public partial class DemoPlayer
{
    public const string InjuryHudAction = "hud_injuries";
    public PadOverlay PadView { get; private set; }
    public BodyOverlay BodyView { get; private set; }
    public SteerGuide Guide { get; private set; }       // punches and kicks on the right stick, for whoever fights with the body
    public bool GuideShown { get => Guide.On; set => Guide.On = value; }
    private bool _padShown = true, _bodyShown, _filming;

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
        layer.AddChild(Guide = new SteerGuide { Classes = Classes, UsingPad = () => _usingPad });
        Guide.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        (Guide.OffsetLeft, Guide.OffsetTop, Guide.OffsetRight, Guide.OffsetBottom) = (16f, -96f - SteerGuide.High, 16f + SteerGuide.Wide, -96f);
        // Over the health bars at the bottom right, and at the left, over the help
        const float up = 16f + PadPanel.High + 4f;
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

    // Neither is in clips. The minimal UI has no list of buttons, but the body stays if it was asked for
    private void ShowOverlays()
    {
        if (PadView == null) return;
        bool may = _allHudVisible && !_filming && !Ui.Recording && Ui.Effective != UiMode.Hidden;
        PadView.SetDisplayed(may && _padShown && Ui.Effective == UiMode.Full);
        BodyView.SetDisplayed(may && _bodyShown);
        Guide.OffsetRight = (Guide.OffsetLeft = BodyView.Visible ? 24f + BodyOverlay.Wide : 16f) + SteerGuide.Wide;
        Guide.May = may && Ui.Effective == UiMode.Full;
        BodyView.Modulate = new Color(1f, 1f, 1f, Ui.Effective == UiMode.Minimal ? Mathf.Max(Ui.Opacity, 0.6f) : 1f);
        // It says the same as the panel's little figure, only better
        Pad.FigureShown = !BodyView.Visible;
        Pad.Raised = PadView.Visible ? PadOverlay.High + 4f : 0f;
    }

    // What the sticks, the D-pad and the rest do as things stand. The class's own slots are the panel's to tell
    private IEnumerable<(string, string)> OtherButtonsNow()
    {
        yield return ("pause", "Menu. Hold: view, longer: shoulder");
        if (HasPack) yield return (PackAction, "Pack");
        yield return (CaptureTool.CaptureTool.RecordAction, CaptureWheel.IsOpen ? "Let go to choose" : DungeonTools ? "Camera menu (hold)" : "Record. Hold: camera menu");
        if (!Classes.Self.IsAlive) yield break;
        if (Bare) { yield return ("forward", "Move"); yield return ("look_up", "Look"); yield break; }

        bool music = Classes.Kit is BardKit { Playing: true }, boxes = Classes.InCombat && Classes.Kit is BoxerKit { FullSpectrumHost: true };
        bool zooms = (Classes.Kit == null || Classes.Kit is ParkourKit) && !music;
        yield return ("forward", Motor.IsRagdolling || Motor.IsLimbClimbing ? "Reach, steer" : Motor.IsOnLedge || Motor.IsHolding ? "Shimmy, climb, swing" : Classes.InCombat ? Classes.Shares ? "Move, aim steps" : "Move, aim dodges" : "Move");
        yield return ("look_up", Wheel.IsOpen ? "Pick a weapon" : ItemWheel.IsOpen || SkillWheel.IsOpen || CaptureWheel.IsOpen ? "Pick one" : Classes.Throwing ? "Aim the throw" : Classes.Steering ? Classes.SteersFists ? "Aim the fists" : Classes.SteersFeet ? "Aim the kick" : "Steer the blade" : Classes.Kit is TaekwondoKit { Steers: true } ? "Raise a knee" : boxes ? "Punches, head" : zooms && Input.IsActionPressed(ButtonMap.Id("camera_mod")) ? "Zoom" : !IsOnFloor() && Motor.SpinModifierHeld ? "Turn in the air" : Classes.FacesTarget ? "Body part, flick: target" : "Look");
        bool fights = Classes.Kit is { NonCombat: false };
        if (InTown) { if (Classes.Kit is not { NonCombat: true }) yield return (ClassController.LockAction, "Draw (hold)"); }
        else if (fights) yield return (ClassController.LockAction, Classes.LockPutsAway ? "Weapons away" : "Lock on");
        if (!music)
        {
            if (Motor.FreerunAction != ClassController.Unused) yield return ("freerun", "Mode");
            if (Classes.HasBelt) yield return (ClassController.BeltAction, "Next weapon. Hold: pick");
            if (Classes.InCombat && Classes.HasFightingLayout && !Classes.Shares) yield return ("freerun", Classes.Fighting ? "Specialized buttons" : "Fighting buttons");
            if (boxes) yield return ("boxing_stance", "Stance");
            yield return (HealAction, Kits.Infinite || Kits.Count > 0 ? "Heal" : "");
            if (Motor.IsRagdolling) yield return ("ragdoll", "Let go: get up");
            else if (NoLimpOnPad) { yield return (Chapter1.PitonAction, "Piton"); yield return (Chapter1.FlareAction, "Flare"); }
            else if (Motor.RagdollAction != ClassController.Unused) yield return ("ragdoll", "Go limp (hold)");
        }
        if (Classes.Shares && Classes.InCombat) yield return (ClassController.ItemAction, $"{Classes.Items.Now.Name} {Classes.Items.Count(Classes.Items.Index)}. Tap: next, hold: choose");
        if (InTown) { if (Classes.Kit == null || (fights && Classes.Carried.Count > 1)) yield return (Classes.Kit == null ? "weapon_next" : ClassController.SwordAction, "Choose weapon (hold)"); }
        else if (fights) yield return (ClassController.SwordAction, (Classes.Sword.Drawn ? $"{Classes.Sword.Kind.Name} away" : Classes.Sword.Kind.Name) + (Classes.Carried.Count > 1 ? ", pick (hold)" : ""));
        else if (Classes.Kit == null) yield return ("weapon_next", "Weapon, wheel (hold)");
    }
}

using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;

// UI modes + the context button (Michael, 2026-12-26 evening).
// Clips default to minimal transparent UI; the context button X (E on
// keys) interacts for every class, nearest target in range + cone,
// and falls through to dash/class action when nothing is in range.
public partial class DemoPlayer
{
    public const string InteractAction = "interact";
    public ClipUiState Ui { get; } = new();
    public Dojo Dojo { get; private set; }
    public string InteractPrompt { get; private set; } = "";
    private bool _interactFired;
    public Interactable InReach { get; private set; }       // what the button would use now
    public Prop PropInReach { get; private set; }
    public bool OnPad => _usingPad;
    private Vector3 _promptAnchor;
    private string _promptText = "";

    public UiMode UiModeSetting
    {
        get => Ui.Mode;
        set { Ui.SetMode(value); ApplyUiMode(); }
    }

    public float UiOpacity
    {
        get => Ui.Opacity;
        set { Ui.Opacity = value; ApplyUiMode(); }
    }

    private void SetUpUiInteract()
    {
        if (!InputMap.HasAction(ButtonMap.Id(InteractAction)))
        {
            InputMap.AddAction(InteractAction, 0.5f);
            InputMap.ActionAddEvent(InteractAction, new InputEventJoypadButton { ButtonIndex = JoyButton.X, Device = -1 });
            InputMap.ActionAddEvent(InteractAction, new InputEventKey { PhysicalKeycode = Key.E, Device = -1 });
        }
        var labels = FloatingLabels.Ensure(this);
        labels.LockedBody = () => Classes.Target?.Body;
        FloatingLabels.Register(() => _promptAnchor, () => _promptText, () => FloatPriority.Prompt, new Color(1f, 0.92f, 0.55f));
        if (Capture != null)
            Capture.ClipUi = on =>
            {
                if (on) Ui.BeginRecording(); else Ui.EndRecording();
                ApplyUiMode();
            };
        Dojo = new Dojo { Player = this, Name = "Dojo" };
        GetParent().CallDeferred(Node.MethodName.AddChild, Dojo);
        ApplyUiMode();
    }

    public void ApplyUiMode()
    {
        UiMode mode = Ui.Effective;
        float alpha = mode == UiMode.Minimal ? Ui.Opacity : 1f;
        bool full = mode == UiMode.Full, minimal = mode == UiMode.Minimal;
        if (Hud != null) Hud.Visible = full;
        if (_help != null) _help.Visible = full;
        if (Strip != null) (Strip.Allowed, Strip.Debug) = (full, GameMode.Debug);
        if (Animator?.Hints != null) Animator.Hints.Visible = full;
        if (Capture != null) Capture.ChromeVisible = full;
        if (Pad != null)
        {
            Pad.Minimal = minimal;
            Pad.UiHidden = mode == UiMode.Hidden;
            Pad.Modulate = new Color(1f, 1f, 1f, alpha);
        }
        if (ModeLight != null)
        {
            ModeLight.Visible = mode != UiMode.Hidden;
            ModeLight.Modulate = new Color(1f, 1f, 1f, alpha);
        }
        if (_stanceLabel != null) _stanceLabel.Modulate = new Color(1f, 1f, 1f, alpha);
        if (_qteLabel != null) _qteLabel.Modulate = new Color(1f, 1f, 1f, alpha);
        if (FloatingLabels.Instance is { } labels)
        {
            labels.Mode = mode;
            labels.Opacity = Ui.Opacity;
        }
        ShowOverlays();
    }

    // Reused every physics frame: building fresh candidate/spot lists and
    // formatting every target's prompt (plus a pickup closure) each tick
    // was steady allocation; only the winner's prompt is ever shown.
    private readonly record struct Candidate(Vector3 At, float Range, Interactable Target, Prop Prop);
    private readonly List<Candidate> _candidates = new();
    private readonly List<(Vector3, float, bool)> _spots = new();

    // Before Classes.Tick: a fired interact mutes the class slots that
    // share the button (X pad / E key = class B) for this frame.
    private void TickInteract()
    {
        _interactFired = false;
        (InReach, PropInReach) = (null, null);
        if (InTown) { Classes.Mute(PadSlot.X); Classes.Mute(PadSlot.LT); Classes.Mute(PadSlot.LB); }      // the classes without a fight use these on foot
        _candidates.Clear();
        foreach (var target in Interactable.All)
            if (target.Live)
                _candidates.Add(new Candidate(target.Anchor, target.Range, target, null));
        if (PropHands is { Held: null } && PropHands.Find() is { } prop)
            _candidates.Add(new Candidate(prop.GlobalPosition + Vector3.Up * 0.5f, 3f, null, prop));
        _spots.Clear();
        foreach (var c in _candidates) _spots.Add((c.At, c.Range, true));
        int pick = Classes.Self.IsAlive && !Classes.BladeHeld ? InteractPicker.Pick(_spots, GlobalPosition, Classes.Self.Facing) : -1;
        if (pick < 0)
        {
            InteractPrompt = _promptText = "";
            return;
        }
        var chosen = _candidates[pick];
        (InReach, PropInReach) = (chosen.Target, chosen.Prop);
        _promptAnchor = chosen.At;
        string prompt = chosen.Target != null ? chosen.Target.Prompt() : $"Pick up {chosen.Prop.Kind.Name}";
        InteractPrompt = _promptText = $"[{MoveList.ButtonFor(InteractAction, _usingPad)}] {prompt}";
        if (TownSight.LookedAt is { } seen && (seen == InReach || seen == PropInReach || (seen as Townsfolk)?.Talk == InReach && InReach != null)) _promptText = "";      // the close look says it
        // The same button on a pad ends whoever is on their knees in front of you
        if (Classes.Fallen != null) _promptText = "";       // and the words over their head stay readable
        if (Classes.Fallen != null && _usingPad) { InteractPrompt = ""; return; }
        bool holds = chosen.Target?.Held != null;
        if (holds ? !Input.IsActionPressed(ButtonMap.Id(InteractAction)) : !Input.IsActionJustPressed(ButtonMap.Id(InteractAction))) return;
        _interactFired = true;
        Classes.Mute(PadSlot.X);
        Classes.Mute(PadSlot.B);
        if (holds) chosen.Target.Held((float)GetPhysicsProcessDeltaTime()); else if (chosen.Target != null) chosen.Target.Act(); else PropHands.TakeContext(chosen.Prop);
    }

    // After Classes.Tick
    private void FinishInteract() => Classes.UnmuteAll();
}

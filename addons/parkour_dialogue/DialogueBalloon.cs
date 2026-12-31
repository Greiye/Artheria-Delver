using System;
using System.Linq;
using DialogueManagerRuntime;
using Godot;

namespace ParkourDialogue;

// Subtitles on a dark strip at the bottom, and the answers in a column beside the face, one of them lit for the pad. Look from
// Artheria-Python's balloon.gd. Layer 40 (below pause 50), always processes so it works while Talk has the world paused.
// An answer that isn't allowed is greyed with its requirement, never hidden.
public partial class DialogueBalloon : CanvasLayer
{
    public static float TextScale { get; set; } = 1f;

    public event Action<string> ResponseChosen;
    public event Action AdvanceRequested;
    public event Action<char> Spoke;
    public event Action Hushed;

    private static readonly Color Light = new("f4ecdc"), Amber = new("d8a24a"), Dark = new(0.06f, 0.05f, 0.06f, 0.78f);
    private Label _name;
    private RichTextLabel _body;
    private VBoxContainer _strip;
    private Control _above;
    private VBoxContainer _responses;
    private string _fullText = "";
    private float _shown;
    public float LettersPerSecond { get; set; } = 45f;             // for the line that is on
    public bool Typing => _shown < _fullText.Length;
    public string BodyText => _fullText;
    public string Speaker => _name.Text;
    public int ResponseCount => _responses?.GetChildCount() ?? 0;

    public override void _Ready()
    {
        Layer = 40;
        ProcessMode = ProcessModeEnum.Always;
        var strip = new PanelContainer { AnchorLeft = 0.12f, AnchorRight = 0.88f, AnchorTop = 0.95f, AnchorBottom = 0.95f, GrowVertical = Control.GrowDirection.Begin, MouseFilter = Control.MouseFilterEnum.Ignore };
        strip.AddThemeStyleboxOverride("panel", Box(Dark, new(0.02f, 0.02f, 0.02f), 18));
        AddChild(strip);
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        strip.AddChild(_strip = col);
        _name = Text(20);
        _body = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0f, 66f * TextScale), VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsBeforeShaping };
        foreach (string size in new[] { "normal_font_size", "italics_font_size" }) _body.AddThemeFontSizeOverride(size, (int)(25 * TextScale));
        _body.AddThemeColorOverride("default_color", Light);
        _body.AddThemeColorOverride("font_outline_color", new(0.03f, 0.02f, 0.03f));
        _body.AddThemeConstantOverride("outline_size", 3);
        col.AddChild(_name);
        col.AddChild(_body);
        // The camera puts the face left of the middle when there is something to answer
        _responses = new VBoxContainer { AnchorLeft = 0.6f, AnchorRight = 0.96f, AnchorTop = 0.42f, AnchorBottom = 0.42f, GrowVertical = Control.GrowDirection.Both, MouseFilter = Control.MouseFilterEnum.Ignore };
        _responses.AddThemeConstantOverride("separation", 8);
        AddChild(_responses);
    }

    private static Label Text(int size)
    {
        var label = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", (int)(size * TextScale));
        label.AddThemeColorOverride("font_color", Light);
        label.AddThemeColorOverride("font_outline_color", new(0.03f, 0.02f, 0.03f));
        label.AddThemeConstantOverride("outline_size", 3);
        return label;
    }

    private static StyleBoxFlat Box(Color fill, Color edge, int margin) => new()
    {
        BgColor = fill, BorderColor = edge, BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
        ContentMarginLeft = margin, ContentMarginRight = margin, ContentMarginTop = margin / 2, ContentMarginBottom = margin / 2,
    };

    // marked: the line as BBCode, when it isn't to be shown the way it is written
    public void ShowLine(DialogueLine line, string marked = null)
    {
        LettersPerSecond = 45f;
        Above(null);
        var speaker = SpeakerRegistry.Get(line.Character);
        _name.Text = speaker.Name;
        _name.AddThemeColorOverride("font_color", speaker.Colour);
        _body.Text = marked ?? line.Text.Replace("[", "[lb]");
        _fullText = _body.GetParsedText();
        _shown = 0;
        _body.VisibleCharacters = 0;
        foreach (Node child in _responses.GetChildren()) { _responses.RemoveChild(child); child.QueueFree(); }
        foreach (var response in line.Responses)
        {
            string next = response.NextId;
            var button = Answer(response.Text, response.IsAllowed);
            button.Pressed += () => ResponseChosen?.Invoke(next);
            _responses.AddChild(button);
        }
        // Up and down go through what can be picked, round and round
        var open = _responses.GetChildren().Cast<Button>().Where(b => !b.Disabled).ToArray();
        for (int i = 0; i < open.Length; i++)
        {
            var below = open[(i + 1) % open.Length];
            (open[i].FocusNeighborBottom, below.FocusNeighborTop) = (open[i].GetPathTo(below), below.GetPathTo(open[i]));
        }
        open.FirstOrDefault()?.GrabFocus();
    }

    // Something that goes with the line, between the name and the words. Gone with the next line
    public void Above(Control what)
    {
        _above?.QueueFree();
        _above = what;
        if (what == null) return;
        _strip.AddChild(what);
        _strip.MoveChild(what, 1);
    }

    private static Button Answer(string text, bool allowed)
    {
        var button = new Button { Text = text, Disabled = !allowed, FocusMode = allowed ? Control.FocusModeEnum.All : Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        button.AddThemeFontSizeOverride("font_size", (int)(21 * TextScale));
        foreach (string state in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color" }) button.AddThemeColorOverride(state, Light);
        button.AddThemeColorOverride("font_disabled_color", new Color(Light, 0.42f));
        var plain = Box(new(0.08f, 0.07f, 0.08f, 0.92f), new(0.02f, 0.02f, 0.02f), 16);
        var lit = Box(new(0.2f, 0.16f, 0.13f, 0.96f), Amber, 16);
        foreach (string state in new[] { "normal", "disabled" }) button.AddThemeStyleboxOverride(state, plain);
        foreach (string state in new[] { "hover", "focus", "pressed" }) button.AddThemeStyleboxOverride(state, lit);
        button.MouseEntered += () => { if (!button.Disabled) button.GrabFocus(); };         // one lit at a time, whatever is used
        return button;
    }

    // Host/test driving without synthetic input events.
    public bool ChooseResponse(int index)
    {
        if (_responses.GetChildOrNull<Button>(index) is not { Disabled: false } button) return false;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }
    public bool ResponseDisabled(int index) => _responses.GetChildOrNull<Button>(index)?.Disabled ?? true;
    public string ResponseText(int index) => _responses.GetChildOrNull<Button>(index)?.Text ?? "";
    public void Advance() { if (Typing) CompleteTyping(); else if (ResponseCount == 0) AdvanceRequested?.Invoke(); }

    public void CompleteTyping()
    {
        if (!Typing) return;
        _shown = _fullText.Length;
        _body.VisibleCharacters = -1;
        Hushed?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (!Typing) return;
        int was = (int)_shown;
        _shown = Mathf.Min(_fullText.Length, _shown + (float)delta * LettersPerSecond);
        for (int i = was; i < (int)_shown; i++) Spoke?.Invoke(_fullText[i]);
        _body.VisibleCharacters = Typing ? (int)_shown : -1;
        if (!Typing) Hushed?.Invoke();
    }

    // The button that started the talk moves it along as well
    public override void _UnhandledInput(InputEvent e)
    {
        bool interact = InputMap.HasAction("interact") && e.IsActionPressed("interact");
        if (!interact && !e.IsActionPressed("ui_accept") && e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
        GetViewport().SetInputAsHandled();
        if (Typing) CompleteTyping();
        else if (ResponseCount == 0) AdvanceRequested?.Invoke();
        else if (interact) (_responses.GetViewport().GuiGetFocusOwner() as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
        // ui_cancel in Talk does nothing: no accidental exit mid-quest.
    }
}

using System;
using DialogueManagerRuntime;
using Godot;

namespace ParkourDialogue;

// Bottom dialogue panel, small portrait slot (collapsed until art lands),
// code-built like PauseMenu. Layer 40 (below pause 50), always processes
// so it works while Talk has the world paused. Failed-check responses
// render disabled with their requirement text, never hidden.
public partial class DialogueBalloon : CanvasLayer
{
    public event Action<string> ResponseChosen;
    public event Action AdvanceRequested;

    private Label _name, _body;
    private VBoxContainer _responses;
    private string _fullText = "";
    private float _shown;
    public bool Typing => _shown < _fullText.Length;
    public string BodyText => _fullText;
    public int ResponseCount => _responses?.GetChildCount() ?? 0;

    public override void _Ready()
    {
        Layer = 40;
        ProcessMode = ProcessModeEnum.Always;
        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        panel.OffsetLeft = 80; panel.OffsetRight = -80; panel.OffsetTop = -220; panel.OffsetBottom = -24;
        AddChild(panel);
        var col = new VBoxContainer();
        panel.AddChild(col);
        _name = new Label { Text = "" };
        _body = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 64) };
        _responses = new VBoxContainer();
        col.AddChild(_name);
        col.AddChild(_body);
        col.AddChild(_responses);
    }

    public void ShowLine(DialogueLine line)
    {
        var speaker = SpeakerRegistry.Get(line.Character);
        _name.Text = speaker.Name;
        _name.AddThemeColorOverride("font_color", speaker.Colour);
        _fullText = line.Text;
        _shown = 0;
        _body.Text = "";
        foreach (Node child in _responses.GetChildren()) child.QueueFree();
        Button first = null;
        foreach (var response in line.Responses)
        {
            var button = new Button
            {
                Text = response.Text,
                Disabled = !response.IsAllowed,   // failed check: visible, greyed
                Alignment = HorizontalAlignment.Left,
            };
            string next = response.NextId;
            button.Pressed += () => ResponseChosen?.Invoke(next);
            _responses.AddChild(button);
            if (response.IsAllowed) first ??= button;
        }
        first?.GrabFocus();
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

    public void CompleteTyping() { _shown = _fullText.Length; _body.Text = _fullText; }

    public override void _Process(double delta)
    {
        if (!Typing) return;
        _shown = Mathf.Min(_fullText.Length, _shown + (float)delta * 60f);
        _body.Text = _fullText[..(int)_shown];
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_accept") || e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (Typing) CompleteTyping();
            else if (ResponseCount == 0) AdvanceRequested?.Invoke();
        }
        // ui_cancel in Talk does nothing: no accidental exit mid-quest.
    }
}

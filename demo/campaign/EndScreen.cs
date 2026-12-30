using System;
using System.Linq;
using Godot;

// The screen fades, a title and a line, and what to do next. The first choice is lit, for the pad. Everything behind it stands still.
public partial class EndScreen : CanvasLayer
{
    public const float FadeTime = 0.8f;
    public string Title { get; private set; }
    public string Text { get; private set; }

    private ColorRect _dark;
    private VBoxContainer _box;
    private Action _chosen;
    private (string Text, Action Act)[] _choices;
    private bool _wasPaused;

    public static EndScreen Show(Node host, string title, string text, Color color, params (string Text, Action Act)[] choices)
    {
        var screen = new EndScreen { Name = "EndScreen", Layer = 46, ProcessMode = ProcessModeEnum.Always, Title = title, Text = text, _choices = choices, _color = color };
        host.AddChild(screen);
        return screen;
    }

    // Down in the campaign: from the last safe place, or out
    public static EndScreen GameOver(Node host, Action retry) => Show(host, "Game over", "", new(0.85f, 0.25f, 0.18f),
        ("Retry from checkpoint", retry), ("Main menu", () => StartMenu.Back(host.GetTree())));

    private Color _color;

    public override void _Ready()
    {
        _wasPaused = GetTree().Paused;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        AddChild(_dark = new ColorRect { Color = new(0.03f, 0.025f, 0.025f, 0.9f), Modulate = Colors.Transparent });
        _dark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var middle = new CenterContainer();
        _dark.AddChild(middle);
        middle.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        middle.AddChild(_box = new VBoxContainer { CustomMinimumSize = new(420f, 0f) });
        _box.AddThemeConstantOverride("separation", 14);
        _box.AddChild(Line(Title, 60, _color));
        if (Text != "") _box.AddChild(Line(Text, 20, Colors.White));
        foreach (var (text, act) in _choices)
        {
            var button = new Button { Text = text, Name = text.Replace(" ", "") };
            button.AddThemeFontSizeOverride("font_size", 22);
            button.Pressed += () => Choose(act);
            _box.AddChild(button);
        }
        CreateTween().TweenProperty(_dark, "modulate", Colors.White, FadeTime);
        MenuSounds.Hear(this);
        First.GrabFocus();
    }

    public Button First => _box.GetChildren().OfType<Button>().First();
    public Button Named(string text) => _box.GetChildren().OfType<Button>().First(b => b.Text == text);

    private void Choose(Action act)
    {
        if (_chosen != null) return;
        _chosen = act;
        GetTree().Paused = _wasPaused;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        GetParent().RemoveChild(this);
        QueueFree();
        act();
    }

    // The pause menu waits until this is answered
    public override void _Input(InputEvent e) { if (e.IsActionPressed("pause")) GetViewport().SetInputAsHandled(); }

    private static Label Line(string text, int size, Color color)
    {
        var line = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, Modulate = color };
        line.AddThemeFontSizeOverride("font_size", size);
        return line;
    }
}

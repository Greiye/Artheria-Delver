using System.Linq;
using Godot;

// The list of landmark climbs, over the map. Back goes to the start menu, or to the climb that was going on.
public partial class ClimbPicker : CanvasLayer
{
    public DemoPlayer Player { get; init; }

    public static ClimbPicker Open(DemoPlayer player)
    {
        var map = player.GetParent();
        if (map.GetChildren().OfType<ClimbPicker>().FirstOrDefault(p => !p.IsQueuedForDeletion()) is { } open) return open;
        var picker = new ClimbPicker { Name = "ClimbPicker", Player = player, Layer = 48, ProcessMode = ProcessModeEnum.Always };
        map.AddChild(picker);
        return picker;
    }

    public override void _Ready()
    {
        PauseMenu.UsePad();
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        var shade = new ColorRect { Color = new Color(0.04f, 0.05f, 0.07f, 0.85f) };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var middle = new CenterContainer();
        AddChild(middle);
        middle.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var list = new VBoxContainer { CustomMinimumSize = new Vector2(560f, 0f) };
        list.AddThemeConstantOverride("separation", 6);
        middle.AddChild(list);
        var title = new Label { Text = "Landmark climbs" };
        title.AddThemeFontSizeOverride("font_size", 30);
        list.AddChild(title);
        for (int i = 0; i < ClimbLevel.All.Length; i++)
        {
            int n = i;
            var climb = ClimbLevel.All[i];
            var button = new Button { Name = "Climb" + i, Text = $"{i + 1}. {Trial.Label(climb.Course)}   ({climb.Height:0} m)", Alignment = HorizontalAlignment.Left };
            button.Pressed += () => { Close(); ClimbLevel.Open(Player, n); };
            list.AddChild(button);
            if (i == 0) button.GrabFocus();
        }
        var drag = new CheckButton { Name = "Drag", Text = "Drag limbs with the mouse", ButtonPressed = Player.Drag.Enabled };
        drag.Toggled += on => { Player.Drag.Enabled = on; Player.GetParent().GetNodeOrNull<PauseMenu>("PauseMenu")?.SaveDrag(); };
        list.AddChild(drag);
        var back = new Button { Name = "Back", Text = "Back" };
        back.Pressed += Back;
        list.AddChild(back);
        MenuSounds.Hear(this);
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsActionPressed("ui_cancel") && e is not InputEventKey { Keycode: Key.Escape }) { GetViewport().SetInputAsHandled(); Back(); }
        else if (e.IsActionPressed("pause")) Close();       // and the pause menu opens on the same press
    }

    private void Back()
    {
        bool climbing = Player.GetParent().GetChildren().OfType<ClimbLevel>().Any();
        Close();
        if (!climbing) StartMenu.Back(GetTree());
    }

    private void Close()
    {
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        QueueFree();
    }
}

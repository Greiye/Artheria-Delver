using System;
using Godot;

namespace ParkourDialogue;

// Proximity prompt + interact key. Host sets the player node, dialogue
// resource/cue, and SyncState (copy stats/class into DialogueState).
// One shared DialogueState per Talkable keeps flags across conversations.
public partial class Talkable : Node3D
{
    [Export] public string ResourcePath { get; set; } = "";
    [Export] public string Cue { get; set; } = "start";
    [Export] public string Prompt { get; set; } = "[E] Talk";
    [Export] public float Radius { get; set; } = 2.5f;

    public Node3D Player { get; set; }
    public DialogueService Service { get; set; }
    public Action<DialogueState> SyncState { get; set; }
    public DialogueState State { get; } = new();
    public bool InRange { get; private set; }

    private Label _prompt;

    public override void _Ready()
    {
        var layer = new CanvasLayer { Layer = 39 };
        AddChild(layer);
        _prompt = new Label { Text = Prompt, Visible = false };
        _prompt.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _prompt.OffsetTop = -120;
        layer.AddChild(_prompt);
    }

    public override void _Process(double delta)
    {
        InRange = Player != null && Service is { IsActive: false }
            && GlobalPosition.DistanceTo(Player.GlobalPosition) <= Radius;
        _prompt.Visible = InRange;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!InRange) return;
        bool pressed = e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.E }
            || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Y };
        if (pressed) _ = Talk();
    }

    public async System.Threading.Tasks.Task<bool> Talk()
    {
        if (Service == null) return false;
        SyncState?.Invoke(State);
        return await Service.StartTalk(GD.Load<Resource>(ResourcePath), Cue, State);
    }
}

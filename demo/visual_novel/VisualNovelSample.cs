using Godot;

// What the visual novel screen can do, opened from Works In Progress: a line, three cards, and an answer to each.
public partial class VisualNovelSample : Node
{
    public override void _Ready() => Ask("Three things on the table. Take one, or tell me I'm wrong about you.");

    private void Ask(string line)
    {
        var screen = VisualNovel.Open(this, "Sample");
        screen.Say("Somebody", line);
        var first = screen.Card("SampleTorch", "A torch", "Choose", ["floor2-torch-lit.glb"], 0.075f, () => Ask("Light. Sensible. Dull."), lit: true);
        screen.Card("SampleRope", "A rope", "Choose", ["floor2-rope-coil.glb"], 0.280f, () => Ask("So you plan on coming back up."));
        screen.Card("SampleLeave", "Main menu", "Leave", ["floor2-grapple.glb"], 0.485f, () => StartMenu.Back(GetTree()));
        first.GrabFocus();
    }
}

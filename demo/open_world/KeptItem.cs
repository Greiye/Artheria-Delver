using Godot;
using WorldStream;

// Something to take from a streamed cell, once
public partial class KeptItem : Node3D, ICellState
{
    [Export] public string What { get; set; } = "Purse";
    [Export] public Mesh Looks { get; set; }
    public bool Taken { get; private set; }
    public Variant Save() => Taken;
    public void Load(Variant was) => Taken = was.AsBool();

    public override void _Ready()
    {
        if (Taken) { Visible = false; return; }
        AddChild(new MeshInstance3D { Mesh = Looks });
        AddChild(new Interactable { Called = What, Prompt = () => $"Take {What.ToLower()}", Enabled = () => !Taken, Act = Take, AnchorHeight = 0.6f });
    }

    public void Take()
    {
        (Taken, Visible) = (true, false);
        OpenWorld.Now?.Player.Found(What);
    }
}

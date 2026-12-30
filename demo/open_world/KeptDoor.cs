using Godot;
using WorldStream;

// A door in a streamed cell. Stays as it was left
public partial class KeptDoor : Node3D, ICellState
{
    [Export] public bool Open { get; set; }
    public Variant Save() => Open;
    public void Load(Variant was) => Open = was.AsBool();

    private CampaignDoor _door;

    public override void _Ready()
    {
        AddChild(_door = new CampaignDoor { Name = "Door" });
        _door.Open = Open;
        AddChild(new Interactable { Called = "Door", Prompt = () => Open ? "Close" : "Open", Act = Use });
    }

    public void Use()
    {
        _door.Open = Open = !Open;
        OpenWorld.Now?.Player.HitSounds.Play("door_swing", GlobalPosition, -6f, 1f);
    }
}

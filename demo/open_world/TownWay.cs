using Godot;

// A corner of the town's paths. To holds the names of those one can walk to from it, and back
public partial class TownWay : Marker3D
{
    [Export] public string To { get; set; } = "";
}

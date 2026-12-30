using Godot;

namespace BuildingModule;

// The machines of a place that isn't a building file, put together part by part. BuildingMachines.Of runs them.
// Reach is how far a dart, a flame, a blade's arm, a crusher's head or a tripwire goes: nothing is there to work it out from.
public sealed class MachineTable
{
    private static readonly GDScript Catalog = GD.Load<GDScript>("res://addons/machines/machine_catalog.gd"), Turning = GD.Load<GDScript>("res://addons/machines/rotation_parts.gd");

    private readonly Godot.Collections.Array _parts = [], _links = [];

    internal Godot.Collections.Dictionary Rows => new() { ["version"] = 1, ["parts"] = _parts, ["links"] = _links };

    // at: the middle of its underside. yaw turns its front from +Z. time: seconds until a trap is ready again; 0 is the part's own
    public int Add(string type, Vector3 at, float yaw = 0f, float reach = 0f, float time = 0f) => Keep((Godot.Collections.Dictionary)Catalog.Call("part_json", type, at, yaw, false), reach, time);

    // Something that turns, on a half metre grid. at: its middle. front: along its axle
    public int Turn(string type, Vector3 at, Vector3 front, float reach = 0f, float swing = 0f)
    {
        var part = (Godot.Collections.Dictionary)Turning.Call("json", type, at, front);
        if (swing > 0f) part["swing"] = swing;
        return Keep(part, reach, 0f);
    }

    // Shafts end to end between two points on one line
    public void Shaft(Vector3 from, Vector3 to)
    {
        Vector3 way = (to - from).Normalized();
        for (float d = 0.25f; d < from.DistanceTo(to); d += 0.5f) Turn("mech_shaft", from + way * d, way.Abs());
    }

    public void Link(int from, int to, string port = "") => _links.Add(new Godot.Collections.Array { from, to, port });

    private int Keep(Godot.Collections.Dictionary part, float reach, float time)
    {
        int id = _parts.Count + 1;
        part["id"] = id;
        if (reach > 0f) part["reach"] = reach;
        if (time > 0f) part["time"] = time;
        _parts.Add(part);
        return id;
    }
}

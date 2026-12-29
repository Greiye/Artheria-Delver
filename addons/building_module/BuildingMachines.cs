using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace BuildingModule;

// One machine part. At is its middle, in the space of BuildingMachines. ByHand: a lever, button, chest or crank. Lasting: a trap
// that hurts for as long as someone stands in it, not once a strike
public sealed record MachinePart(int Id, string Type, string Name, Vector3 At, bool ByHand, bool Lasting)
{
    public Aabb Box { get; init; }      // in the same space
}

// Something a trap did to a body. Harm is fire, acid, pierce, crush, slash or shock. Health is what a strike takes, or this
// frame's share from a lasting trap. Way points from the trap to the body, level.
public readonly record struct MachineHit(Node3D Body, MachinePart Trap, string Harm, float Health, Vector3 Way);

// The levers, gates, doors, shafts, lifts and traps of a building, running. The work is done by addons/machines, which is
// Artheria-Architect's own machines/ folder, so they do here what they did in the editor.
// Say who is about with Bodies, and decide what a hit does in Hurt.
public partial class BuildingMachines : Node3D
{
    public const float BoulderRadius = 0.65f;       // MechTraps.BOULDER_RADIUS
    private const string Works = "res://addons/machines/machine_works.gd";

    // Who presses plates, keeps doors open, rides lifts and gets hurt. Their origin is at their feet
    public Func<IEnumerable<Node3D>> Bodies { get; set; } = () => [];
    public event Action<MachineHit> Hurt;
    public event Action<Node3D> Dropped;        // a trapdoor starts to open under them
    public event Action<MachinePart> Fell;      // what held it has gone, and so has the part
    public event Action<MachinePart, Vector3> Rammed;       // a boulder ran into something solid: where, in the world
    public IReadOnlyDictionary<int, MachinePart> Parts { get; private set; }

    private Node3D _works;
    private sealed class Boulder { public GodotObject Trap; public MachinePart Part; public Vector3 From, Way; public float Reach, Was; }
    private readonly List<Boulder> _boulders = new();
    private readonly List<long> _ids = new();
    private readonly List<Vector3> _feet = new();

    // Null when the file has none, or only some from a later version
    internal static BuildingMachines Of(BuildingFile data, uint layer)
    {
        if (data.Machines == "") return null;
        var works = (Node3D)GD.Load<GDScript>(Works).New();
        if (!(bool)works.Call("load_table", data.Machines, false, layer))
        {
            GD.PushWarning($"Building {data.Name}: its machines can't be read by this version");
            works.Free();
            return null;
        }
        var machines = new BuildingMachines { Name = "Machines", Transform = data.Settled, _works = works };
        machines.AddChild(works);
        works.Connect("harmed", Callable.From<long, long, string, float, bool>(machines.OnHarmed));
        works.Connect("dropped", Callable.From<long, long>((_, id) => { if (InstanceFromId((ulong)id) is Node3D body) machines.Dropped?.Invoke(body); }));
        machines.Dress(layer);
        return machines;
    }

    // Whenever the parts have been built
    private void Dress(uint layer)
    {
        _layer = layer;
        var shape = GD.Load<GDScript>("res://addons/machines/part_shape.gd");
        var site = _works.Get("site").AsGodotObject();
        Parts = ((Godot.Collections.Array)_works.Call("listing")).Select(row => (Godot.Collections.Array)row)
            .Select(row => new MachinePart((int)row[0], (string)row[1], (string)row[2], (Vector3)row[3], (bool)row[4], (bool)row[5]) { Box = (Aabb)shape.Call("saved_bounds", site.Call("part", row[0])) }).ToDictionary(part => part.Id);
        foreach (var node in _works.FindChildren("*", "AnimatableBody3D", true, false))
        {
            ((AnimatableBody3D)node).CollisionLayer = layer;
            node.SetMeta("surface", "wood");    // for footsteps
        }
        // Hidden plates, spikes and trapdoors look like the floor they lie in
        foreach (var node in _works.FindChildren("*", "MeshInstance3D", true, false))
            if (node.HasMeta("floor")) ((MeshInstance3D)node).MaterialOverride = DeltaTextures.Paint((Color)node.GetMeta("floor"));
        _boulders.Clear();
        foreach (var item in (Godot.Collections.Array)_works.Get("mech").AsGodotObject().Get("traps"))
        {
            var trap = item.AsGodotObject();
            if ((string)trap.Get("type") != "mech_boulder" || !(bool)trap.Get("blocked")) continue;
            var body = trap.Get("shape").AsGodotObject();
            _boulders.Add(new() { Trap = trap, Part = Parts[(int)trap.Get("id")], From = (Vector3)body.Get("centre"), Way = (Vector3)body.Get("dir"), Reach = (float)trap.Get("reach"), Was = (float)trap.Get("pos") });
        }
    }

    private uint _layer;

    // Takes parts away. The others go on as they were: the same site keeps its levers, timers and half-open doors
    internal void Drop(IReadOnlyCollection<int> ids)
    {
        var site = _works.Get("site").AsGodotObject();
        var decor = (Godot.Collections.Array)site.Get("decor");
        for (int i = decor.Count - 1; i >= 0; i--) if (ids.Contains((int)((Godot.Collections.Dictionary)decor[i])["id"])) decor.RemoveAt(i);
        var links = (Godot.Collections.Array)site.Get("links");
        for (int i = links.Count - 1; i >= 0; i--)
        {
            var link = links[i].AsGodotObject();
            if (ids.Contains((int)link.Get("from")) || ids.Contains((int)link.Get("to"))) links.RemoveAt(i);
        }
        var fell = ids.Select(id => Parts[id]).ToArray();
        _works.Call("set_up", site, _works.Get("sim").AsGodotObject().Get("_night"));
        Dress(_layer);
        foreach (var part in fell) Fell?.Invoke(part);
    }

    public bool Use(int id) => (bool)_works.Call("use", id);

    // What a part's signal says: a lever that is on, a lit gate
    public bool IsOn(int id) => (bool)_works.Get("sim").AsGodotObject().Call("signal_of", id);

    // 0 shut to 1 open
    public float Openness(int id) => (float)_works.Get("sim").AsGodotObject().Call("openness", id);

    public void SetNight(bool night) => _works.Get("sim").AsGodotObject().Call("set_night", night);

    public override void _PhysicsProcess(double delta)
    {
        _ids.Clear();
        _feet.Clear();
        Transform3D here = GlobalTransform.AffineInverse();
        foreach (var body in Bodies())
        {
            _ids.Add((long)body.GetInstanceId());
            _feet.Add(here * body.GlobalPosition);
        }
        _works.Call("step", delta, _ids.ToArray(), _feet.ToArray());
        foreach (var boulder in _boulders)
        {
            float now = (float)boulder.Trap.Get("pos");
            if (now >= boulder.Reach && boulder.Was < boulder.Reach) Rammed?.Invoke(boulder.Part, GlobalTransform * (boulder.From + boulder.Way * (now + BoulderRadius)));
            boulder.Was = now;
        }
        var lifted = (Godot.Collections.Dictionary)_works.Get("lifted");
        foreach (var (id, height) in lifted)
            if (InstanceFromId((ulong)(long)id) is Node3D body && body is not CharacterBody3D { Velocity.Y: > 0.01f })
                body.GlobalPosition = body.GlobalPosition with { Y = (GlobalTransform * new Vector3(0f, (float)height, 0f)).Y };
    }

    private void OnHarmed(long trap, long id, string harm, float health, bool first)
    {
        if (InstanceFromId((ulong)id) is not Node3D body) return;
        if (!Parts.TryGetValue((int)trap, out var part)) return;
        Vector3 way = (body.GlobalPosition - GlobalTransform * part.At) with { Y = 0f };
        Hurt?.Invoke(new(body, part, harm, health, way.LengthSquared() > 1e-4f ? way.Normalized() : Vector3.Zero));
    }
}

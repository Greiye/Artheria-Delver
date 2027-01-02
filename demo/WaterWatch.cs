using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;
using Swimming;

// Tells everyone in the scene how they stand in water, whichever kind of place it belongs to: pools, the river, flooded halls.
// They wade in it, swim where it is too deep to stand, and are under it once it closes over the head.
public partial class WaterWatch : Node
{
    private const float Splash = 0.3f;                  // how deep water soaks who stands in it, and puts out their fire, m
    private static WaterWatch _now;
    private readonly HashSet<Combatant> _wet = new();

    // Whoever adds water calls this. One is enough for a scene
    public static void Ensure(Node inside)
    {
        if (IsInstanceValid(_now) && !_now.IsQueuedForDeletion()) return;
        inside.GetTree().Root.CallDeferred(Node.MethodName.AddChild, _now = new WaterWatch { Name = "WaterWatch", ProcessPhysicsPriority = -5 });
    }

    // Feet a hair under the surface of the floor they stand on still count as on it
    public static WaterSample? Under(Vector3 feet) => Waters.At(feet + Vector3.Up * 0.05f);

    public override void _PhysicsProcess(double delta)
    {
        for (int i = 0; i < Combatant.All.Count; i++)
        {
            var who = Combatant.All[i];
            if (who.Body == null) continue;
            bool rides = who.Body is DemoPlayer { Ride: not null };
            if (!who.IsAlive || rides || Under(who.Body.GlobalPosition) is not { } water)
            {
                if (_wet.Remove(who)) Out(who);
                continue;
            }
            _wet.Add(who);
            float depth = water.Surface - who.Body.GlobalPosition.Y;
            (who.Wading, who.Swims, who.Submerged) = (water.Slow, depth > BuildingModule.BuildingLiquids.Wade, water.Dive && depth > who.Height * 0.9f);
            if (water.Dive && depth > Splash) who.Soak(1f, who.Swims ? 9f : depth + 0.05f);
        }
        _wet.RemoveWhere(who => !IsInstanceValid(who));
    }

    public override void _ExitTree()
    {
        foreach (var who in _wet) if (IsInstanceValid(who)) Out(who);
        _wet.Clear();
    }

    private static void Out(Combatant who) => (who.Wading, who.Swims, who.Submerged) = (1f, false, false);
}

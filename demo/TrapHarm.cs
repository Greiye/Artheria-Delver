using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;
using ParkourClasses;

// What a building's traps do to people here, and the context button on its levers. Traps have no side: whoever walks into one
// is hurt, enemies too. A raised guard stops darts and bullets; a dodge gets past anything.
public static class TrapHarm
{
    public const float Portion = 6f;            // Harm that runs on is dealt out this much at a time
    private const float Fall = 1f;              // Seconds in which nobody catches the rim of a trapdoor
    private const float Level = 2f;             // Levers on another floor are out of reach

    private const float Ram = 300f;             // What a boulder does to the wall that stops it: through stone in three rolls

    public static void Wire(Building building, Node3D player)
    {
        Attach(building, player);
        building.Repaired += () => Attach(building, player);        // its machines are new
    }

    private static void Attach(Building building, Node3D player)
    {
        if (building.Machines is not { } machines) return;
        Serve(machines, player);
        // A crusher does nothing to the floor it comes down on: it was built to strike there, and would soon be through it
        machines.Rammed += (_, at) => building.Damage(at, Ram, BuildingMachines.BoulderRadius, above: at.Y - BuildingMachines.BoulderRadius);     // not the floor it rolls on
    }

    // whom: those it minds, or everyone. deal: what is done with a blow, or it is simply taken
    public static void Serve(BuildingMachines machines, Node3D player, Func<Combatant, bool> whom = null, Action<Combatant, HitInfo> deal = null)
    {
        if (player is DemoPlayer { HitSounds: { } sounds }) TrapSounds.Hear(machines, sounds);
        machines.Bodies = () => Combatant.All.Where(c => c.IsAlive && c.Body != null && whom?.Invoke(c) != false).Select(c => c.Body);
        var waiting = new Dictionary<(int, Node3D), float>();
        machines.Hurt += hit =>
        {
            if (Combatant.All.FirstOrDefault(c => c.Body == hit.Body) is not { } who) return;
            float health = hit.Health;
            if (hit.Trap.Lasting)
            {
                health += waiting.GetValueOrDefault((hit.Trap.Id, hit.Body));
                waiting[(hit.Trap.Id, hit.Body)] = health < Portion ? health : 0f;
                if (health < Portion) return;
            }
            if (deal != null) deal(who, Blow(hit, health));
            else who.Take(Blow(hit, health));
        };
        machines.Dropped += body => (body as DemoPlayer)?.Motor.LoseFooting(Fall);
        machines.Dropped += body => (body as ClassEnemy)?.Motor.LoseFooting(Fall);
        var spots = new Dictionary<int, Interactable>();
        machines.Fell += part => { if (spots.Remove(part.Id, out var spot)) spot.QueueFree(); };
        foreach (var part in machines.Parts.Values.Where(p => p.ByHand))
        {
            var spot = new Interactable { Position = part.At, AnchorHeight = 0.25f, Range = 2f, Prompt = () => $"Use {part.Name.ToLowerInvariant()}", Act = () => machines.Use(part.Id) };
            spot.Enabled = () => Mathf.Abs(spot.GlobalPosition.Y - player.GlobalPosition.Y - 1f) < Level;
            machines.AddChild(spots[part.Id] = spot);
        }
    }

    public static HitInfo Blow(MachineHit hit, float health)
    {
        bool shot = hit.Trap.Type is "trap_darts" or "trap_turret";
        return new()
        {
            Damage = health,
            Direction = hit.Way,
            Unblockable = !shot,
            Ranged = shot,
            Cuts = hit.Harm is "slash" or "pierce",
            Burn = hit.Harm == "fire" ? 2f : 0f,
            Slow = hit.Harm == "shock" ? 0.6f : 0f,
            Shock = hit.Harm == "shock" ? 0.3f : 0f,
            Knockback = hit.Trap.Lasting ? 0f : hit.Harm == "crush" ? 5f : 1.5f,
            Poise = hit.Trap.Lasting ? 0f : health * 0.6f,
            Stun = hit.Trap.Lasting ? 0f : 0.25f,
            Floor = hit.Harm == "crush" && !hit.Trap.Lasting ? 1.2f : 0f,
            On = hit.Trap.Type is "trap_spikes" or "trap_shock" ? [BodyZone.LeftLeg, BodyZone.RightLeg] : null,
        };
    }
}

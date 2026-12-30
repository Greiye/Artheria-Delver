using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;
using ParkourClasses;

// What a building's water, lava and acid do to people: they slow whoever wades, hold up whoever is in too deep, and lava and
// acid hurt, whichever side one is on. Enemies go round what hurts and what is too deep, but can be knocked into it.
public partial class LiquidHarm : Node
{
    private const float Sink = -1.5f, Rise = 2.5f;      // m/s
    private const float Slowing = 40f, Rising = 30f;    // m/s², against the fall
    private const float Splash = 0.3f;                  // how deep water puts out who is on fire, m

    private BuildingLiquids _liquids;
    private readonly Dictionary<Combatant, float> _waiting = new();     // everyone who is in it, and the harm not yet dealt

    public static void Wire(Building building)
    {
        EnemyBrain.Shuns = ground => BuildingLiquids.Touching(ground, 1.5f) is { } touch && (touch.Skin.Harm != "" || touch.Depth > BuildingLiquids.Wade);
        Attach(building);
        building.Repaired += () => Attach(building);        // its liquids are new
    }

    private static void Attach(Building building) => building.Liquids?.AddChild(new LiquidHarm { _liquids = building.Liquids });

    public override void _PhysicsProcess(double delta)
    {
        foreach (var who in Combatant.All.ToArray())
        {
            if (!who.IsAlive || who.Body == null || _liquids.Touch(who.Body.GlobalPosition, who.Height) is not { } touch)
            {
                if (_waiting.Remove(who)) Out(who);
                continue;
            }
            (who.Wading, who.Swims) = (touch.Skin.Slow, touch.Depth > BuildingLiquids.Wade);
            float harm = _waiting.GetValueOrDefault(who) + touch.Skin.Damage * (float)delta;
            _waiting[who] = harm < TrapHarm.Portion ? harm : 0f;
            if (touch.Skin.Harm == "" && touch.Depth > Splash) who.Burning = 0f;
            if (harm >= TrapHarm.Portion) who.Take(new() { Damage = harm, Unblockable = true, Burn = touch.Skin.Harm == "fire" ? 2f : 0f });
        }
    }

    public override void _ExitTree()
    {
        foreach (var who in _waiting.Keys) if (IsInstanceValid(who)) Out(who);
        _waiting.Clear();
    }

    private static void Out(Combatant who) => (who.Wading, who.Swims) = (1f, false);

    // How fast someone in too deep goes up or down, from how fast they would fall
    public static float Swim(float fall, bool up, float dt)
        => up ? Mathf.MoveToward(fall, Rise, Rising * dt) : fall < Sink ? Mathf.MoveToward(fall, Sink, Slowing * dt) : fall;
}

using System.Collections.Generic;
using Godot;
using ParkourClasses;
using WorldStream;

// Where an enemy lives in a streamed cell. Beaten, it stays beaten. While it fights, OpenWorld has its cell held
public partial class KeptFoe : Node3D, ICellState
{
    public static readonly List<KeptFoe> Here = new();

    [Export] public string Kind { get; set; } = "Brawler";
    public ClassEnemy Foe { get; private set; }
    public bool Beaten { get; private set; }
    public bool Fighting => IsInstanceValid(Foe) && Foe.Combatant is { IsAlive: true, Downed: false } && (Foe.Brain?.Fighting ?? false);
    public Variant Save() => Beaten |= IsInstanceValid(Foe) && Foe.Combatant is not { IsAlive: true, Downed: false, Routed: false };
    public void Load(Variant was) => Beaten = was.AsBool();

    public override void _Ready()
    {
        Here.Add(this);
        if (!Beaten) CallDeferred(MethodName.Come);
    }

    private void Come()
    {
        if (!IsInsideTree() || OpenWorld.Now is not { } world) return;
        Foe = world.Player.MakeFoe(Kind, GlobalPosition, new EnemySquad(world.Player.FoeTuning) { Spares = world.Player.OffLimits }, GlobalRotation.Y);
    }

    public override void _ExitTree()
    {
        Here.Remove(this);
        if (IsInstanceValid(Foe)) Foe.QueueFree();
        Foe = null;
    }
}

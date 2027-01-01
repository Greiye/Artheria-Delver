using System.Collections.Generic;
using Godot;
using ParkourClasses;

// The allies at the player's side: how many, of which class, and the switches for how they behave. Nothing is kept after quitting.
public partial class DemoPlayer
{
    public static readonly Vector3 AllyArena = FoeArena + new Vector3(0f, 0f, 1f);
    private static readonly string[] AllyMix = ["Fighter", "Ranger", "Monk", "Sorcerer", "Boxer", "Bard"];

    public AllyTuning AllyTuning { get; } = new();
    public IReadOnlyList<ClassAlly> Allies => _allies;
    private readonly List<ClassAlly> _allies = new();
    private EnemySquad _band;
    private Combatant _lastFoe;         // who hit the player last
    private bool _alliesOn;
    private int _allyCount = 2;
    private string _allyKind = AnyClass;

    public bool AlliesOn { get => _alliesOn; set { if (_alliesOn == value) return; _alliesOn = value; SpawnAllies(); } }
    public int AllyCount { get => _allyCount; set { if (_allyCount == value) return; _allyCount = value; SpawnAllies(); } }
    public string AllyKind { get => _allyKind; set { if (_allyKind == value) return; _allyKind = value; SpawnAllies(); } }

    // Afresh, round the player
    public void SpawnAllies()
    {
        foreach (var ally in _allies) if (IsInstanceValid(ally)) { ally.Classes.Props?.PutDown(); ally.QueueFree(); }
        _allies.Clear();
        if (!_alliesOn) return;
        if (_band == null) Classes.Self.Struck += (hit, _, _) => { if (hit.Source is { } foe && foe.Team != Classes.Self.Team) { _lastFoe = foe; _band.Heed(foe); } };
        _band = new EnemySquad(AllyTuning) { Leader = Classes.Self, Focus = Fighting, Spares = c => !AllyTuning.Practice && c.Body is not (ClassEnemy or Ally) };
        for (int i = 0; i < _allyCount; i++) AddAlly(_allyKind == AnyClass ? AllyMix[i % AllyMix.Length] : _allyKind, ClassAlly.Spot(this, i) ?? GlobalPosition);
    }

    private void AddAlly(string kind, Vector3 at)
    {
        var ally = new ClassAlly { Kind = kind, Squad = _band, Player = this, Position = at, Rotation = Rotation };
        _allies.Add(ally);
        TakeIn(ally);
    }

    // One the dojo looks after: its own squad, menu switches leave it alone
    public ClassAlly MakeAlly(string kind, Vector3 at, EnemySquad squad)
    {
        var ally = new ClassAlly { Kind = kind, Squad = squad, Player = this, Position = at, Rotation = Rotation };
        TakeIn(ally);
        return ally;
    }

    // A squad of the player's own side, for someone the story brings along
    public EnemySquad MakeBand(AllyTuning tuning) => new(tuning) { Leader = Classes.Self, Focus = Fighting };

    // For the squads of enemies: whoever is in town, and allies while the switch has enemies leave them be
    public bool OffLimits(Combatant c) => (!AllyTuning.DrawFire && c.Body is ClassAlly) || (c.Body is { } body && TownArea.Holds(body.GlobalPosition));

    // Whom the player has locked on to, or else who hit them last
    private Combatant Fighting()
    {
        foreach (var foe in new[] { Classes.Target, _lastFoe })
            if (IsInstanceValid(foe) && !foe.IsQueuedForDeletion() && foe.IsAlive && foe.Team != Classes.Self.Team) return foe;
        return null;
    }
}

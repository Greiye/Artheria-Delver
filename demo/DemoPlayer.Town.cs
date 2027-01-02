using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The town layout: inside a TownArea there is no fighting. Weapons go away at its edge and stay away, no blow lands, enemies let go and no
// body goes limp; all of it is back outside. X only uses things, LT looks closely, LB is the journal and the senses.
public partial class DemoPlayer
{
    public const string TownTool = "grapple_throw";                 // LB
    public const float HoldToSense = 0.25f, CalmAfter = 0.3f;       // seconds held, and before it begins

    public bool InTown { get; private set; }
    public bool LooksClosely { get; private set; }
    public TownView TownSight { get; private set; }
    private float _calm, _toolFor = -1f, _sinceTown = 99f;

    private bool Peaceful => !Bare && !Aside && !Classes.InCombat && Classes.Self.IsAlive && Classes.Self.HeldBy == null && Classes.Fallen == null && !MovesLimbs
        && Weapons.Current == Weapon.None && Orbs.Held == SpellOrbs.OrbKind.None && PropHands.Held == null && WipVelocity == null
        && Classes.Kit is not (ParkourSports.BasketballKit or BardKit { Playing: true }) && TownArea.Holds(GlobalPosition);

    private void SetUpTown()
    {
        Combatant.Peace = TownArea.Holds;
        Hud.GetParent().AddChild(TownSight = new TownView { Player = this });
        Hud.GetParent().MoveChild(TownSight, 0);
    }

    // Before anything hears a button
    private void ReadTown(float dt)
    {
        bool safe = TownArea.Holds(GlobalPosition), was = InTown;
        Motor.NoRagdoll = safe && Classes.Self.IsAlive;
        bool plays = Classes.Kit is ParkourSports.BasketballKit or BardKit { Playing: true };
        Classes.AtPeace = safe && !plays;
        if (safe && !plays) PutAway();
        bool peace = Peaceful;
        _calm = peace ? _calm + dt : 0f;
        InTown = peace && (was || _calm > CalmAfter);
        if (InTown != was)
        {
            PropHands.Listens = !InTown;        // RT picks nothing up to swing. X still does
            if (InTown && _sinceTown > 10f) { Flash("Town buttons"); Classes.Say("Town buttons"); }
        }
        _sinceTown = InTown ? 0f : _sinceTown + dt;
        LooksClosely = InTown && !LineHasLeft && !Wheel.IsOpen && Input.IsActionPressed(ButtonMap.Id("aim"));
        bool senses = false;
        if (!InTown) _toolFor = -1f;
        else
        {
            StringName tool = ButtonMap.Id(TownTool);
            if (Input.IsActionJustPressed(ButtonMap.Id(ClassController.LockAction)) && Classes.Kit is not { NonCombat: true }) Classes.Say("No fighting in town");
            if (Input.IsActionJustPressed(tool)) _toolFor = 0f;
            if (_toolFor >= 0f)
            {
                if (Input.IsActionPressed(tool)) senses = (_toolFor += dt) >= HoldToSense;
                else
                {
                    if (_toolFor < HoldToSense) OpenWorld.Now?.OpenJournal();       // the only place with one so far
                    _toolFor = -1f;
                }
            }
        }
        TownSight.Tick(dt, LooksClosely, senses);
    }

    private void PutAway()
    {
        if (Classes.InCombat) Classes.StandDown();
        if (Orbs.Held != SpellOrbs.OrbKind.None) EquipOrb(SpellOrbs.OrbKind.None);
        if (Weapons.Current == Weapon.None) return;
        _last = InHand ?? _last;        // what a tap brings back outside
        Weapons.Draw(Weapon.None);
    }

    // The wheel in town only chooses what comes out first outside. Gear is worn at once, as anywhere
    private void PickInTown(WeaponItem item)
    {
        if (ChooseGear(item)) return;
        if (Classes.Kit == null) _last = item ?? _last;
        else if (item != null && Classes.Carried.Contains(item)) Classes.Sword.Item = item;
        string said = item != null ? $"{item.Name}: ready outside town" : "Weapons stay away in town";
        Flash(said);
        Classes.Say(said);
    }

    private string TownText(PadSlot slot) => slot switch
    {
        PadSlot.X => InteractPrompt == "" || !_usingPad ? "" : "Interact",
        PadSlot.LT => "Look closely (hold)",
        PadSlot.LB => TownToolText,
        _ => null,
    };

    private static string TownToolText => OpenWorld.Now != null ? "Journal, senses (hold)" : "Senses (hold)";
}

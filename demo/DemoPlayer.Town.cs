using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The town layout: inside a TownArea, with weapons away and nobody after the player, no button hurts anyone. X only uses things, LT looks
// closely, LB is the journal and the senses, and weapons take a held R3. Being hit, or drawing, ends it.
public partial class DemoPlayer
{
    public const string TownTool = "grapple_throw";                 // LB
    public const float HoldToDraw = 0.4f, HoldToSense = 0.25f;      // seconds
    private const float CalmAfter = 0.3f, CalmAfterHurt = 5f;       // seconds before it comes back

    public bool InTown { get; private set; }
    public bool LooksClosely { get; private set; }
    public TownView TownSight { get; private set; }
    private float _calm, _drawFor = -1f, _toolFor = -1f, _sinceTown = 99f;
    private bool _picked;
    private WeaponItem _pick;           // what R3 brings out, once chosen on the wheel. Null is the class's own, or none

    private bool Peaceful => !Bare && !Aside && !Classes.InCombat && Classes.Self.IsAlive && Classes.Self.HeldBy == null && Classes.Fallen == null && !MovesLimbs
        && Weapons.Current == Weapon.None && Orbs.Held == SpellOrbs.OrbKind.None && PropHands.Held == null && WipVelocity == null && !Music.Threatened && _sinceHurt > CalmAfterHurt
        && Classes.Kit is not (ParkourSports.BasketballKit or BardKit { Playing: true }) && TownArea.Holds(GlobalPosition);

    private void SetUpTown()
    {
        Hud.GetParent().AddChild(TownSight = new TownView { Player = this });
        Hud.GetParent().MoveChild(TownSight, 0);
    }

    // Before anything hears a button
    private void ReadTown(float dt)
    {
        bool peace = Peaceful, was = InTown;
        _calm = peace ? _calm + dt : 0f;
        InTown = peace && (was || _calm > CalmAfter);
        if (InTown != was)
        {
            Classes.AtPeace = InTown;
            PropHands.Listens = !InTown;        // RT picks nothing up to swing. X still does
            if (InTown && _sinceTown > 10f) { Flash("Town buttons"); Classes.Say("Town buttons"); }
        }
        _sinceTown = InTown ? 0f : _sinceTown + dt;
        LooksClosely = InTown && !LineHasLeft && !Wheel.IsOpen && Input.IsActionPressed(ButtonMap.Id("aim"));
        bool senses = false;
        if (!InTown) _drawFor = _toolFor = -1f;
        else
        {
            StringName draw = ButtonMap.Id(ClassController.LockAction), tool = ButtonMap.Id(TownTool);
            if (Input.IsActionJustPressed(draw)) _drawFor = 0f;
            else if (!Input.IsActionPressed(draw)) _drawFor = -1f;
            if (_drawFor >= 0f && (_drawFor += dt) >= HoldToDraw) { _drawFor = -1f; DrawInTown(); }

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

    private void DrawInTown()
    {
        if (Classes.Kit == null)
        {
            var item = _picked ? _pick : _last;
            if (item == null) foreach (var own in Weapons.Items) if (own.Slot != Weapon.Knife || own.Count > 0) { item = own; break; }
            if (item == null) Classes.Say("Nothing to draw"); else Choose(item);
        }
        else if (Classes.Kit.NonCombat) Classes.Say("Nothing to draw");
        else if (_picked && _pick != null && Classes.Carried.Contains(_pick)) Classes.Hold(_pick);
        else Classes.TakeUp();
    }

    // The wheel in town only chooses. Gear is worn at once, as anywhere
    private void PickInTown(WeaponItem item)
    {
        if (ChooseGear(item)) return;
        (_picked, _pick) = (true, item);
        string said = $"{MoveList.ButtonFor(ClassController.LockAction, _usingPad)} (hold) draws {(item != null ? item.Name.ToLower() : Classes.Kit != null ? "your own weapon" : "the first weapon")}";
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

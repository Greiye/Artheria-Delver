using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Profession: Sword-rider. A ClassKit by seam, a profession by label — it
// lives in the training-range WIP bay only and is never wired into the
// dungeon. The kit carries identity, buttons and the pure core; the bay
// (demo/wip) drives the core because kit Tick only runs in combat stance,
// and riding is not combat. Tricks v1: ollie + kickflip only.
public class SwordRiderKit : ClassKit
{
    public SwordRiderCore Core { get; } = new();
    public FlickDetector Flick { get; } = new();

    public override ClassDefinition Definition { get; } =
        new("Sword-rider", 12, 1f, MoveSet.All, [], 100f, 0.95f)
        { Shirt = new(0.55f, 0.85f, 0.95f), Learns = new() { [WeaponFamily.Blades] = 1.3f } };

    public override KitAction[] Actions { get; } =
    [
        new("rider_stance", PadSlot.Y),     // draw from / sheathe to the back slot
        new("rider_pulse", PadSlot.RT),     // mana-pulse (the push)
        new("rider_bail", PadSlot.B),       // step off and let it fall (WIP practice)
        new("rider_flick", PadSlot.X),      // reminder only: tricks are right-stick flicks
    ];

    public override bool ClaimsFlick => true;   // right stick is the sword while riding
    public override bool TakesLook => Core.Riding;
    public override string WeaponInHand => WeaponFamiliarity.Unarmed;
    public override string Status => Core.State switch
    {
        RiderSwordState.Riding => "Riding — RS flick up: ollie, up+corner: kickflip",
        RiderSwordState.Deploying => "Drawing from back slot…",
        RiderSwordState.Dismissing => "Sheathing to back slot…",
        RiderSwordState.Dropped => "Sword down — walk over it to sheathe",
        _ => "Profession (WIP bay): Y draws the sword from your back",
    };

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.Y => Core.Riding ? "Sheathe sword (back slot)" : "Draw sword, ride it",
        PadSlot.RT => "Mana-pulse",
        PadSlot.B => "Bail (practice)",
        PadSlot.X => "Ollie / kickflip: right-stick flicks",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "Profession — WIP bay only", (PadSlot.Y, "Draw sword, ride it: from your back slot, never summoned. Again to sheathe. Works mid-air"),
            (PadSlot.RT, "Mana-pulse: the push, up to full ride speed"), (PadSlot.B, "Bail (practice): sword stays where it falls, walk over it to sheathe"),
            (PadSlot.X, "Ollie / kickflip: right-stick flicks — up is ollie, up+corner is kickflip. Left stick carves")),
    ];

    public override string SheetNote =>
        "Sword-rider is a WIP profession: it only works inside the fenced WIP bay in the training range, never in the dungeon. " +
        "The sword is not summonable — back slot out, back slot back. Ollie and kickflip are the only tricks for now.";

    // Riding is not combat; the bay drives Core. Nothing to do in stance.
    public override void Tick(float dt, Vector3 wishDir) { }

    public override void Exit() => Core.ForceBackSlot();
    public override void Unequip() => Core.ForceBackSlot();
}

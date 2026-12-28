using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Profession: Literal Trickster. A ClassKit by seam, a profession by label —
// WIP bay only, never the dungeon, and a separate module from Sword-rider
// (no combined combos). One move: the butterfly kick, expression only, no
// hitbox. Procedural pose for now; Michael adds mocap later. The bay drives
// the core because kit Tick only runs in combat stance.
public class LiteralTricksterKit : ClassKit
{
    public TricksterCore Core { get; } = new();

    public override ClassDefinition Definition { get; } =
        new("Literal Trickster", 14, 1.02f, MoveSet.All, [], 90f, 0.9f)
        { Shirt = new(0.95f, 0.65f, 0.35f), Learns = new() { [WeaponFamily.Unarmed] = 1.2f } };

    public override KitAction[] Actions { get; } =
    [
        new("trick_butterfly", PadSlot.RB),   // held with jump: butterfly kick
        new("trick_reminder", PadSlot.X),     // reminder only: the kick is jump + RB
    ];

    public override string WeaponInHand => WeaponFamiliarity.Unarmed;
    public override string Status => Core.Spinning
        ? "Butterfly kick — left stick steers the spin"
        : "Profession (WIP bay): jump + RB, butterfly kick";

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.RB => "Butterfly kick (with jump)",
        PadSlot.X => "Butterfly kick needs jump + RB",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "Profession — WIP bay only", (PadSlot.RB, "Butterfly kick (with jump): left stick steers spin speed, release to spot the landing"),
            (PadSlot.X, "Butterfly kick needs jump + RB: expression only, it hits nothing")),
    ];

    public override string SheetNote =>
        "Literal Trickster is a WIP profession: it only works inside the fenced WIP bay in the training range, never in the dungeon. " +
        "One move for now, expression only — it hits nothing. The module grows after the feel is rated.";

    public override void Tick(float dt, Vector3 wishDir) { }

    public override void Exit() => Core.Reset();
    public override void Unequip() => Core.Reset();
}

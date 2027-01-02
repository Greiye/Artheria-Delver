using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;
using SpellOrbs;

// The toys off the toy rack. They are on the items page of the wheel beside the orbs, and fill the hand as an orb does: DemoPlayer.Orbs.cs
public partial class DemoPlayer
{
    public const string ToyAltAction = "toy_alt";
    public ToyRig Toys { get; private set; }

    private static readonly (ToyKind Kind, WeaponItem Item)[] AllToys =
    [
        (ToyKind.Nailgun, Toy_("toy_nailgun", "Nailgun")), (ToyKind.Lasso, Toy_("toy_lasso", "Lasso")), (ToyKind.Flamethrower, Toy_("toy_flamethrower", "Flamethrower")),
        (ToyKind.Grease, Toy_("toy_grease", "Grease flask")), (ToyKind.Wand, Toy_("toy_wand", "Wand")),
    ];
    private static WeaponItem Toy_(string id, string name) => new() { Id = id, Name = name, Slot = Weapon.None };
    private readonly HashSet<ToyKind> _toys = new();
    public event System.Action ToysChanged;
    private WeaponItem[] _packedOrbs = [];

    public bool HasToy(ToyKind kind) => _toys.Contains(kind);
    private IEnumerable<WeaponItem> ToysToHand => AllToys.Where(t => _toys.Contains(t.Kind)).Select(t => t.Item);
    private static ToyKind ToyOf(WeaponItem item) => item == null ? ToyKind.None : AllToys.FirstOrDefault(t => t.Item == item).Kind;
    private WeaponItem HeldToyItem => Toys.Kind == ToyKind.None ? null : AllToys.First(t => t.Kind == Toys.Kind).Item;
    private bool HandHolds => Orbs.Held != OrbKind.None || Toys.Kind != ToyKind.None;

    private void SetUpToys()
    {
        PadLayout.Register(ToyAltAction, axis: JoyAxis.TriggerLeft, mouse: MouseButton.Right, use: ParkourMovement.ButtonUse.Orb);
        AddChild(Toys = new ToyRig { Player = this });
    }

    // From the rack and straight into the hand
    public void TakeToy(ToyKind kind)
    {
        _toys.Add(kind);
        ToysChanged?.Invoke();
        CarryOrbs(_packedOrbs);
        EquipToy(kind);
    }

    public void ReturnToy(ToyKind kind)
    {
        if (Toys.Kind == kind) EquipToy(ToyKind.None);
        _toys.Remove(kind);
        ToysChanged?.Invoke();
        if (ToyOf(_last) == kind) _last = null;
        CarryOrbs(_packedOrbs);
    }

    public void EquipToy(ToyKind kind)
    {
        if (kind == Toys.Kind) return;
        if (kind != ToyKind.None)
        {
            if (Orbs.Held != OrbKind.None) EquipOrb(OrbKind.None);
            if (Classes.SwordOut) Classes.Hold(null);
            if (Classes.InCombat) Classes.StandDown();
            Weapons.Draw(Weapon.None);
        }
        Toys.Take(kind);
        Classes.HandTaken = kind != ToyKind.None;
    }

    private void ReadToys(float dt)
    {
        if (Toys.Kind == ToyKind.None) return;
        // A death or another weapon in hand puts it away
        if (!Classes.Self.IsAlive || Weapons.Current != Weapon.None || Classes.SwordOut || Classes.Kit?.HandsFull == true || PropHands.Held != null) { EquipToy(ToyKind.None); return; }
        bool free = !Wheel.IsOpen && !Motor.IsRagdolling && Classes.Self.HeldBy == null;
        Toys.Tick(dt, free && Input.IsActionPressed(UseOrbAction), free && Input.IsActionPressed(ToyAltAction));
    }

    private string ToyText(PadSlot slot) => Toys.Held is not { } toy ? null : slot switch { PadSlot.RT => Capital(toy.Use), PadSlot.LT => toy.Alt == "-" ? "" : Capital(toy.Alt), _ => null };
    private static string Capital(string text) => char.ToUpper(text[0]) + text[1..];
}

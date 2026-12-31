using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The pack: a grid of what the player has picked up, and the armor being worn. While it is in use (OpenPack: the hall, so far) it says which
// steered weapons and orbs there are to choose from. The pistol, knives and hammer are on the belt and take no room.
public partial class DemoPlayer
{
    public PackGrid Pack { get; } = new(10, 5);
    public PackKind Suit { get; private set; }
    public PackKind Helmet { get; private set; }
    public bool HasPack { get; private set; }
    public event Action PackChanged;

    private readonly Dictionary<string, WeaponItem> _steered = new();

    public bool Has(string id) => Pack.Find(id) != null || Suit?.Id == id || Helmet?.Id == id;

    // From the scene, once. What was in it last time is still there; the first time it is a sword
    public void OpenPack() => Callable.From(() =>
    {
        HasPack = true;
        Unpack();
        UsePack();
    }).CallDeferred();

    // True when there was room, or it is there already
    public bool Pocket(PackKind kind) => Has(kind.Id) || (Pack.Lay(kind.Id, kind.Size) && Repacked());

    public bool Discard(string id)
    {
        if (!Has(id)) return false;
        Pack.Lift(id);
        if (Suit?.Id == id) Suit = null;
        if (Helmet?.Id == id) Helmet = null;
        return Repacked();
    }

    // Out of the pack and on. What was worn there goes into the pack, and with no room for that nothing changes
    public bool PutOn(PackKind kind)
    {
        if (kind?.Armor == null || Pack.Find(kind.Id) is not { } was) return false;
        Pack.Lift(kind.Id);
        if ((kind.Armor.OnHead ? Helmet : Suit) is { } old && !Pack.Lay(old.Id, old.Size)) { Pack.Lay(was); return false; }
        if (kind.Armor.OnHead) Helmet = kind; else Suit = kind;
        return Repacked();
    }

    // Off and into the pack, there or wherever there is room
    public bool TakeOff(PackKind kind, PackGrid.Laid? there = null)
    {
        if (kind == null || (Suit != kind && Helmet != kind)) return false;
        if (!(there is { } at ? Pack.Lay(at) : Pack.Lay(kind.Id, kind.Size))) return false;
        if (Suit == kind) Suit = null; else Helmet = null;
        return Repacked();
    }

    public bool Move(PackGrid.Laid to) => Pack.Lay(to) && Repacked();

    private bool Repacked()
    {
        UsePack();
        OptionsStore.WriteSection("pack", new()
        {
            ["items"] = string.Join(";", Pack.All.Select(l => $"{l.Id},{l.At.X},{l.At.Y},{(l.Turned ? 1 : 0)}")), ["suit"] = Suit?.Id ?? "", ["helmet"] = Helmet?.Id ?? "",
        });
        PackChanged?.Invoke();
        return true;
    }

    private void Unpack()
    {
        var saved = OptionsStore.ReadSection("pack");
        Pack.All.Clear();
        string Saved(string key) => saved.TryGetValue(key, out var text) ? text.AsString() : "";
        if (!saved.ContainsKey("items")) Pack.Lay(WeaponFamiliarity.Sword, PackKind.Named(WeaponFamiliarity.Sword).Size);
        foreach (string[] item in Saved("items").Split(';').Select(i => i.Split(',')))
            if (item.Length == 4 && PackKind.Named(item[0]) is { } kind && int.TryParse(item[1], out int x) && int.TryParse(item[2], out int y) && !Pack.Lay(new PackGrid.Laid(kind.Id, new(x, y), kind.Size, item[3] == "1")))
                Pack.Lay(kind.Id, kind.Size);
        Suit = PackKind.Named(Saved("suit")) is { Armor.OnHead: false } suit && Pack.Find(suit.Id) == null ? suit : null;
        Helmet = PackKind.Named(Saved("helmet")) is { Armor.OnHead: true } helmet && Pack.Find(helmet.Id) == null ? helmet : null;
        PackChanged?.Invoke();
    }

    // Makes the wheels, the body and its toughness fit what is in the pack
    private void UsePack()
    {
        if (!HasPack || Weapons?.Skeleton == null || _orbItems == null) return;
        WeaponItem[] steered = [.. SteeredWeapon.All.Where(k => Pack.Find(k.Id) != null).Select(k => _steered.TryGetValue(k.Id, out var item) ? item : _steered[k.Id] = k.Item())];
        if (!steered.SequenceEqual(Classes.Carried))
        {
            if (steered.Contains(Classes.Sword.Item)) { Classes.Carried.Clear(); Classes.Carried.AddRange(steered); }     // what is in the hand stays there
            else Classes.Carry(steered);
        }
        CarryOrbs([.. AllOrbs.Where(o => Pack.Find(o.Id) != null)]);
        Armor[] worn = [.. new[] { Suit?.Armor, Helmet?.Armor }.Where(a => a != null)];
        if (worn.SequenceEqual(Classes.Self.Worn)) return;
        Classes.Self.Worn = worn;
        PlateArmor.Wear(Weapons.Skeleton, worn);
        float burden = worn.Aggregate(1f, (all, a) => all * a.Burden);
        (Motor.CadenceScale, Motor.StaminaUse) = (burden, burden);
    }
}

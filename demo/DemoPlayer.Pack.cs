using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The pack: what the player has picked up and where it is, and the armor being worn. While it is in use (OpenPack: the hall, so far) it says
// which steered weapons and orbs are to hand. The pistol, knives and hammer the body carries by itself take no room.
public partial class DemoPlayer
{
    public PackGrid Pack { get; } = new(PackPlace.Board.X, PackPlace.Board.Y);       // every place is a region of it
    public PackKind Suit { get; private set; }
    public PackKind Helmet { get; private set; }
    public bool HasPack { get; private set; }
    public event Action PackChanged;

    private readonly Dictionary<string, WeaponItem> _steered = new();
    private readonly Dictionary<string, PackKind> _bags = new();       // by where each is worn
    private PackGear _gear;

    // In the order a thing picked up is put somewhere
    private static readonly string[] Order = ["hipL", "hipR", "back", "sideL", "sideR", "pockets", "thigh", "pack"];

    public IReadOnlyCollection<PackKind> Bags => _bags.Values;
    public IEnumerable<PackPlace> Places => _bags.Values.SelectMany(b => b.Bag.Places).Append(PackPlace.Pockets).OrderBy(p => Array.IndexOf(Order, p.Id));
    public PackPlace PlaceAt(Vector2I square) => Places.FirstOrDefault(p => p.At.HasPoint(square));
    public PackPlace PlaceOf(string id) => Pack.Find(id) is { } laid ? PlaceAt(laid.At) : null;

    // What is on this square: in a slot, whatever the slot holds
    public PackGrid.Laid? ItemAt(Vector2I square) => PlaceAt(square) is { Slot: true } slot ? Pack.All.Where(l => slot.At.HasPoint(l.At)).Select(l => (PackGrid.Laid?)l).FirstOrDefault() : Pack.On(square);

    public bool Fits(PackGrid.Laid what) => PlaceAt(what.At) is { } place && place.At.Encloses(what.Area) && place.Allows(PackKind.Named(what.Id)) && Pack.Fits(what)
        && (!place.Slot || Pack.All.All(l => l.Id == what.Id || !place.At.HasPoint(l.At)));

    // Where there is room for it, upright if it can
    private PackGrid.Laid? Room(PackKind kind, bool slots = true)
    {
        foreach (var place in Places.Where(p => slots || !p.Slot))
            foreach (bool turned in new[] { false, true })
                for (int y = place.At.Position.Y; y < place.At.End.Y; y++)
                    for (int x = place.At.Position.X; x < place.At.End.X; x++)
                        if (new PackGrid.Laid(kind.Id, new(x, y), kind.Size, turned) is var there && (!place.Slot || there.At == place.At.Position) && Fits(there)) return there;
        return null;
    }

    public bool Has(string id) => Pack.Find(id) != null || Suit?.Id == id || Helmet?.Id == id || _bags.Values.Any(b => b.Id == id);

    // From the scene, once. What was carried last time is still there; the first time it is a belt with a sword on it
    public static void BindPack() => PadLayout.Register(PackAction, JoyButton.Back, key: Key.I, use: ParkourMovement.ButtonUse.Always);

    public void OpenPack() => Callable.From(() =>
    {
        HasPack = true;
        Unpack();
        if (YardRules) { EmptyHands(); AddSummoners(GetParent()); }
        UsePack();
    }).CallDeferred();

    // True when there was room, or it is carried already. A bag is put on, and armor with nowhere to go is too
    public bool Pocket(PackKind kind)
    {
        if (Has(kind.Id)) return true;
        if (kind.Bag != null) return Rewear(kind.Bag.On, kind);
        if (Room(kind) is { } there) return Pack.Lay(there) && Repacked();
        if (kind.Armor == null || (kind.Armor.OnHead ? Helmet : Suit) != null) return false;
        if (kind.Armor.OnHead) Helmet = kind; else Suit = kind;
        return Repacked();
    }

    public bool Discard(string id)
    {
        if (!Has(id)) return false;
        if (_bags.Values.FirstOrDefault(b => b.Id == id) is { } bag) return Rewear(bag.Bag.On, null);
        Pack.Lift(id);
        if (Suit?.Id == id) Suit = null;
        if (Helmet?.Id == id) Helmet = null;
        return Repacked();
    }

    // Changes what is worn there. What was in it moves to wherever else there is room, and with none nothing changes
    private bool Rewear(string on, PackKind bag)
    {
        var was = Pack.All.ToArray();
        var old = _bags.GetValueOrDefault(on);
        if (bag == null) _bags.Remove(on); else _bags[on] = bag;
        var loose = was.Where(l => PlaceAt(l.At) is not { } place || !place.At.Encloses(l.Area) || (old?.Bag.Places.Any(p => p.At.HasPoint(l.At)) == true && !place.Allows(PackKind.Named(l.Id)))).ToArray();
        foreach (var laid in loose) Pack.Lift(laid.Id);
        foreach (var laid in loose)
        {
            if (Room(PackKind.Named(laid.Id)) is { } there && Pack.Lay(there)) continue;
            if (old == null) _bags.Remove(on); else _bags[on] = old;
            Pack.All.Clear();
            Pack.All.AddRange(was);
            return false;
        }
        return Repacked();
    }

    // Out of the pack and on. What was worn there goes into the pack, and with no room for that nothing changes
    public bool PutOn(PackKind kind)
    {
        if (kind?.Armor == null || Pack.Find(kind.Id) is not { } was) return false;
        Pack.Lift(kind.Id);
        if ((kind.Armor.OnHead ? Helmet : Suit) is { } old)
        {
            if (Room(old) is not { } there) { Pack.Lay(was); return false; }
            Pack.Lay(there);
        }
        if (kind.Armor.OnHead) Helmet = kind; else Suit = kind;
        return Repacked();
    }

    // Off and into the pack, there or wherever there is room
    public bool TakeOff(PackKind kind, PackGrid.Laid? there = null)
    {
        if (kind == null || (Suit != kind && Helmet != kind)) return false;
        if ((there ?? Room(kind)) is not { } at || !Fits(at)) return false;
        Pack.Lay(at);
        if (Suit == kind) Suit = null; else Helmet = null;
        return Repacked();
    }

    public bool Move(PackGrid.Laid to) => Fits(to) && Pack.Lay(to) && Repacked();

    // Everything loose laid again, the largest first, so the small things close the gaps. What hangs in a slot outside stays there
    public void Tidy()
    {
        var loose = Pack.All.Where(l => PlaceAt(l.At) is { Slot: false }).OrderByDescending(l => l.Size.X * l.Size.Y).ThenBy(l => PackKind.Named(l.Id)?.Name).ToList();
        foreach (var laid in loose) Pack.Lift(laid.Id);
        foreach (var laid in loose)
            if (!(Room(PackKind.Named(laid.Id), slots: false) is { } there && Pack.Lay(there))) Pack.Lay(laid);
        Repacked();
    }

    // What of it is told by numbers, beside the same of what is in the hand or on the body
    public string Compared(PackKind kind)
    {
        if (kind.Armor is { } armor)
        {
            var worn = armor.OnHead ? Helmet : Suit;
            return worn?.Armor == null || worn == kind ? "" : $"Worn now: {worn.Name}, stops {(1f - worn.Armor.Through) * 100f:0}%";
        }
        if (SteeredWeapon.All.FirstOrDefault(k => k.Id == kind.Id) is not { } weapon) return "";
        var held = SteeredWeapon.Of(Classes.Sword.Item);
        string own = $"Reach {weapon.Tip:0.00} m, {(weapon.Cuts ? "cuts" : "blunt")}";
        return held.Id == weapon.Id ? $"{own}. In your hand" : $"{own}. In your hand: {held.Name.ToLower()}, {held.Tip:0.00} m, {(held.Cuts ? "cuts" : "blunt")}";
    }

    // What is carried besides, that has no place on the board
    public string Supplies => $"Nets {Classes.Items.Count(0)}    Smoke grenades {Classes.Items.Count(1)}    Health kits {(Kits.Infinite ? "∞" : Kits.Count.ToString())}";

    private bool Repacked()
    {
        UsePack();
        OptionsStore.WriteSection("pack", new()
        {
            ["items"] = string.Join(";", Pack.All.Select(l => $"{l.Id},{l.At.X},{l.At.Y},{(l.Turned ? 1 : 0)}")), ["suit"] = Suit?.Id ?? "", ["helmet"] = Helmet?.Id ?? "",
            ["bags"] = string.Join(";", _bags.Values.Select(b => b.Id)),
        });
        PackChanged?.Invoke();
        return true;
    }

    private void Unpack()
    {
        var saved = OptionsStore.ReadSection("pack");
        Pack.All.Clear();
        _bags.Clear();
        string Saved(string key) => saved.TryGetValue(key, out var text) ? text.AsString() : "";
        bool first = !saved.ContainsKey("bags");
        foreach (var bag in (first ? "belt" : Saved("bags")).Split(';').Select(PackKind.Named)) if (bag?.Bag != null) _bags[bag.Bag.On] = bag;
        if (first) Pack.Lay(Room(PackKind.Named(WeaponFamiliarity.Sword)).Value);
        else
            foreach (string[] item in Saved("items").Split(';').Select(i => i.Split(',')))
                if (item.Length == 4 && PackKind.Named(item[0]) is { } kind && int.TryParse(item[1], out int x) && int.TryParse(item[2], out int y))
                {
                    var there = new PackGrid.Laid(kind.Id, new(x, y), kind.Size, item[3] == "1");
                    if (Fits(there) || Room(kind) is { } other && Fits(there = other)) Pack.Lay(there);
                }
        Suit = PackKind.Named(Saved("suit")) is { Armor.OnHead: false } suit && Pack.Find(suit.Id) == null ? suit : null;
        Helmet = PackKind.Named(Saved("helmet")) is { Armor.OnHead: true } helmet && Pack.Find(helmet.Id) == null ? helmet : null;
        PackChanged?.Invoke();
    }

    // What hangs outside, and the thing in each slot
    public IEnumerable<(PackPlace Place, PackKind Kind)> Outside => Pack.All.Select(l => (Place: PlaceAt(l.At), Kind: PackKind.Named(l.Id))).Where(o => o.Place is { Slot: true } && !StaysInYard(o.Kind.Id));

    // Makes the wheels, the body and its toughness fit what is in the pack
    private void UsePack()
    {
        if (!HasPack || Weapons?.Skeleton == null || _orbItems == null) return;
        CheckTool();
        HoldOwn();
        WeaponItem[] own = Classes.OwnBlade is { } blade && Classes.Lacks == null ? [blade] : [];
        WeaponItem[] steered = [.. own, .. SteeredWeapon.All.Where(k => PlaceOf(k.Id) is { Quick: true }).Select(k => _steered.TryGetValue(k.Id, out var item) ? item : _steered[k.Id] = k.Item())];
        if (!steered.SequenceEqual(Classes.Carried))
        {
            if (steered.Contains(Classes.Sword.Item)) { Classes.Carried.Clear(); Classes.Carried.AddRange(steered); }     // what is in the hand stays there
            else Classes.Carry(steered);
        }
        CarryOrbs([.. AllOrbs.Where(o => PlaceOf(o.Id) is { Quick: true })]);
        if (_gear == null) AddChild(_gear = new PackGear { InHand = () => Orbs.Held != SpellOrbs.OrbKind.None ? HeldOrbItem?.Id : Classes.SwordOut || Classes.Sword.Drawn ? SteeredWeapon.Of(Classes.Sword.Item).Id : Classes.InCombat ? ToolOf(Classes.Kit?.InHand)?.Id : Weapons.Current switch { Weapon.Pistol => "pistol", Weapon.Hammer => WeaponFamiliarity.Hammer, _ => "" } });
        _gear.Wear(Weapons.Skeleton, Bags, Outside);
        Armor[] worn = [.. new[] { Suit?.Armor, Helmet?.Armor }.Where(a => a != null)];
        if (worn.SequenceEqual(Classes.Self.Worn)) return;
        Classes.Self.Worn = worn;
        PlateArmor.Wear(Weapons.Skeleton, worn);
        float burden = worn.Aggregate(1f, (all, a) => all * a.Burden);
        (Motor.CadenceScale, Motor.StaminaUse) = (burden, burden);
    }
}

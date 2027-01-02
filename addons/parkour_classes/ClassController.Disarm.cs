using System.Linq;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// Having the weapon knocked out of the hand. A class without its weapon can still move, dodge, shove and hit with its fists. The weapon
// lies where it landed (LooseWeapon) until someone picks it up; only when it is gone for good does another turn up by itself.
public partial class ClassController
{
    [Export] public float PickUpTime { get; set; } = 3f;            // seconds before a class's own weapon is back in its hands

    public float Disarmed { get => Lacks != null ? Mathf.Max(_disarmed, 1f) : _disarmed; private set => _disarmed = value; }      // seconds left without it
    private float _disarmed;
    // The host's: what this class fights with and hasn't picked up yet, by name. Until it has, it is as good as disarmed: fists, feet and whatever is carried to steer
    public string Lacks { get; set; }
    public bool AimsOwn => Kit.OwnTrigger && Lacks == null;         // LT is the class's own trigger just now

    // Bare fists and spells from the hands are nothing to take
    private bool KitIsArmed => InCombat && Kit != null && Disarmed <= 0f && (Kit.Prop != KitProp.None || WeaponFamiliarity.FamilyOf(Kit.WeaponInHand ?? "") is not (null or WeaponFamily.Unarmed));

    internal static ClassController Of(Combatant fighter) => fighter.Body.GetChildren().OfType<ClassController>().FirstOrDefault();

    // A knife or sword to take, or a class's own weapon to knock away
    public static bool HasWeapon(Combatant foe) => foe.Armed || Of(foe) is { } theirs && (theirs.Sword.Drawn || theirs.KitIsArmed);

    // Takes theirs from them, or sends it flying if it is part of their class. What it was, or null if they had nothing
    public string Disarm(Combatant foe)
    {
        if (foe.Armed)
        {
            var item = TakeWeapon(foe);
            if (item.Slot == Weapon.Sword && InCombat) ToggleSword();      // put by, since the hands are full: drawn like any sword
            return item.Name.ToLower();
        }
        return HasWeapon(foe) ? Of(foe).LoseWeapon() : null;
    }

    // The weapon in their hand, whatever it is, onto the floor. What it was, or null if there was none
    public static string KnockLoose(Combatant foe)
    {
        if (!HasWeapon(foe)) return null;
        string what = foe.Holding?.Name.ToLower() ?? (foe.Armed ? "knife" : Of(foe).Sword.Kind.Name.ToLower());
        if (!Sword.Strip(foe)) return Of(foe).LoseWeapon();
        Of(foe)?.Say($"Lost the {what}");
        return what;
    }

    public const float ReelTime = 1.2f;       // seconds to haul a tied sword back
    private float SwordBack => Sword.Kind.Tied ? ReelTime : LooseWeapon.Drops.Real ? LooseWeapon.Drops.Spare : FetchTime;

    private string LoseWeapon()
    {
        string what = Sword.Kind.Name.ToLower();
        bool blade = Sword.Drawn;
        bool real = LooseWeapon.Drops.Real;
        if (blade)
        {
            (SwordOut, SwordGone, Sword.Drawn) = (false, SwordBack, false);
            if (real && !Sword.Kind.Tied)
            {
                LooseWeapon.Drop(Self, Lost(Self, Sword.Item));
                Sword.Item = Sword.Item.Another(true);
            }
        }
        else
        {
            var kit = Kit;
            var prop = kit.Prop;
            what = prop == KitProp.None ? WeaponFamiliarity.KindOf(kit.WeaponInHand) : prop.ToString().ToLower();
            if (real) LooseWeapon.Drop(this, kit); else KitProps.Fling(kit, this, PickUpTime);
            Weapons?.Draw(Weapon.None);
            Disarmed = real ? LooseWeapon.Drops.Spare : PickUpTime;
        }
        if (Sword.Kind.Tied && blade) Sword.Yank();
        Striker.Cancel();
        Self.Guarding = false;
        Say($"Lost the {what}");
        return what;
    }

    // --- picking one up

    public bool IsUnarmed => Kit != null && (Disarmed > 0f || (Kit.Fences && SwordGone > 0f));

    // Enemies' own are like any other of theirs. The player's keeps what it has been practised with
    internal static WeaponItem Lost(Combatant who, WeaponItem item)
    {
        if (Of(who) is { Pad: null }) item.Players = true;
        return item.IsOwn && item.Made == null && !item.Players ? item.Another(false) : item;
    }

    // For a class that fights with one of the usual weapons
    internal WeaponItem HeldItem(ClassKit kit)
    {
        var slot = SlotOf(kit);
        if (Weapons?.Pick(slot) is not { IsOwn: false } item) return Lost(Self, WeaponItem.Own(slot));
        Weapons.Items.Remove(item);
        return item;
    }

    private static Weapon SlotOf(ClassKit kit) => kit switch { GunslingerKit => Weapon.Pistol, FighterKit or RogueKit => Weapon.Knife, _ => Weapon.None };

    internal bool Wields(LooseWeapon loose)
    {
        if (loose.Item is not { } item) return Kit != null && Disarmed > 0f && (loose.Class == Kit.Definition.Name || Self.Dropped == loose);
        if (item.Slot == Weapon.Sword) return Kit != null && (Pad == null || (Kit.Fences && SwordGone > 0f));
        if (Kit == null) return Weapons != null && !item.IsOwn;
        return SlotOf(Kit.InHand) == item.Slot && (Disarmed > 0f || (Weapons != null && !item.IsOwn));
    }

    internal void TakeUp(LooseWeapon loose)
    {
        if (loose.Item is { Slot: Weapon.Sword } sword)
        {
            if (!Sword.Item.IsOwn && SwordGone <= 0f) LooseWeapon.Lay(Self, Sword.Item);
            Sword.Cancel();
            SwordGone = 0f;
            HoldSword(sword);
            if (!InCombat) Draw();
            Striker.Cancel();
            Weapons?.Draw(Weapon.None);
        }
        else if (loose.Item is { IsOwn: false } item && Weapons != null)
        {
            Disarmed = 0f;
            if (Weapons.Items.Find(i => i.Taken && i.Slot == item.Slot && i.Count > 0) is { } old) LooseWeapon.Lay(Self, old);
            Weapons.TakeFromEnemy(item);
            if (Kit == null) Weapons.Draw(item);
        }
        else Disarmed = 0f;
        Say($"Picked up the {loose.Kind.Name}");
    }

    private void HoldSword(WeaponItem item)
    {
        bool known = item.Taken || item.IsOwn;
        SwordOut = true;
        item.Taken = !item.IsOwn;
        Sword.Item = item;
        if (!known) Weapons?.Familiarity?.TakenFromEnemy(item.Id);
    }

    // For the screen: whether to go and get it, or how long until there is another
    public string WeaponBack(string what, float seconds) => Lacks != null ? $"Take the {Lacks} from a rack first" : Self.MissesWeapon ? $"Pick up your {Self.Dropped.Kind.Name}" : $"{what} back in {seconds:0.0} s";

    private void Rearmed() => (Disarmed, SwordGone, Self.Dropped) = (0f, 0f, null);

    // --- without it

    public static readonly Strike Fist = new(1.35f, 1.3f, 5f, 0.13f, 0.27f) { Poise = 6f, Weapon = WeaponFamiliarity.Unarmed }, OtherFist = Fist with { Left = true };
    private bool _left, _fell;

    public bool CanPunch => IsUnarmed && KitHasButtons && Able && Motor.FreeToAct && !Striker.IsBusy && _recover <= 0f && !Sword.Drawn && Self.LimpArms == 0;

    public void Punch()
    {
        if (!CanPunch) return;
        Striker.Begin(_left ? OtherFist : Fist);
        _left = !_left;
    }

    private void TickFists()
    {
        if (!Self.IsAlive) _fell = true;
        else if (_fell) { _fell = false; Rearmed(); }       // up again, with everything back
        if (Pad != null || (Shares && Lacks != null) || Disarmed <= 0f || !CanPunch || Props is { Held: not null } || Kit.ActionOn(PadSlot.RT) is not { } hit || !IsJustPressed(hit)) return;
        Kit.Forget(PadSlot.RT);
        Punch();
    }
}

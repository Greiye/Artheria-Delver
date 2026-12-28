using System;
using ParkourClasses;
using ParkourMovement;

// A place that makes everyone one class for as long as they are there, such as the basketball court.
// The player's own waits in Loadout, and is what gets saved.
public partial class DemoPlayer
{
    private ClassKit _borrowed;
    private LocomotionMode _homeMode;
    private Loadout _homeWas;

    public bool IsBorrowed => _borrowed != null;
    public string HomeClass => IsBorrowed ? Loadout?.Class ?? "None" : Classes.Kit?.Definition.Name ?? "None";

    // Again while it lasts, once the menu has put another class on: that one is then what there is to go back to
    public void BorrowClass(ClassKit kit)
    {
        if (!IsBorrowed || Loadout != _homeWas) (_homeMode, _homeWas) = (Motor.Mode, Loadout);
        _borrowed = kit;
        KeepHealth(() => Classes.Use(kit));
        Motor.Mode = LocomotionMode.Default;
        CombatDummy.Dress(Visual, kit.Definition.Shirt);
    }

    public void ReturnClass()
    {
        if (!IsBorrowed) return;
        _borrowed = null;
        KeepHealth(() => UseLoadout(Loadout));
        Motor.Mode = _homeMode;
    }

    // Changing class makes one whole again. Not by walking on and off a court
    private void KeepHealth(Action change)
    {
        float share = Classes.Self.Health / Classes.Self.MaxHealth;
        change();
        Classes.Self.Health = Classes.Self.MaxHealth * share;
    }
}

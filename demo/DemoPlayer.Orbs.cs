using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;
using SpellOrbs;

// The spell orbs, carried on the items page of the weapon wheel. What is worn is on it too: DemoPlayer.Rope.cs
public partial class DemoPlayer
{
    public const string UseOrbAction = "orb_use", WheelPageAction = "wheel_page";

    public SpellOrbRig Orbs { get; private set; }
    private WeaponItem[] _orbItems;
    private bool _primeWas;

    private void SetUpOrbs()
    {
        AddChild(Orbs = new SpellOrbRig());
        CarryOrbs(AllOrbs);
        Orbs.Lidar.Mask = Motor.WorldMask | Combatant.FighterLayer;
        Orbs.Lidar.Exclude = [GetRid()];
        Orbs.Lidar.IsFoe = what => what is CombatDummy { Combatant: { IsAlive: true, Team: not 0 } };
        Orbs.Foes = FoesInEarshot;
        PadLayout.Register(UseOrbAction, axis: JoyAxis.TriggerRight, mouse: MouseButton.Left, use: ParkourMovement.ButtonUse.Orb);
        PadLayout.Register(WheelPageAction, JoyButton.RightShoulder, key: Key.R, use: ParkourMovement.ButtonUse.Wheel);
    }

    private static readonly WeaponItem[] AllOrbs = [new WeaponItem { Id = "orb_sonar", Name = "Sonar Orb", Slot = Weapon.None }, new WeaponItem { Id = "orb_lidar", Name = "Lidar Orb", Slot = Weapon.None }];

    // Only these on the items page. The last three places are for the torch and what is worn: SetUpRope
    private void CarryOrbs(WeaponItem[] orbs)
    {
        _packedOrbs = orbs;
        _orbItems = [null, .. orbs, .. ToysToHand, null, null, null];
        NameGear();
        if (KindOf(_last) != OrbKind.None && !orbs.Contains(_last)) _last = null;
        if (Orbs.Held != OrbKind.None && HeldOrbItem == null) EquipOrb(OrbKind.None);
    }

    // Every foe's feet within the ping's reach, dummies included
    private IReadOnlyList<Vector3> FoesInEarshot()
    {
        if (Orbs.Sonar.Radius < 0f) return [];
        using var around = new SphereShape3D { Radius = SonarPulse.MaxRange };
        using var query = new PhysicsShapeQueryParameters3D { Shape = around, Transform = new Transform3D(Basis.Identity, GlobalPosition), CollisionMask = Combatant.FighterLayer };
        return GetWorld3D().DirectSpaceState.IntersectShape(query, 32)
            .Select(hit => hit["collider"].AsGodotObject()).Where(Orbs.Lidar.IsFoe).Cast<CombatDummy>().Distinct().Select(foe => foe.GlobalPosition).ToList();
    }

    private OrbKind KindOf(WeaponItem item) => item?.Id switch { "orb_sonar" => OrbKind.Sonar, "orb_lidar" => OrbKind.Lidar, _ => OrbKind.None };

    private WeaponItem HeldOrbItem => _orbItems.FirstOrDefault(i => i != null && KindOf(i) == Orbs.Held);

    private bool GrappleInReach => SoftLock.Pick(Classes.Self) is { } foe && ((foe.Body.GlobalPosition - GlobalPosition) with { Y = 0f }).Length() <= 1.8f;

    public void EquipOrb(OrbKind orb)
    {
        EquipToy(ToyKind.None);
        if (orb == Orbs.Held) return;
        if (Orbs.Held == OrbKind.None) _primeWas = Motor.PrimeStanceEnabled;
        if (orb != OrbKind.None) { if (Classes.SwordOut) Classes.Hold(null); Weapons.Draw(Weapon.None); Motor.PrimeStanceEnabled = false; }
        else Motor.PrimeStanceEnabled = _primeWas;
        Orbs.Equip(orb);
        Classes.HandTaken = orb != OrbKind.None;
    }

    private void ReadOrbs(float dt)
    {
        // A death or another weapon in hand puts the orb away
        if (Orbs.Held != OrbKind.None && (!Classes.Self.IsAlive || Weapons.Current != Weapon.None || Classes.SwordOut || Classes.Kit?.HandsFull == true)) EquipOrb(OrbKind.None);
        if (_lbTapped && Classes.Kit == null && (HandHolds || !GrappleInReach)) HolsterOrDraw();
        Orbs.Tick(dt, !Wheel.IsOpen && Input.IsActionPressed(UseOrbAction), Camera.GlobalTransform);
    }
}

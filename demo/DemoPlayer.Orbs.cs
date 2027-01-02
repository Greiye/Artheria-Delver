using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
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
        CarryOrbs(AllOrbs[..2]);      // the missile only where there is a pack to take it with
        Orbs.Lidar.Mask = Motor.WorldMask | Combatant.FighterLayer;
        Orbs.Lidar.Exclude = [GetRid()];
        Orbs.Lidar.IsFoe = what => what is CombatDummy { Combatant: { IsAlive: true, Team: not 0 } };
        Orbs.Foes = FoesInEarshot;
        Orbs.Cast = FlyMissile;
        Orbs.Hint = () => $"Hold {MoveList.ButtonFor(UseOrbAction, _usingPad)}, let go to use";
        PadLayout.Register(UseOrbAction, axis: JoyAxis.TriggerRight, mouse: MouseButton.Left, use: ParkourMovement.ButtonUse.Orb);
        PadLayout.Register(WheelPageAction, JoyButton.RightShoulder, key: Key.R, use: ParkourMovement.ButtonUse.Wheel);
    }

    private static readonly WeaponItem[] AllOrbs = [new WeaponItem { Id = "orb_sonar", Name = "Sonar Orb", Slot = Weapon.None }, new WeaponItem { Id = "orb_lidar", Name = "Lidar Orb", Slot = Weapon.None }, new WeaponItem { Id = "orb_missile", Name = "Magic Missile Orb", Slot = Weapon.None }];

    // Only these on the items page. The last three places are for the torch and what is worn: SetUpRope
    private void CarryOrbs(WeaponItem[] orbs)
    {
        orbs = [.. orbs.Where(o => !StaysInYard(o.Id))];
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

    // From the orb to where the view points, bending toward whoever is nearest the middle of it
    private void FlyMissile(MissileSpell spell)
    {
        var (eye, look) = Classes.View;
        Vector3 from = Classes.Chest + Classes.Self.Facing * 0.45f;
        Combatant target = null;
        float least = Mathf.DegToRad(MissileSpell.AimCone);
        foreach (var foe in Combatant.All)
        {
            if (foe == Classes.Self || foe.Team == Classes.Self.Team || !foe.IsAlive || foe.Body == null || foe.Aimed.DistanceTo(from) > MissileSpell.Range) continue;
            float off = look.AngleTo(foe.Aimed - eye);
            if (off < least && !Area.Ray(Classes.Self, from, foe.Aimed, out _, out _, out _)) (target, least) = (foe, off);
        }
        Classes.StayInCombat();
        Classes.Sound("spell_bolt", from);
        CombatFx.Burst(GetParent(), from, spell.Color, 10, 1.5f);
        Projectile.Fire(new Projectile
        {
            Source = Classes.Self, Velocity = (Classes.AimPoint(from, spell.Speed) - from).Normalized() * spell.Speed, Homing = target, Turn = spell.Turn, Thickness = spell.Size, Trail = spell.Color, Life = MissileSpell.Range / spell.Speed,
            Hit = new HitInfo { Damage = spell.Damage, Poise = spell.Poise, Knockback = spell.Shove },
            Struck = (shot, foe, result) => { CombatFx.Burst(shot.GetParent(), Area.Middle(foe), spell.Color, 18); Classes.Sound(result == HitResult.Hit ? "punch" : "clang", Area.Middle(foe), -3f, 1.3f); },
            Landed = (shot, at, normal, _) => CombatFx.Burst(shot.GetParent(), at, spell.Color, 14, 3f, 0.1f, normal),
        }, from, CombatFx.Ball(spell.Color, spell.Size));
    }

    // The missile is for the training grounds only (Mike, 2027-01-02): one still in the pack does nothing anywhere else
    private bool StaysInYard(string id) => _leftYard && id == "orb_missile";

    private OrbKind KindOf(WeaponItem item) => item?.Id switch { "orb_sonar" => OrbKind.Sonar, "orb_lidar" => OrbKind.Lidar, "orb_missile" => OrbKind.Missile, _ => OrbKind.None };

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

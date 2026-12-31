using System;
using System.Collections.Generic;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// A kind of weapon that is steered like the sword (Sword.cs): what it looks like, and where along it, in metres from the hand, the part
// that strikes and stops a blow begins and ends. Everything else, the damage and the timing too, is the sword's own for all of them.
// A WeaponItem is one of these by the kind in its Id, and is held with Slot Weapon.Sword.
public sealed record SteeredWeapon(string Id, string Name, float Guard, float Tip, bool Cuts, Func<Node3D> Model)
{
    public float Heft { get; init; } = 0.35f;   // 0..1, looks only: how far it trails the hand that steers it, and how much of the body goes with it
    public float Second { get; init; }          // metres from the hand to where the other hand holds it: behind is negative, 0 leaves that arm free
    public Vector3? Free { get; init; }         // where that arm is carried when it holds nothing, in the body's space. Null is low, out on its own side
    public SteerPath Path { get; init; } = SteerPath.Blade;
    public SteeredLimb Body { get; init; }      // set for a fist or a foot: it strikes the body where it touches it, and stops there
    public bool Locks { get; init; } = true;    // binds with another that is swung into it, and catches one near the hand
    public Func<Vector2, SwordWork> Strikes { get; init; }      // the numbers of a strike from each spot. Null is the sword's for all
    // Whether it stops that one when it is in its way
    public bool Stops(SteeredWeapon other) => Body == null || other.Body != null || (Body.StopsWeapons && !other.Cuts);
    public bool Tied { get; init; }             // on a line to the wrist: knocked out of the hand, it is hauled back and never lies about
    public bool Twin { get; init; }             // one in each hand. Each has its half of the stick, and the other keeps a guard by itself

    public static readonly SteeredWeapon Sword = new(WeaponFamiliarity.Sword, "Sword", BladePose.Guard, BladePose.Tip, true, WeaponModels.Sword) { Second = -0.12f };

    public static readonly SteeredWeapon Roped = Sword with { Id = WeaponFamiliarity.Roped, Name = "Roped sword", Tied = true, Model = Knotted };

    // The sword with the line's loop through its pommel
    private static Node3D Knotted()
    {
        var sword = WeaponModels.Sword();
        sword.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.022f, OuterRadius = 0.036f }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new(0.5f, 0.06f, 0.05f), Roughness = 0.9f }, Position = new(0f, 0f, 0.14f), RotationDegrees = new(0f, 0f, 90f) });
        return sword;
    }

    // The Duelist's own (ClassKit.OwnBlade), so not among those anyone can carry. In one hand, the other up behind
    public static readonly SteeredWeapon Foil = new(WeaponFamiliarity.Foil, "Foil", BladePose.Guard, BladePose.Tip, true, () => Whole("Foil", "foil")) { Heft = 0.1f, Free = new(-0.36f, 1.62f, 0.26f) };

    // In the order they are offered
    public static readonly SteeredWeapon[] All =
    [
        Sword,
        Roped,
        new(WeaponFamiliarity.Knife, "Dagger", 0.04f, 0.26f, true, WeaponModels.Knife) { Heft = 0.05f },
        new(WeaponFamiliarity.Daggers, "Twin daggers", 0.04f, 0.26f, true, WeaponModels.Knife) { Twin = true, Heft = 0.05f },
        new(WeaponFamiliarity.Axe, "Axe", 0.1f, 0.59f, true, () => Whole("Axe", "axe")) { Heft = 0.5f },
        new(WeaponFamiliarity.Mace, "Mace", 0.1f, 0.62f, false, () => Whole("Mace", "mace")) { Heft = 0.55f },
        new(WeaponFamiliarity.Hammer, "Hammer", 0.1f, 0.55f, false, WeaponModels.Hammer) { Heft = 0.5f },
        new(WeaponFamiliarity.Sticks, "Stick", 0.06f, 0.58f, false, Stick) { Heft = 0.2f },
        new(WeaponFamiliarity.Staff, "Staff", 0.1f, 1.35f, false, Staff) { Heft = 0.5f, Second = 0.5f },
        new(WeaponFamiliarity.Spear, "Spear", 0.1f, 1.13f, true, () => Whole("Spear", "spear")) { Heft = 0.55f, Second = 0.45f },
        new(WeaponFamiliarity.Warhammer, "Warhammer", 0.1f, 0.91f, false, () => Whole("Warhammer", "warhammer")) { Heft = 0.85f, Second = 0.4f },
        new(WeaponFamiliarity.Halberd, "Halberd", 0.1f, 1.76f, true, () => Whole("Halberd", "halberd")) { Heft = 1f, Second = 0.5f },
    ];

    private static readonly Dictionary<string, SteeredWeapon> ById = new();
    static SteeredWeapon() { foreach (var kind in All) ById[kind.Id] = kind; ById[Foil.Id] = Foil; }

    // A made blade, or anything else unknown, is a sword
    public static SteeredWeapon Of(WeaponItem item) => item != null && ById.TryGetValue(WeaponFamiliarity.KindOf(item.Id), out var kind) ? kind : Sword;
    public static SteeredWeapon Named(string id) => ById.GetValueOrDefault(id);

    // Metres from the hand to the part put in the way of a cut: the sword's 0.5
    public float Middle => (Guard + Tip) * 0.5f - 0.025f;

    // A character's own
    public WeaponItem Item() => WeaponItem.Steered(Id, Name);

    // Along the striking part, from 0 nearest the hand to 1 at the end
    public Vector3 On(Transform3D pose, float along) => pose.Origin - pose.Basis.Z * Mathf.Lerp(Guard, Tip, along);

    private static Node3D Whole(string name, string model)
    {
        var whole = new Node3D { Name = name };
        whole.AddChild(WeaponModels.Part(model, WeaponModels.Forward));
        return whole;
    }

    private static Node3D Stick()
    {
        var stick = new Node3D { Name = "Stick" };
        stick.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.016f, BottomRadius = 0.018f, Height = 0.68f, RadialSegments = 8, Rings = 1 }, CombatFx.Matt(new(0.72f, 0.52f, 0.3f)), new(0f, 0f, -0.24f), new(-90f, 0f, 0f)));
        return stick;
    }

    // The Staff Fighter's, held a third of the way along
    private static Node3D Staff()
    {
        var staff = StaffArms.Model();
        staff.Name = "Staff";
        foreach (var part in staff.GetChildren()) if (part is Node3D piece) piece.Position += Vector3.Forward * (1.35f - StaffArms.Length * 0.5f);
        return staff;
    }
}

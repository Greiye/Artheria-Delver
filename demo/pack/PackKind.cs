using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// Something that goes in the pack: how many squares it takes, where it is worn, if it is, and what it looks like
public sealed record PackKind(string Id, string Name, Vector2I Size, Func<Node3D> Model)
{
    public PackBag Bag { get; init; }
    public Armor Armor { get; init; }       // null for what isn't worn
    public string Note { get; init; } = "";
    public TentKind Tent { get; init; }     // null for what isn't pitched
    public bool IsWeapon { get; init; }

    public static readonly PackKind[] Weapons = [.. SteeredWeapon.All.Select(k => new PackKind(k.Id, k.Name, SizeOf(k.Id), () => Upright(k)) { IsWeapon = true, Note = "For any fighting class: hold the draw button to choose it" })];

    // What only one class, or a class without a steered weapon, fights with
    public static readonly PackKind[] Tools =
    [
        new("bow", "Bow", new(2, 5), () => Tool(KitProp.Bow)) { IsWeapon = true, Note = "The Ranger's and the Generalist's" },
        new("wizard_staff", "Wizard's staff", new(1, 5), () => Tool(KitProp.Staff, true)) { IsWeapon = true, Note = "The Wizard's, and for the Generalist's bolt" },
        new("pistol", "Pistol", new(2, 1), () => Tool(KitProp.Pistol)) { IsWeapon = true, Note = "The Gunslinger's. The Parkour class can draw it too" },
        new("throwing_knives", "Throwing knives", new(1, 1), () => Knives()) { IsWeapon = true, Note = "For the Fighter, the Rogue and the Parkour class" },
        new("shield", "Shield", new(2, 4), ShieldOnArm.Make) { IsWeapon = true, Note = "The Shieldbearer's" },
        new(WeaponFamiliarity.Foil, "Foil", new(1, 3), () => Upright(SteeredWeapon.Foil)) { IsWeapon = true, Note = "The Duelist's" },
        new("cards", "Cards", new(1, 1), () => Tool(KitProp.Cards)) { IsWeapon = true, Note = "The Cartomancer's" },
        new("instrument", "Instruments", new(2, 4), () => Tool(KitProp.Lute, true)) { IsWeapon = true, Note = "The Bard's: lute, flute, violin, harp and drum" },
    ];

    private static Node3D Tool(KitProp prop, bool upright = false)
    {
        var holder = new Node3D();
        var one = KitProps.Make(prop);
        if (upright) one.RotationDegrees = new(90f, 0f, 0f);
        holder.AddChild(one);
        return holder;
    }

    private static Node3D Knives()
    {
        var holder = new Node3D();
        for (int i = -1; i <= 1; i++)
        {
            var one = WeaponModels.Knife();
            one.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), Vector3.Right * 0.06f * i) * one.Transform;
            holder.AddChild(one);
        }
        return holder;
    }

    public static readonly PackKind[] Armors = [.. Armor.All.Select(a => new PackKind(a.Id, a.Name, a.OnHead ? new(2, 2) : new(2, 4), () => PlateArmor.Display(a)) { Armor = a, Note = Says(a) })];

    public static readonly PackKind[] Orbs =
    [
        new("orb_sonar", "Sonar Orb", Vector2I.One, () => Orb(new(0.2f, 0.9f, 1f))) { Note = "On the weapon wheel. RT held raises it, let go uses it" },
        new("orb_lidar", "Lidar Orb", Vector2I.One, () => Orb(new(0.3f, 1f, 0.5f))) { Note = "On the weapon wheel. RT held raises it, let go uses it" },
        new("orb_missile", "Magic Missile Orb", Vector2I.One, () => Orb(SpellOrbs.MissileSpell.Magic.Color)) { Note = "On the weapon wheel. RT held raises it, let go casts it. Bends toward whoever you look at" },
    ];

    public static readonly PackKind[] Tents =
    [
        new(TentKind.Small.Id, TentKind.Small.Name, new(2, 2), () => TentModel.Rolled(TentKind.Small)) { Tent = TentKind.Small, Note = "Sleeps one. For open ground outside a town" },
        new(TentKind.Traveller.Id, TentKind.Traveller.Name, new(4, 3), () => TentModel.Rolled(TentKind.Traveller)) { Tent = TentKind.Traveller, Note = "Sleeps one, with room to stand. For open ground outside a town" },
    ];

    public static readonly PackKind[] Bags =
    [
        new("belt", "Belt", new(2, 1), PackGear.Belt) { Bag = new("waist", [PackPlace.LeftHip, PackPlace.RightHip]), Note = "A loop on each hip" },
        new("thigh_pouch", "Thigh pouch", new(2, 2), PackGear.Pouch) { Bag = new("thigh", [PackPlace.Thigh]), Note = "Small things, to hand" },
        new("light_pack", "Light pack", new(3, 3), PackGear.LightPack) { Bag = new("back", [PackPlace.LightInside, PackPlace.Back]), Note = "A little room, and one long thing across it" },
        new("backpack", "Backpack", new(4, 4), PackGear.Backpack) { Bag = new("back", [PackPlace.Inside, PackPlace.Back, PackPlace.LeftSide, PackPlace.RightSide]), Note = "Room for much, and three things outside" },
    ];

    private static readonly Dictionary<string, PackKind> ById = Weapons.Concat(Tools).Concat(Armors).Concat(Orbs).Concat(Tents).Concat(Bags).ToDictionary(k => k.Id);
    public static PackKind Named(string id) => ById.GetValueOrDefault(id ?? "");

    private static Vector2I SizeOf(string weapon) => weapon switch
    {
        WeaponFamiliarity.Knife => new(1, 1),
        WeaponFamiliarity.Daggers => new(2, 1),
        WeaponFamiliarity.Sword or WeaponFamiliarity.Roped or WeaponFamiliarity.Axe or WeaponFamiliarity.Mace => new(1, 3),
        WeaponFamiliarity.Hammer or WeaponFamiliarity.Sticks => new(1, 2),
        WeaponFamiliarity.Nunchaku => new(1, 2),
        WeaponFamiliarity.Tonfa or WeaponFamiliarity.Kusarigama => new(2, 2),
        WeaponFamiliarity.Whip => new(2, 1),
        WeaponFamiliarity.RingBlade => new(3, 3),
        WeaponFamiliarity.Warhammer => new(2, 4),
        WeaponFamiliarity.Halberd => new(2, 5),
        _ => new(1, 5),
    };

    private static string Says(Armor a) => $"Stops {(1f - a.Through) * 100f:0}% of what hits the {(a.OnHead ? "head" : "body, arms and legs")}, {(a.Edge >= 1f ? "every cut" : "light cuts")} and {(a.Point >= 0.3f ? "most points" : "the weaker points")}"
        + (a.Burden > 1f ? $". Climbs, vaults and rolls take {(a.Burden - 1f) * 100f:0}% longer and tire more" : "");

    // Point up, and one of each for a pair
    private static Node3D Upright(SteeredWeapon kind)
    {
        var holder = new Node3D();
        foreach (float side in kind.Twin ? new[] { -0.07f, 0.07f } : [0f])
        {
            var one = kind.Model();
            one.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), Vector3.Right * side) * one.Transform;
            holder.AddChild(one);
        }
        return holder;
    }

    private static Node3D Orb(Color color)
    {
        var holder = new Node3D();
        holder.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.09f, Height = 0.18f, Material = new StandardMaterial3D { AlbedoColor = color, EmissionEnabled = true, Emission = color, EmissionEnergyMultiplier = 0.6f, Roughness = 0.2f } } });
        return holder;
    }

    // The box around all of a model's meshes, in its parent's space
    public static Aabb Around(Node3D model)
    {
        Aabb? all = null;
        void Look(Node node, Transform3D up)
        {
            if (node is Node3D here) up *= here.Transform;
            if (node is MeshInstance3D { Mesh: not null } mesh) all = all is { } so ? so.Merge(up * mesh.GetAabb()) : up * mesh.GetAabb();
            foreach (var child in node.GetChildren()) Look(child, up);
        }
        Look(model, Transform3D.Identity);
        return all ?? new Aabb();
    }
}

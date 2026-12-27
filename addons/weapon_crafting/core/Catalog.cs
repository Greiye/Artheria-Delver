using System.Collections.Generic;

namespace WeaponCrafting;

// How a material behaves at the bench: wood is shaved/carved/sanded, stone is knapped/pecked,
// metal is drawn/folded/quenched/tempered/ground, bone is carved/sanded like wood but harder.
public enum MaterialKind { Wood, Stone, Metal, Bone }

// Density kg/m3. Bend is the load at which it breaks, Pa. Colour is 0xRRGGBB for raw and freshly cut faces.
// Stone is kept for the old checks; Kind is the general behaviour flag.
public sealed record Material(string Id, string Name, bool Stone, double Density, double Bend, int Raw, int Cut, MaterialKind Kind = MaterialKind.Wood);

// Grip is how hard it holds. Loosens is how fast hits undo it. Stretch is what each retightening uses up. Snap is the pull that breaks it.
public sealed record Wrap(string Id, string Name, double Grip, double Loosens, double Stretch, double Snap, double Thick, int Colour);

// Ingot: a flat metal bar to draw out. Board: a wide flat plank/bar, shaped into a shield.
public enum Blank { Billet, ClubBlock, Flake, Cobble, Ingot, Board }

// Plain data. Add your own rows.
public static class Catalog
{
    public static readonly Dictionary<string, Material> Materials = new()
    {
        ["ash"] = new("ash", "Ash", false, 600, 103e6, 0x8a7355, 0xe0c493),
        ["hickory"] = new("hickory", "Hickory", false, 720, 139e6, 0x6f5238, 0xc08a5a),
        ["flint"] = new("flint", "Flint", true, 2600, 60e6, 0xb9b3a2, 0x3f444c, MaterialKind.Stone),
        ["granite"] = new("granite", "Granite", true, 2700, 20e6, 0x86827c, 0xaaa49a, MaterialKind.Stone),
        ["oak"] = new("oak", "Oak", false, 720, 97e6, 0x7a5c3e, 0xc9a86a),
        ["bone"] = new("bone", "Bone", false, 1900, 150e6, 0xd8cfb8, 0xf0e8d4, MaterialKind.Bone),
        // Metals: bend is yield-ish breaking load, far above wood; density is the real figure.
        ["bronze"] = new("bronze", "Bronze", false, 8800, 300e6, 0x8c6a3f, 0xc9974f, MaterialKind.Metal),
        ["iron"] = new("iron", "Iron", false, 7870, 250e6, 0x4a4d52, 0x8a8f96, MaterialKind.Metal),
        ["steel"] = new("steel", "Steel", false, 7850, 600e6, 0x5d636b, 0xb9c0c8, MaterialKind.Metal),
    };

    public static readonly Dictionary<string, Wrap> Wraps = new()
    {
        ["cord"] = new("cord", "Plant cord", 0.85, 1.5, 0.14, 0.88, 0.0022, 0xb79a5b),
        ["leather"] = new("leather", "Leather strap", 1.0, 1.0, 0.08, 0.96, 0.0028, 0x6e3f22),
    };
}

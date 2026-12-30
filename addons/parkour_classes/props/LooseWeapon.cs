using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// What the pause menu changes about weapons knocked out of the hand
public sealed class DropRules
{
    public bool Real = true;        // they stay where they land. Off, they fade and come back to the hand by themselves
    public float Grip = 1f;         // times the chance that a blow alone knocks one loose
    public float Spare = 10f;       // seconds until another is found, once the lost one is out of reach for good
}

// A weapon lying about, for anyone to pick up. Whoever fights with its sort is armed with it; to anyone else it is a prop, to carry, swing or throw.
public partial class LooseWeapon : Prop
{
    public static DropRules Drops { get; set; } = new();
    public const float Far = 30f;           // metres from its owner at which it is given up
    public const int Most = 24;             // lying about at once. The oldest go first
    private const float Unbreakable = 1e9f;

    public WeaponItem Item { get; init; }   // a sword, knife, hammer or pistol
    public string Class { get; init; }      // or one that belongs to a class: which
    private LooseWeapon _twin;              // the other of a pair
    private float _still;                   // seconds it has lain here
    private Vector3 _lay;

    private static readonly List<LooseWeapon> Lying = new();
    private static readonly Dictionary<string, PropKind> Kinds = new();

    // --- out of the hand

    // What this fighter holds, on its way to the floor. False if that is nothing with a shape
    public static bool Drop(Combatant from, WeaponItem item) => Send(from, null, 1f, KindOf(item), item);

    public static bool Drop(ClassController from, ClassKit kit)
    {
        var held = kit.InHand;
        string name = kit.Definition.Name;
        if (held.Prop == KitProp.None && held is not IStaffUser) return Drop(from.Self, from.HeldItem(held));
        var kind = KindOf(held.Prop);
        if (held.Prop != KitProp.Sticks) return Send(from.Self, name, 1f, kind, null);
        Send(from.Self, name, -1f, kind, null);
        var left = from.Self.Dropped;
        Send(from.Self, name, 1f, kind, null);
        (left._twin, from.Self.Dropped._twin) = (from.Self.Dropped, left);
        return true;
    }

    // At the feet, in exchange for another
    public static void Lay(Combatant from, WeaponItem item)
    {
        var lost = from.Dropped;
        Send(from, null, 0.2f, KindOf(item), item);
        from.Dropped = lost;
    }

    private static bool Send(Combatant from, string kit, float side, PropKind kind, WeaponItem item)
    {
        Vector3 aside = from.Body.GlobalBasis.X * side, chest = from.Body.GlobalPosition + Vector3.Up * Mathf.Min(1.2f, from.Height * 0.7f), at = chest + aside * 0.45f;
        if (Area.Ray(from, chest, at + aside * 0.2f, out _, out _, out _)) at = chest;
        var loose = new LooseWeapon { Kind = kind, Item = item, Class = kit };
        from.Body.GetParent().AddChild(loose);
        loose.GlobalTransform = new Transform3D(from.Body.GlobalBasis.Orthonormalized(), at);
        // As if put down, so that it hurts nobody on the way
        loose.PickUp(from);
        loose.Release(Vector3.Zero);
        (loose.LinearVelocity, loose.AngularVelocity) = (aside * 2.2f + Vector3.Up * 2.8f - from.Facing, aside * 9f + Vector3.Up * 5f * side);
        from.Dropped = loose;
        Lying.RemoveAll(w => !IsInstanceValid(w) || w.IsQueuedForDeletion());
        Lying.Add(loose);
        for (int i = 0; Lying.Count > Most && i < Lying.Count; i++) if (Lying[i] is { Carrier: null } old) { Lying.RemoveAt(i--); old.QueueFree(); }
        return true;
    }

    // --- into another

    public static LooseWeapon Nearest(Combatant who, float within)
    {
        LooseWeapon best = null;
        foreach (var prop in All)
            if (prop is LooseWeapon weapon && weapon.GlobalPosition.DistanceTo(who.Body.GlobalPosition) is var far && far < within && weapon.Suits(who)) (best, within) = (weapon, far);
        return best;
    }

    // Whether they would fight with it, rather than only carry it
    public bool Suits(Combatant who) => CanLift && !IsQueuedForDeletion() && who.IsAlive && !who.Limp(BodyZone.RightArm) && !(who.HasSmall && who.Parts.Gone(Small.RightHand)) && !who.Crawling
        && (ClassController.Of(who) is { } host ? host.Wields(this) : Item != null && who.Arms == Item.Slot && !who.Armed);

    public bool ArmWith(Combatant who)
    {
        if (!Suits(who)) return false;
        if (ClassController.Of(who) is { } host) host.TakeUp(this);
        else
        {
            (who.Armed, who.Holding) = (true, Item);
            if (who.Sword != null) who.Sword.Item = Item;
        }
        who.Dropped = null;
        if (IsInstanceValid(_twin) && _twin.Carrier == null) _twin.QueueFree();
        QueueFree();
        return true;
    }

    // Still there for whoever lost it to go and get
    public bool Waits(Combatant owner) => Drops.Real && Carrier == null && !IsBroken && IsInsideTree() && !IsQueuedForDeletion() && GlobalPosition.DistanceTo(owner.Body.GlobalPosition) < Far;

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        // Something this thin and long would tremble on the floor for ever
        if (Sleeping || Carrier != null || GlobalPosition.DistanceSquaredTo(_lay) > 0.0004f) (_lay, _still) = (GlobalPosition, 0f);
        else if ((_still += (float)delta) > 0.5f) (LinearVelocity, AngularVelocity, Sleeping) = (Vector3.Zero, Vector3.Zero, true);
        if (GlobalPosition.Y < -20f && Carrier == null) QueueFree();     // off the map
    }

    // --- what it looks like: the very one from the hand, in one piece

    private static PropKind KindOf(WeaponItem item) => item.Made != null
        ? Sort(item.Name.ToLower(), item.Id, () => One(new MeshInstance3D { Mesh = item.Made.Mesh }), 1.4f, 14f)
        : item.Slot switch
        {
            Weapon.Sword when SteeredWeapon.Of(item) is var kind => Sort(kind.Name.ToLower(), kind.Id == WeaponFamiliarity.Sword ? "sword" : "steered " + kind.Id, () => One(kind.Model()), 1.3f, 16f),
            Weapon.Hammer => Sort("hammer", "hammer", () => One(WeaponModels.Hammer()), 3f, 20f),
            Weapon.Pistol => Sort("pistol", "pistol", () => One(WeaponModels.Pistol()), 0.9f, 9f),
            _ => Sort("knife", "knife", () => One(WeaponModels.Knife()), 0.3f, 12f),
        };

    // A hatchet to carry about and swing like any other prop
    public static PropKind Hatchet => KindOf(KitProp.Hatchet);

    private static PropKind KindOf(KitProp prop) => prop switch
    {
        KitProp.None => Sort("staff", "long staff", () => One(StaffArms.Model()), 1.6f, 14f, "wood"),
        KitProp.Shield => Sort("shield", "shield", () => One(ShieldOnArm.Make()), 3.5f, 14f),
        KitProp.Sticks => Sort("stick", "stick", () => One(KitProps.Make(prop), new Basis(Vector3.Right, -Mathf.DegToRad(StrikeArms.StickTilt))), 0.5f, 11f, "wood"),
        KitProp.Hatchet => Sort("hatchet", "hatchet", () => One(KitProps.Make(prop)), 1.1f, 15f),
        KitProp.Pistol => Sort("pistol", "pistol", () => One(WeaponModels.Pistol()), 0.9f, 9f),
        KitProp.Cards => Sort("cards", "cards", () => One(KitProps.Make(prop)), 0.1f, 2f, "wood"),
        _ => Sort(prop.ToString().ToLower(), "kit " + prop, () => One(KitProps.Make(prop)), 1.1f, 11f, "wood"),
    };

    private static PropKind Sort(string name, string key, Func<(ArrayMesh, Vector3)> build, float mass, float blow, string surface = "metal")
    {
        if (Kinds.TryGetValue(key, out var kind)) return kind;
        var (mesh, middle) = build();
        Vector3 half = mesh.GetAabb().Size * 0.5f;
        return Kinds[key] = new PropKind(name, null, half * 2f, mass, Unbreakable)
        {
            Shape = mesh, Form = PropForm.Box, Surface = surface, Blow = blow, Length = Mathf.Clamp(half.Z + Mathf.Abs(middle.Z), 0.1f, 1f),
            Up = 0f, Grip = new(-middle.X / half.X, -middle.Y / half.Y, -middle.Z / half.Z),
        };
    }

    // The same with the hand still at the origin, as MadeWeapon wants it
    public static ArrayMesh OneMesh(Node3D model)
    {
        var (mesh, middle) = One(model);
        using var tool = new SurfaceTool();
        var whole = new ArrayMesh();
        for (int i = 0; i < mesh.GetSurfaceCount(); i++) { tool.Clear(); tool.AppendFrom(mesh, i, new Transform3D(Basis.Identity, middle)); tool.SetMaterial(mesh.SurfaceGetMaterial(i)); tool.Commit(whole); }
        return whole;
    }

    // The parts of a model as one mesh about its own middle, and where that was from the hand
    private static (ArrayMesh, Vector3) One(Node3D model, Basis? turn = null)
    {
        var parts = new List<(MeshInstance3D Part, Transform3D At)>();
        void Gather(Node3D node, Transform3D at)
        {
            at *= node.Transform;
            if (node is MeshInstance3D { Mesh: not null } part) parts.Add((part, at));
            foreach (var child in node.GetChildren().OfType<Node3D>()) Gather(child, at);
        }
        Gather(model, new Transform3D(turn ?? Basis.Identity, Vector3.Zero));
        Aabb box = parts[0].At * parts[0].Part.Mesh.GetAabb();
        foreach (var (part, at) in parts) box = box.Merge(at * part.Mesh.GetAabb());
        Vector3 middle = box.GetCenter();
        var whole = new ArrayMesh();
        foreach (var same in parts.SelectMany(p => Enumerable.Range(0, p.Part.Mesh.GetSurfaceCount()).Select(i => (p.Part.Mesh, i, At: p.At.Translated(-middle), Paint: p.Part.GetActiveMaterial(i)))).GroupBy(p => p.Paint))
        {
            using var tool = new SurfaceTool();
            foreach (var (mesh, i, at, _) in same) tool.AppendFrom(mesh, i, at);
            if (same.Key != null) tool.SetMaterial(same.Key);
            tool.Commit(whole);
        }
        model.Free();
        return (whole, middle);
    }

    // For the host to call when it closes
    public static void ForgetKinds() { Kinds.Clear(); Lying.Clear(); }
}

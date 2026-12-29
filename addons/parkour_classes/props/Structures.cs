using System.Collections.Generic;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// Blows and blasts that land on a building rather than on somebody. What the building does about it is its own business.
public static class Structures
{
    // Whatever wall is in front of a blow that met nobody: at the height of the chest, or if that is over it, of the knees
    public static void Swept(Combatant fighter, Strike strike, uint mask = 1)
    {
        if (strike is { Cry: true } or { Only: not null } or not { Damage: > 0f, Range: > 0f }) return;
        Vector3 feet = fighter.Body.GlobalPosition, way = fighter.Facing;
        foreach (float height in new[] { 1.1f, 0.4f })
        {
            Vector3 from = feet + Vector3.Up * height * fighter.Size;
            if (!Area.Ray(fighter, from, from + way * strike.Range, out var point, out _, out var what, mask)) continue;
            if (what is IStructure wall)
                if (strike.Blade) wall.TakeCut(strike.Damage, point, way, Vector3.Down); else wall.TakeBlow(strike.Damage, point, way);
            return;
        }
    }

    private static readonly SphereShape3D Ball = new();

    public static void Blast(Combatant self, Vector3 at, float radius, float damage, float arc = 7f, Vector3 facing = default)
    {
        if (damage <= 0f || radius <= 0f) return;
        Ball.Radius = radius;
        using var query = new PhysicsShapeQueryParameters3D { Shape = Ball, Transform = new(Basis.Identity, at), CollisionMask = 1 };
        HashSet<object> done = null;
        foreach (var hit in self.Body.GetWorld3D().DirectSpaceState.IntersectShape(query, 64))
        {
            using (hit)
                if (hit["collider"].AsGodotObject() is IStructure wall && (done ??= new()).Add(wall.Whole)) wall.TakeBlast(at, radius, damage, arc, facing);
        }
    }
}

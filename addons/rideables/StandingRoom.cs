using Godot;

namespace Rideables;

// Looks for a place to stand next to something: ground at about the height of its feet, and room for a body over it
public static class StandingRoom
{
    public const float Radius = 0.35f, Height = 1.8f, Up = 1.1f, Down = 1.3f;
    private static readonly CapsuleShape3D Body = new() { Radius = Radius, Height = Height };

    // sides: offsets from the middle, in the order they are tried. feet: how high the ground is expected
    public static bool Find(Node3D by, Vector3[] sides, float feet, uint mask, Godot.Collections.Array<Rid> ignore, out Vector3 spot)
    {
        spot = default;
        var space = by.GetWorld3D().DirectSpaceState;
        Vector3 middle = by.GlobalPosition with { Y = feet };
        foreach (var side in sides)
        {
            Vector3 over = middle + (by.GlobalBasis * side with { Y = 0f }) + Vector3.Up * Up;
            using var ray = PhysicsRayQueryParameters3D.Create(over, over + Vector3.Down * (Up + Down), mask, ignore);
            ray.HitFromInside = true;
            using var hit = space.IntersectRay(ray);
            if (hit.Count == 0 || hit["normal"].AsVector3().Y < 0.75f) continue;
            Vector3 ground = hit["position"].AsVector3();
            if (!Fits(space, ground, mask, ignore)) continue;
            // Not through a wall
            using var across = PhysicsRayQueryParameters3D.Create(middle + Vector3.Up * 1.4f, ground + Vector3.Up * 1.2f, mask, ignore);
            across.HitFromInside = true;
            using var wall = space.IntersectRay(across);
            if (wall.Count > 0) continue;
            spot = ground + Vector3.Up * 0.05f;
            return true;
        }
        return false;
    }

    public static bool Fits(PhysicsDirectSpaceState3D space, Vector3 ground, uint mask, Godot.Collections.Array<Rid> ignore) 
    {
        using var ask = new PhysicsShapeQueryParameters3D { Shape = Body, Transform = new(Basis.Identity, ground + Vector3.Up * (Height * 0.5f + 0.12f)), CollisionMask = mask, Exclude = ignore };
        return space.IntersectShape(ask, 1).Count == 0;
    }

    // Left, right, behind, in front and between, nearest first
    public static Vector3[] Round(float wide, float deep) =>
    [
        new(-wide, 0f, 0f), new(wide, 0f, 0f), new(-wide, 0f, deep * 0.6f), new(wide, 0f, deep * 0.6f), new(-wide, 0f, -deep * 0.6f), new(wide, 0f, -deep * 0.6f),
        new(0f, 0f, deep), new(0f, 0f, -deep), new(-wide - 0.7f, 0f, 0f), new(wide + 0.7f, 0f, 0f), new(-wide, 0f, deep), new(wide, 0f, deep), new(-wide, 0f, -deep), new(wide, 0f, -deep),
    ];
}

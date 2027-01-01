using Godot;

namespace ParkourMovement;

// Whether a wall stands between an ear and a sound. One ray, so ask when a sound starts or a few times a second, not every frame.
public static class Walls
{
    public const float DullHz = 900f, ClearHz = 5000f, Quieter = 5f;     // the engine's own cutoff is ClearHz. dB
    private const float Near = 5f, Short = 0.5f;                         // closer than this is always clear, and the thing that sounds isn't a wall, m

    public static bool Enabled = true;

    public static bool Between(Node3D from, Vector3 ear, Vector3 at)
    {
        Vector3 way = at - ear;
        float far = way.Length();
        if (!Enabled || far < Near || !from.IsInsideTree()) return false;
        using var query = PhysicsRayQueryParameters3D.Create(ear, ear + way * ((far - Short) / far), 1);
        using var hit = from.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count > 0 && hit[RayHit.Collider].AsGodotObject() is not (CharacterBody3D or RigidBody3D);
    }
}

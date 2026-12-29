using Godot;

namespace SceneTuning;

// Cheaper drawing for a scene that is already built, without changing how it looks. Copy the folder into any Godot 4
// C# project; it uses nothing but the engine.
public static class SceneTuner
{
    public static bool Enabled { get; set; } = true;        // off to compare

    // One cube for every box: scaled per box, with the material on the node, boxes of one material are drawn in one call.
    // Only for materials laid on by world position, since a scaled cube stretches its own UVs.
    public static readonly BoxMesh Cube = new();

    public static MeshInstance3D Box(Vector3 size, Material material) => new() { Mesh = Cube, Scale = size, MaterialOverride = material };

    // Walls, floors and roofs hide what is behind them: an occluder for every big box of the plain static bodies under root.
    // Culling by them costs the CPU a little every frame, so it is on only while root is there: measure whether a place gains by it.
    // Call it once the scene stands. Bodies with a script (doors, targets) are left out because they may move or break,
    // and so must be anything see-through: every box here has to be drawn solid.
    public static int Occlude(Node3D root, float least = 2f)
    {
        if (!Enabled) return 0;
        var holder = new Node3D { Name = "Occluders" };
        int made = 0;
        foreach (var node in root.FindChildren("*", "CollisionShape3D", true, false))
        {
            var shape = (CollisionShape3D)node;
            if (shape.Disabled || shape.Shape is not BoxShape3D box || shape.GetParent() is not StaticBody3D body || body.GetScript().Obj != null) continue;
            Vector3 size = box.Size;
            float middle = size.X + size.Y + size.Z - Mathf.Max(size.X, Mathf.Max(size.Y, size.Z)) - Mathf.Min(size.X, Mathf.Min(size.Y, size.Z));
            if (middle < least) continue;       // posts, rails and steps hide too little to pay for themselves
            var at = shape.Transform;
            for (Node up = body; up != root; up = up.GetParent()) if (up is Node3D place) at = place.Transform * at;
            // A little smaller than the wall, so that it never hides the wall itself
            holder.AddChild(new OccluderInstance3D { Transform = at, Occluder = new BoxOccluder3D { Size = (size - Vector3.One * 0.04f).Max(Vector3.One * 0.01f) } });
            made++;
        }
        if (made == 0) { holder.Free(); return 0; }
        root.AddChild(holder);
        var view = root.GetViewport();
        view.UseOcclusionCulling = true;
        holder.TreeExiting += () => view.UseOcclusionCulling = false;
        return made;
    }

    // Small things stop being drawn where they would be a few pixels high. metres: how far off a thing one metre long goes
    public static int HideSmall(Node3D root, float metres = 140f, float never = 95f)
    {
        if (!Enabled) return 0;
        int set = 0;
        foreach (var node in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            if (mesh.Mesh == null || mesh.VisibilityRangeEnd > 0f || mesh.GetParent() is Skeleton3D) continue;
            float end = (mesh.GlobalTransform * mesh.GetAabb()).GetLongestAxisSize() * metres;
            if (end >= never) continue;
            (mesh.VisibilityRangeEnd, mesh.VisibilityRangeEndMargin) = (end, end * 0.05f);      // the margin stops it flickering at the edge
            set++;
        }
        return set;
    }

    // A sun redraws everything in reach once per split. Fewer splits over a shorter reach: the near ones stay as sharp
    public static void Sun(DirectionalLight3D sun, float reach = 60f)
    {
        if (!Enabled || sun == null) return;
        sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
        sun.DirectionalShadowSplit1 = 0.2f;
        sun.DirectionalShadowMaxDistance = reach;
    }
}

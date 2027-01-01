using System.Collections.Generic;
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
            if (mesh.Mesh == null || mesh.VisibilityRangeEnd > 0f || mesh.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly || mesh.GetParent() is Skeleton3D) continue;
            float end = (mesh.GlobalTransform * mesh.GetAabb()).GetLongestAxisSize() * metres;
            if (end >= never) continue;
            (mesh.VisibilityRangeEnd, mesh.VisibilityRangeEndMargin) = (end, end * 0.05f);      // the margin stops it flickering at the edge
            set++;
        }
        return set;
    }

    // The shadows of all that never moves in a place, as one mesh made beforehand (tools/open_world/shadow_meshes.gd): one draw for each split
    // of the sun instead of one for each thing. What it stands for throws none of its own from then on.
    public static int JoinShadows(Node3D root, Mesh joined)
    {
        if (!Enabled || joined == null) return 0;
        int off = 0;
        foreach (string path in joined.GetMeta("joined").AsStringArray())
        {
            if (root.GetNodeOrNull<MeshInstance3D>(path) is not { } mesh) continue;
            if (mesh.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) mesh.Visible = false;
            else mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            off++;
        }
        Throw(root, joined);
        return off;
    }

    private static void Throw(Node3D root, Mesh joined) => root.AddChild(new MeshInstance3D { Name = "JoinedShadows", Mesh = joined, MaterialOverride = Dark, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly }, true);

    // The same for a place put together in code: call it once everything stands. Left out: whatever has a script on it or above it below root,
    // bodies that move, skins and anything see-through. into: where the shadows go, for a root whose children are counted. In squares of so many metres, so that the near split draws only what is near
    public static int JoinShadows(Node3D root, float square = 24f, Node3D into = null)
    {
        if (!Enabled) return 0;
        var squares = new Dictionary<Vector2I, List<Vector3>>();
        int off = 0;
        foreach (var node in root.FindChildren("*", "GeometryInstance3D", true, false))
        {
            var thing = (GeometryInstance3D)node;
            if (!thing.Visible || thing.CastShadow != GeometryInstance3D.ShadowCastingSetting.On || !Stays(thing, root, out var at)) continue;
            Mesh mesh = thing switch { MeshInstance3D { Skin: null } m => m.Mesh, CsgBox3D { Operation: CsgShape3D.OperationEnum.Union } b when b.GetChildCount() == 0 && b.GetParent() is not CsgShape3D => new BoxMesh { Size = b.Size }, _ => null };
            if (mesh == null) continue;
            bool solid = true;
            for (int i = 0; i < mesh.GetSurfaceCount(); i++) solid &= Solid(thing.MaterialOverride ?? (thing is CsgBox3D box ? box.Material : mesh.SurfaceGetMaterial(i)));
            if (!solid) continue;
            Vector3 middle = (at * mesh.GetAabb()).GetCenter();
            var key = new Vector2I(Mathf.FloorToInt(middle.X / square), Mathf.FloorToInt(middle.Z / square));
            if (!squares.TryGetValue(key, out var corners)) squares[key] = corners = new();
            foreach (var corner in mesh.GetFaces()) corners.Add(at * corner);
            thing.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            off++;
        }
        foreach (var corners in squares.Values)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = corners.ToArray();
            var joined = new ArrayMesh();
            joined.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            Throw(into ?? root, joined);
        }
        return off;
    }

    // A shader counts too, if it neither moves the corners nor lets anything through
    private static bool Solid(Material paint) => paint switch
    {
        null or BaseMaterial3D { Transparency: BaseMaterial3D.TransparencyEnum.Disabled } => true,
        ShaderMaterial { Shader: { } shader } => !System.Text.RegularExpressions.Regex.IsMatch(shader.Code, @"\bVERTEX(\.\w+)?\s*[-+*/]?=[^=]|\b(POSITION|ALPHA)\s*=|\bdiscard\b"),
        _ => false,
    };

    private static bool Stays(Node3D thing, Node3D root, out Transform3D at)
    {
        at = Transform3D.Identity;
        for (Node up = thing; up != root; up = up.GetParent())
        {
            if (up is not Node3D { Visible: true } place || up is RigidBody3D or AnimatableBody3D or CharacterBody3D or Skeleton3D || up.GetScript().Obj != null) return false;
            at = place.Transform * at;
        }
        return true;
    }
    private static readonly StandardMaterial3D Dark = new() { CullMode = BaseMaterial3D.CullModeEnum.Disabled };

    // A sun redraws everything in reach once per split. Fewer splits over a shorter reach: the near ones stay as sharp
    public static void Sun(DirectionalLight3D sun, float reach = 60f)
    {
        if (!Enabled || sun == null) return;
        sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
        sun.DirectionalShadowSplit1 = 0.2f;
        sun.DirectionalShadowMaxDistance = reach;
    }
}

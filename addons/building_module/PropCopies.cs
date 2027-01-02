using System.Collections.Generic;
using Godot;

namespace BuildingModule;

// Draws equal meshes together: one MultiMesh for each mesh in each square of Area metres, so what is out of sight is still left out.
// Add everything, then Build. A copy can be hidden later on its own.
public sealed class PropCopies
{
    public const float Area = 16f;

    public sealed class Copy
    {
        internal GeometryInstance3D Node;
        internal int Index;
        public void Hide()
        {
            if (Node is MultiMeshInstance3D many) many.Multimesh.SetInstanceTransform(Index, new(Basis.FromScale(Vector3.Zero), many.Multimesh.GetInstanceTransform(Index).Origin));
            else if (Node != null) Node.Visible = false;
        }
    }

    private readonly Dictionary<(Mesh, Material, Vector2I), List<(Transform3D At, Copy Copy)>> _groups = new();

    public Copy Add(Mesh mesh, Material material, Transform3D at)
    {
        var key = (mesh, material, new Vector2I(Mathf.FloorToInt(at.Origin.X / Area), Mathf.FloorToInt(at.Origin.Z / Area)));
        if (!_groups.TryGetValue(key, out var group)) _groups[key] = group = new();
        var copy = new Copy();
        group.Add((at, copy));
        return copy;
    }

    public void Build(Node3D parent)
    {
        foreach (var ((mesh, material, _), group) in _groups)
        {
            GeometryInstance3D node;
            if (group.Count == 1) node = new MeshInstance3D { Mesh = mesh, Transform = group[0].At };
            else
            {
                var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = group.Count };
                for (int i = 0; i < group.Count; i++) many.SetInstanceTransform(i, group[i].At);
                node = new MultiMeshInstance3D { Multimesh = many };
            }
            node.MaterialOverride = material;
            for (int i = 0; i < group.Count; i++) (group[i].Copy.Node, group[i].Copy.Index) = (node, i);
            parent.AddChild(node);
        }
        _groups.Clear();
    }
}

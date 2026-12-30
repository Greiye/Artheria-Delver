using System;
using System.Collections.Generic;
using Godot;

namespace BuildingModule;

// Gathers boxes and other simple meshes into one. Plain lists of points, so that a wall with a new hole in it is redrawn within the frame.
internal sealed class BuildingMesh
{
    private readonly List<Vector3> _points = new(), _normals = new();
    private readonly List<int> _index = new();
    private static (Vector3[] Points, Vector3[] Normals, int[] Index)? _cube;

    public bool IsEmpty => _index.Count == 0;

    private static (Vector3[] Points, Vector3[] Normals, int[] Index) Read(PrimitiveMesh mesh)
    {
        var arrays = mesh.GetMeshArrays();
        return (arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), arrays[(int)Mesh.ArrayType.Normal].AsVector3Array(), arrays[(int)Mesh.ArrayType.Index].AsInt32Array());
    }

    public void Box(Vector3 size, Transform3D at)
    {
        var cube = _cube ??= Read(new BoxMesh { Size = Vector3.One });
        Append(cube, at, size);
    }

    // Any round shape: k, for the ones that come many times over, saves making it again
    private static readonly Dictionary<(char, float, float, float), (Vector3[], Vector3[], int[])> Known = new();

    public void Add((char Shape, float A, float B, float C) k, Func<PrimitiveMesh> make, Transform3D at)
    {
        if (!Known.TryGetValue(k, out var part)) Known[k] = part = Read(make());
        Append(part, at, Vector3.One);
    }

    private void Append((Vector3[] Points, Vector3[] Normals, int[] Index) part, Transform3D at, Vector3 size)
    {
        int first = _points.Count;
        foreach (var p in part.Points) _points.Add(at * (p * size));
        foreach (var n in part.Normals) _normals.Add(at.Basis * n);
        foreach (int i in part.Index) _index.Add(first + i);
    }

    public ArrayMesh Commit()
    {
        if (IsEmpty) return null;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        (arrays[(int)Mesh.ArrayType.Vertex], arrays[(int)Mesh.ArrayType.Normal], arrays[(int)Mesh.ArrayType.Index]) = (_points.ToArray(), _normals.ToArray(), _index.ToArray());
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}

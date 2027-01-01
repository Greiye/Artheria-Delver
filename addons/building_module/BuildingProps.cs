using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace BuildingModule;

// The furnishings of Artheria-Architect. props/props.json says what each is: its model, real size and what of it is solid.
// tools/building_props.py writes it from Architect's own catalogue, so the two stay in step.
// Foot is in 0.5 m cells, Height in metres after Scale. Box is the real size. Solids: null for all of Box, empty for what one walks through.
public sealed record BuildingPropDef(string Model, int FootX, int FootZ, float Height, float Scale)
{
    public string Path => Model.StartsWith("res://") ? Model : BuildingProps.ModelDir + Model;
    public Aabb Box { get; init; } = new(new(FootX * BuildingProps.Cell * -0.5f, 0f, FootZ * BuildingProps.Cell * -0.5f), new(FootX * BuildingProps.Cell, Height, FootZ * BuildingProps.Cell));
    public IReadOnlyList<Aabb> Solids { get; init; }
    public IReadOnlyDictionary<string, BuildingPropHolder> Holders { get; init; }   // the post or bracket it has on a "floor", "wall" or "ceiling"
    public bool Tiles { get; init; }        // drawn with Architect's sheet of surfaces
    public bool Centred { get; init; }      // the model has an origin of its own: it goes where Box is
}

public sealed record BuildingPropHolder(Color Color, IReadOnlyList<Aabb> Boxes);

// One mesh of a prop, in the prop's space
public readonly record struct PropPart(Mesh Mesh, Transform3D At, Material Material);

public static class BuildingProps
{
    public const string ModelDir = "res://addons/building_module/props/";
    public const float Cell = 0.5f;

    private const string Surfaces = "res://addons/machines/surfaces.gd";
    private static IReadOnlyDictionary<string, BuildingPropDef> _defs;
    private static ShaderMaterial _tiles;
    private static readonly Dictionary<string, PropPart[]> Models = new();
    private static readonly Dictionary<(string, string, string), PropPart[]> Looks = new();

    public static IReadOnlyDictionary<string, BuildingPropDef> Defs => _defs ??= Read(FileAccess.GetFileAsString(ModelDir + "props.json"));

    public static bool TryGet(string type, out BuildingPropDef def) => Defs.TryGetValue(type, out def);

    private static Dictionary<string, BuildingPropDef> Read(string text)
    {
        var defs = new Dictionary<string, BuildingPropDef>();
        if (text == "") { GD.PushError($"Can't read {ModelDir}props.json: buildings have no furniture"); return defs; }
        using var table = JsonDocument.Parse(text);
        static Aabb Box(JsonElement row) { var v = row.EnumerateArray().Select(n => n.GetSingle()).ToArray(); return new(new(v[0], v[1], v[2]), new(v[3], v[4], v[5])); }
        static Aabb[] Boxes(JsonElement rows) => rows.EnumerateArray().Select(Box).ToArray();
        foreach (var row in table.RootElement.EnumerateObject())
        {
            var (v, foot) = (row.Value, row.Value.GetProperty("foot"));
            defs[row.Name] = new("res://" + v.GetProperty("model").GetString(), foot[0].GetInt32(), foot[1].GetInt32(), v.GetProperty("height").GetSingle(),
                v.TryGetProperty("scale", out var scale) ? scale.GetSingle() : 1f)
            {
                Box = Box(v.GetProperty("box")),
                Solids = v.TryGetProperty("solids", out var solids) ? Boxes(solids) : null,
                Holders = v.TryGetProperty("holders", out var holders)
                    ? holders.EnumerateObject().ToDictionary(h => h.Name, h => new BuildingPropHolder(new(h.Value.GetProperty("color").GetString()), Boxes(h.Value.GetProperty("boxes")))) : null,
                Tiles = v.TryGetProperty("tiles", out _),
                Centred = v.TryGetProperty("centred", out _),
            };
        }
        return defs;
    }

    // What to draw for a prop on such a face, in such a paint ("" for its own colours). None if its model is missing
    public static IReadOnlyList<PropPart> Parts(BuildingPropDef def, string face, string paint)
    {
        var key = (def.Path, face, paint);
        if (Looks.TryGetValue(key, out var parts)) return parts;
        parts = Model(def);
        if (parts.Length > 0 && paint != "" && def.Tiles) parts = Painted(parts, Color.FromString(paint, Colors.White));
        if (parts.Length > 0 && def.Holders?.GetValueOrDefault(face) is { } holder)
            parts = [.. parts, .. holder.Boxes.Select(box => new PropPart(new BoxMesh { Size = box.Size }, new(Basis.Identity, box.GetCenter()), DeltaTextures.Paint(holder.Color)))];
        return Looks[key] = parts;
    }

    // One load per model, shared by every copy in every building
    private static PropPart[] Model(BuildingPropDef def)
    {
        if (Models.TryGetValue(def.Path, out var parts)) return parts;
        var found = new List<PropPart>();
        void Add(Mesh mesh, Transform3D at) => found.Add(new(mesh, at, def.Tiles && mesh.GetSurfaceCount() == 1 ? Tiles : null));
        switch (ResourceLoader.Exists(def.Path) ? GD.Load(def.Path) : null)
        {
            case Mesh mesh: Add(mesh, Transform3D.Identity); break;
            case PackedScene scene:
                var root = scene.Instantiate();
                void Collect(Node node, Transform3D up)
                {
                    var at = node is Node3D spot ? up * spot.Transform : up;
                    if (node is MeshInstance3D { Mesh: { } mesh }) Add(mesh, at);
                    foreach (var child in node.GetChildren()) Collect(child, at);
                }
                Collect(root, Transform3D.Identity);
                root.Free();
                break;
            default: GD.PushWarning($"Building prop model missing: {def.Path} (placeholder box instead)"); break;
        }
        var place = new Transform3D(Basis.FromScale(Vector3.One * def.Scale), Vector3.Zero);
        if (def.Centred && found.Count > 0)
            place.Origin = def.Box.Position - found.Select(part => part.At * part.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b)).Position * def.Scale;
        return Models[def.Path] = found.Select(part => part with { At = place * part.At }).ToArray();
    }

    private static ShaderMaterial Tiles
    {
        get
        {
            if (_tiles != null) return _tiles;
            _tiles = new() { Shader = GD.Load<Shader>("res://addons/building_module/prop.gdshader") };
            _tiles.SetShaderParameter("surfaces", GD.Load("res://addons/machines/surfaces.webp"));
            return _tiles;
        }
    }

    // As in the editor: metal fittings and leaves keep their colour
    private static PropPart[] Painted(PropPart[] parts, Color color)
    {
        var surfaces = GD.Load<GDScript>(Surfaces);
        var keep = surfaces.Call("unpainted", new Godot.Collections.Array(parts.Select(part => Variant.From(part.Mesh))));
        return Array.ConvertAll(parts, part => part.Material != Tiles ? part : part with { Mesh = (Mesh)surfaces.Call("repaint", part.Mesh, color, keep, 1f / 2.2f) });
    }
}

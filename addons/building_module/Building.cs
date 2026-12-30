using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace BuildingModule;

// A building made in the BuildingModule sandbox, with collision ready for parkour. Set File, or call Load or Show.
// The node's origin is the middle of the footprint at ground level, with the door side toward -Z.
[GlobalClass]
public partial class Building : Node3D
{
    [Export(PropertyHint.File, "*.json")] public string File { get; set; } = "";
    [Export(PropertyHint.Layers3DPhysics)] public uint Layer { get; set; } = 1;
    [Export] public Vector2 Rooms { get; set; }                 // only from here to here, front to back in the file's metres. None: all of it
    [Export] public bool Furniture { get; set; } = true;
    // Dungeon props as real GLB models; off draws placeholder boxes instead (A/B benchmark,
    // any-device fallback). Either way props keep their box collision.
    [Export] public bool PropModels { get; set; } = true;

    public BuildingFile Data { get; private set; }
    public BuildingMachines Machines { get; private set; }      // null in a building without any
    public BuildingLiquids Liquids { get; private set; }        // the same

    // Both ends of every zip line, in this node's space. They are only drawn here: hang your own ride on them
    public IEnumerable<(Vector3 From, Vector3 To)> Cables => Data.Cables.Select(c => (c.At * new Vector3(0f, 0f, c.Size.Z * -0.5f), c.At * new Vector3(0f, 0f, c.Size.Z * 0.5f)));

    public const string Group = "buildings";

    public override void _Ready()
    {
        AddToGroup(Group);
        if (File != "" && Data == null) Load(File);
    }

    // Any path: res://, user:// or one on disk. Leaves what is there alone if the file can't be read.
    public bool Load(string path)
    {
        try
        {
            string text = FileAccess.GetFileAsString(path);
            if (text == "") throw new FormatException($"Can't read it ({FileAccess.GetOpenError()})");
            Show(BuildingFile.Parse(text, Rooms == Vector2.Zero ? null : Rooms));
            return true;
        }
        catch (Exception e)
        {
            GD.PushError($"Building {path}: {e.Message}");
            return false;
        }
    }

    public void Show(BuildingFile data)
    {
        foreach (var child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
        Data = data;
        Mend();
        if (data.Skipped.Count > 0) GD.PushWarning($"Building {data.Name}: left out unknown pieces {string.Join(", ", data.Skipped)}");

        var bodies = new Dictionary<string, StaticBody3D>();
        foreach (var box in data.Solids)
        {
            // Bars and poles are bodies of their own: whoever holds one passes through that body, and only that one
            bool held = BuildingFile.IsHeld(box.Part);
            string key = held ? $"{box.Part}{bodies.Count}" : box.Surface;
            if (!bodies.TryGetValue(key, out var body)) bodies[key] = body = AddBody(box.Surface);
            _solids.Add(new(box, AddBox(body, box)));
        }
        if (Furniture && data.Fittings.Count + data.FittingSolids.Count > 0)
        {
            var body = data.FittingSolids.Count > 0 ? AddBody("wood") : null;
            GatherSets(data.FittingSolids.ConvertAll(box => AddBox(body, box)));
        }
        if (Furniture && data.Props.Count > 0) DrawProps(data);
        Draw(data);
        if ((Machines = BuildingMachines.Of(data, Layer)) != null) AddChild(Machines);
        if ((Liquids = BuildingLiquids.Of(data)) != null) AddChild(Liquids);
    }

    // One load per model file, shared by every instance and building: clones of a PackedScene
    // share mesh resources, so a room of barrels costs one barrel of memory.
    private static readonly Dictionary<string, PackedScene> PropScenes = new();

    private static PackedScene PropScene(BuildingPropDef def)
    {
        if (!PropScenes.TryGetValue(def.Path, out var scene))
        {
            scene = ResourceLoader.Exists(def.Path) ? GD.Load<PackedScene>(def.Path) : null;
            if (scene == null) GD.PushWarning($"Building prop model missing: {def.Path} (placeholder box instead)");
            PropScenes[def.Path] = scene;
        }
        return scene;
    }

    private static readonly Color PropWood = new("#7a5232");

    private void DrawProps(BuildingFile data)
    {
        var body = AddBody("wood");
        foreach (var prop in data.Props)
        {
            var size = new Vector3(prop.Def.FootX * BuildingProps.Cell, prop.Def.Height, prop.Def.FootZ * BuildingProps.Cell);
            var box = new BuildingBox(prop.At.TranslatedLocal(new(0f, size.Y * 0.5f, 0f)), size, PropWood, PropWood, "wood", prop.Type) { Material = "wood" };
            var shape = AddBox(body, box);
            Node3D stands;
            PackedScene scene = PropModels ? PropScene(prop.Def) : null;
            if (scene?.Instantiate() is Node3D model)
            {
                model.Transform = prop.At * new Transform3D(Basis.FromScale(Vector3.One * prop.Def.Scale), Vector3.Zero);
                AddChild(stands = model);
            }
            else
                AddChild(stands = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = size },
                    MaterialOverride = DeltaTextures.Paint(PropWood), // placeholder prop: wood tile
                    Transform = box.At,
                });
            _things.Add(new(box, shape, stands));
        }
    }

    private StaticBody3D AddBody(string surface)
    {
        var body = MakeBody?.Invoke(this) ?? new StaticBody3D();
        (body.CollisionLayer, body.CollisionMask) = (Layer, 0);
        body.SetMeta("surface", surface);   // for footsteps
        AddChild(body);
        return body;
    }

    private static CollisionShape3D AddBox(StaticBody3D body, BuildingBox box)
    {
        int axis = BuildingFile.RoundAxis(box.Part);
        var shape = axis < 0
            ? new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size }, Transform = box.At }
            : new CollisionShape3D { Shape = new CylinderShape3D { Radius = box.Size.Z * 0.5f, Height = box.Size[axis] }, Transform = Upright(box, axis) };
        body.AddChild(shape);
        return shape;
    }

    // Cylinders stand along Y; this lays one along the part's own axis
    private static Transform3D Upright(BuildingBox box, int axis) => axis == 0 ? box.At.RotatedLocal(Vector3.Back, Mathf.Pi / 2f) : box.At;

    // One mesh for each colour. With only, just those: the rest are as they were
    private void Draw(BuildingFile data, HashSet<(Color, bool)> only = null)
    {
        var meshes = new Dictionary<(Color, bool), BuildingMesh>();
        bool Wanted(Color color, bool glows = false) => only == null || only.Contains((color, glows));
        foreach (var (box, _) in _looks) if (Wanted(box.Color) || Wanted(box.Back)) DrawBox(box, meshes, only);
        if (Furniture) for (int i = 0; i < data.Fittings.Count; i++) if (Wanted(data.Fittings[i].Color, data.Fittings[i].Glows) && !_lostFittings.Contains(i)) DrawFitting(data.Fittings[i], meshes);

        foreach (var (key, mesh) in meshes)
        {
            if (_skins.TryGetValue(key, out var skin)) { skin.Mesh = mesh.Commit(); continue; }
            AddChild(_skins[key] = new MeshInstance3D { Mesh = mesh.Commit(), MaterialOverride = Skin(key) });
        }
        if (only != null) foreach (var key in only) if (!meshes.ContainsKey(key) && _skins.TryGetValue(key, out var bare)) bare.Mesh = null;     // the last of it has gone
    }

    // Delta atlas: tile by hue family, brightness preserved; glowing fittings get emissive tile.
    // DELTA_TEXTURES=0 falls back to flat paint inside Paint/Mat.
    private static Material Skin((Color Color, bool Glows) look) => look.Glows ? DeltaTextures.Mat(DeltaTextures.Tile.EmissiveAmber, look.Color, emissive: true) : DeltaTextures.Paint(look.Color);

    private static BuildingMesh Of(Dictionary<(Color, bool), BuildingMesh> meshes, Color color, bool glows = false)
    {
        if (!meshes.TryGetValue((color, glows), out var mesh)) meshes[(color, glows)] = mesh = new();
        return mesh;
    }

    private static void DrawBox(BuildingBox box, Dictionary<(Color, bool), BuildingMesh> meshes, HashSet<(Color, bool)> only = null)
    {
        void Box(Vector3 size, Transform3D at, Color color) { if (only == null || only.Contains((color, false))) Of(meshes, color).Box(size, at); }
        int axis = BuildingFile.RoundAxis(box.Part);
        if (box.Part == "stairs") Treads(box, Box);
        else if (axis >= 0)
            Of(meshes, box.Color).Add(('p', box.Size.Z, box.Size[axis], 0f), () => new CylinderMesh { TopRadius = box.Size.Z * 0.5f, BottomRadius = box.Size.Z * 0.5f, Height = box.Size[axis], RadialSegments = box.Size.Z > 2f ? 48 : 16, Rings = 1 }, Upright(box, axis));
        else if (box.Color == box.Back) Box(box.Size, box.At, box.Color);
        else
        {
            // Painted differently on each side: two halves
            bool alongX = box.Size.X > box.Size.Z;
            Vector3 half = alongX ? box.Size with { Z = box.Size.Z * 0.5f } : box.Size with { X = box.Size.X * 0.5f };
            Vector3 off = alongX ? new(0f, 0f, half.Z * 0.5f) : new(half.X * 0.5f, 0f, 0f);
            Box(half, box.At.TranslatedLocal(-off), box.Color);
            Box(half, box.At.TranslatedLocal(off), box.Back);
        }
    }

    private static void DrawFitting(BuildingShape f, Dictionary<(Color, bool), BuildingMesh> meshes)
    {
        var mesh = Of(meshes, f.Color, f.Glows);
        if (f.Shape == 'b') mesh.Box(new(f.Dims[0], f.Dims[1], f.Dims[2]), f.At);
        else mesh.Add((f.Shape, f.Dims[0], f.Dims.Length > 1 ? f.Dims[1] : 0f, f.Dims.Length > 2 ? f.Dims[2] : 0f), () => f.Shape switch
        {
            'c' => new CylinderMesh { TopRadius = f.Dims[0], BottomRadius = f.Dims[1], Height = f.Dims[2], RadialSegments = 16, Rings = 0 },
            's' => new SphereMesh { Radius = f.Dims[0], Height = f.Dims[0] * 2f, RadialSegments = 12, Rings = 6 },
            _ => new TorusMesh { InnerRadius = f.Dims[0] - f.Dims[1], OuterRadius = f.Dims[0] + f.Dims[1], Rings = 16, RingSegments = 8 },
        }, f.Shape == 't' ? f.At.RotatedLocal(Vector3.Right, Mathf.Pi / 2f) : f.At);
    }

    // The slope is what you walk on; the steps are only for show, drawn level with it
    private static void Treads(BuildingBox box, Action<Vector3, Transform3D, Color> draw)
    {
        const int steps = 8;
        const float side = 2f, rise = side / steps;
        var flat = new Transform3D(box.At.Basis * new Basis(Vector3.Right, Mathf.Pi / 4f), box.At.Origin);
        for (int i = 0; i < steps; i++)
            draw(new(box.Size.X * 0.92f, 0.08f, rise + 0.04f), flat.TranslatedLocal(new(0f, -side * 0.5f + (i + 1) * rise, -side * 0.5f + (i + 0.5f) * rise)), box.Color);
        foreach (float x in new[] { -1f, 1f })
            draw(new(0.12f, 0.28f, box.Size.Z), box.At.TranslatedLocal(new(x * (box.Size.X * 0.5f - 0.06f), -0.06f, 0f)), box.Color);
    }
}

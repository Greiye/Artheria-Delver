using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace BuildingModule;

// What a liquid is like. Harm is one of the words of MachineHit, or empty; Damage is health a second. Slow is the share of
// walking speed left inside it. Light is how much it glows.
public sealed record LiquidSkin(string Id, string Harm, float Damage, float Slow, float Light, Color Color, Color Deep, float Alpha);

// A box of one liquid, in blocks of the file
public sealed record BuildingLiquid(LiquidSkin Skin, Vector3I From, Vector3I Count);

// What someone stands in. Depth is how far their feet are under the surface, m
public readonly record struct LiquidTouch(LiquidSkin Skin, float Depth);

// The still water, lava and acid of a building. It has no body: ask Touching who is in it. It is no block either, so it holds
// nothing up, can't be broken, and stays as it is when its basin goes.
// Drawn as Artheria-Architect draws it, with its shaders: one mesh, and nothing to do per frame.
public partial class BuildingLiquids : Node3D
{
    public const float Wade = 1f;               // m. Deeper than this one swims
    private const float Full = 0.84f;           // An open surface is this far up its block, so that a full basin has a rim
    private const int MostLamps = 8, Deepest = 8;
    private const string Shaders = "res://addons/building_module/liquids/";

    // SKINS of core/liquids.gd in Artheria-Architect
    private static readonly LiquidSkin[] Skins =
    [
        new("water", "", 0f, 0.55f, 0f, new("2f86b8"), new("123f66"), 0.72f),
        new("lava", "fire", 40f, 0.3f, 1f, new("ff7a1c"), new("3a1510"), 1f),
        new("acid", "acid", 15f, 0.5f, 0.25f, new("7fbf2a"), new("1f4a12"), 0.85f),
    ];
    public static LiquidSkin Skin(string id) => Array.Find(Skins, s => s.Id == id);

    private static readonly List<BuildingLiquids> All = new();
    private static readonly Dictionary<LiquidSkin, ShaderMaterial> Looks = new();
    private readonly Dictionary<Vector3I, LiquidSkin> _cells = new();
    private float _cell;
    private Aabb _bounds;

    public int Triangles { get; private set; }

    // Null for a building without any
    internal static BuildingLiquids Of(BuildingFile data)
    {
        if (data.Liquids.Count == 0) return null;
        var made = new BuildingLiquids { Name = "Liquids", Transform = data.Settled, _cell = data.Cell };
        foreach (var box in data.Liquids)
        {
            for (int x = 0; x < box.Count.X; x++) for (int y = 0; y < box.Count.Y; y++) for (int z = 0; z < box.Count.Z; z++)
                made._cells[box.From + new Vector3I(x, y, z)] = box.Skin;
            var room = new Aabb((Vector3)box.From * data.Cell, (Vector3)box.Count * data.Cell);
            made._bounds = made._bounds.Size == Vector3.Zero ? room : made._bounds.Merge(room);
        }
        made.Draw();
        return made;
    }

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    // What a body is in whose feet are here in the world, in any building. Of two liquids, the one that hurts more
    public static LiquidTouch? Touching(Vector3 feet, float height)
    {
        foreach (var liquids in All)
            if (liquids.Touch(feet, height) is { } touch) return touch;
        return null;
    }

    // The same, for this building's only
    public LiquidTouch? Touch(Vector3 feet, float height)
    {
        feet = ToLocal(feet);
        if (!_bounds.Intersects(new Aabb(feet, new Vector3(0.001f, height, 0.001f)))) return null;
        var at = (Vector3I)(feet / _cell).Floor();
        LiquidSkin worst = null;
        float depth = 0f;
        for (int y = at.Y, last = Mathf.FloorToInt((feet.Y + height) / _cell); y <= last; y++)
        {
            var cell = at with { Y = y };
            if (!_cells.TryGetValue(cell, out var skin)) continue;
            float top = (y + (_cells.ContainsKey(cell + Vector3I.Up) ? 1f : Full)) * _cell;
            if (top <= feet.Y) continue;
            depth = Mathf.Min(top - feet.Y, height);
            if (worst == null || skin.Damage > worst.Damage) worst = skin;
        }
        return worst == null ? null : new(worst, depth);
    }

    // The surface over a point that is in one of them, in the world: how high it is, and of what
    public (float Height, LiquidSkin Skin)? Surface(Vector3 point)
    {
        Vector3 at = ToLocal(point);
        var cell = (Vector3I)(at / _cell).Floor();
        if (!_cells.TryGetValue(cell, out var skin)) return null;
        while (_cells.ContainsKey(cell + Vector3I.Up)) cell += Vector3I.Up;
        float top = (cell.Y + Full) * _cell;
        return at.Y > top ? null : (point.Y + top - at.Y, skin);
    }

    // --- showing it

    private enum Edge { Whole, Open, Lip }      // Lip: the strip over a neighbour whose surface is lower
    private static readonly Vector3I[] Ways = [Vector3I.Right, Vector3I.Left, Vector3I.Back, Vector3I.Forward, Vector3I.Up, Vector3I.Down];

    // The faces between two blocks of liquid are left out, but not those against walls: they face into the wall, where nobody sees
    // them, and are there when it breaks.
    private void Draw()
    {
        // Of a skin, way and height, so that what is merged is flat. No two of a kind lie behind each other
        var faces = new Dictionary<(LiquidSkin Skin, int Way, Edge Edge, int Depth), HashSet<Vector3I>>();
        void Face(LiquidSkin skin, int way, Edge edge, int depth, Vector3I cell)
        {
            if (!faces.TryGetValue((skin, way, edge, depth), out var set)) faces[(skin, way, edge, depth)] = set = new();
            set.Add(cell);
        }
        foreach (var (cell, skin) in _cells)
        {
            bool open = !_cells.ContainsKey(cell + Vector3I.Up);
            for (int way = 0; way < 6; way++)
            {
                var beside = cell + Ways[way];
                bool wet = _cells.TryGetValue(beside, out var other);
                var edge = open ? Edge.Open : Edge.Whole;
                int depth = 0;
                if (way == 4 && open) { depth = 1; while (depth < Deepest && _cells.ContainsKey(cell + Vector3I.Down * depth)) depth++; }
                // Where two kinds meet, only one of them draws
                if (wet && Array.IndexOf(Skins, skin) <= Array.IndexOf(Skins, other))
                {
                    if (way > 3 || open || _cells.ContainsKey(beside + Vector3I.Up)) continue;
                    edge = Edge.Lip;
                }
                Face(skin, way, edge, depth, cell);
            }
        }

        var mesh = new ArrayMesh();
        var glows = new List<(float Area, Vector3 At, LiquidSkin Skin)>();
        foreach (var kind in faces.GroupBy(f => f.Key.Skin))
        {
            var sheet = new Sheet();
            foreach (var ((skin, way, edge, depth), cells) in kind)
                foreach (var (from, count) in BuildingFile.Merge(cells, true))
                {
                    Vector3 low = (Vector3)from * _cell, high = low + (Vector3)count * _cell;
                    if (edge == Edge.Open) high.Y -= (1f - Full) * _cell;
                    if (edge == Edge.Lip) low.Y += Full * _cell;
                    float shade = (float)depth / Deepest;
                    sheet.Quad(low, high, way, way > 3 ? depth > 0 ? shade : 1f : 0.25f, way > 3 ? depth > 0 ? shade : 1f : 0.75f);
                    if (depth > 0 && skin.Light > 0f) glows.Add(((high.X - low.X) * (high.Z - low.Z), new((low.X + high.X) * 0.5f, high.Y, (low.Z + high.Z) * 0.5f), skin));
                }
            sheet.Commit(mesh);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, Look(kind.Key));
            Triangles += sheet.Triangles;
        }
        AddChild(new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        Light(glows);
    }

    // The widest glowing surfaces get lamps, but not two of a kind close together
    private void Light(List<(float Area, Vector3 At, LiquidSkin Skin)> glows)
    {
        static float Reach(float area) => Mathf.Clamp(Mathf.Sqrt(area) * 1.2f, 1.5f, 10f);
        var lit = new List<(float Area, Vector3 At, LiquidSkin Skin)>();
        foreach (var glow in glows.OrderByDescending(g => g.Area))
        {
            if (lit.Count == MostLamps) break;
            if (lit.Any(l => l.Skin == glow.Skin && l.At.DistanceTo(glow.At) < Reach(l.Area) + 1f)) continue;
            lit.Add(glow);
            float reach = Reach(glow.Area);
            AddChild(new OmniLight3D { Position = glow.At + Vector3.Up * Mathf.Min(reach * 0.35f, 1.5f), OmniRange = reach + 2.5f, LightColor = glow.Skin.Color, LightEnergy = 2.2f * glow.Skin.Light, LightSpecular = 0f });
        }
    }

    private static ShaderMaterial Look(LiquidSkin skin)
    {
        if (Looks.TryGetValue(skin, out var look)) return look;
        bool clear = skin.Alpha < 1f;
        Looks[skin] = look = new ShaderMaterial { Shader = GD.Load<Shader>(Shaders + (clear ? "liquid_clear.gdshader" : "liquid_hot.gdshader")) };
        look.SetShaderParameter("noise", _soft ??= Pattern(new() { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.02f }));
        look.SetShaderParameter("cells", _plates ??= Pattern(new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.03f, FractalType = FastNoiseLite.FractalTypeEnum.None, CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance }));
        look.SetShaderParameter("color", skin.Color);
        look.SetShaderParameter("deep", skin.Deep);
        if (!clear) return look;
        look.SetShaderParameter("alpha", skin.Alpha);
        look.SetShaderParameter("glow", skin.Light);
        look.SetShaderParameter("bubbles", skin.Harm != "" ? 1f : 0f);
        return look;
    }

    private static NoiseTexture2D _soft, _plates;
    private static NoiseTexture2D Pattern(FastNoiseLite noise) => new() { Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true, Noise = noise };

    private sealed class Sheet
    {
        private readonly List<Vector3> _points = new(), _normals = new();
        private readonly List<Color> _colors = new();
        private readonly List<int> _index = new();
        public int Triangles => _index.Count / 3;

        // One side of a box, clockwise from outside. Shades: how deep it is there, at the top and at the bottom, 0 to 1
        public void Quad(Vector3 a, Vector3 b, int way, float top, float bottom)
        {
            Vector3[] corners = way switch
            {
                0 => [new(b.X, b.Y, b.Z), new(b.X, b.Y, a.Z), new(b.X, a.Y, a.Z), new(b.X, a.Y, b.Z)],
                1 => [new(a.X, b.Y, a.Z), new(a.X, b.Y, b.Z), new(a.X, a.Y, b.Z), new(a.X, a.Y, a.Z)],
                2 => [new(a.X, b.Y, b.Z), new(b.X, b.Y, b.Z), new(b.X, a.Y, b.Z), new(a.X, a.Y, b.Z)],
                3 => [new(b.X, b.Y, a.Z), new(a.X, b.Y, a.Z), new(a.X, a.Y, a.Z), new(b.X, a.Y, a.Z)],
                4 => [new(a.X, b.Y, a.Z), new(b.X, b.Y, a.Z), new(b.X, b.Y, b.Z), new(a.X, b.Y, b.Z)],
                _ => [new(a.X, a.Y, b.Z), new(b.X, a.Y, b.Z), new(b.X, a.Y, a.Z), new(a.X, a.Y, a.Z)],
            };
            int first = _points.Count;
            for (int i = 0; i < 4; i++) { _points.Add(corners[i]); _normals.Add(Ways[way]); _colors.Add(new(i < 2 ? top : bottom, 0f, 0f)); }
            foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) _index.Add(first + i);
        }

        public void Commit(ArrayMesh mesh)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            (arrays[(int)Mesh.ArrayType.Vertex], arrays[(int)Mesh.ArrayType.Normal], arrays[(int)Mesh.ArrayType.Color], arrays[(int)Mesh.ArrayType.Index]) = (_points.ToArray(), _normals.ToArray(), _colors.ToArray(), _index.ToArray());
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        }
    }
}

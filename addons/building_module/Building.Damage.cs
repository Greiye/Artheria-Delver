using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace BuildingModule;

public enum BuildingBlow { Blunt, Cut, Pierce, Blast }

// What the pause menu changes about every building
public sealed class BuildingRules
{
    public bool Breakable = true;
    public float Toughness = 1f;
    public bool Collapse = true;        // what nothing holds up any more comes down
}

// How much a block of 0.5 m takes. Hard is what every single blow loses first, so that fists do nothing to stone however long they try.
public sealed record BuildingStrength(float Health, float Hard, float Cut, float Pierce)
{
    private static readonly BuildingStrength Stone = new(160f, 16f, 0.25f, 0.5f);
    private static readonly Dictionary<string, BuildingStrength> All = new()
    {
        ["thatch"] = new(20f, 0f, 1f, 0.5f), ["plaster"] = new(40f, 2f, 0.6f, 0.5f), ["wood"] = new(60f, 4f, 0.6f, 0.5f), ["core"] = new(90f, 6f, 0.6f, 0.5f),
        ["brick"] = new(120f, 12f, 0.25f, 0.5f), ["stone"] = Stone, ["marble"] = new(180f, 16f, 0.25f, 0.5f), ["iron"] = new(320f, 30f, 0.25f, 0.25f),
    };

    // What a building stands by takes this much more than its furniture, its props and the bars to swing on
    public const float Bearing = 5f;
    private static bool Bears(string part) => part is "block" or "wall" or "halfWall" or "floor" or "floorS" or "roof26" or "roof45" or "stairs" or "roundTower" or "beam" or "pole" or "poleS";

    public static BuildingStrength Of(string material) => All.GetValueOrDefault(material, Stone);

    // Thin walls take less than whole blocks, and long pieces more, but not as much more as they are bigger
    public float HealthOf(Vector3 size, string part) => (Bears(part) ? Bearing : 1f) * Health * Mathf.Clamp(Mathf.Sqrt(size.X * size.Y * size.Z / 0.125f), 0.5f, 4f);

    public float Harm(float damage, BuildingBlow blow) => Mathf.Max(0f, damage * (blow switch { BuildingBlow.Cut => Cut, BuildingBlow.Pierce => Pierce, _ => 1f }) - Hard);
}

// Something that has just broken. At is in the world. Fell: nobody hit it, it lost its support
public sealed record BrokenBlock(Vector3 At, Vector3 Size, string Material, string Surface, string Part, Color Color, bool Fell = false);

// Every block, wall, piece and prop has health of its own. Nothing is kept for them until something is hit: a building that nobody
// touches is the same few boxes and meshes as before. The box that a broken block was in is cut up again around the hole.
public partial class Building
{
    public static BuildingRules Rules { get; set; } = new();
    public static event Action<Building, IReadOnlyList<BrokenBlock>> AnyBroke;      // for sounds, and for whoever was holding on
    public event Action<IReadOnlyList<BrokenBlock>> BlocksBroken;
    public event Action Repaired;           // everything in it is new, its Machines too

    // The host's own kind of body, so that its weapons know what they hit. Null: plain ones
    public Func<Building, StaticBody3D> MakeBody { get; set; }

    public int Broken => _broken.Count;
    public int Cracked => _worn.Count;

    private sealed record Solid(BuildingBox Box, CollisionShape3D Shape);
    private sealed record Thing(BuildingBox Box, CollisionShape3D[] Shapes, Transform3D At, IReadOnlyList<PropPart> Parts, PropCopies.Copy[] Copies)
    {
        // By itself, for when it falls
        public Node3D Model()
        {
            var model = new Node3D { Transform = At };
            foreach (var part in Parts) model.AddChild(new MeshInstance3D { Mesh = part.Mesh, MaterialOverride = part.Material, Transform = part.At });
            return model;
        }
    }
    private readonly record struct Block(Vector3I Key, BuildingBox Box);

    private const float Reach = 0.08f;      // m a blow may be off the surface
    private const int MostDust = 12, Whole = int.MinValue;
    private readonly List<Solid> _solids = new();
    private readonly List<(BuildingBox Box, int Piece)> _looks = new();     // what still stands of Data.Visuals. Piece: which of those it is
    private readonly List<Thing> _things = new();
    private readonly Dictionary<(Color, bool), MeshInstance3D> _skins = new();
    private readonly HashSet<Vector3I> _broken = new();
    private readonly Dictionary<Vector3I, (Block Block, float Harm)> _worn = new();
    private readonly List<Block> _falling = new();
    private readonly MeshInstance3D[] _cracks = new MeshInstance3D[3];
    private bool _due;

    private void Mend()
    {
        _solids.Clear(); _looks.Clear(); _things.Clear(); _skins.Clear(); _broken.Clear(); _worn.Clear(); _falling.Clear(); _sets.Clear(); _lostFittings.Clear();
        Array.Clear(_cracks);
        (_frame, _waiting) = (null, false);
        _crushed.Clear();
        SetPhysicsProcess(false);
        for (int i = 0; i < Data.Visuals.Count; i++) _looks.Add((Data.Visuals[i], i));
    }

    // Everything whole again
    public void Repair()
    {
        if (_broken.Count == 0 && _worn.Count == 0) return;
        Show(Data);
        Repaired?.Invoke();
    }

    // --- hitting it. Points and directions are in the world

    // One blow on whatever is at this point. True if that broke it
    public bool Hit(Vector3 point, Vector3 direction, float damage, BuildingBlow blow = BuildingBlow.Blunt)
        => Rules.Breakable && Find(point, direction) is { } block && Wear(block, damage, blow);

    // Everything within radius of a point, half as hard at the edge. Without a radius, only what is at the point.
    // Arc and facing leave out what is to the side; above is for what is lower than that height, such as the floor someone stands on: it gets only `under` of it, or nothing.
    public int Damage(Vector3 point, float damage, float radius = 0f, float arc = 7f, Vector3 facing = default, float above = float.MinValue, float under = 0f)
    {
        if (radius <= 0f) return Hit(point, Vector3.Zero, damage, BuildingBlow.Blast) ? 1 : 0;
        if (!Rules.Breakable || damage <= 0f || Data == null) return 0;
        Vector3 at = ToLocal(point);
        int broke = 0;
        void Try(Block block)
        {
            float far = Away(block.Box, at);
            if (far > radius) return;
            Vector3 there = ToGlobal(block.Box.At.Origin), way = (there - point) with { Y = 0f };
            bool low = there.Y < above;
            if (low && under <= 0f || arc < 6.2f && way.LengthSquared() > 0.04f && facing.AngleTo(way) > arc * 0.5f) return;
            if (Wear(block, damage * (low ? under : 1f) * (1f - 0.5f * far / radius), BuildingBlow.Blast)) broke++;
        }
        foreach (var (box, piece) in _looks)
        {
            if (Away(box, at) > radius) continue;
            if (!IsGrid(box)) { Try(new(new(Whole, piece, 0), box)); continue; }
            Vector3 middle = box.At.AffineInverse() * at, step = Step(box, out var n);
            Vector3I from = Index(middle - Vector3.One * radius, box, step, n), to = Index(middle + Vector3.One * radius, box, step, n);
            for (int x = from.X; x <= to.X; x++) for (int y = from.Y; y <= to.Y; y++) for (int z = from.Z; z <= to.Z; z++) Try(One(box, new(x, y, z), step));
        }
        for (int i = 0; i < _things.Count; i++) Try(new(new(Whole, i, 1), _things[i].Box));
        return broke;
    }

    // Whether a block still stands at this point
    public bool IsSolidAt(Vector3 point, Vector3 direction = default) => Find(point, direction) != null;

    // What is left of the block at this point, from 1 down to 0 for none
    public float HealthAt(Vector3 point, Vector3 direction = default) => Find(point, direction) is not { } block ? 0f
        : 1f - _worn.GetValueOrDefault(block.Key).Harm / BuildingStrength.Of(block.Box.Material).HealthOf(block.Box.Size, block.Box.Part);

    private bool Wear(Block block, float damage, BuildingBlow blow)
    {
        var strength = BuildingStrength.Of(block.Box.Material);
        float harm = strength.Harm(damage, blow) / Mathf.Max(Rules.Toughness, 0.01f);
        if (harm <= 0f || _broken.Contains(block.Key)) return false;
        StartFrame();
        harm += _worn.GetValueOrDefault(block.Key).Harm;
        bool broke = harm >= strength.HealthOf(block.Box.Size, block.Box.Part);
        if (broke)
        {
            _worn.Remove(block.Key);
            _broken.Add(block.Key);
            _falling.Add(block);
        }
        else _worn[block.Key] = (block, harm);
        // Once for all that is hit in this frame, and never in the middle of a physics step
        if (!_due) { _due = true; Callable.From(Settle).CallDeferred(); }
        return broke;
    }

    // --- finding blocks. A box of the file is a grid of blocks if it is made of them, or one piece

    private static bool IsGrid(BuildingBox box) => box.Part is "block" or "wall";

    private Vector3 Step(BuildingBox box, out Vector3I n) => Step(Data, box, out n);

    private static Vector3 Step(BuildingFile data, BuildingBox box, out Vector3I n)
    {
        n = Vector3I.One;
        for (int a = 0; a < 3; a++) n[a] = Mathf.Max(1, Mathf.RoundToInt(box.Size[a] / data.Cell));
        return box.Size / n;
    }

    private static Vector3I Index(Vector3 local, BuildingBox box, Vector3 step, Vector3I n)
        => ((Vector3I)((local + box.Size * 0.5f) / step).Floor()).Clamp(Vector3I.Zero, n - Vector3I.One);

    // Twice the file's coordinates: odd in the middle of a block, even across a wall, so a wall never has a block's key
    private Block One(BuildingBox box, Vector3I index, Vector3 step) => One(Data, box, index, step);

    private static Block One(BuildingFile data, BuildingBox box, Vector3I index, Vector3 step)
    {
        var at = box.At.TranslatedLocal(box.Size * -0.5f + (index + Vector3.One * 0.5f) * step);
        return new((Vector3I)(data.Settled.AffineInverse() * at.Origin / data.Cell * 2f).Round(), box with { At = at, Size = step });
    }

    private static float Away(BuildingBox box, Vector3 at)
    {
        Vector3 local = box.At.AffineInverse() * at;
        return ((local.Abs() - box.Size * 0.5f).Max(Vector3.Zero)).Length();
    }

    private Block? Find(Vector3 point, Vector3 direction)
    {
        if (Data == null) return null;
        // A little further in, so that it is this side of an edge and not the other
        Vector3 at = ToLocal(point + direction.Normalized() * 0.04f);
        float nearest = Reach;
        Block? found = null;
        void Try(Block block, float far)
        {
            if (far >= nearest || _broken.Contains(block.Key)) return;
            (found, nearest) = (block, far);
        }
        foreach (var (box, piece) in _looks)
        {
            float far = Away(box, at);
            if (far >= nearest) continue;
            if (!IsGrid(box)) { Try(new(new(Whole, piece, 0), box), far); continue; }
            Vector3 step = Step(box, out var n);
            Try(One(box, Index(box.At.AffineInverse() * at, box, step, n), step), far);
        }
        for (int i = 0; i < _things.Count; i++) Try(new(new(Whole, i, 1), _things[i].Box), Away(_things[i].Box, at));
        return found;
    }

    // --- taking away what broke

    // At once rather than at the end of the frame
    public void FinishNow() => Settle(true);

    private void Settle() => Settle(false);

    private void Settle(bool now)
    {
        _due = false;
        if (Data == null || !IsInsideTree()) return;
        if (_falling.Count > 0 || _waiting)
        {
            int hit = _falling.Count;
            var lumps = Unheld(now);
            if (lumps != null)
                foreach (var part in lumps.SelectMany(lump => lump))
                {
                    _worn.Remove(part.Key);
                    _broken.Add(part.Key);
                    _falling.Add(BlockOf(part));
                }
            var gone = _falling.ToArray();
            _falling.Clear();
            if (gone.Length == 0) return;
            for (int i = _solids.Count - 1; i >= 0; i--)
            {
                var (box, shape) = _solids[i];
                if (Without(box, gone) is not { } left) continue;
                var body = shape.GetParent<StaticBody3D>();
                body.RemoveChild(shape);
                shape.QueueFree();
                _solids.RemoveAt(i);
                foreach (var part in left) _solids.Add(new(part, AddBox(body, part)));
            }
            var colors = new HashSet<(Color, bool)>();
            for (int i = _looks.Count - 1; i >= 0; i--)
            {
                var (box, piece) = _looks[i];
                List<BuildingBox> left = null;
                if (IsGrid(box)) left = Without(box, gone);
                else if (_broken.Contains(new(Whole, piece, 0))) left = new();
                if (left == null) continue;
                colors.Add((box.Color, false));
                colors.Add((box.Back, false));
                _looks.RemoveAt(i);
                foreach (var part in left) _looks.Add((part, piece));
            }
            for (int i = 0; i < gone.Length; i++)
                if (gone[i].Key is { X: Whole, Z: 1 })
                {
                    var thing = _things[gone[i].Key.Y];
                    foreach (var shape in thing.Shapes) shape.QueueFree();
                    foreach (var copy in thing.Copies) copy.Hide();
                }
                else if (gone[i].Key is { X: Whole, Z: 2 })
                {
                    var set = _sets[gone[i].Key.Y];
                    foreach (var shape in set.Shapes) shape.QueueFree();
                    foreach (int f in set.Fittings) if (_lostFittings.Add(f)) colors.Add((Data.Fittings[f].Color, Data.Fittings[f].Glows));
                }
            if (colors.Count > 0) Draw(Data, colors);
            if (lumps != null)
                foreach (var lump in lumps)
                    Drop(lump, lump.Where(part => part.Key is { X: Whole, Z: 1 }).Select(part => _things[part.Key.Y].Model()).ToList());
            var news = new BrokenBlock[gone.Length];
            for (int i = 0; i < gone.Length; i++)
            {
                var box = gone[i].Box;
                news[i] = new(ToGlobal(box.At.Origin), box.Size, box.Material, box.Surface, box.Part, box.Color, i >= hit);
                // Spread over them if there are many. What falls makes its own where it lands
                if (i < hit && (i * MostDust / hit != (i - 1) * MostDust / hit || i == 0)) Dust(box);
            }
            if (Machines != null) DropParts(gone);
            BlocksBroken?.Invoke(news);
            AnyBroke?.Invoke(this, news);
        }
        DrawCracks();
    }

    // Machine parts whose last block has just gone. What never touched any, such as a cog on a shaft, stays
    private void DropParts(Block[] gone)
    {
        const float touch = 0.06f;
        var into = Data.Settled.AffineInverse();
        Aabb Of(BuildingBox box) => into * box.At * new Aabb(box.Size * -0.5f, box.Size);
        var holes = Array.ConvertAll(gone, block => Of(block.Box));
        List<Aabb> left = null;
        List<int> fell = null;
        foreach (var part in Machines.Parts.Values)
        {
            Aabb near = part.Box.Grow(touch);
            if ((Data.Settled * part.Box).Position.Y < touch || !Array.Exists(holes, near.Intersects)) continue;
            left ??= _looks.ConvertAll(look => Of(look.Box));
            if (!left.Exists(near.Intersects)) (fell ??= new()).Add(part.Id);
        }
        if (fell != null) Machines.Drop(fell);
    }

    // What is left of a box, in as few boxes as before. Null if none of it broke
    private List<BuildingBox> Without(BuildingBox box, Block[] gone)
    {
        var into = box.At.AffineInverse();
        if (!IsGrid(box))
        {
            // Poles and beams end to end are one solid: this takes one of them out of it
            foreach (var block in gone)
            {
                if (block.Box.Part != box.Part || block.Key.X != Whole) continue;
                Vector3 local = into * block.Box.At.Origin;
                int axis = (int)box.Size.MaxAxisIndex();
                Vector3 aside = local;
                aside[axis] = 0f;
                if (aside.Length() > 0.03f || Mathf.Abs(local[axis]) > box.Size[axis] * 0.5f) continue;
                var parts = new List<BuildingBox>();
                float half = box.Size[axis] * 0.5f, own = block.Box.Size[axis] * 0.5f;
                foreach (var (from, to) in new[] { (-half, local[axis] - own), (local[axis] + own, half) })
                {
                    if (to - from < 0.05f) continue;
                    Vector3 size = box.Size, off = Vector3.Zero;
                    (size[axis], off[axis]) = (to - from, (from + to) * 0.5f);
                    // It may have been more than two
                    var part = box with { Size = size, At = box.At.TranslatedLocal(off) };
                    if (Without(part, gone) is { } fewer) parts.AddRange(fewer); else parts.Add(part);
                }
                return parts;
            }
            return null;
        }
        HashSet<Vector3I> holes = null;
        Vector3 step = Step(box, out var n);
        foreach (var block in gone)
        {
            if (block.Box.Part != box.Part || block.Key.X == Whole) continue;
            Vector3 local = into * block.Box.At.Origin;
            if (Mathf.Abs(local.X) > box.Size.X * 0.5f || Mathf.Abs(local.Y) > box.Size.Y * 0.5f || Mathf.Abs(local.Z) > box.Size.Z * 0.5f) continue;
            (holes ??= new()).Add(Index(local, box, step, n));
        }
        if (holes == null) return null;
        var cells = new HashSet<Vector3I>();
        for (int x = 0; x < n.X; x++) for (int y = 0; y < n.Y; y++) for (int z = 0; z < n.Z; z++)
            if (!holes.Contains(new(x, y, z))) cells.Add(new(x, y, z));
        var left = new List<BuildingBox>();
        foreach (var (from, count) in BuildingFile.Merge(cells, true))
            left.Add(box with { At = box.At.TranslatedLocal(box.Size * -0.5f + (from + (Vector3)count * 0.5f) * step), Size = count * step });
        return left;
    }

    // --- showing it

    private static readonly ShaderMaterial[] CrackLook = new ShaderMaterial[3];

    // Three meshes at most, one for each stage of it
    private void DrawCracks()
    {
        var stages = new BuildingMesh[3];
        foreach (var (block, harm) in _worn.Values)
        {
            int stage = Mathf.Min(2, (int)(harm / BuildingStrength.Of(block.Box.Material).HealthOf(block.Box.Size, block.Box.Part) * 3f));
            (stages[stage] ??= new()).Box(block.Box.Size + Vector3.One * 0.012f, block.Box.At);
        }
        for (int i = 0; i < 3; i++)
        {
            if (stages[i] == null && _cracks[i] == null) continue;
            if (_cracks[i] == null) AddChild(_cracks[i] = new MeshInstance3D { MaterialOverride = Crack(i), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            _cracks[i].Mesh = stages[i]?.Commit();
        }
    }

    private static ShaderMaterial Crack(int stage)
    {
        if (CrackLook[stage] != null) return CrackLook[stage];
        var look = new ShaderMaterial { Shader = CrackLook[0]?.Shader ?? CrackLook[1]?.Shader ?? CrackLook[2]?.Shader ?? new Shader
        {
            // Dark lines between the cells of a random pattern, on the same 32 texels a metre as the walls
            Code = """
                shader_type spatial;
                render_mode unshaded, shadows_disabled;
                uniform float width = 0.05;
                uniform float dark = 0.5;
                varying vec3 wp;
                varying vec3 wn;
                vec2 spot(vec2 c) { return fract(sin(vec2(dot(c, vec2(127.1, 311.7)), dot(c, vec2(269.5, 183.3)))) * 43758.5453); }
                void vertex() {
                    wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                }
                void fragment() {
                    vec3 an = abs(wn);
                    vec2 p = (an.y > an.x && an.y > an.z) ? wp.xz : (an.x > an.z ? wp.zy : wp.xy);
                    p = floor(p * 32.0) / 32.0 * 5.0;
                    vec2 c = floor(p);
                    float a = 9.0, b = 9.0;
                    for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) {
                        vec2 o = c + vec2(float(x), float(y));
                        float d = distance(p, o + spot(o));
                        if (d < a) { b = a; a = d; } else if (d < b) { b = d; }
                    }
                    ALBEDO = vec3(0.03, 0.025, 0.02);
                    ALPHA = b - a < width ? dark : 0.0;
                }
                """,
        } };
        look.SetShaderParameter("width", 0.07f + 0.08f * stage);
        look.SetShaderParameter("dark", 0.55f + 0.17f * stage);
        return CrackLook[stage] = look;
    }

    private void Dust(BuildingBox box) => Chips(this, box.At, box.Size, box.Color);

    // Rubble that is only for show
    public static void Chips(Node3D parent, Transform3D at, Vector3 size, Color color)
    {
        var chips = new CpuParticles3D
        {
            Transform = at, Amount = 12, OneShot = true, Explosiveness = 1f, Lifetime = 0.9f, EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = size * 0.4f,
            Direction = Vector3.Up, Spread = 180f, InitialVelocityMin = 0.8f, InitialVelocityMax = 3f, Gravity = Vector3.Down * 12f, AngularVelocityMin = -400f, AngularVelocityMax = 400f, ScaleAmountMin = 0.4f, ScaleAmountMax = 1.4f,
            Mesh = new BoxMesh { Size = Vector3.One * 0.12f, Material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.95f } },
        };
        parent.AddChild(chips);
        chips.Finished += chips.QueueFree;
        chips.Emitting = true;
    }
}

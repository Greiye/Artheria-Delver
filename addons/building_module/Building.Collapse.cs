using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace BuildingModule;

// Blocks that nothing holds up come down: see BuildingFrame for when that is. What falls together falls as one piece, and shatters where it lands.
public partial class Building
{
    // Every physics frame while something is coming down, and once more with Landed. The host decides what it does to whoever is under it
    public static event Action<Building, FallingBlocks> AnyFalling;

    private Task<BuildingFrame> _frame;
    private readonly List<Set> _sets = new();       // baked furniture, by what stands together
    private readonly HashSet<int> _lostFittings = new();
    private bool _waiting;

    private sealed record Set(BuildingBox Box, List<int> Fittings, List<CollisionShape3D> Shapes);

    // At the first blow, not when the building is made: most are never touched
    private void StartFrame()
    {
        if (_frame != null || !Rules.Collapse || Data == null) return;
        var data = Data;
        var looks = data.Visuals.ToArray();
        var things = _things.Select(thing => thing.Box).Concat(_sets.Select(set => set.Box)).ToArray();
        int props = _things.Count;
        IEnumerable<(BuildingFrame.Part, BuildingBox)> All()
        {
            for (int piece = 0; piece < looks.Length; piece++)
            {
                var box = looks[piece];
                if (!IsGrid(box)) { yield return (new(new(Whole, piece, 0), box.Part == "zipLine" ? BuildingFrame.Kind.Line : BuildingFrame.Kind.Block, piece, default, box), box); continue; }
                Vector3 step = Step(data, box, out var n);
                for (int x = 0; x < n.X; x++) for (int y = 0; y < n.Y; y++) for (int z = 0; z < n.Z; z++)
                {
                    var block = One(data, box, new(x, y, z), step);
                    yield return (new(block.Key, BuildingFrame.Kind.Block, piece, new(x, y, z), null), block.Box);
                }
            }
            for (int i = 0; i < things.Length; i++) yield return (new(i < props ? new(Whole, i, 1) : new(Whole, i - props, 2), BuildingFrame.Kind.Thing, 0, default, things[i]), things[i]);
        }
        int most = looks.Sum(box => IsGrid(box) ? Mathf.CeilToInt(box.Size.X * box.Size.Y * box.Size.Z / (data.Cell * data.Cell * Mathf.Min(data.Cell, box.Size[(int)box.Size.MinAxisIndex()]))) : 1) + things.Length;
        _frame = Task.Run(() => new BuildingFrame(most, All()));
    }

    public bool IsFittingUp(int index) => !_lostFittings.Contains(index);      // of Data.Fittings

    // Furniture comes as loose shapes: those that touch are one piece of it
    private void GatherSets(IReadOnlyList<CollisionShape3D> solids)
    {
        var shapes = new List<(Aabb Box, int Fitting, CollisionShape3D Solid)>();
        for (int i = 0; i < Data.Fittings.Count; i++)
        {
            var f = Data.Fittings[i];
            Vector3 size = f.Shape switch
            {
                'b' => new(f.Dims[0], f.Dims[1], f.Dims[2]),
                'c' => new(Mathf.Max(f.Dims[0], f.Dims[1]) * 2f, f.Dims[2], Mathf.Max(f.Dims[0], f.Dims[1]) * 2f),
                's' => Vector3.One * f.Dims[0] * 2f,
                _ => new((f.Dims[0] + f.Dims[1]) * 2f, (f.Dims[0] + f.Dims[1]) * 2f, f.Dims[1] * 2f),
            };
            shapes.Add((f.At * new Aabb(size * -0.5f, size), i, null));
        }
        for (int i = 0; i < solids.Count; i++)
        {
            var box = Data.FittingSolids[i];
            shapes.Add((box.At * new Aabb(box.Size * -0.5f, box.Size), -1, solids[i]));
        }
        var left = new List<int>(Enumerable.Range(0, shapes.Count));
        while (left.Count > 0)
        {
            var together = new List<int> { left[^1] };
            left.RemoveAt(left.Count - 1);
            for (int at = 0; at < together.Count; at++)
                for (int i = left.Count - 1; i >= 0; i--)
                    if (shapes[together[at]].Box.Grow(0.05f).Intersects(shapes[left[i]].Box)) { together.Add(left[i]); left.RemoveAt(i); }
            Aabb all = shapes[together[0]].Box;
            foreach (int i in together) all = all.Merge(shapes[i].Box);
            _sets.Add(new(new(new(Basis.Identity, all.GetCenter()), all.Size, Colors.White, Colors.White, "wood", "furniture") { Material = "wood" },
                together.Where(i => shapes[i].Fitting >= 0).Select(i => shapes[i].Fitting).ToList(), together.Where(i => shapes[i].Solid != null).Select(i => shapes[i].Solid).ToList()));
        }
    }

    private Block BlockOf(BuildingFrame.Part part) => part.Box != null ? new(part.Key, part.Box) : One(Data.Visuals[part.Look], part.Cell, Step(Data.Visuals[part.Look], out _));

    // Tonnes that the block at this point carries, and how many it can. For whoever tunes it: it waits for the frame
    public (float Load, float Most) LoadAt(Vector3 point)
    {
        StartFrame();
        return _frame != null && Find(point, Vector3.Zero) is { } block ? _frame.Result.LoadOf(block.Key) : default;
    }

    // Crushed blocks go a moment after those that left them with the load, so that a row of pillars goes one after the other
    private const float Groan = 0.3f;       // s
    private readonly List<BuildingFrame.Part> _crushed = new();
    private double _crushAt;

    public override void _PhysicsProcess(double delta)
    {
        if ((_crushAt -= delta) > 0) return;
        SetPhysicsProcess(false);
        foreach (var part in _crushed)
        {
            if (!_broken.Add(part.Key)) continue;
            _worn.Remove(part.Key);
            _falling.Add(BlockOf(part));
        }
        _crushed.Clear();
        if (_falling.Count > 0) Settle();
    }

    // What comes down because of what has just gone
    private List<List<BuildingFrame.Part>> Unheld(bool now)
    {
        _waiting = false;
        if (!Rules.Collapse) return null;
        StartFrame();
        if (!now && !_frame.IsCompleted)
        {
            // A moment later, rather than hold everything up for it
            _waiting = true;
            _frame.ContinueWith(_ => Callable.From(() => { if (IsInstanceValid(this) && _waiting) Settle(); }).CallDeferred());
            return null;
        }
        // All that ever broke, as some of it may have been while this was turned off. What it knows of already costs nothing
        var lumps = _frame.Result.Remove(_broken, _crushed);
        if (_crushed.Count > 0 && !IsPhysicsProcessing()) { _crushAt = Groan; SetPhysicsProcess(true); }
        return lumps.Count > 0 ? lumps : null;
    }

    private void Drop(List<BuildingFrame.Part> lump, List<(Node3D Model, Transform3D At)> models)
    {
        var falling = new FallingBlocks { Building = this, Layer = Layer };
        var meshes = new Dictionary<(Color, bool), BuildingMesh>();
        foreach (var part in lump)
        {
            var (key, box) = BlockOf(part);
            falling.Boxes.Add(box);
            if (key is { X: Whole, Z: 1 }) continue;            // its own model comes along
            if (key is { X: Whole, Z: 2 }) foreach (int i in _sets[key.Y].Fittings) DrawFitting(Data.Fittings[i], meshes);
            else DrawBox(box, meshes);
        }
        foreach (var (look, mesh) in meshes) falling.AddChild(new MeshInstance3D { Mesh = mesh.Commit(), MaterialOverride = Skin(look) });
        AddChild(falling);
        foreach (var (model, at) in models) { model.Reparent(falling, false); model.Transform = at; }
        falling.Fell += () => AnyFalling?.Invoke(this, falling);
        falling.Shattered += () => Shatter(falling);
    }

    private void Shatter(FallingBlocks falling)
    {
        AnyFalling?.Invoke(this, falling);
        int n = falling.Boxes.Count, chips = Mathf.Min(n, MostDust);
        for (int i = 0; i < chips; i++)
        {
            var box = falling.Boxes[i * n / chips];
            Dust(box with { At = falling.Transform * box.At });
        }
    }
}

// Part of a building on its way down
public partial class FallingBlocks : Node3D
{
    public Building Building { get; init; }
    public uint Layer { get; init; } = 1;
    public List<BuildingBox> Boxes { get; } = new();        // in this node's space
    public float Speed { get; private set; }
    public bool Landed { get; private set; }
    public float Volume => _volume > 0f ? _volume : _volume = Boxes.Sum(box => box.Size.X * box.Size.Y * box.Size.Z);
    public Vector3 Middle => ToGlobal(_middle);

    internal event Action Fell, Shattered;

    private const float Gravity = 14f, Furthest = 40f;
    private const int MostRays = 48;
    private float _volume, _drop = -1f;
    private Vector3 _middle;
    private Aabb _bounds;

    public override void _Ready()
    {
        _bounds = Boxes[0].At * new Aabb(Boxes[0].Size * -0.5f, Boxes[0].Size);
        foreach (var box in Boxes) _bounds = _bounds.Merge(box.At * new Aabb(box.Size * -0.5f, box.Size));
        _middle = _bounds.GetCenter();
    }

    // Whether this point in the world is in one of the blocks, or this close to it
    public bool Covers(Vector3 point, float by = 0f)
    {
        Vector3 at = ToLocal(point);
        if (!_bounds.Grow(by).HasPoint(at)) return false;
        foreach (var box in Boxes)
        {
            Vector3 local = (box.At.AffineInverse() * at).Abs() - box.Size * 0.5f;
            if (local.X <= by && local.Y <= by && local.Z <= by) return true;
        }
        return false;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_drop < 0f) _drop = Room();
        Speed += Gravity * (float)delta;
        float left = _drop + Position.Y;        // it starts at nothing and goes down
        float step = Mathf.Min(Speed * (float)delta, left);
        Position += Vector3.Down * step;
        if (left - step > 0.001f) { Fell?.Invoke(); return; }
        Landed = true;
        SetPhysicsProcess(false);
        Shattered?.Invoke();
        QueueFree();
    }

    // How far it can go before any of it meets something: from under the lowest block of each column
    private float Room()
    {
        var lowest = new Dictionary<Vector2I, (float Y, Vector3 At)>();
        foreach (var box in Boxes)
        {
            Aabb around = box.At * new Aabb(box.Size * -0.5f, box.Size);
            Vector3 under = around.GetCenter() with { Y = around.Position.Y };
            var column = new Vector2I(Mathf.RoundToInt(under.X * 2f), Mathf.RoundToInt(under.Z * 2f));
            if (!lowest.TryGetValue(column, out var was) || under.Y < was.Y) lowest[column] = (under.Y, under);
        }
        var space = GetWorld3D().DirectSpaceState;
        float room = Furthest;
        int skip = Mathf.CeilToInt(lowest.Count / (float)MostRays), i = 0;
        foreach (var (_, at) in lowest.Values)
        {
            if (i++ % skip != 0) continue;
            Vector3 from = ToGlobal(at) + Vector3.Up * 0.03f;
            using var query = PhysicsRayQueryParameters3D.Create(from, from + Vector3.Down * Furthest, Layer);
            using var hit = space.IntersectRay(query);
            if (hit.Count > 0 && hit["collider"].AsGodotObject() is not CharacterBody3D) room = Mathf.Min(room, Mathf.Max(0f, from.Y - 0.03f - hit["position"].AsVector3().Y));
        }
        return room;
    }
}

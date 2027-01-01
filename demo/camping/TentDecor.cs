using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using ParkourClasses;

// What stands in a tent besides its bed. Places are in the tent's own space, on a grid of Grid metres; Turn is in quarters.
public partial class TentDecor : Node3D
{
    public sealed record Placed(DecorKind Kind, Vector2 At, int Turn);

    public const float Grid = 0.25f, Shoulder = 0.27f;      // m; half of what somebody needs to get through
    private const float Headroom = 2.3f;

    public TentKind Tent { get; init; }
    public IReadOnlyList<Placed> All => _all;
    public virtual IEnumerable<DecorKind> Kinds => DecorKind.All.Where(k => !k.PavilionOnly || Tent.Pavilion);
    public virtual int Turns => 4;                          // steps of Turn in a whole turn
    public virtual bool Many => false;                      // several of a kind
    protected float Angle(int turn) => turn * Mathf.Tau / Turns;
    public int StatPlaces => Tent.Pavilion ? 5 : Tent == TentKind.Small ? 1 : 3;
    public virtual int OtherPlaces => Tent.Pavilion ? 10 : Tent == TentKind.Small ? 2 : 5;
    public int StatsUsed => _all.Count(p => p.Kind.Stat != null);
    public int OthersUsed => _all.Count - StatsUsed;
    public Dictionary<Stat, int> Worth => DecorKind.Worth(_all.Select(p => p.Kind));

    protected readonly List<Placed> _all = new();
    protected readonly Dictionary<Placed, Node3D> _nodes = new();

    // ---------- where it may go ----------
    private static Vector2 Turned(Vector2 size, int turn) => turn % 2 == 0 ? size : new(size.Y, size.X);
    public static Rect2 Area(DecorKind kind, Vector2 at, int turn) { var size = Turned(kind.Size, turn); return new(at - size * 0.5f, size); }
    public Rect2 BedArea => new(new Vector2(Tent.BedAt.X, Tent.BedAt.Z) - Tent.BedSize * 0.5f, Tent.BedSize);

    // Whether the tent takes this kind at all. Empty when it does
    public virtual string Refuses(DecorKind kind, Placed moving = null)
    {
        if (kind.PavilionOnly && !Tent.Pavilion) return "only for the pavilion";
        if (kind.Bonus > 1 && Tent == TentKind.Small) return "too big for the small tent";
        bool same = moving != null && (moving.Kind.Stat != null) == (kind.Stat != null);
        if (kind.Stat != null ? StatsUsed - (same ? 1 : 0) >= StatPlaces : OthersUsed - (same ? 1 : 0) >= OtherPlaces) return "no place left";
        return "";
    }

    // To the grid, inside the walls. What hangs on a wall goes to the nearest one, and faces away from it
    public virtual (Vector2 At, int Turn) Snap(DecorKind kind, Vector2 at, int turn)
    {
        Vector2 half = Tent.Floor * 0.5f;
        if (kind.Way == DecorWay.Wall)
        {
            float back = at.Y + half.Y, left = at.X + half.X, right = half.X - at.X;
            turn = Tent.Look == TentLook.Worn || back <= left && back <= right ? 0 : left <= right ? 1 : 3;     // the sides of the small one slope too much
        }
        Vector2 size = Turned(kind.Size, turn), low = -half + size * 0.5f, high = half - size * 0.5f;
        if (kind.Way == DecorWay.Wall) at = turn switch { 0 => at with { Y = low.Y }, 1 => at with { X = low.X }, _ => at with { X = high.X } };
        if (kind.Way == DecorWay.Wall)
        {
            // Where the cloth behind it is flat
            float along = Mathf.Max(Tent.Straight(turn == 0) - kind.Size.X * 0.5f, 0f);
            if (turn == 0) (low.X, high.X) = (Mathf.Max(low.X, -along), Mathf.Min(high.X, along)); else (low.Y, high.Y) = (Mathf.Max(low.Y, -along), Mathf.Min(high.Y, along));
        }
        // The corner of it goes on the grid, counted from the corner of the tent
        Vector2 steps = ((at - low) / Grid).Round() * Grid + low;
        return (steps.Clamp(low, high), turn);
    }

    public virtual string WhyNot(DecorKind kind, Vector2 at, int turn, Placed moving = null)
    {
        if (Refuses(kind, moving) is { Length: > 0 } no) return no;
        var area = Area(kind, at, turn).Grow(-0.02f);
        if (!new Rect2(-Tent.Floor * 0.5f, Tent.Floor).Encloses(area)) return "outside the tent";
        var others = _all.Where(p => p != moving).ToArray();
        bool flat = kind.Way == DecorWay.Flat;
        if (kind.Way == DecorWay.Floor && new[] { area.Position, area.End, new Vector2(area.Position.X, area.End.Y), new Vector2(area.End.X, area.Position.Y) }.Any(c => RoofAt(c) < kind.Tall * 0.9f)) return "too tall for there";
        if (!flat && area.Intersects(BedArea)) return "the bed is there";
        if (!flat && Tent.Pavilion && area.Grow(0.07f).HasPoint(Vector2.Zero)) return "the pole is there";
        if (others.FirstOrDefault(p => (p.Kind.Way == DecorWay.Flat) == flat && Area(p.Kind, p.At, p.Turn).Intersects(area)) is { } taken) return $"the {taken.Kind.Name.ToLower()} is there";
        if (kind.Way == DecorWay.Floor && !WayToBed(others.Where(p => p.Kind.Way == DecorWay.Floor).Select(p => Area(p.Kind, p.At, p.Turn)).Append(area))) return "no way to the bed";
        return "";
    }

    private bool Free(Vector2 at, IEnumerable<Rect2> solid)
    {
        Vector2 room = Tent.Floor * 0.5f - Vector2.One * Shoulder;
        if (Mathf.Abs(at.X) > room.X || Mathf.Abs(at.Y) > room.Y) return false;
        if (Tent.Pavilion && at.Length() < Shoulder + 0.07f) return false;
        return !BedArea.Grow(Shoulder).HasPoint(at) && !solid.Any(r => r.Grow(Shoulder).HasPoint(at));
    }
    public bool Free(Vector2 at) => Free(at, _all.Where(p => p.Kind.Way == DecorWay.Floor).Select(p => Area(p.Kind, p.At, p.Turn)));
    public Vector2 ByTheDoor => new(0f, Tent.Floor.Y * 0.5f - Shoulder - 0.05f);

    // From the door to beside the bed, for somebody's width
    private bool WayToBed(IEnumerable<Rect2> solid)
    {
        const float step = 0.1f;
        var all = solid.ToArray();
        Vector2 At(Vector2I cell) => ByTheDoor + (Vector2)cell * step;
        var beside = BedArea.Grow(Shoulder + 0.2f);
        var seen = new HashSet<Vector2I> { Vector2I.Zero };
        var next = new Queue<Vector2I>(seen);
        if (!Free(At(Vector2I.Zero), all)) return false;
        while (next.TryDequeue(out var cell))
        {
            if (beside.HasPoint(At(cell))) return true;
            foreach (var way in new[] { Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down })
                if (Free(At(cell + way), all) && seen.Add(cell + way)) next.Enqueue(cell + way);
        }
        return false;
    }

    // A place where it fits, near here
    public virtual (Vector2 At, int Turn)? FreePlace(DecorKind kind, Vector2 near)
    {
        var half = Tent.Floor * 0.5f;
        var spots = new List<(Vector2 At, int Turn)>();
        for (float x = -half.X; x <= half.X; x += Grid) for (float y = -half.Y; y <= half.Y; y += Grid) for (int turn = 0; turn < 4; turn++) spots.Add(Snap(kind, new(x, y), turn));
        foreach (var (at, turn) in spots.Distinct().OrderBy(s => s.At.DistanceTo(near) + s.Turn * 0.01f)) if (WhyNot(kind, at, turn) == "") return (at, turn);
        return null;
    }

    // ---------- putting it there ----------
    public virtual Transform3D Where(DecorKind kind, Vector2 at, int turn)
    {
        // Against a wall it is a hand off the cloth
        Vector3 spot = new(at.X, 0f, at.Y);
        if (kind.Way == DecorWay.Flat) spot.Y = 0.02f;      // on the groundsheet
        if (kind.Way == DecorWay.Hang) spot.Y = Mathf.Min(RoofAt(at) - 0.03f, Headroom);
        if (kind.Way == DecorWay.Wall) spot += new Basis(Vector3.Up, turn * Mathf.Pi * 0.5f) * Vector3.Forward * (kind.Size.Y * 0.5f - 0.03f + (turn == 0 ? Tent.Out.Y - Tent.Floor.Y * 0.5f : Tent.Out.X - Tent.Floor.X * 0.5f)) + Vector3.Up * (Tent.Wall - 0.5f);
        return new(new Basis(Vector3.Up, turn * Mathf.Pi * 0.5f), spot);
    }

    public float RoofAt(Vector2 at) => Tent.RoofAt(at);

    public Placed Add(DecorKind kind, Vector2 at, int turn)
    {
        var placed = new Placed(kind, at, turn);
        var node = kind.Make();
        node.Transform = Where(kind, at, turn);
        if (kind.Way == DecorWay.Hang && RoofAt(at) - node.Position.Y > 0.06f)
        {
            float line = RoofAt(at) - node.Position.Y;
            node.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.008f, BottomRadius = 0.008f, Height = line, RadialSegments = 5 }, Position = Vector3.Up * line * 0.5f, MaterialOverride = GD.Load<Material>(OpenWorld.Folder + "/textures/cloth_gold.tres") });
        }
        if (kind.Way == DecorWay.Floor)
        {
            var body = new StaticBody3D();
            body.SetMeta("surface", "wood");
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(kind.Size.X - 0.04f, kind.Tall, kind.Size.Y - 0.04f) }, Position = Vector3.Up * kind.Tall * 0.5f });
            node.AddChild(body);
        }
        AddChild(node);
        _all.Add(placed);
        _nodes[placed] = node;
        return placed;
    }

    public void Remove(Placed placed)
    {
        if (!_all.Remove(placed)) return;
        _nodes.Remove(placed, out var node);
        node.Free();
    }

    public Node3D NodeOf(Placed placed) => _nodes[placed];

    // While the tent is furnished or emptied: this share of it is there
    public void Show(float share)
    {
        for (int i = 0; i < _all.Count; i++)
        {
            float there = Mathf.Clamp(share * _all.Count - i, 0f, 1f);
            var node = _nodes[_all[i]];
            (node.Visible, node.Scale) = (there > 0f, Vector3.One * Mathf.Max(Mathf.SmoothStep(0f, 1f, there), 0.01f));
        }
    }

    // ---------- kept ----------
    public virtual string Text => string.Join(";", _all.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Kind.Id},{p.At.X:0.###},{p.At.Y:0.###},{p.Turn}")));

    // What no longer fits is left out
    public virtual void Read(string text)
    {
        foreach (string one in text.Split(';', System.StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = one.Split(',');
            if (bits.Length != 4 || DecorKind.Named(bits[0]) is not { } kind) continue;
            Vector2 at = new(bits[1].ToFloat(), bits[2].ToFloat());
            int turn = Mathf.PosMod(bits[3].ToInt(), 4);
            if (kind.Way == DecorWay.Wall) (at, turn) = Snap(kind, at, turn);      // the walls may have been others when it was saved
            if (WhyNot(kind, at, turn) == "") Add(kind, at, turn);
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

// What stands around the tent, up to Reach metres from it: for looks, freely placed and turned, on ground that carries it. In the tent's own
// space too, so it is pitched again the same way. What doesn't fit the new place is kept for the next one.
public partial class CampYard : TentDecor
{
    public const float Reach = 8f;
    private const float Step = 0.05f, Uneven = 0.4f, WayOut = 2f;       // m; WayOut is kept clear before the door

    public DemoPlayer Player { get; init; }
    public override IEnumerable<DecorKind> Kinds => DecorKind.Yard;
    public override int Turns => 24;
    public override bool Many => true;
    public override int OtherPlaces => Tent.Pavilion ? 15 : Tent == TentKind.Small ? 3 : 8;

    private readonly List<string> _kept = new();        // no room for these here
    private Vector2? _knownAt;
    private float _known;

    public override string Refuses(DecorKind kind, Placed moving = null) => OthersUsed - (moving != null ? 1 : 0) >= OtherPlaces ? "no place left" : "";

    public override (Vector2 At, int Turn) Snap(DecorKind kind, Vector2 at, int turn)
    {
        Vector2 most = Tent.Out + Vector2.One * (Reach + 2f);
        return ((at / Step).Round().Clamp(-most / Step, most / Step) * Step, Mathf.PosMod(turn, Turns));
    }

    private Vector2[] Outline(DecorKind kind, Vector2 at, int turn, float more = 0f)
    {
        Vector2 half = kind.Size * 0.5f + Vector2.One * more;
        // Turned the way Basis(Up) turns x and z
        return [.. new Vector2[] { new(-half.X, -half.Y), new(half.X, -half.Y), new(half.X, half.Y), new(-half.X, half.Y) }.Select(c => at + c.Rotated(-Angle(turn)))];
    }
    private static bool Meets(Vector2[] a, Vector2[] b) => Geometry2D.IntersectPolygons(a, b).Count > 0;
    private static Vector2[] Square(Vector2 low, Vector2 high) => [low, new(high.X, low.Y), high, new(low.X, high.Y)];

    public override string WhyNot(DecorKind kind, Vector2 at, int turn, Placed moving = null)
    {
        if (Refuses(kind, moving) is { Length: > 0 } no) return no;
        if ((at.Abs() - Tent.Out).Max(Vector2.Zero).Length() > Reach) return "too far from the tent";
        var outline = Outline(kind, at, turn);
        if (Meets(outline, Square(-Tent.Out - Vector2.One * 0.15f, Tent.Out + Vector2.One * 0.15f))) return "the tent is there";
        float door = Tent.Door * 0.5f + 0.1f;
        if (Meets(outline, Square(new(-door, Tent.Out.Y), new(door, Tent.Out.Y + WayOut)))) return "that blocks the door";
        if (_all.FirstOrDefault(p => p != moving && Meets(outline, Outline(p.Kind, p.At, p.Turn))) is { } taken) return $"the {taken.Kind.Name.ToLower()} is there";
        float low = float.MaxValue, high = float.MinValue;
        foreach (var corner in outline.Append(at))
        {
            if (TownArea.Holds(ToGlobal(new(corner.X, 0f, corner.Y)))) return "too close to town";
            if (Ground(corner) is not { } y) return "something is in the way";
            (low, high) = (Mathf.Min(low, y), Mathf.Max(high, y));
        }
        if (OpenWorld.Now != null && ToGlobal(Vector3.Up * low).Y - OpenWorld.Now.GlobalPosition.Y < OpenWorld.WaterAt + 0.05f) return "the ground is wet";
        if (high - low > Uneven) return "the ground is not flat";
        var box = new PhysicsShapeQueryParameters3D { Shape = new BoxShape3D { Size = new(kind.Size.X, Mathf.Max(kind.Tall - Uneven, 0.2f), kind.Size.Y) }, CollisionMask = 1, Exclude = Own() };
        box.Transform = GlobalTransform * new Transform3D(new Basis(Vector3.Up, Angle(turn)), new(at.X, high + 0.1f + Mathf.Max(kind.Tall - Uneven, 0.2f) * 0.5f, at.Y));
        return GetWorld3D().DirectSpaceState.IntersectShape(box, 1).Count > 0 ? "something is in the way" : "";
    }

    private Godot.Collections.Array<Rid> Own()
    {
        var own = new Godot.Collections.Array<Rid> { Player.GetRid() };
        foreach (var body in GetParent().FindChildren("*", "CollisionObject3D", true, false)) own.Add(((CollisionObject3D)body).GetRid());
        return own;
    }

    // How high the ground is, or null where there is something else on it
    private float? Ground(Vector2 at)
    {
        var ray = PhysicsRayQueryParameters3D.Create(ToGlobal(new(at.X, 2.5f, at.Y)), ToGlobal(new(at.X, -3f, at.Y)), 1, Own());
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        return hit.Count > 0 && ((Node)hit["collider"].AsGodotObject()).IsInGroup("ground") ? ToLocal(hit["position"].AsVector3()).Y : null;
    }

    public override (Vector2 At, int Turn)? FreePlace(DecorKind kind, Vector2 near)
    {
        // In rings from before the door
        Vector2 from = new(0f, Tent.Out.Y + WayOut + 0.6f);
        for (float far = 0f; far < Reach + Tent.Out.Y * 2f; far += 0.75f)
            for (int i = 0; i < (far == 0f ? 1 : 16); i++)
            {
                var (at, turn) = Snap(kind, from + Vector2.Right.Rotated(Mathf.Tau * i / 16f) * far, 0);
                if (WhyNot(kind, at, turn) == "") return (at, turn);
            }
        return null;
    }

    public override Transform3D Where(DecorKind kind, Vector2 at, int turn)
        => new(new Basis(Vector3.Up, Angle(turn)), new(at.X, _knownAt == at ? _known : Ground(at) ?? 0f, at.Y));

    // The one standing there
    public Placed StandingAt(Vector2 at) => _all.LastOrDefault(p => Geometry2D.IsPointInPolygon(at, Outline(p.Kind, p.At, p.Turn, 0.1f)));
    public bool Blocks(Vector2 at) => _all.Any(p => Geometry2D.IsPointInPolygon(at, Outline(p.Kind, p.At, p.Turn, Shoulder)));

    // ---------- kept ----------
    public override string Text => string.Join(";", _all.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Kind.Id},{p.At.X:0.###},{p.At.Y:0.###},{p.Turn},{_nodes[p].Position.Y:0.###}")).Concat(_kept.Select(k => k + ",kept")));

    public override void Read(string text) => Read(text, false);

    // Known: the same place as when it was saved, so nothing is looked at again. The ground may not even be there yet
    public void Read(string text, bool known)
    {
        foreach (string one in text.Split(';', System.StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = one.Split(',');
            if (bits.Length is not (5 or 6) || DecorKind.Yard.FirstOrDefault(k => k.Id == bits[0]) is not { } kind) continue;
            Vector2 at = new(bits[1].ToFloat(), bits[2].ToFloat());
            int turn = Mathf.PosMod(bits[3].ToInt(), Turns);
            if (known ? bits.Length == 6 || Refuses(kind) != "" : WhyNot(kind, at, turn) != "") { _kept.Add(string.Join(",", bits[..5])); continue; }
            if (known) (_knownAt, _known) = (at, bits[4].ToFloat());
            Add(kind, at, turn);
            _knownAt = null;
        }
    }
}

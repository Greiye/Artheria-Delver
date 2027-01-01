using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// The part of a weapon that isn't stiff: the thong of a whip, a chain and what hangs on its end. Made of stiff pieces that hang on each other, each drawn along
// its own -Z. Coiled up as made (on a rack, in the pack); in the hand SwordArms drives it: it hangs, drags on the ground and trails, and a strike pulls it straight,
// onto the line that hits. Points and lengths after Verlet, as in github.com/Tshmofen/verlet-rope-4 (MIT), written anew for a few pieces with a stiff pull.
public partial class WeaponLine : Node3D
{
    public Vector3 From { get; init; }                  // where it hangs from, in the weapon's space
    public float[] Lengths { get; init; }               // of each piece, metres
    public Func<int, Node3D> Piece { get; init; }
    public Func<int, Vector3> Coiled { get; init; }     // the same for each joint while nobody holds it, 0 being From
    public float Gathered { get; init; } = 1f;          // how much of it is out of the hand between strikes

    private const float Step = 1f / 120f;
    private Node3D[] _pieces;
    private Vector3[] _at, _was;
    private float _over, _out;
    private bool _driven;

    public Vector3 End => GlobalTransform * (_pieces[^1].Transform * (Vector3.Forward * Lengths[^1]));

    public override void _Ready()
    {
        _pieces = new Node3D[Lengths.Length];
        for (int i = 0; i < _pieces.Length; i++) AddChild(_pieces[i] = Piece(i));
        (_at, _was) = (new Vector3[Lengths.Length + 1], new Vector3[Lengths.Length + 1]);
        for (int i = 0; i < _pieces.Length; i++) Lay(i, Coiled(i), Coiled(i + 1));
    }

    private void Lay(int i, Vector3 from, Vector3 to)
    {
        Vector3 z = from - to;
        if (z.LengthSquared() < 1e-8f) return;
        z = z.Normalized();
        Vector3 side = Mathf.Abs(z.Y) > 0.9f ? Vector3.Right : Vector3.Up, x = side.Cross(z).Normalized();
        _pieces[i].Transform = new Transform3D(new Basis(x, z.Cross(x), z), from);
    }

    public void Drop() => _driven = false;

    // Held where that is in the world, pulled toward the straight line to the tip: not at all at 0, onto it at 1. Out is whether all of it is let go of
    public void Drive(Transform3D weapon, Vector3 tip, float taut, bool out_, float floor, float dt)
    {
        Vector3 root = weapon * From, way = tip - root;
        float all = 0f;
        foreach (float length in Lengths) all += length;
        if (!_driven)
        {
            (_driven, _over, _out) = (true, 0f, Gathered);
            Vector3 at = root;
            for (int i = 0; i <= Lengths.Length; i++) { (_at[i], _was[i]) = (at, at); if (i < Lengths.Length) at += (Vector3.Down + way * 0.1f).Normalized() * Lengths[i] * Gathered; }
        }
        Vector3 start = _at[0];
        int steps = (int)((_over += Mathf.Min(dt, 0.05f)) / Step);
        _over -= steps * Step;
        for (int n = 1; n <= steps; n++)
        {
            _out = Mathf.MoveToward(_out, out_ ? 1f : Gathered, Step * (out_ ? 9f : 3f));
            _at[0] = _was[0] = start.Lerp(root, n / (float)steps);
            float along = 0f;
            for (int i = 1; i < _at.Length; i++)
            {
                along += Lengths[i - 1];
                Vector3 moved = (_at[i] - _was[i]) * 0.985f;
                _was[i] = _at[i];
                _at[i] += moved + Vector3.Down * (9.8f * Step * Step);
                if (taut > 0f) _at[i] = _at[i].Lerp(_at[0] + way * (along / all), 1f - Mathf.Exp(-taut * Mathf.Lerp(400f, 240f, along / all) * Step));
            }
            for (int pass = 0; pass < 8; pass++)
                for (int i = 1; i < _at.Length; i++)
                {
                    Vector3 apart = _at[i] - _at[i - 1];
                    float length = Lengths[i - 1] * _out;
                    Vector3 off = apart.Normalized() * (apart.Length() - length);
                    if (i == 1) _at[i] -= off; else (_at[i - 1], _at[i]) = (_at[i - 1] + off * 0.5f, _at[i] - off * 0.5f);
                    if (_at[i].Y < floor) { _at[i].Y = floor; _was[i] = _was[i].Lerp(_at[i], 0.3f); }
                }
        }
        if (steps == 0) for (int i = 0; i < _at.Length; i++) { Vector3 by = root - start; _at[i] += by; _was[i] += by; }
        var local = weapon.AffineInverse();
        for (int i = 0; i < _pieces.Length; i++) Lay(i, local * _at[i], local * _at[i + 1]);
    }

    // --- the weapons that have one

    private static readonly Color Leather = new(0.25f, 0.13f, 0.07f), Wood = new(0.16f, 0.1f, 0.07f), Iron = new(0.42f, 0.43f, 0.46f), Steel = new(0.78f, 0.8f, 0.84f);

    private static MeshInstance3D Rod(float radius, float end, float from, float to, Color color, float metal = 0f)
        => CombatFx.Shape(new CylinderMesh { BottomRadius = radius, TopRadius = end, Height = to - from, RadialSegments = 10, Rings = 1 }, Paint(color, metal), new(0f, 0f, -(from + to) * 0.5f), new(-90f, 0f, 0f));
    private static StandardMaterial3D Paint(Color color, float metal = 0f) => new() { AlbedoColor = color, Metallic = metal, Roughness = metal > 0f ? 0.35f : 0.75f };

    private static Node3D Named(string name, params Node3D[] parts)
    {
        var whole = new Node3D { Name = name };
        foreach (var part in parts) whole.AddChild(part);
        return whole;
    }

    // Two links a piece, one turned to the other
    private static Node3D Link(float length)
    {
        var link = new Node3D();
        var ring = new TorusMesh { InnerRadius = 0.007f, OuterRadius = 0.012f, Rings = 8, RingSegments = 5 };
        for (int i = 0; i < 2; i++)
        {
            var one = CombatFx.Shape(ring, Paint(Iron, 0.8f), new(0f, 0f, -length * (0.25f + 0.5f * i)), new(0f, 0f, i * 90f));
            one.Scale = new(1f, 1f, 1.5f);
            link.AddChild(one);
        }
        return link;
    }

    public static Node3D Whip()
    {
        const int pieces = 20;
        const float grip = 0.2f, each = (WhipTip - grip) / pieces;
        float Thick(int i) => Mathf.Lerp(0.012f, 0.0025f, i / (float)pieces);
        return Named("Whip", Rod(0.016f, 0.014f, -0.08f, grip, Leather), Rod(0.021f, 0.021f, -0.1f, -0.07f, Iron, 0.6f), Rod(0.019f, 0.017f, grip - 0.03f, grip, Wood),
            new WeaponLine
            {
                From = new(0f, 0f, -grip), Lengths = Even(pieces, each), Piece = i => Named($"Piece{i}", Rod(Thick(i), Thick(i + 1), -0.004f, each + 0.004f, Leather)),
                Coiled = i => new Vector3(0.004f * i, 0.13f * Mathf.Sin(i * 0.72f), -grip + 0.13f - 0.13f * Mathf.Cos(i * 0.72f)),
            });
    }
    public const float WhipTip = 1.9f;

    public static Node3D Nunchaku()
    {
        const float grip = 0.2f, chain = 0.09f, stick = NunchakuTip - grip - chain;
        return Named("Nunchaku", Rod(0.016f, 0.014f, -0.13f, grip, Wood), Rod(0.0155f, 0.0155f, grip - 0.02f, grip + 0.004f, Steel, 0.8f),
            new WeaponLine
            {
                From = new(0f, 0f, -grip), Lengths = [chain / 3f, chain / 3f, chain / 3f, stick],
                Piece = i => i < 3 ? Link(chain / 3f) : Named("Stick", Rod(0.014f, 0.016f, 0f, stick, Wood), Rod(0.0155f, 0.0155f, -0.004f, 0.02f, Steel, 0.8f)),
                Coiled = i => i switch { 0 => new(0f, 0f, -grip), 1 => new(0f, 0.012f, -grip - 0.026f), 2 => new(0f, 0.036f, -grip - 0.026f), 3 => new(0f, 0.048f, -grip), _ => new(0f, 0.048f, stick - grip) },
            });
    }
    public const float NunchakuTip = 0.64f;

    // A sickle with a weight on a chain from the end of its handle. Between strikes most of the chain is gathered in
    public static Node3D Kusarigama()
    {
        const int pieces = 26;
        const float butt = 0.12f, each = (KusarigamaFar + butt - 0.07f) / pieces;
        var sickle = Named("Kusarigama", Rod(0.015f, 0.015f, -butt, 0.44f, Wood), Rod(0.018f, 0.018f, 0.38f, 0.45f, Iron, 0.7f), Rod(0.018f, 0.018f, -butt - 0.005f, -butt + 0.02f, Iron, 0.7f));
        // The blade bends away from the thumb, the way it cuts
        for (int i = 0; i < 7; i++)
        {
            float a = i / 7f * 1.35f, b = (i + 1) / 7f * 1.35f, wide = Mathf.Lerp(0.046f, 0.01f, i / 6f);
            Vector3 from = new(0f, -0.26f * Mathf.Sin(a), -0.42f - 0.11f * Mathf.Sin(a * 1.7f)), to = new(0f, -0.26f * Mathf.Sin(b), -0.42f - 0.11f * Mathf.Sin(b * 1.7f));
            var part = CombatFx.Shape(new BoxMesh { Size = new(0.005f, wide, from.DistanceTo(to) + 0.012f) }, Paint(Steel, 0.9f));
            part.Transform = new Transform3D(Basis.LookingAt(to - from, Vector3.Right.Cross(to - from)), (from + to) * 0.5f);
            sickle.AddChild(part);
        }
        var lengths = new List<float>(Even(pieces, each)) { 0.07f };
        sickle.AddChild(new WeaponLine
        {
            From = new(0f, 0f, butt), Gathered = 0.3f, Lengths = [.. lengths],
            Piece = i => i < pieces ? Link(each) : Named("Weight", Rod(0.016f, 0.024f, 0f, 0.07f, Iron, 0.7f)),
            Coiled = i => new Vector3(0.02f + 0.0015f * i, 0.07f * Mathf.Sin(i * 0.95f), butt - 0.07f + 0.07f * Mathf.Cos(i * 0.95f)),
        });
        return sickle;
    }
    public const float KusarigamaTip = 0.53f, KusarigamaFar = 1.7f;

    // Held by the short handle that stands on its shaft
    public static Node3D Tonfa() => Named("Tonfa",
        CombatFx.Shape(new CylinderMesh { TopRadius = 0.016f, BottomRadius = 0.016f, Height = 0.15f, RadialSegments = 10, Rings = 1 }, Paint(Wood), new(0f, 0.01f, 0f)),
        CombatFx.Shape(new SphereMesh { Radius = 0.022f, Height = 0.044f, RadialSegments = 10, Rings = 5 }, Paint(Wood), new(0f, -0.07f, 0f)),
        Lifted(Rod(0.02f, 0.02f, -0.16f, TonfaTip, new(0.3f, 0.18f, 0.1f)), 0.085f));
    public const float TonfaTip = 0.48f;
    private static Node3D Lifted(Node3D part, float by) { part.Position += Vector3.Up * by; return part; }

    // A hoop with an edge all the way round but where it is held
    public static Node3D Ring()
    {
        const float across = RingTip * 0.5f;
        MeshInstance3D Hoop(float inner, float outer, float thick, Color color, float metal)
        {
            var hoop = CombatFx.Shape(new TorusMesh { InnerRadius = inner, OuterRadius = outer, Rings = 48, RingSegments = 8 }, Paint(color, metal), new(0f, 0f, -across), new(0f, 0f, 90f));
            hoop.Scale = new(1f, thick, 1f);
            return hoop;
        }
        var ring = Named("Ring blade", Hoop(across - 0.05f, across, 0.22f, Steel, 0.9f), Hoop(across - 0.056f, across - 0.026f, 0.65f, new(0.5f, 0.12f, 0.1f), 0.3f));
        ring.AddChild(CombatFx.Shape(new CapsuleMesh { Radius = 0.021f, Height = 0.2f, RadialSegments = 10 }, Paint(Leather), new(0f, 0f, -0.018f)));
        return ring;
    }
    public const float RingTip = 0.8f;

    private static float[] Even(int count, float each) { var all = new float[count]; Array.Fill(all, each); return all; }
}

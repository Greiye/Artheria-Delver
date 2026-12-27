using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WeaponCrafting;

// The forge side of the bench: metalwork/woodwork tools and the ghost-form guide.
// Every tool is a public method (buttons, keys and the pad all call these), same as the
// rest of the bench. The ghost is a translucent silhouette of the target form's ideal
// shape (ShapeForms.ProfilePoints) laid over the workpiece; guide only, nothing snaps.
public partial class WeaponBench
{
    public string GhostTarget { get; private set; }     // named form being aimed at, or null
    public bool GhostOn = true;
    private FormTracker _live = new();
    private string _liveName;
    private MeshInstance3D _ghost;

    // The shape the bench is currently judging: the piece on the bench plus its mate.
    public ShapeParams BenchShape => Current == null ? null
        : Current.Blank == Blank.Billet ? ShapeForms.FromParts(Current, Head)
        : ShapeForms.FromParts(Handle, Current);

    // Live name with hysteresis: changes once the shape is sufficient, never flickers.
    public string LiveFormName => BenchShape is { } s ? _live.Update(s) : null;
    public double GhostSimilarity => GhostTarget == null || BenchShape is not { } s ? 0 : ShapeForms.Similarity(s, GhostTarget);

    public void SetGhostTarget(string form)
    {
        GhostTarget = form != null && ShapeForms.Ideal(form) != null ? form : null;
        if (Held != null) Held.GhostTarget = GhostTarget;
        Message = GhostTarget == null ? "Ghost guide off." : $"Ghost guide: shape it into a {GhostTarget}. It is named what it is until the shape is sufficient.";
        _dirty = true;
    }

    public void CycleGhost(int dir)
    {
        var names = ShapeForms.AllFormNames;
        int at = GhostTarget == null ? (dir > 0 ? -1 : 0) : Array.IndexOf(names, GhostTarget);
        SetGhostTarget(names[(at + dir + names.Length) % names.Length]);
    }

    private void ResetLive() { _live = new FormTracker(); _liveName = null; }

    // After a shaping op: if the sufficient-shape name just changed, say so.
    private void Named()
    {
        string now = LiveFormName;
        if (now != null && _liveName != null && now != _liveName) Message += $" It is a {now} now.";
        _liveName = now;
        _dirty = true;
    }

    private bool NoPiece(string verb)
    {
        if (Current != null) return false;
        Message = $"Take a blank from the shelf first, then {verb}.";
        return true;
    }

    private bool NotMetal(string verb)
    {
        if (Current?.Material.Kind == MaterialKind.Metal) return false;
        Message = $"Only metal can {verb}. This is {Current?.Material.Name.ToLowerInvariant()}.";
        return true;
    }

    // ---- Forge tools ----
    public bool HeatForge()
    {
        if (NoPiece("heat it") || NotMetal("be heated")) return false;
        Tools.Heat(Current, 1); Hear("forge_heat");
        Message = $"{Current.Material.Name} is forge-hot. Draw it, fold it, or bend it now.";
        Named(); return true;
    }

    public bool DrawBench()
    {
        if (NoPiece("draw it") || NotMetal("be drawn out")) return false;
        if (Current.Heat < 0.3) { Message = "Cold metal won't draw. Heat it first (U)."; return false; }
        Tools.DrawMetal(Current, 0.15); Hear("hammer_metal");
        Message = $"Drawn out to {(Current.Ends.hi - Current.Ends.lo) * 100:F0} cm, thinner as it lengthens.";
        Named(); return true;
    }

    public bool FlattenBench()
    {
        if (NoPiece("flatten it") || NotMetal("be hammered flat")) return false;
        if (Current.Heat < 0.3) { Message = "Cold metal won't spread. Heat it first (U)."; return false; }
        Tools.Flatten(Current, 0.18); Hear("hammer_metal");
        Message = $"Hammered flat: {Current.Width((Current.Ends.lo + Current.Ends.hi) / 2) * 1000:F0} mm wide now.";
        Named(); return true;
    }

    public bool FoldBench()
    {
        if (NoPiece("fold it") || NotMetal("be folded")) return false;
        if (!Tools.Fold(Current)) { Message = "Too cold to weld a fold. Heat it first (U)."; return false; }
        Hear("hammer_metal");
        Message = $"Folded and welded, {Current.Folds} fold{(Current.Folds == 1 ? "" : "s")} in the billet.";
        Named(); return true;
    }

    public bool QuenchBench()
    {
        if (NoPiece("quench it") || NotMetal("be quenched")) return false;
        bool hot = Current.Heat > 0.5;
        Tools.Quench(Current); Hear("quench");
        Message = hot ? $"Quenched hard ({Current.Hardness * 100:F0}%), but brittle. Temper it (L) to toughen it."
                      : "Quenched cold, so it barely hardened. Heat it first (U) for a real quench.";
        Named(); return true;
    }

    public bool TemperBench()
    {
        if (NoPiece("temper it") || NotMetal("be tempered")) return false;
        Tools.Temper(Current); Hear("forge_heat");
        Message = $"Tempered: hardness {Current.Hardness * 100:F0}%, brittleness {Current.Brittleness * 100:F0}%.";
        Named(); return true;
    }

    // Grind at the cursor (or mid-piece): metal's edge work, both edges over repeated passes.
    public double GrindBench()
    {
        if (NoPiece("grind it") || NotMetal("be ground")) return 0;
        // One press = a working pass along the front of the blade, a few strokes deep.
        var (lo, hi) = Current.Ends; double off = 0;
        for (int pass = 0; pass < 2; pass++)
            foreach (double t in new[] { 0.35, 0.5, 0.65, 0.8, 0.95 })
                off += Tools.Grind(Current, lo + (hi - lo) * t, Side, Pressure);
        if (off > 0) { Hear("grind"); Message = $"Ground one edge. Sharpness {Current.Sharpness * 100:F0}%. R: other edge — one edge makes a falchion, two a sword."; Named(); }
        return off;
    }

    public bool SandBench()
    {
        if (NoPiece("sand it")) return false;
        if (!Tools.Sand(Current, Pressure)) { Message = $"Sanding is for wood and bone. This is {Current.Material.Name.ToLowerInvariant()} — grind metal, knap stone."; return false; }
        Hear("sand");
        Message = $"Sanded. Finish {Current.Finish * 100:F0}%, grip holds {(Current.GripQuality * 100):F0}%.";
        Named(); return true;
    }

    public double CarveBench()
    {
        if (NoPiece("carve it")) return 0;
        var (lo, hi) = Current.Ends;
        double off = Tools.Carve(Current, lo + (hi - lo) * 0.1, hi - (hi - lo) * 0.1, Math.PI / 2, Pressure);
        if (off <= 0) { Message = $"Carving is for wood and bone. This is {Current.Material.Name.ToLowerInvariant()}."; return 0; }
        Hear("whittle");
        Message = "Carved a fine pass along the top. Roll it (Q/E) and carve the next face.";
        Named(); return off;
    }

    public bool BendBench(int dir)
    {
        if (NoPiece("bend it")) return false;
        if (!Tools.Bend(Current, 0.12 * dir))
        {
            Message = Current.Material.Kind == MaterialKind.Metal ? "Cold metal won't bend. Heat it first (U)."
                    : "Stone doesn't bend. Knap it to shape instead.";
            return false;
        }
        Hear("bend");
        Message = $"Bent. Curvature {Current.Curvature:+0.00;-0.00;0}. Curve is what makes a falchion or katana.";
        Named(); return true;
    }

    // ---- Ghost overlay ----
    // Translucent filled silhouette + bright outline, in part space, riding on _piece's
    // transform. Colour runs red -> green with similarity. Guide only: no snap, no assist.
    private void DrawGhost()
    {
        if (_ghost == null) return;
        _ghost.Visible = false;
        if (!GhostOn || !Sandbox || GhostTarget == null || Current == null || At is not (Station.Bench or Station.Mat)) return;
        var ideal = ShapeForms.Ideal(GhostTarget);
        if (ideal == null) return;
        var pts = ShapeForms.ProfilePoints(ideal);
        double lo = Current.Ends.lo, z = Current.Width((Current.Ends.lo + Current.Ends.hi) / 2, Math.PI / 2) / 2 + 0.003;
        // Profile frame: haft below y=0, blade above. Align blade base with the piece's low end.
        Vector3 P((double X, double Y) p) => new((float)p.X, (float)(lo + p.Y), (float)z);
        double sim = GhostSimilarity / 100;
        var fill = new Color(1f - (float)sim * 0.75f, 0.35f + (float)sim * 0.6f, 0.95f, 0.22f);
        var edge = new Color(fill.R, fill.G, fill.B, 0.9f);

        var verts = new List<Vector3>(); var cols = new List<Color>();
        var centre = Vector3.Zero;
        foreach (var p in pts) centre += P(p);
        centre /= pts.Length;
        for (int i = 0; i < pts.Length; i++)
        {
            verts.Add(centre); verts.Add(P(pts[i])); verts.Add(P(pts[(i + 1) % pts.Length]));
            cols.Add(fill); cols.Add(fill); cols.Add(fill);
        }
        var linePts = new List<(Vector3, Color)>();
        for (int i = 0; i < pts.Length; i++) { linePts.Add((P(pts[i]), edge)); linePts.Add((P(pts[(i + 1) % pts.Length]), edge)); }

        var mesh = new ArrayMesh();
        var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts.ToArray(); arr[(int)Mesh.ArrayType.Color] = cols.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        mesh.SurfaceSetMaterial(0, GhostMat);
        var larr = new Godot.Collections.Array(); larr.Resize((int)Mesh.ArrayType.Max);
        larr[(int)Mesh.ArrayType.Vertex] = linePts.Select(x => x.Item1).ToArray();
        larr[(int)Mesh.ArrayType.Color] = linePts.Select(x => x.Item2).ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, larr);
        mesh.SurfaceSetMaterial(1, Ink);
        _ghost.Mesh = mesh;
        _ghost.Visible = true;
    }

    private static readonly StandardMaterial3D GhostMat = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = true,
    };
}

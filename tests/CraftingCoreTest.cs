using System;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace WeaponCrafting;

public partial class CraftingCoreTest : Node
{
    private int _bad;
    private void Check(bool ok, string what) { if (!ok) _bad++; GD.Print((ok ? "ok    " : "FAIL  ") + what); }
    private void Near(double got, double want, double tol, string what) => Check(Math.Abs(got - want) <= tol, $"{what}: {got:G6}, expected {want:G6}");

    public override void _Ready()
    {
        try { Solids(); Parts(); Rules(); Whole(); Metalwork(); }
        catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private static (double v, V3 c, V3 s) M(Solid s) { double v = 0; V3 a = default, b = default; s.AddMass(ref v, ref a, ref b); return (v, a * (1 / v), b); }

    // Blocks worked out by hand
    private void Solids()
    {
        Solid Box() => Solid.Box(new(0, 0, 0), new(2, 3, 4), Skin.Raw, Skin.Raw, Skin.Raw);
        var m = M(Box());
        Near(m.v, 24, 1e-9, "box volume"); Near(m.c.Y, 1.5, 1e-9, "box centre"); Near(m.s.X, 32, 1e-9, "box second moment x (24*4/3)"); Near(m.s.Z, 128, 1e-9, "box second moment z (24*16/3)");
        var wedge = Box(); wedge.Cut(new(3, 2, 0), 6, Skin.Cut);
        m = M(wedge);
        Near(m.v, 12, 1e-9, "half cut on the diagonal"); Near(m.c.X, 2.0 / 3, 1e-9, "wedge centre x"); Near(m.c.Y, 1, 1e-9, "wedge centre y"); Near(m.c.Z, 2, 1e-9, "wedge centre z");
        Check(wedge.Faces.Count == 5, "wedge has 5 faces");
        var corner = Box(); corner.Cut(new(1, 1, 1), 8, Skin.Cut);
        Near(M(corner).v, 24 - 1.0 / 6, 1e-9, "corner off: 24 - 1/6");
        Check(!Box().Cut(new(1, 0, 0), 5, Skin.Cut), "a miss removes nothing");
        var none = Box(); none.Cut(new(1, 0, 0), -1, Skin.Cut); Check(none.Empty, "a cut below the block takes it all");
        var r = new Random(4); var many = Box(); double last = 24; bool down = true, closed = true;
        for (int i = 0; i < 400; i++)
        {
            var n = new V3(r.NextDouble() - .5, r.NextDouble() - .5, r.NextDouble() - .5).Unit;
            many.Cut(n, n.Dot(new(1, 1.5, 2)) + 0.8 + r.NextDouble(), Skin.Cut);
            double v = M(many).v; down &= v <= last + 1e-9; last = v;
            V3 sum = default; foreach (var f in many.Faces) for (int k = 1; k < f.P.Count - 1; k++) sum += (f.P[k] - f.P[0]).Cross(f.P[k + 1] - f.P[0]);
            closed &= sum.Length < 1e-6;
        }
        Check(down && closed, $"400 random cuts: volume only falls and the skin stays closed ({many.Faces.Count} faces)");
    }

    private void Parts()
    {
        var p = new Part(Blank.Billet, "ash", 2);
        Near(p.Mass, 0.046 * 0.046 * 0.62 * 600, 1e-6, "billet mass");
        var clock = Stopwatch.StartNew();
        Recipes.Round(p, 0.015, p.Ends.lo, p.Ends.hi);
        Near(p.Width(0), 0.030, 0.0025, "whittled handle width at the middle");
        double round = Enumerable.Range(0, 16).Max(k => p.Reach(0.05, k * 0.3927)) / Enumerable.Range(0, 16).Min(k => p.Reach(0.05, k * 0.3927));
        Check(round < 1.12, $"square blank is round now (widest over narrowest {round:F2}) after {p.Ops.Count} strokes, {clock.Elapsed.TotalMilliseconds / p.Ops.Count:F2} ms each");
        double v1 = p.Volume; int n = p.Ops.Count;
        Tools.Shave(p, -0.05, 0.05 , 0, 1, 1, out _); p.Undo();
        Near(p.Volume, v1, 1e-12, "undo gives back the exact shape"); Check(p.Ops.Count == n, "undo drops one stroke");
        var q = WeaponFile.ReadPart(System.Text.Json.Nodes.JsonNode.Parse(WeaponFile.Write(p).ToJsonString()));
        Near(q.Volume, p.Volume, 1e-12, "a saved part replays to the same shape");
        var t = new Part(Blank.Billet, "ash", 2);
        double clean = Tools.Shave(t, -0.05, 0.05, 0, 0.5, 0.8, out bool torn0), rough = Tools.Shave(t, 0.05, -0.05, Math.PI, 0.5, 0.8, out bool torn1);
        Check(!torn0 && torn1 && rough > clean * 1.15, "against the grain tears deeper");
        double dull = Tools.Shave(new Part(Blank.Billet, "ash", 2), -0.05, 0.05, 0, 0.5, 0.1, out _);
        Check(dull < clean, "a dull tool takes less");
    }

    private void Rules()
    {
        var raw = new Part(Blank.Flake, "flint", 11);
        double before = raw.Sharpness, mass = raw.Mass;
        Check(before > 0.02 && before < 0.5, $"a raw flake cuts a little (sharpness {before:F2}, {mass * 1000:F0} g)");
        var b = Recipes.Blade(11);
        Check(b.Sharpness > before + 0.2 && b.Mass > mass * 0.25, $"careful flaking: sharpness {b.Sharpness:F2}, edge {b.EdgeAngle:F0} deg, {b.Mass * 1000:F0} g of {mass * 1000:F0} left, {b.Ops.Count} flakes");
        var f = Tools.Foresee(raw, 0, 1, 1, 0.003, 25, 0.0);
        Check(f.Strike == Strike.Step, "too soft a blow steps");
        Check(Tools.Foresee(raw, 0, 1, 1, 0.003, 25, f.Need).Strike == Strike.Feather, "the right blow feathers");
        Check(Tools.Foresee(raw, 0, 1, 1, 0.003, 75, f.Need).Strike == Strike.Crush, "too steep a blow crushes the edge");
        Check(Tools.Foresee(raw, raw.Ends.hi - 0.015, 1, 1, 0.003, 25, 1).Strike == Strike.Snap, "a wild blow near the tip snaps it");
        var broke = Recipes.Blade(11); double len = broke.Ends.hi - broke.Ends.lo;
        Tools.Knap(broke, 0.02, 1, 1, 0.002, 25, 1, false, new Random(1));
        Check(broke.Ends.hi - broke.Ends.lo < len - 0.015, $"one careless strike ruins a blade: {len * 1000:F0} mm to {(broke.Ends.hi - broke.Ends.lo) * 1000:F0} mm");
        Check(Recipes.HammerHead(5).Groove > 0.0025, $"pecking cuts a groove: {Recipes.HammerHead(5).Groove * 1000:F1} mm");
        Check(Recipes.ClubHead("hickory", 5).Groove > 0.004, "whittling cuts a neck");
    }

    private static int _id;
    public static Weapon Make(Part handle, Part head, string wrap = "leather", double pull = 0.92) => Weapon.Assemble(handle, head, wrap, pull, () => "w" + ++_id, out _why);
    private static string _why;

    private void Whole()
    {
        var knife = Make(Recipes.Handle("ash", 2, 0.12, 0.0135), Recipes.Blade(11));
        var club = Make(Recipes.Handle("ash", 4, 0.55, 0.0155), Recipes.ClubHead("hickory", 5));
        var hammer = Make(Recipes.Handle("hickory", 6, 0.36, 0.0155), Recipes.HammerHead(5));
        foreach (var w in new[] { knife, club, hammer })
        {
            Check(w != null, "assembles " + _why); if (w == null) return;
            var s = w.Measure();
            GD.Print($"      {w.Name}: {s.Length * 100:F0} cm, {s.Mass * 1000:F0} g, balance {s.Balance * 100:F0} cm, {s.Speed:F1} m/s, {s.Energy:F0} J, cut {s.Cut:F0}, blunt {s.Blunt:F0}, fit {w.Fit:F2}, breaks at {s.BreakLoad:F0} N");
            int tris = GameMesh.Build(w).Count;
            Check(tris < 300, $"{w.Name} is {tris} triangles");
            var back = WeaponFile.Read(WeaponFile.Write(w));
            Check(back.Id == w.Id && Math.Abs(back.Measure().Mass - s.Mass) < 1e-9 && back.Tension == Math.Round(w.Tension, 4), $"{w.Name} saves and loads the same ({WeaponFile.Write(w).Length / 1024.0:F1} KB)");
        }
        Check(Weapon.Assemble(Recipes.Handle("ash", 2, 0.12, 0.0135), Recipes.Blade(12), "cord", 0.95, () => "x", out string why) == null, "pulling too hard: " + why);
        Check(Weapon.Assemble(new Part(Blank.Billet, "ash", 1), Recipes.ClubHead("ash", 1), "cord", 0.5, () => "x", out why) == null, "square blank in a socket: " + why);

        // Knife: dull, re-flake, sharp again but smaller
        double keen = knife.Measure().Sharpness, blade = knife.Head.Mass;
        for (int i = 0; i < 25; i++) knife.Strike(1);
        double worn = knife.Measure().Sharpness;
        Recipes.Edge(knife.Head, new Random(3));
        double again = knife.Measure().Sharpness;
        Check(worn < keen * 0.6 && again > keen * 0.85 && knife.Head.Mass < blade, $"knife edge {keen:F2}, after 25 cuts {worn:F2}, re-flaked {again:F2}, blade {blade * 1000:F0} g to {knife.Head.Mass * 1000:F0} g");

        // Club: loosens, wobbles, flies off; retightening costs stretch
        int hits = 0; bool loose = false;
        while (club.Tension > 0.5 && hits++ < 500) loose |= club.Strike(1) == Hit.Loose;
        Check(loose && club.Lean > 0, $"club head wobbles after {hits} hits");
        Check(club.Retighten() && club.Tension > 0.85 && club.MaxTension < 1, $"retightened to {club.Tension:F2}");
        Hit last = Hit.Fine; hits = 0; while (last is Hit.Fine or Hit.Loose && hits++ < 2000) last = club.Strike(1);
        Check(last == Hit.HeadOff, $"left loose, the head flies off after {hits} more hits (handle crack {club.Handle.Crack:F2})");
        var (h, d) = club.TakeApart(); var again2 = Make(h, d, "cord", 0.8);
        Check(again2.Id == club.Id && again2.Changes == 0, "rebound with the same parts, it is the same weapon");
        var swap = Make(Recipes.Handle("hickory", 8, 0.55, 0.0155), d);
        Check(swap.Id == club.Id && swap.FamiliarityLoss == 5, "a new handle keeps the weapon and costs 5 familiarity");

        // Hammer with a handle whittled too thin
        var thin = Make(Recipes.Handle("ash", 6, 0.36, 0.0080), Recipes.HammerHead(5));
        last = Hit.Fine; hits = 0; while (last is Hit.Fine or Hit.Loose && hits++ < 2000) last = thin.Strike(1);
        Check(last == Hit.Snapped && hits < 30, $"a 16 mm handle snaps after {hits} hits");
        double hm = hammer.Head.Mass; for (int i = 0; i < 40; i++) hammer.Strike(1);
        Check(hammer.Head.Mass < hm && !hammer.Snapped, $"hammer after 40 hits: head {hm * 1000:F0} g to {hammer.Head.Mass * 1000:F0} g, crack {hammer.Handle.Crack:F2}, tension {hammer.Tension:F2}");
    }

    // Metalwork/woodwork mechanics + shape-classified forms (falchion = curved wide-tip sword).
    private void Metalwork()
    {
        // Pulling/drawing metal: longer and thinner, volume kept
        var bar = new Part(Blank.Ingot, "steel", 7);
        double len0 = bar.Ends.hi - bar.Ends.lo, wid0 = bar.Width(0), vol0 = bar.Volume;
        Check(Tools.DrawMetal(bar, 0.5), "draw steel");
        double len1 = bar.Ends.hi - bar.Ends.lo;
        Check(len1 > len0 * 1.4 && bar.Width(0) < wid0 * 0.9, $"pulled metal lengthens and thins: {len0 * 100:F0} to {len1 * 100:F0} cm, width {wid0 * 1000:F0} to {bar.Width(0) * 1000:F0} mm");
        Near(bar.Volume, vol0, vol0 * 0.02, "drawing keeps the volume");
        Check(!Tools.DrawMetal(new Part(Blank.Billet, "ash", 1), 0.2), "wood does not draw like metal");

        // Heat, fold, quench, temper
        Check(!Tools.Fold(bar), "cold steel will not fold");
        Tools.Heat(bar, 1);
        Check(Tools.Fold(bar) && bar.Folds == 1, "hot steel folds");
        double hard0 = bar.Hardness;
        Tools.Quench(bar);
        Check(bar.Hardness > hard0 + 0.3 && bar.Brittleness > 0.2 && bar.Heat == 0, $"quench hardens and embrittles: hardness {bar.Hardness:F2}, brittleness {bar.Brittleness:F2}");
        double brittle = bar.Brittleness, hard = bar.Hardness;
        Tools.Temper(bar);
        Check(bar.Brittleness < brittle - 0.2 && bar.Hardness < hard, $"temper trades hardness for toughness: brittleness {bar.Brittleness:F2}");

        // Bend: cold metal refuses, hot metal curves; stone never
        Check(!Tools.Bend(bar, 0.3), "cold steel will not bend");
        Tools.Heat(bar, 0.8);
        Check(Tools.Bend(bar, 0.3) && bar.Curvature > 0.25, $"hot steel bends: curvature {bar.Curvature:F2}");
        Check(!Tools.Bend(new Part(Blank.Flake, "flint", 3), 0.3), "stone will not bend");

        // Sanding wood: finish and grip rise, rough faces smooth out
        var grip = new Part(Blank.Billet, "oak", 4);
        Tools.Shave(grip, 0.05, -0.05, 0, 0.8, 0.8, out _);   // against the grain: rough
        double rough0 = grip.RoughShare, grip0 = grip.GripQuality;
        for (int i = 0; i < 4; i++) Tools.Sand(grip, 1);
        Check(grip.Finish >= 0.99 && grip.GripQuality > grip0 && grip.RoughShare < rough0, $"sanding: finish {grip.Finish:F2}, grip {grip0:F2} to {grip.GripQuality:F2}, rough {rough0:F2} to {grip.RoughShare:F2}");
        Check(!Tools.Sand(bar, 1), "metal is ground, not sanded");
        Check(Tools.Carve(grip, -0.05, 0.05, Math.PI / 2, 0.5) > 0, "carving oak");
        Check(Tools.Grind(bar, 0, 1, 0.8) >= 0 && bar.Sharpness >= 0, "grinding steel does not error");

        // Shape classification: same sword, three shapes, three names
        ShapeParams Sword(double curve, double taper, EdgeShape edge, double haft) => new()
            { BladeLength = 0.72, BladeWidth = 0.052, Curvature = curve, Taper = taper, Edge = edge, HaftLength = haft };
        Check(ShapeForms.Classify(Sword(0, 0.35, EdgeShape.Double, 0.12)).Name == "arming sword", "straight double-edged sword");
        Check(ShapeForms.Classify(Sword(0.35, 1.1, EdgeShape.Single, 0.12)).Name == "falchion", "curved wide-tip single edge is a falchion");
        Check(ShapeForms.Classify(Sword(0.30, 0.35, EdgeShape.Single, 0.28)).Name == "katana", "curved tapering single edge, two-hand grip, is a katana");

        // Every advertised form is reachable from some shape, and the count is exact
        var samples = ShapeForms.Ideals.Values.ToArray();
        var got = samples.Select(x => ShapeForms.Classify(x).Name).ToArray();
        var missing = ShapeForms.AllFormNames.Except(got).ToArray();
        var extra = got.Except(ShapeForms.AllFormNames).ToArray();
        Check(missing.Length == 0 && extra.Length == 0,
            $"{ShapeForms.AllFormNames.Length} named forms, all reachable (missing: {string.Join(",", missing)}; unlisted: {string.Join(",", extra)})");
        GD.Print($"      forms ({ShapeForms.AllFormNames.Length}): {string.Join(", ", ShapeForms.AllFormNames)}");

        // Excluded on purpose: magical, mechanical/geared, throwables (alchemy table WIP)
        string[] banned = { "crossbow", "ballista", "gunlance", "switch axe", "charge blade", "bowgun", "pistol", "musket", "rifle", "shotgun", "hand cannon", "sacred seal", "talisman", "chime", "pyromancy", "perfume", "throwing", "bomb", "glintstone" };
        Check(!ShapeForms.AllFormNames.Any(n => banned.Any(b => n.Contains(b))), "no magical/mechanical/throwable forms");

        // Existing forms unchanged
        Check(Forms.Get(WeaponKind.Knife, Size.Short).Name == "knife" && Forms.Get(WeaponKind.Knife, Size.Staff).Name == "spear"
            && Forms.Get(WeaponKind.Club, Size.Stick).Name == "club" && Forms.Get(WeaponKind.Hammer, Size.Stick).Name == "hammer"
            && Forms.Get(WeaponKind.Plain, Size.Staff).Name == "staff", "old length-class forms unchanged");


        // Ghost guide: ideal exists for every form, similarity is 100 at the ideal,
        // and rises monotonically along a correct shaping sequence toward a falchion.
        Check(ShapeForms.AllFormNames.All(n => ShapeForms.Ideal(n) != null), "ghost ideal for every named form");
        Near(ShapeForms.Similarity(ShapeForms.Ideal("falchion"), "falchion"), 100, 1e-9, "similarity at the ideal");
        var seq = new[]
        {
            new ShapeParams { BladeLength = 0.30, BladeWidth = 0.040, Taper = 0.4, HaftLength = 0.12 },
            new ShapeParams { BladeLength = 0.45, BladeWidth = 0.045, Taper = 0.5, Edge = EdgeShape.Single, HaftLength = 0.12 },
            new ShapeParams { BladeLength = 0.60, BladeWidth = 0.050, Curvature = 0.15, Taper = 0.8, Edge = EdgeShape.Single, HaftLength = 0.12 },
            new ShapeParams { BladeLength = 0.68, BladeWidth = 0.052, Curvature = 0.28, Taper = 1.0, Edge = EdgeShape.Single, HaftLength = 0.12 },
            ShapeForms.Ideal("falchion"),
        };
        var sims = seq.Select(x => ShapeForms.Similarity(x, "falchion")).ToArray();
        Check(sims.Zip(sims.Skip(1), (a, b) => b > a).All(x => x),
            $"ghost similarity rises monotonically: {string.Join(" -> ", sims.Select(x => x.ToString("F0")))}%");
        var ghost = ShapeForms.ProfilePoints(ShapeForms.Ideal("falchion"));
        Check(ghost.Length > 30 && ghost.Max(p => p.Y) > 0.7, $"ghost profile outline has {ghost.Length} points, tip at {ghost.Max(p => p.Y):F2} m");

        // Live naming: intermediate name first, falchion once sufficient, exactly one change,
        // and no flicker when oscillating on the curvature boundary afterwards.
        var tracker = new FormTracker();
        var names = seq.Select(x => tracker.Update(x)).ToArray();
        Check(names[^1] == "falchion" && names[0] != "falchion",
            $"live name: {string.Join(" -> ", names)}");
        int changesAtFalchion = tracker.Changes;
        for (int i = 0; i < 10; i++)
        {
            var osc = ShapeForms.Ideal("falchion") with { Curvature = i % 2 == 0 ? 0.16 : 0.20 };
            tracker.Update(osc);
        }
        Check(tracker.Current == "falchion" && tracker.Changes == changesAtFalchion,
            $"no flicker on the boundary (still {tracker.Current}, {tracker.Changes} changes total)");

        // Serialization: new ops round-trip; an unknown op is skipped, not fatal
        var saved = WeaponFile.Write(bar);
        var back = WeaponFile.ReadPart(System.Text.Json.Nodes.JsonNode.Parse(saved.ToJsonString()));
        Check(Math.Abs(back.Curvature - bar.Curvature) < 1e-9 && back.Folds == bar.Folds
            && Math.Abs(back.Hardness - bar.Hardness) < 1e-9 && Math.Abs(back.Volume - bar.Volume) < 1e-9,
            "metal part saves and replays the same (curvature, folds, hardness, volume)");
        var node = System.Text.Json.Nodes.JsonNode.Parse(saved.ToJsonString());
        node["ops"].AsArray().Add(new System.Text.Json.Nodes.JsonArray("Z", 0, 0, 0, 0, 0, 0));
        int skippedBefore = WeaponFile.Skipped.Count;
        var tolerant = WeaponFile.ReadPart(node);
        Check(WeaponFile.Skipped.Count == skippedBefore + 1 && Math.Abs(tolerant.Volume - bar.Volume) < 1e-9,
            "unknown op skipped gracefully (BuildingFile rule)");
    }
}

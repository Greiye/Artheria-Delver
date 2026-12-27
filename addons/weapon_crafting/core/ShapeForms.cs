using System;
using System.Collections.Generic;
using System.Linq;

namespace WeaponCrafting;

// What is on the end of the haft, by shape rather than by recipe.
public enum HeadShape { None, Blade, Axe, Blunt, Spike, Hook, Shield, Bow }
public enum EdgeShape { None, Single, Double, Point }   // Point: thrust only, no cutting edge (estoc, spear)

/// <summary>
/// The shape of a finished piece, in metres. A weapon's name is classified from these numbers,
/// never picked from a recipe list: a falchion is just a sword whose blade is single-edged, curved
/// and wider at the tip than at the base. This is the building module's pattern applied to weapons
/// (addons/building_module): a building is assembled pieces from a plain-data catalog and the reader
/// skips pieces it doesn't know (BuildingFile.Skipped); a weapon is assembled shaped parts from the
/// plain-data Catalog, its form is read off the shape, and WeaponFile skips ops it doesn't know.
/// </summary>
public sealed record ShapeParams
{
    public double BladeLength;      // head/blade length; for a shield, its height; for a bow, tip to tip
    public double BladeWidth;       // widest width of blade/head/shield
    public double Curvature;        // -1..1 signed bend (Part.Curvature); sign is direction, size is how curved
    public double Taper = 0.4;      // tip width / base width: <1 tapers to a point, ~1 blunt tip, >1 widens (falchion)
    public double HaftLength;       // handle/haft length; 0 for a shield or a fist weapon
    public HeadShape Head = HeadShape.Blade;
    public EdgeShape Edge = EdgeShape.Double;
    public bool Spiked;             // spikes on a blunt head (morning star)
    public bool Beak;               // back spike/beak on a hammer or axe head (warhammer, pole axe)
    public bool Flanged;            // flanged/ribbed blunt head (mace)
    public bool Chain;              // head on a chain (flail)
    public bool Perpendicular;      // blade set across the haft (scythe/reaper)
    public bool Flexible;           // bends along its whole length (whip)
    public bool SideHandle;         // grip sticks out of the side (tonfa)
    public bool DoubleEnded;        // a blade at both ends (twinblade)
    public bool Pair;               // made as a matched pair (dual blades)
    public bool Round;              // round shield
    public bool Recurve;            // bow limbs curve away at the tips
}

/// <summary>
/// Classifies shape into a named form. Covers the physical, non-magical, non-mechanical weapon
/// types of Mordhau / Monster Hunter / Crimson Desert / Elden Ring / Dark Souls. Excluded on
/// purpose: magical catalysts (staves, seals, talismans, chimes, pyromancy flames, perfume
/// bottles), mechanical/geared weapons (switch axe, charge blade, gunlance, bowguns, firearms,
/// hand cannon, ballista, crossbow) and throwables/bombs (they wait for the alchemy table, WIP).
/// Variants inside a form are parametric: length, width, curvature, taper, material and finish
/// vary continuously, so the number of distinct weapons is unlimited; AllFormNames is the number
/// of distinct names the classifier can give.
/// </summary>
public static class ShapeForms
{
    private static readonly Move Swing = new("swing", 1, 1), Overhead = new("overhead", 1.15, 1.2),
        Both = new("two-handed swing", 1.25, 1.3), Spin = new("spin", 0.9, 0.8), Thrust = new("thrust", 1, 0.7),
        Sweep = new("sweep", 1.1, 1.2), Slash = new("slash", 1, 1), Stab = new("stab", 1.1, 0.9),
        Chop = new("chop", 1.15, 1.1), Block = new("block", 0, 0.6), Bash = new("shield bash", 0.6, 0.8),
        Shoot = new("shoot", 1, 1), Punch = new("punch", 0.8, 0.6), Lash = new("lash", 0.9, 0.9);

    private static Form F(string name, string family, int hands, params Move[] moves) => new(name, family, hands, moves);

    public static Form Classify(ShapeParams s)
    {
        double blade = s.BladeLength, haft = s.HaftLength, curve = Math.Abs(s.Curvature);
        bool curved = curve >= 0.18, veryCurved = curve >= 0.45;
        bool wide = s.BladeWidth >= 0.055, narrow = s.BladeWidth <= 0.028, wideTip = s.Taper >= 0.95;

        if (s.Flexible) return F("whip", "Whips", 1, Lash, Sweep);
        if (s.SideHandle) return F("tonfa", "Fists", 1, Punch, Swing);
        if (s.Head == HeadShape.Shield)
        {
            if (blade >= 1.15) return F("pavise", "Shields", 1, Block);
            if (blade >= 0.95) return F(s.Round ? "greatshield" : "kite shield", "Shields", 1, Block, Bash);
            if (s.Round) return F(blade <= 0.38 ? "buckler" : "targe", "Shields", 1, Block, Bash);
            return F(blade >= 0.72 ? "kite shield" : "heater shield", "Shields", 1, Block, Bash);
        }
        if (s.Head == HeadShape.Bow)
        {
            if (blade >= 1.85) return F("greatbow", "Bows", 2, Shoot);
            if (s.Recurve) return F("recurve bow", "Bows", 2, Shoot);
            return F(blade < 1.15 ? "short bow" : blade >= 1.55 ? "longbow" : "bow", "Bows", 2, Shoot);
        }
        if (s.Chain) return F("flail", "Bludgeons", haft >= 0.75 ? 2 : 1, Swing, Overhead);
        if (s.Perpendicular) return F("reaper", "Polearms", 2, Sweep, Slash);   // scythe shape
        if (s.DoubleEnded) return F("twinblade", "Blades", 2, Spin, Slash, Thrust);
        if (s.Pair) return F("dual blades", "Blades", 2, Slash, Stab, Spin);

        if (s.Head == HeadShape.None)
        {
            // Plain haft / fist: the old Forms names, kept identical.
            if (haft <= 0.16 && blade <= 0.16) return F(s.Edge == EdgeShape.Point ? "claws" : "fist weapon", "Fists", 1, Punch, Slash);
            var plain = Forms.Get(WeaponKind.Plain, Forms.Of(haft));
            return plain.Name == "staff" && haft >= 1.7 ? F("quarterstaff", "Staffs", 2, Spin, Thrust, Sweep) : plain;
        }

        // Polearms: a long haft with something on the end. Checked before blades, so a spear
        // head on a 2 m haft is a spear, not a dagger on a stick.
        if (haft >= 1.05)
        {
            if (s.Head == HeadShape.Axe && s.Beak) return F("halberd", "Polearms", 2, Chop, Thrust, Sweep);
            if (s.Head == HeadShape.Axe) return F(haft >= 1.6 && blade >= 0.30 ? "bardiche" : "pole axe", "Polearms", 2, Chop, Sweep);
            if (s.Head == HeadShape.Blunt) return F("polehammer", "Polearms", 2, Overhead, Thrust);
            if (s.Head == HeadShape.Hook) return F("billhook", "Polearms", 2, Chop, Sweep);
            if (s.Edge == EdgeShape.Point || blade <= 0.34)
            {
                if (haft >= 2.5) return F("pike", "Polearms", 2, Thrust);
                if (haft >= 2.1 && narrow) return F("lance", "Polearms", 1, Thrust);
                if (blade >= 0.30 && wide) return F("great spear", "Polearms", 2, Thrust, Sweep);
                return F(haft >= 1.4 ? "spear" : "short spear", "Polearms", 2, Thrust, Sweep);
            }
            if (curved && s.Edge == EdgeShape.Single) return F("falx", "Polearms", 2, Slash, Sweep);
            if (wide) return F("partisan", "Polearms", 2, Thrust, Slash);
            return F("spear", "Polearms", 2, Thrust, Sweep);
        }

        if (s.Head == HeadShape.Axe)
        {
            if (haft >= 0.85 || blade >= 0.30) return F("greataxe", "Axes", 2, Chop, Sweep);
            return F(haft >= 0.62 ? "battle axe" : haft >= 0.45 ? "war axe" : "hand axe", "Axes", haft >= 0.62 ? 2 : 1, Chop, Swing);
        }
        if (s.Head is HeadShape.Blunt or HeadShape.Spike)
        {
            if (s.Spiked) return F("morning star", "Bludgeons", 1, Overhead, Swing);
            if (s.Beak) return F("warhammer", "Bludgeons", 1, Overhead, Thrust);
            if (s.Flanged) return F("mace", "Bludgeons", 1, Overhead, Swing);
            if (haft >= 0.80) return F("maul", "Bludgeons", 2, Overhead, Both);
            if (blade >= 0.16) return F("hammer", "Bludgeons", 1, Overhead, Swing);
            return F("club", "Bludgeons", 1, Overhead, Swing);
        }
        // Blades. Length first, then edge, curvature and tip shape split the families:
        // falchion = single edge + curved + tip as wide as the base; katana = single edge +
        // curved + tapering + two-hand grip; scimitar = single edge + very curved + narrow.
        int hands = haft >= 0.24 || blade >= 1.15 ? 2 : 1;
        if (blade < 0.30)
            return wide && wideTip && s.Edge == EdgeShape.Single
                ? F("cleaver", "Blades", 1, Chop, Slash)
                : F("dagger", "Blades", 1, Slash, Stab);   // the old flake "knife" is this shape in stone
        if (s.Edge == EdgeShape.Point)
            return F(narrow ? "estoc" : "rapier", "Blades", 1, Thrust, Stab);
        if (narrow && blade >= 0.75 && s.Taper < 0.5) return F("rapier", "Blades", 1, Thrust, Slash);
        if (blade >= 1.75 || (blade >= 1.45 && wide)) return F("colossal sword", "Blades", 2, Both, Overhead);
        if (blade >= 1.45) return F("zweihander", "Blades", 2, Both, Sweep);
        if (curved && blade >= 1.10) return F("curved greatsword", "Blades", 2, Both, Slash);
        if (blade >= 1.18) return F("greatsword", "Blades", 2, Both, Slash);
        if (wide && wideTip && blade >= 0.85) return F("executioner's sword", "Blades", hands, Chop, Both);
        if (s.Edge == EdgeShape.Single)
        {
            if (curved && s.Taper >= 0.90) return F("falchion", "Blades", hands, Slash, Chop);
            if (veryCurved && narrow) return F("scimitar", "Blades", 1, Slash, Spin);
            if (curved && haft >= 0.24) return F("katana", "Blades", 2, Slash, Stab);
            if (curved) return F("curved sword", "Blades", hands, Slash, Spin);
            if (blade >= 0.98) return F("longsword", "Blades", 2, Slash, Thrust);
            return F(haft >= 0.20 ? "messer" : "curved sword", "Blades", hands, Slash, Chop);
        }
        if (curved) return F("curved sword", "Blades", hands, Slash, Spin);
        if (blade < 0.55) return F("shortsword", "Blades", 1, Slash, Stab);
        if (blade < 0.82) return F("arming sword", "Blades", 1, Slash, Thrust);
        if (blade < 0.98) return F("bastard sword", "Blades", 2, Slash, Thrust);
        return F("longsword", "Blades", 2, Slash, Thrust);
    }

    // Every name Classify can produce. Count is the answer to "how many weapons can I make"
    // at the named-form level; shape/material/finish variants within each are unlimited.
    public static readonly string[] AllFormNames =
    {
        // blades
        "dagger", "cleaver", "shortsword", "arming sword", "falchion", "scimitar", "curved sword",
        "rapier", "estoc", "bastard sword", "longsword", "messer", "katana", "greatsword",
        "curved greatsword", "executioner's sword", "zweihander", "colossal sword", "twinblade", "dual blades",
        // axes
        "hand axe", "war axe", "battle axe", "greataxe", "bardiche",
        // blunt
        "club", "mace", "morning star", "warhammer", "hammer", "maul", "flail", "quarterstaff",
        // polearms
        "short spear", "spear", "pike", "partisan", "great spear", "lance", "halberd", "pole axe",
        "polehammer", "billhook", "falx", "reaper",
        // fist / close
        "fist weapon", "claws", "whip", "tonfa",
        // bows
        "short bow", "bow", "recurve bow", "longbow", "greatbow",
        // shields
        "buckler", "targe", "heater shield", "kite shield", "pavise", "greatshield",
        // plain hafts (existing Forms names, unchanged)
        "short stick", "club stick", "long club", "staff",
    };

    /// <summary>Reads shape parameters off real parts: haft from the handle, blade from the head.</summary>
    public static ShapeParams FromParts(Part handle, Part head)
    {
        double Haft(Part p) => p == null ? 0 : p.Ends.hi - p.Ends.lo;
        if (head == null)
            return new() { Head = HeadShape.None, HaftLength = Haft(handle), Curvature = handle?.Curvature ?? 0 };
        var (lo, hi) = head.Ends;
        double len = hi - lo;
        double WidthAt(double t) => head.Width(lo + len * t);
        double baseW = Math.Max(WidthAt(0.15), 1e-4), tipW = WidthAt(0.9);
        bool keenPlus = Enumerable.Range(0, head.Slices.Length).Any(i => head.Keen(i, 1) > 0.15);
        bool keenMinus = Enumerable.Range(0, head.Slices.Length).Any(i => head.Keen(i, -1) > 0.15);
        return new ShapeParams
        {
            BladeLength = len,
            BladeWidth = Math.Max(baseW, WidthAt(0.5)),
            Curvature = head.Curvature,
            Taper = tipW / baseW,
            HaftLength = Haft(handle),
            Head = head.Blank switch
            {
                Blank.Board => HeadShape.Shield,
                Blank.ClubBlock => HeadShape.Blunt,
                Blank.Cobble => HeadShape.Blunt,
                _ => HeadShape.Blade,
            },
            Edge = keenPlus && keenMinus ? EdgeShape.Double : keenPlus || keenMinus ? EdgeShape.Single : EdgeShape.Point,
            Round = head.Blank == Blank.Board && Math.Abs(head.Curvature) > 0.3,
        };
    }

    // ---- Ghost guide ----
    // The ideal shape of each named form: what the bench draws as a translucent ghost silhouette
    // over the workpiece when the player picks a target. Guide only — nothing snaps to it.
    // Bench hook: draw ProfilePoints(Ideal(target)) as a translucent outline scaled to the
    // workpiece frame, and show Similarity(current, target) as a percentage. (Bench rendering
    // itself is not wired in this slice; this is the core API it will consume.)
    public static readonly Dictionary<string, ShapeParams> Ideals = new()
    {
        ["dagger"] = new() { BladeLength = 0.22, BladeWidth = 0.03, HaftLength = 0.11 },
        ["cleaver"] = new() { BladeLength = 0.24, BladeWidth = 0.07, Taper = 1.0, Edge = EdgeShape.Single, HaftLength = 0.12 },
        ["shortsword"] = new() { BladeLength = 0.45, BladeWidth = 0.045, HaftLength = 0.12 },
        ["arming sword"] = new() { BladeLength = 0.72, BladeWidth = 0.052, Taper = 0.35, HaftLength = 0.12 },
        ["falchion"] = new() { BladeLength = 0.72, BladeWidth = 0.052, Curvature = 0.35, Taper = 1.1, Edge = EdgeShape.Single, HaftLength = 0.12 },
        ["scimitar"] = new() { BladeLength = 0.72, BladeWidth = 0.025, Curvature = 0.6, Edge = EdgeShape.Single, HaftLength = 0.12 },
        ["curved sword"] = new() { BladeLength = 0.72, BladeWidth = 0.04, Curvature = 0.3, HaftLength = 0.12 },
        ["rapier"] = new() { BladeLength = 0.90, BladeWidth = 0.022, Taper = 0.3, HaftLength = 0.12 },
        ["estoc"] = new() { BladeLength = 0.90, BladeWidth = 0.022, Edge = EdgeShape.Point, HaftLength = 0.12 },
        ["bastard sword"] = new() { BladeLength = 0.90, BladeWidth = 0.05, HaftLength = 0.20 },
        ["longsword"] = new() { BladeLength = 1.05, BladeWidth = 0.05, HaftLength = 0.24 },
        ["messer"] = new() { BladeLength = 0.72, BladeWidth = 0.045, Edge = EdgeShape.Single, HaftLength = 0.22 },
        ["katana"] = new() { BladeLength = 0.72, BladeWidth = 0.052, Curvature = 0.30, Taper = 0.35, Edge = EdgeShape.Single, HaftLength = 0.28 },
        ["greatsword"] = new() { BladeLength = 1.30, BladeWidth = 0.055, HaftLength = 0.28 },
        ["curved greatsword"] = new() { BladeLength = 1.25, BladeWidth = 0.05, Curvature = 0.35, Edge = EdgeShape.Single, HaftLength = 0.28 },
        ["executioner's sword"] = new() { BladeLength = 1.0, BladeWidth = 0.07, Taper = 1.0, HaftLength = 0.24 },
        ["zweihander"] = new() { BladeLength = 1.60, BladeWidth = 0.05, HaftLength = 0.35 },
        ["colossal sword"] = new() { BladeLength = 1.90, BladeWidth = 0.08, HaftLength = 0.35 },
        ["twinblade"] = new() { BladeLength = 0.80, BladeWidth = 0.04, HaftLength = 0.30, DoubleEnded = true },
        ["dual blades"] = new() { BladeLength = 0.45, BladeWidth = 0.04, Curvature = 0.3, HaftLength = 0.12, Pair = true },
        ["hand axe"] = new() { Head = HeadShape.Axe, BladeLength = 0.16, BladeWidth = 0.10, HaftLength = 0.35 },
        ["war axe"] = new() { Head = HeadShape.Axe, BladeLength = 0.18, BladeWidth = 0.12, HaftLength = 0.52 },
        ["battle axe"] = new() { Head = HeadShape.Axe, BladeLength = 0.22, BladeWidth = 0.16, HaftLength = 0.72 },
        ["greataxe"] = new() { Head = HeadShape.Axe, BladeLength = 0.32, BladeWidth = 0.22, HaftLength = 0.95 },
        ["bardiche"] = new() { Head = HeadShape.Axe, BladeLength = 0.40, BladeWidth = 0.14, HaftLength = 1.80 },
        ["club"] = new() { Head = HeadShape.Blunt, BladeLength = 0.12, BladeWidth = 0.07, HaftLength = 0.40 },
        ["mace"] = new() { Head = HeadShape.Blunt, BladeLength = 0.12, BladeWidth = 0.06, HaftLength = 0.50, Flanged = true },
        ["morning star"] = new() { Head = HeadShape.Blunt, BladeLength = 0.12, BladeWidth = 0.08, HaftLength = 0.50, Spiked = true },
        ["warhammer"] = new() { Head = HeadShape.Blunt, BladeLength = 0.14, BladeWidth = 0.05, HaftLength = 0.55, Beak = true },
        ["hammer"] = new() { Head = HeadShape.Blunt, BladeLength = 0.20, BladeWidth = 0.06, HaftLength = 0.40 },
        ["maul"] = new() { Head = HeadShape.Blunt, BladeLength = 0.24, BladeWidth = 0.12, HaftLength = 0.95 },
        ["flail"] = new() { Head = HeadShape.Blunt, BladeLength = 0.12, BladeWidth = 0.07, HaftLength = 0.45, Chain = true },
        ["quarterstaff"] = new() { Head = HeadShape.None, HaftLength = 1.85 },
        ["short spear"] = new() { BladeLength = 0.22, BladeWidth = 0.03, Edge = EdgeShape.Point, HaftLength = 1.20 },
        ["spear"] = new() { BladeLength = 0.25, BladeWidth = 0.035, Edge = EdgeShape.Point, HaftLength = 1.80 },
        ["pike"] = new() { BladeLength = 0.25, BladeWidth = 0.03, Edge = EdgeShape.Point, HaftLength = 2.80 },
        ["partisan"] = new() { BladeLength = 0.45, BladeWidth = 0.07, HaftLength = 1.80 },
        ["great spear"] = new() { BladeLength = 0.34, BladeWidth = 0.06, Edge = EdgeShape.Point, HaftLength = 1.80 },
        ["lance"] = new() { BladeLength = 0.30, BladeWidth = 0.025, Edge = EdgeShape.Point, HaftLength = 2.30 },
        ["halberd"] = new() { Head = HeadShape.Axe, BladeLength = 0.28, BladeWidth = 0.16, HaftLength = 1.90, Beak = true },
        ["pole axe"] = new() { Head = HeadShape.Axe, BladeLength = 0.24, BladeWidth = 0.14, HaftLength = 1.50 },
        ["polehammer"] = new() { Head = HeadShape.Blunt, BladeLength = 0.20, BladeWidth = 0.08, HaftLength = 1.60 },
        ["billhook"] = new() { Head = HeadShape.Hook, BladeLength = 0.22, BladeWidth = 0.08, HaftLength = 1.60 },
        ["falx"] = new() { BladeLength = 0.60, BladeWidth = 0.045, Curvature = 0.4, Edge = EdgeShape.Single, HaftLength = 1.40 },
        ["reaper"] = new() { BladeLength = 0.55, BladeWidth = 0.04, Edge = EdgeShape.Single, HaftLength = 1.60, Perpendicular = true },
        ["fist weapon"] = new() { Head = HeadShape.None, BladeLength = 0.10, HaftLength = 0.10 },
        ["claws"] = new() { Head = HeadShape.None, BladeLength = 0.12, HaftLength = 0.10, Edge = EdgeShape.Point },
        ["whip"] = new() { BladeLength = 1.6, HaftLength = 0.12, Flexible = true },
        ["tonfa"] = new() { BladeLength = 0.45, HaftLength = 0.12, SideHandle = true },
        ["short bow"] = new() { Head = HeadShape.Bow, BladeLength = 1.0 },
        ["bow"] = new() { Head = HeadShape.Bow, BladeLength = 1.35 },
        ["recurve bow"] = new() { Head = HeadShape.Bow, BladeLength = 1.30, Recurve = true },
        ["longbow"] = new() { Head = HeadShape.Bow, BladeLength = 1.65 },
        ["greatbow"] = new() { Head = HeadShape.Bow, BladeLength = 1.95 },
        ["buckler"] = new() { Head = HeadShape.Shield, BladeLength = 0.32, BladeWidth = 0.32, Round = true },
        ["targe"] = new() { Head = HeadShape.Shield, BladeLength = 0.50, BladeWidth = 0.50, Round = true },
        ["heater shield"] = new() { Head = HeadShape.Shield, BladeLength = 0.60, BladeWidth = 0.45 },
        ["kite shield"] = new() { Head = HeadShape.Shield, BladeLength = 0.85, BladeWidth = 0.50 },
        ["pavise"] = new() { Head = HeadShape.Shield, BladeLength = 1.25, BladeWidth = 0.60 },
        ["greatshield"] = new() { Head = HeadShape.Shield, BladeLength = 1.05, BladeWidth = 0.70, Round = true },
        ["short stick"] = new() { Head = HeadShape.None, HaftLength = 0.22 },
        ["club stick"] = new() { Head = HeadShape.None, HaftLength = 0.55 },
        ["long club"] = new() { Head = HeadShape.None, HaftLength = 1.05 },
        ["staff"] = new() { Head = HeadShape.None, HaftLength = 1.50 },
    };

    public static ShapeParams Ideal(string formName) => Ideals.TryGetValue(formName, out var p) ? p : null;

    /// <summary>How close a workpiece is to a target form, 0..100. 100 is the ideal shape.</summary>
    public static double Similarity(ShapeParams current, string targetForm)
        => Ideal(targetForm) is { } ideal ? Similarity(current, ideal) : 0;

    public static double Similarity(ShapeParams a, ShapeParams b)
    {
        static double Ratio(double x, double y) => x <= 0 || y <= 0 ? (x == y ? 0 : 1) : Math.Min(1, Math.Abs(Math.Log(x / y)));
        double err = 0.25 * Ratio(a.BladeLength, b.BladeLength)
                   + 0.15 * Ratio(a.BladeWidth, b.BladeWidth)
                   + 0.20 * Math.Min(1, Math.Abs(a.Curvature - b.Curvature) / 0.6)
                   + 0.15 * Math.Min(1, Math.Abs(a.Taper - b.Taper) / 0.8)
                   + 0.15 * Ratio(a.HaftLength, b.HaftLength)
                   + 0.10 * ((a.Head != b.Head ? 0.7 : 0) + (a.Edge != b.Edge ? 0.3 : 0));
        return Math.Clamp(100 * (1 - err), 0, 100);
    }

    /// <summary>
    /// Outline of the ideal silhouette in the workpiece frame (x across, y along, metres),
    /// for the bench to draw as the translucent ghost. Haft below y=0, blade/head above.
    /// </summary>
    public static (double X, double Y)[] ProfilePoints(ShapeParams s, int steps = 16)
    {
        var pts = new List<(double, double)>();
        double Centre(double t) => s.Curvature * 0.18 * s.BladeLength * t * t;   // bend grows toward the tip
        double Half(double t) => s.BladeWidth / 2 * (1 + (s.Taper - 1) * t);
        pts.Add((-0.016, -s.HaftLength)); pts.Add((0.016, -s.HaftLength)); pts.Add((0.016, 0));
        for (int i = 0; i <= steps; i++) { double t = (double)i / steps; pts.Add((Centre(t) + Half(t), t * s.BladeLength)); }
        for (int i = steps; i >= 0; i--) { double t = (double)i / steps; pts.Add((Centre(t) - Half(t), t * s.BladeLength)); }
        pts.Add((-0.016, 0));
        return pts.ToArray();
    }
}


/// <summary>
/// Live naming with hysteresis, same anti-flicker idea as Forms' Up/Down edges: the displayed
/// name changes only when the new form is a sufficient shape (similarity to its ideal at least
/// Sufficient) and clearly closer than the current name's ideal (by Margin points). Oscillating
/// on a boundary therefore changes the name at most once; before the shape is sufficient the
/// workpiece keeps the intermediate form it currently is (curved sword, then falchion).
/// </summary>
public sealed class FormTracker
{
    public const double Sufficient = 72, Margin = 3;
    public string Current { get; private set; }
    public int Changes { get; private set; }

    public string Update(ShapeParams shape)
    {
        string candidate = ShapeForms.Classify(shape).Name;
        if (Current == null) { Current = candidate; return Current; }
        if (candidate == Current) return Current;
        double toNew = ShapeForms.Similarity(shape, candidate);
        double toOld = ShapeForms.Similarity(shape, Current);
        if (toNew >= Sufficient && toNew >= toOld + Margin) { Current = candidate; Changes++; }
        return Current;
    }
}

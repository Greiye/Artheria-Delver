using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ParkourClasses;
using ParkourMovement;

// The skill tree's nodes and rules. The nodes aren't written by hand: every class's buttons come from SkillBook, and the parkour moves from
// MoveList, so a new class or move is in the tree by itself. No scene needed, so the rules can be tested headless.
namespace SkillTree;

// Root: a discipline's first skill, what the rest grows from. Major costs two points
public enum NodeKind { Root, Skill, Major }

// Slot for a class's skill, Move for a parkour move. One of Needs has to be learned first, and Agility is what the body must have for it
public sealed record NodeDef(string Id, string Discipline, NodeKind Kind, string Name, string Text, string[] Needs,
    PadSlot? Slot = null, Maneuver? Move = null, int Agility = 0)
{
    public int Cost => Kind == NodeKind.Major ? 2 : 1;
    public float X { get; internal set; }
    public float Y { get; internal set; }
}

public sealed record DisciplineDef(string Name, string Type, string Trainer, NodeDef[] Nodes)
{
    public float X { get; internal set; }
    public float Y { get; internal set; }
    public NodeDef Root => Nodes[0];
}

public sealed class SkillTreeState
{
    public int Points = 30;                                         // to try things out with. The campaign starts at none
    public int Agility = AgilityTable.Max;                          // of whoever learns
    public bool Open;                                               // the training hall: everything is known, nothing to buy
    public HashSet<string> Owned = new();
    public HashSet<string> Taught = new();                          // disciplines a trainer has taught
    public List<(string NodeId, int Seq)> History = new();          // purchases, oldest first
    public int NextSeq = 1;
    public string LastMessage = "";

    public bool Has(NodeDef n) => Open || n == SkillTreeData.Core.Root || Owned.Contains(n.Id);
    public bool Knows(DisciplineDef d) => Open || d == SkillTreeData.Core || Taught.Contains(d.Name);
}

public static class SkillTreeData
{
    public const int RespecWindow = 5;
    public const string Movement = "Movement", Climbing = "Climbing", Parkour = "Parkour", Freerunning = "Free-running";

    // What each move grows out of. Its set's first line is where that set begins
    private static readonly (Maneuver Move, Maneuver? From)[] Roots =
    [
        (Maneuver.Mantle, null), (Maneuver.LedgeGrab, Maneuver.Mantle), (Maneuver.LedgeJump, Maneuver.LedgeGrab), (Maneuver.PoleClimb, Maneuver.Mantle),
        (Maneuver.BarSwing, Maneuver.LedgeGrab), (Maneuver.ZipLine, Maneuver.PoleClimb),

        (Maneuver.Vault, null), (Maneuver.Slide, Maneuver.Vault), (Maneuver.Roll, Maneuver.Vault), (Maneuver.Dash, Maneuver.Slide),
        (Maneuver.PrecisionJump, Maneuver.Vault), (Maneuver.CatLeap, Maneuver.PrecisionJump), (Maneuver.WallClimb, Maneuver.Vault),
        (Maneuver.TicTac, Maneuver.WallClimb), (Maneuver.WallKick, Maneuver.WallClimb), (Maneuver.WallRun, Maneuver.TicTac), (Maneuver.CornerSwing, Maneuver.WallRun),

        (Maneuver.Cartwheel, null), (Maneuver.OneHandCartwheel, Maneuver.Cartwheel), (Maneuver.SideAerial, Maneuver.OneHandCartwheel),
        (Maneuver.RoundOff, Maneuver.Cartwheel), (Maneuver.WallSpin, Maneuver.RoundOff), (Maneuver.Backflip, Maneuver.RoundOff),
        (Maneuver.Layout, Maneuver.Backflip), (Maneuver.Twist, Maneuver.Backflip),
        (Maneuver.Handstand, Maneuver.Cartwheel), (Maneuver.GiantSwing, Maneuver.Handstand), (Maneuver.Flyaway, Maneuver.GiantSwing), (Maneuver.ReleaseMove, Maneuver.GiantSwing),
        (Maneuver.Handspring, Maneuver.Handstand), (Maneuver.KongSpring, Maneuver.Handspring),
        (Maneuver.KipUp, Maneuver.Cartwheel), (Maneuver.FrontFlip, Maneuver.KipUp), (Maneuver.Webster, Maneuver.FrontFlip),
    ];

    private static readonly Dictionary<string, string> Trainers = new()
    {
        [Climbing] = "a climbing companion", [Parkour] = "a climbing companion", [Freerunning] = "a rooftop runner", ["Gymnast"] = "an acrobat",
        ["Fighter"] = "a sword master", ["Duelist"] = "a dueling master", ["Rogue"] = "a knife seller", ["Shieldbearer"] = "a shield captain",
        ["Staff Fighter"] = "a staff master", ["Stick Fighter"] = "a stick master", ["Boxer"] = "a boxing coach", ["Brawler"] = "a tavern brawler",
        ["Karate"] = "a karate master", ["Taekwondo"] = "a kick trainer", ["Monk"] = "a monk", ["Capoeirista"] = "a capoeira mestre",
        ["Grappler"] = "a wrestling coach", ["Jiu-Jitsu Fighter"] = "a jiu-jitsu professor", ["Luchador"] = "a masked luchador",
        ["Ranger"] = "a ranger", ["Gunslinger"] = "a gunslinger", ["Trapper"] = "a trapper", ["Tinkerer"] = "a tinkerer", ["Generalist"] = "a jack of all trades",
        ["Wizard"] = "a wizard", ["Sorcerer"] = "a sorcerer", ["Cartomancer"] = "a fortune teller", ["Bard"] = "a bard",
        ["Sword-rider"] = "a sword-rider", ["Literal Trickster"] = "a trickster",
    };

    // What comes with a class from the start, where it isn't a first blow, a guard and a way out of the way
    private static readonly Dictionary<string, PadSlot[]> FirstSkills = new()
    {
        ["Rogue"] = [PadSlot.X, PadSlot.Y, PadSlot.RB],
        ["Wizard"] = [PadSlot.X, PadSlot.RT, PadSlot.RB],
        ["Taekwondo"] = [PadSlot.X, PadSlot.RT, PadSlot.LT, PadSlot.RB],       // RT is its directional kick
        ["Ranger"] = [PadSlot.X, PadSlot.RT, PadSlot.RB], ["Gunslinger"] = [PadSlot.X, PadSlot.RT, PadSlot.RB],
    };

    // The middle of the wheel, and of every fight: steering the blow. Known from the start and never locked, whatever else is
    public static readonly DisciplineDef Core = new("Directional attack", "Combat", "nobody", [new("Core.Steer", "Directional attack", NodeKind.Root, "Directional attack",
        $"Draw your weapon with {{{ClassController.SwordAction}}}. Hold {{{ClassController.SteerAction}}} and push the right stick, or move the mouse, to where the blow should start. {{{ClassController.SwingAction}}} swings from there, and a blade held in the way of theirs blocks."
        + "\nBoxer: the right stick throws the punch. Taekwondo: it raises the knee, {class_rt} kicks.", [])]);

    public static readonly DisciplineDef[] Disciplines = Build(DemoPlayer.Skills.Value);
    public static readonly NodeDef[] Nodes = [Core.Root, .. Disciplines.SelectMany(d => d.Nodes)];
    private static readonly Dictionary<string, NodeDef> _nodes = Nodes.ToDictionary(n => n.Id);
    private static readonly Dictionary<string, DisciplineDef> _disciplines = Disciplines.Prepend(Core).ToDictionary(d => d.Name);
    public static readonly string[] Types = [.. Disciplines.Select(d => d.Type).Distinct()];

    public static NodeDef Node(string id) => id == null ? null : _nodes.GetValueOrDefault(id);
    public static DisciplineDef Discipline(string name) => _disciplines.GetValueOrDefault(name);
    public static DisciplineDef Of(NodeDef n) => _disciplines[n.Discipline];
    public static string IdOf(Maneuver move) => $"Move.{move}";
    public static string Label(DisciplineDef d) => ClassDefinition.LabelOf(d.Name);

    // The first steps that come with being handed a class: enough to fight with
    public static IEnumerable<NodeDef> StartOf(string className) => Discipline(className) is not { } d ? []
        : d.Nodes.Where(n => n == d.Root || (FirstSkills.GetValueOrDefault(className) is { } own ? own.Contains(n.Slot.Value) : n.Slot is PadSlot.LT or PadSlot.RB));

    // --- Building it ---
    private static DisciplineDef[] Build(Skill[] skills)
    {
        DisciplineDef Of(string name, string type, NodeDef[] nodes) => new(name, type, Trainers.GetValueOrDefault(name, "a master of it"), nodes);
        var all = new List<DisciplineDef>();
        foreach (var (name, set) in new[] { (Climbing, MoveSet.Climbing), (Parkour, MoveSet.Parkour), (Freerunning, MoveSet.Freerunning) })
            all.Add(Of(name, Movement, [.. Moves(name, set)]));
        // The classes without a fight stand with the movement they are made of
        foreach (var type in SkillBook.ByType(skills).OrderBy(t => t.Key == SkillBook.NonCombat ? 0 : 1))
            foreach (var of in type.GroupBy(s => s.Class))
                all.Add(Of(of.Key, type.Key == SkillBook.NonCombat ? Movement : type.Key, Skills([.. of])));
        LayOut(all);
        return [.. all];
    }

    // One that MoveSet has and Roots doesn't yet hangs on its set's first
    private static IEnumerable<NodeDef> Moves(string name, MoveSet set)
    {
        var known = Roots.Where(r => ParkourMotor.SetOf(r.Move) == set).ToList();
        foreach (var move in Enum.GetValues<Maneuver>())
            if (ParkourMotor.SetOf(move) == set && !known.Exists(k => k.Move == move)) known.Add((move, known.Count > 0 ? known[0].Move : null));
        int Depth(Maneuver m) => known.Find(k => k.Move == m).From is { } from ? 1 + Depth(from) : 0;
        foreach (var (move, from) in known)
        {
            var info = MoveList.All.Where(i => i.Needs == move && !i.Magic).ToArray();
            yield return new NodeDef(IdOf(move), name, from == null ? NodeKind.Root : Depth(move) >= 2 ? NodeKind.Major : NodeKind.Skill,
                info.FirstOrDefault()?.Name ?? move.ToString(), string.Join("\n", info.Select((i, n) => n == 0 ? i.How : $"{i.Name}: {i.How}")),
                from is { } f ? [IdOf(f)] : [], Move: move, Agility: AgilityTable.UnlockRating(move));
        }
    }

    // A skill that only feeds others grows out of those, any other out of the class's first
    private static NodeDef[] Skills(Skill[] skills)
    {
        var root = skills[0];
        return [.. skills.Select(s =>
        {
            bool Leads(PadSlot home, PadSlot to) => home == to || skills.FirstOrDefault(o => o.Home == home) is { } o && o != root && o.With.Any(w => Leads(w, to));
            string[] needs = s == root ? [] : s.Requires.Length > 0 ? s.Requires
                : [.. s.With.Where(w => skills.Any(o => o.Home == w) && !Leads(w, s.Home)).Select(w => $"{s.Class}.{w}").DefaultIfEmpty(root.Id)];
            var kind = s == root ? NodeKind.Root : s.Home is PadSlot.Y or PadSlot.RT or PadSlot.L3 ? NodeKind.Major : NodeKind.Skill;
            return new NodeDef(s.Id, s.Class, kind, char.ToUpper(s.Name[0]) + s.Name[1..], s.More, needs, Slot: s.Home);
        })];
    }

    // A wheel: the disciplines side by side round it, each a branch that grows outward from its first skill
    public const float Inner = 640f, First = 1000f, Step = 175f, Leaf = 58f, Aside = 92f;
    private static void LayOut(List<DisciplineDef> all)
    {
        var children = all.SelectMany(d => d.Nodes).Where(n => n.Needs.Length > 0).ToLookup(n => n.Needs[0]);
        int Leaves(NodeDef n) => Math.Max(1, children[n.Id].Sum(Leaves));
        float Wide(DisciplineDef d) => Math.Max(3, Leaves(d.Root)) + 1f;
        float total = all.Sum(Wide) + all.Select(d => d.Type).Distinct().Count() * 1.5f, turn = MathF.Tau / total, at = -MathF.PI / 2f;
        // As far out as it takes for the leaves not to touch
        float first = Math.Max(First, total * Leaf / MathF.Tau - Step);
        string type = null;
        foreach (var d in all)
        {
            if (type != null && d.Type != type) at += 1.5f * turn;
            type = d.Type;
            float middle = at + Wide(d) * turn / 2f, from = at + (Wide(d) - Leaves(d.Root)) * turn / 2f;
            (d.X, d.Y) = (MathF.Cos(middle) * (first - Step), MathF.Sin(middle) * (first - Step));
            Place(d.Root, from, 0);
            at += Wide(d) * turn;
        }

        void Place(NodeDef n, float from, int depth)
        {
            float angle = from + Leaves(n) * turn / 2f, out_ = first + depth * Step;
            (n.X, n.Y) = (MathF.Cos(angle) * out_, MathF.Sin(angle) * out_);
            int nth = 0;
            foreach (var child in children[n.Id])
            {
                Place(child, from, depth + 1);
                // Every other end of a branch stands further out, so that they fit side by side
                if (nth++ % 2 == 1 && !children[child.Id].Any()) { float more = 1f + Aside / MathF.Sqrt(child.X * child.X + child.Y * child.Y); (child.X, child.Y) = (child.X * more, child.Y * more); }
                from += Leaves(child) * turn;
            }
        }
    }

    // --- Rules ---
    // What is unheard of is a silhouette: a discipline shows once one of its kind has been taught. The planner shows everything
    public static bool IsRevealed(SkillTreeState s, DisciplineDef d, bool planner) => planner || s.Knows(d) || Disciplines.Any(o => o.Type == d.Type && s.Taught.Contains(o.Name));

    public static bool CanBuy(SkillTreeState s, NodeDef n, out string why)
    {
        why = s.Has(n) ? "Already known."
            : !s.Knows(Of(n)) ? $"Not taught yet. Look for {Of(n).Trainer}."
            : n.Needs.Length > 0 && !n.Needs.Any(s.Owned.Contains) ? $"Learn {string.Join(" or ", n.Needs.Select(id => Node(id).Name))} first."
            : n.Agility > s.Agility ? $"Needs agility {n.Agility}. Yours is {s.Agility}."
            : s.Points < n.Cost ? $"Costs {n.Cost}, and you have {s.Points}." : "";
        return why == "";
    }

    public static bool Buy(SkillTreeState s, string nodeId)
    {
        var n = Node(nodeId);
        string why = "No such skill.";
        if (n == null || !CanBuy(s, n, out why)) { s.LastMessage = why; return false; }
        s.Points -= n.Cost;
        s.Owned.Add(n.Id);
        s.History.Add((n.Id, s.NextSeq++));
        s.LastMessage = $"Learned {n.Name}.";
        return true;
    }

    // Only the 5 most recent purchases can be refunded, last one first; older is permanent. The window hangs on the highest number ever
    // given out, so refunding doesn't slide it back over permanent ones.
    public static bool CanRefund(SkillTreeState s, out string why)
    {
        why = s.History.Count == 0 ? "Nothing to take back."
            : s.History[^1].Seq <= s.NextSeq - 1 - RespecWindow ? "That one is permanent: only the 5 most recent can be taken back." : "";
        return why == "";
    }

    public static bool RefundLast(SkillTreeState s)
    {
        if (!CanRefund(s, out string why)) { s.LastMessage = why; return false; }
        var last = Node(s.History[^1].NodeId);
        s.History.RemoveAt(s.History.Count - 1);
        s.Owned.Remove(last.Id);
        s.Points += last.Cost;
        s.LastMessage = $"Took back {last.Name}.";
        return true;
    }

    public static bool Teach(SkillTreeState s, string name)
    {
        if (Discipline(name) is not { } d || d == Core) { s.LastMessage = "No such discipline."; return false; }
        if (s.Open || !s.Taught.Add(name)) { s.LastMessage = $"{Label(d)} is known already."; return false; }
        s.LastMessage = $"{Label(d)} taught. Spend points to learn it.";
        return true;
    }

    // --- Persistence (JSON; the screen gives the path) ---
    private sealed class SaveDto
    {
        public int Points { get; set; }
        public string[] Owned { get; set; } = [];
        public string[] Taught { get; set; } = [];
        public string[] HistoryNodes { get; set; } = [];
        public int[] HistorySeqs { get; set; } = [];
        public int NextSeq { get; set; } = 1;
    }

    public static void Save(SkillTreeState s, string path) => File.WriteAllText(path, JsonSerializer.Serialize(new SaveDto
    {
        Points = s.Points, Owned = [.. s.Owned], Taught = [.. s.Taught], NextSeq = s.NextSeq,
        HistoryNodes = [.. s.History.Select(h => h.NodeId)], HistorySeqs = [.. s.History.Select(h => h.Seq)],
    }));

    public static SkillTreeState Load(string path)
    {
        if (!File.Exists(path)) return new SkillTreeState();
        try
        {
            var dto = JsonSerializer.Deserialize<SaveDto>(File.ReadAllText(path));
            // A skill that is gone since then is left out
            return new SkillTreeState
            {
                Points = dto.Points, NextSeq = dto.NextSeq, Owned = [.. dto.Owned.Where(_nodes.ContainsKey)], Taught = [.. dto.Taught.Where(_disciplines.ContainsKey)],
                History = [.. dto.HistoryNodes.Zip(dto.HistorySeqs).Where(h => _nodes.ContainsKey(h.First))],
            };
        }
        catch { return new SkillTreeState(); }
    }
}

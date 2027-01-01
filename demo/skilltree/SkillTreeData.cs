using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ParkourClasses;
using ParkourMovement;

// The skill tree's nodes and rules. The nodes aren't written by hand: every class's buttons come from SkillBook, the parkour moves from MoveList, and what
// there is to improve in each from SkillGains, so a new class or move is in the tree by itself. No scene needed, so the rules can be tested headless.
namespace SkillTree;

// Root: a discipline's first skill. Major is one of its big ones, for two points. Gain makes one skill a little better, and Attribute the whole body
public enum NodeKind { Root, Skill, Major, Gain, Attribute }

// Slot for a class's skill, Move for a parkour move, and Agility is what the body must have for it. Needs is what it grows out of, which decides what stands
// beside what. InTurn: all of that must be known first, wherever it stands. A gain is For a skill, by its id
public sealed record NodeDef(string Id, string Discipline, NodeKind Kind, string Name, string Text, string[] Needs,
    PadSlot? Slot = null, Maneuver? Move = null, int Agility = 0, string For = null, Gain? Gain = null, bool InTurn = false)
{
    public int Cost => Kind == NodeKind.Major ? 2 : 1;
    public bool IsSkill => Kind <= NodeKind.Major;
    public float X { get; internal set; }
    public float Y { get; internal set; }
}

public sealed record DisciplineDef(string Name, string Type, string Trainer, NodeDef[] Nodes)
{
    public NodeDef Root => Nodes[0];
}

// A way from one node to the next, straight or round a middle
public sealed record LinkDef(NodeDef From, NodeDef To, (float X, float Y)? Round = null);
// A ring of nodes, for what is drawn behind it
public sealed record ClusterDef(string Discipline, float X, float Y, float Radius, NodeDef[] Nodes);

public sealed class SkillTreeState
{
    public int Points = 100;                                        // to try things out with. The campaign starts at none
    public int Agility = AgilityTable.Max;                          // of whoever learns
    public bool Open;                                               // the training hall: everything is known, nothing to buy
    public HashSet<string> Owned = new();
    public HashSet<string> Taught = new();                          // disciplines a trainer has taught
    public List<(string NodeId, int Seq)> History = new();          // purchases, oldest first
    public int NextSeq = 1;
    public string LastMessage = "";

    public bool Has(NodeDef n) => Open || n == SkillTreeData.Core.Root || Owned.Contains(n.Id);
    public bool Knows(DisciplineDef d) => Open || d == SkillTreeData.Core || d == SkillTreeData.Attributes || Taught.Contains(d.Name);
}

public static class SkillTreeData
{
    public const int RespecWindow = 5;
    public const string Movement = "Movement", Climbing = "Climbing", Parkour = "Parkour", Freerunning = "Free-running", Languages = "Languages", ElvenTongue = "Elven";
    public const float GainStep = 0.03f;                            // what one gain adds: 3%
    public const int AttributePoints = 12;                          // of each attribute, which takes a normal 8 to the most there is, 20

    // What isn't wanted in the tree: a class ("Bard"), one of its skills ("Bard.LT"), a move set ("Free-running") or a move ("Move.KipUp"). What only improves it goes too
    public static readonly string[] LeftOut = [];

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
        $"Draw your weapon with {{{ClassController.SwordAction}}}. Hold {{{ClassController.SteerAction}}} and push the right stick, or move the mouse, to where the blow should start. {{{ClassController.StrikeAction}}} swings from there, harder if you keep it down, and a blade held in the way of theirs blocks."
        + "\nFists and kicks are aimed the same way, with no weapon drawn.", [])]);

    // The body itself, for every class
    public static readonly (string Name, string Text)[] Stats =
    [
        ("Strength", "Lifts, throws, grips and swings harder."), ("Endurance", "Every move costs less stamina, and it comes back sooner."), ("Agility", "Runs, jumps and climbs better, and reaches harder moves."),
        ("Wisdom", "Sees blows and escapes coming sooner."), ("Intellect", "Knowledge: research, appraisal and remembering the map."), ("Willpower", "Stands up to fear."), ("Charisma", "Foes give up sooner."),
    ];
    public static readonly DisciplineDef Attributes = new("Attributes", "Attributes", "nobody", [.. Stats.SelectMany(s => Enumerable.Range(1, AttributePoints)
        .Select(i => new NodeDef($"{s.Name}+{i}", "Attributes", NodeKind.Attribute, $"{s.Name} +1", s.Text, [], For: s.Name)))]);

    public static readonly DisciplineDef[] Disciplines = Build(DemoPlayer.Skills.Value);
    public static readonly NodeDef[] Gains = [.. Improve(Core.Root, Enum.GetValues<Gain>(), 2), .. Disciplines.SelectMany(d => d.Nodes).SelectMany(n => Improve(n, GainsOf(n), n.Move != null ? 2 : 1))];
    public static readonly NodeDef[] Nodes = [Core.Root, .. Disciplines.SelectMany(d => d.Nodes), .. Gains, .. Attributes.Nodes];
    private static readonly Dictionary<string, NodeDef> _nodes = Nodes.ToDictionary(n => n.Id);
    private static readonly Dictionary<string, DisciplineDef> _disciplines = Disciplines.Prepend(Core).Append(Attributes).ToDictionary(d => d.Name);
    public static readonly string[] Types = [.. Disciplines.Select(d => d.Type).Distinct()];
    private static readonly SkillTreeLayout _layout = new(Disciplines, Gains, Attributes.Nodes);
    public static LinkDef[] Links => _layout.Links;
    public static ClusterDef[] Clusters => _layout.Clusters;
    private static readonly ILookup<string, NodeDef> _beside = Links.SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) }).ToLookup(l => l.Item1.Id, l => l.Item2);
    public static IEnumerable<NodeDef> Beside(NodeDef n) => _beside[n.Id];

    private static Gain[] GainsOf(NodeDef n) => n.Move is { } move ? ParkourMotor.Tiring.Contains(move) ? [Gain.Stamina] : [] : SkillGains.Of(n.Id);
    private static IEnumerable<NodeDef> Improve(NodeDef n, Gain[] gains, int each) => gains.SelectMany(g => Enumerable.Range(1, each).Select(i =>
        new NodeDef($"{n.Id}+{g}{(i > 1 ? i : "")}", n.Discipline, NodeKind.Gain, $"{n.Name}: {g.ToString().ToLower()}", g switch
        {
            Gain.Stamina => $"{GainStep * 100f:0}% less stamina for this move.", Gain.Speed => $"This move is {GainStep * 100f:0}% faster, or ready again that much sooner.",
            Gain.Damage => $"{GainStep * 100f:0}% more damage from this move.", _ => $"{GainStep * 100f:0}% more force behind this move: balance and distance.",
        }, [n.Id], For: n.Id, Gain: g)));

    public static NodeDef Node(string id) => id == null ? null : _nodes.GetValueOrDefault(id);
    public static DisciplineDef Discipline(string name) => _disciplines.GetValueOrDefault(name);
    public static DisciplineDef Of(NodeDef n) => _disciplines[n.Discipline];
    public static string IdOf(Maneuver move) => $"Move.{move}";
    public static string Label(DisciplineDef d) => Tongues.Of(d.Name)?.Real is { } real ? $"{d.Name} ({real.Name})" : ClassDefinition.LabelOf(d.Name);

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
        skills = [.. skills.Where(s => !LeftOut.Contains(s.Class) && !LeftOut.Contains(s.Id))];
        foreach (var type in SkillBook.ByType(skills).OrderBy(t => t.Key == SkillBook.NonCombat ? 0 : 1))
            foreach (var of in type.GroupBy(s => s.Class))
                all.Add(Of(of.Key, type.Key == SkillBook.NonCombat ? Movement : type.Key, Skills([.. of])));
        foreach (var tongue in Tongues.All)
            if (!LeftOut.Contains(tongue.Name)) all.Add(Of(tongue.Name, Languages, [.. WordsOf(tongue).Where(n => !LeftOut.Contains(n.Id))]) with { Trainer = tongue == Tongues.Elven ? "the island teacher in the tavern" : $"somebody who speaks {tongue.Name}" });
        // Where the first of them is left out, the next one is what the trainer shows
        return [.. all.Where(d => d.Nodes.Length > 0).Select(d => d.Root.Kind == NodeKind.Root ? d : d with { Nodes = [d.Root with { Kind = NodeKind.Root }, .. d.Nodes[1..]] })];
    }

    public static string IdOfWords(string group, string language = ElvenTongue) => $"{language}.{group}";

    public static string IdOf(string group, string language, Section section) => section == Section.Words ? IdOfWords(group, language) : $"{IdOfWords(group, language)}.{section}";

    // A language: how to read it aloud, then its words, a group at a time (language/Tongue.cs)
    private static IEnumerable<NodeDef> WordsOf(Tongue tongue)
    {
        yield return new NodeDef($"{tongue.Name}.Script", tongue.Name, NodeKind.Root, $"{tongue.Name} script", $"{tongue.Look}. Read it aloud, wherever it stands. What it means takes the words.{(tongue.World is { } world ? $"\nWith real-world languages on, this is {world.Name}." : "")}", []);
        if (tongue.Levels)
        {
            string before = $"{tongue.Name}.Script";
            for (int i = 0; i < Elven.Groups.Length; i++)
                foreach (var section in Enum.GetValues<Section>())
                {
                    string group = Elven.Groups[i], level = $"Level {Elven.Groups.Length - i}", id = IdOf(group, tongue.Name, section);
                    yield return new NodeDef(id, tongue.Name, NodeKind.Skill, $"{level}: {(section == Section.Words ? group : $"{section} {group.ToLower()}")}", section switch
                    {
                        Section.Words => $"{level} of 5, where 1 is the highest. First its words: {string.Join(", ", tongue.Of(group).Select(w => w.Gloss))}.\nIn subtitles they are in English from now on.",
                        Section.Reading => $"Read the words of {level.ToLower()}: what they mean stands under them, over a talk.",
                        _ => $"Follow the words of {level.ToLower()} by ear: they are heard in English. That passes the level, and opens what only those who understand can ask.",
                    }, [before], InTurn: true);
                    before = id;
                }
            yield break;
        }
        foreach (string group in Elven.Groups)
            yield return new NodeDef(IdOfWords(group, tongue.Name), tongue.Name, NodeKind.Skill, group,
                $"Read and understand {string.Join(", ", tongue.Of(group).Select(w => w.Gloss))}.{(tongue == Tongues.Elven ? "\nOr work them out with the island teacher, for no points." : "")}", [$"{tongue.Name}.Script"]);
    }

    // One that MoveSet has and Roots doesn't yet hangs on its set's first
    private static IEnumerable<NodeDef> Moves(string name, MoveSet set)
    {
        if (LeftOut.Contains(name)) yield break;
        var known = Roots.Where(r => ParkourMotor.SetOf(r.Move) == set).ToList();
        foreach (var move in Enum.GetValues<Maneuver>())
            if (ParkourMotor.SetOf(move) == set && !known.Exists(k => k.Move == move)) known.Add((move, known.Count > 0 ? known[0].Move : null));
        int Depth(Maneuver m) => known.Find(k => k.Move == m).From is { } from ? 1 + Depth(from) : 0;
        foreach (var (move, from) in known.Where(k => !LeftOut.Contains(IdOf(k.Move))))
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
            if (ClassController.SharedControls && ClassController.BlowOf(s.Class, s.Home) is { } blow) return new NodeDef(s.Id, s.Class, kind, BlowName(s.Class, blow), BlowText(blow), needs, Slot: s.Home);
            return new NodeDef(s.Id, s.Class, kind, char.ToUpper(s.Name[0]) + s.Name[1..], s.More, needs, Slot: s.Home);
        })];
    }

    // The buttons that struck before every blow was steered teach the steered blows now
    private static string BlowName(string of, ClassController.Blow blow)
    {
        bool bare = of is "Boxer" or "Brawler" or "Karate" or "Monk" or "Taekwondo" or "Capoeirista" or "Grappler" or "Jiu-Jitsu Fighter" or "Luchador";
        return blow switch { ClassController.Blow.Swing => bare ? "Side blows" : "Swing", ClassController.Blow.Power => bare ? "Power blows" : "Power swing", ClassController.Blow.Thrust => bare ? "Straight blows" : "Thrust", _ => "Every blow" };
    }
    private static string BlowText(ClassController.Blow blow) => $"{ClassController.BlowLearned * 100f:0}% more damage with it.\nHold {{{ClassController.SteerAction}}}, " + blow switch
    {
        ClassController.Blow.Swing => $"push {{look_up}} to a side and press {{{ClassController.StrikeAction}}}.",
        ClassController.Blow.Power => $"push {{look_up}} to a side and keep {{{ClassController.StrikeAction}}} down.",
        ClassController.Blow.Thrust => $"leave {{look_up}} in the middle and press {{{ClassController.StrikeAction}}}.",
        _ => $"and strike from anywhere with {{{ClassController.StrikeAction}}}.",
    };

    // --- Rules ---
    // What is unheard of is a silhouette: a discipline shows once one of its kind has been taught. The planner shows everything
    public static bool IsRevealed(SkillTreeState s, DisciplineDef d, bool planner) => planner || s.Knows(d) || Disciplines.Any(o => o.Type == d.Type && s.Taught.Contains(o.Name));

    public static bool CanBuy(SkillTreeState s, NodeDef n, out string why)
    {
        why = s.Has(n) ? "Already known."
            : n.IsSkill && !s.Knows(Of(n)) ? $"Not taught yet. Look for {Of(n).Trainer}."
            : n.InTurn && !n.Needs.All(id => s.Has(Node(id))) ? $"Learn {Node(n.Needs.First(id => !s.Has(Node(id)))).Name} first."
            : !n.InTurn && n.Kind != NodeKind.Root && !Beside(n).Any(s.Has) ? "Learn one beside it first."      // a trainer shows the first one, wherever it is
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
        if (Discipline(name) is not { } d || d == Core || d == Attributes) { s.LastMessage = "No such discipline."; return false; }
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

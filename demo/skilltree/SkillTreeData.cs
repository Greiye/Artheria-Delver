using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

// Move-selection / skill-tree data and rules (see docs in the PR; spec:
// Parkour-Movement-Move-Selection-Skill-Tree-Plan). Plain C# on purpose: the
// rules are testable headless without a scene. No move cards, no deck: the
// tree is the vocabulary, the loadout says which move each input performs.
namespace SkillTree;

public enum NodeKind { Move, Minor, Keystone }
public enum AnimKind { Block, Jab, Cross, Hook, Uppercut, FrontKick, Roundhouse, ClinchThrow, SpearThrust, StaffSweep, SwordSlash, Vault, WallRun, Parry, Avoid }

public sealed record MoveDef(string Id, string Name, string Blurb, AnimKind Anim,
    int Startup, float Stamina, float Range, float GuardImpact, int AdvHit, int AdvGuard,
    string Height, string[] Tags, string[] Icons);

public sealed record NodeDef(string Id, string ClusterId, NodeKind Kind, string Name, string Blurb, int Cost,
    float DX, float DY, string Effect = "");

public sealed record ClusterDef(string Id, string Name, string Family, float X, float Y,
    bool Fundamental, string Trainer, MoveDef Move, string[] Adjacent, string KeystoneName = "", string KeystoneBlurb = "");

public sealed class SkillTreeState
{
    public int Points = 12;
    public HashSet<string> Owned = new() { "fundamentals.move" };   // blocking is known from the start
    public HashSet<string> Taught = new();                          // clusters a trainer has taught
    public Dictionary<string, string> Loadout = new();              // slot -> move id
    public List<(string NodeId, int Seq)> History = new();          // purchases, oldest first
    public int NextSeq = 1;
    public string LastMessage = "";
}

public static class SkillTreeData
{
    public const int RespecWindow = 5;
    public static readonly string[] Slots = ["Light", "Heavy", "Air", "After dodge"];
    public static readonly string[] FilterTags = ["all", "low", "launcher", "airborne", "guard-break", "evasive", "tracking"];

    private static MoveDef M(string id, string name, string blurb, AnimKind anim, int startup, float stam,
        float range, float guard, int advHit, int advGuard, string height, string[] tags, string[] icons) =>
        new(id, name, blurb, anim, startup, stam, range, guard, advHit, advGuard, height, tags, icons);

    // Kinship geography: fist beside kick with grappling on the border,
    // spear beside staff, parkour and free running their own clusters near
    // the center, parry/avoid below the fundamentals.
    public static readonly ClusterDef[] Clusters =
    [
        new("fundamentals", "Delver Fundamentals", "Delver", 500, 350, true, "",
            M("block", "Block", "Guard high, mid or low. Known from the start — you are not a newborn.",
                AnimKind.Block, 4, 0, 0, 0, 0, 0, "Mid", [], ["guard"]),
            ["parkour", "fist", "spear", "parry", "avoid"]),
        new("parkour", "Parkour", "Movement", 360, 205, false, "Rooftop runner",
            M("vault", "Speed Vault", "One hand down, legs through, keep the run. The delver's bread and butter.",
                AnimKind.Vault, 10, 6, 1.6f, 0, 0, 0, "—", ["airborne"], ["mobility"]),
            ["fundamentals", "freerunning", "avoid"]),
        new("freerunning", "Free Running", "Movement", 640, 205, false, "Rooftop runner",
            M("wallrun", "Wall Run", "Three steps on the wall itself. Style that is also a shortcut.",
                AnimKind.WallRun, 12, 10, 3.2f, 0, 0, 0, "—", ["airborne"], ["mobility"]),
            ["parkour", "staff"]),
        new("fist", "Fist — Jab", "Unarmed", 255, 430, false, "Boxing coach",
            M("jab", "Jab", "Quick lead-hand flick. Checks range, interrupts, sets up everything else.",
                AnimKind.Jab, 9, 5, 1.1f, 8, 4, 1, "High", ["tracking"], ["fast"]),
            ["fundamentals", "cross", "frontkick", "parry"]),
        new("cross", "Fist — Cross", "Unarmed", 150, 350, false, "Boxing coach",
            M("cross", "Cross", "Rear hand straight through the guard. The power comes from the floor.",
                AnimKind.Cross, 14, 9, 1.2f, 16, 6, -1, "High", ["guard-break"], ["power"]),
            ["fist", "hook"]),
        new("hook", "Fist — Hook", "Unarmed", 150, 520, false, "Boxing coach",
            M("hook", "Hook", "Around the side of a high guard. Roll the stick, turn the hip.",
                AnimKind.Hook, 16, 11, 0.9f, 14, 5, -2, "High", [], ["power"]),
            ["cross", "uppercut", "clinch"]),
        new("uppercut", "Fist — Uppercut", "Unarmed", 255, 600, false, "Boxing coach",
            M("uppercut", "Uppercut", "Under a ducking head. Launches the careless.",
                AnimKind.Uppercut, 18, 13, 0.8f, 18, 8, -4, "Mid", ["launcher"], ["launcher"]),
            ["hook", "clinch"]),
        new("frontkick", "Kick — Front Kick", "Unarmed", 330, 545, false, "Kick trainer",
            M("frontkick", "Front Kick", "Push kick to the midsection. Makes space, stops a charge.",
                AnimKind.FrontKick, 15, 10, 1.5f, 20, 5, -1, "Mid", ["guard-break"], ["power"]),
            ["fist", "roundhouse", "clinch", "avoid"]),
        new("roundhouse", "Kick — Roundhouse", "Unarmed", 330, 665, false, "Kick trainer",
            M("roundhouse", "Roundhouse Kick", "Shin through the target, low or high. Slow, honest damage.",
                AnimKind.Roundhouse, 21, 16, 1.6f, 26, 7, -5, "Low", ["low", "guard-break"], ["power", "low"]),
            ["frontkick", "clinch"]),
        new("clinch", "Grappling — Clinch Throw", "Unarmed", 255, 725, false, "Grappling coach",
            M("clinchthrow", "Clinch Throw", "Take the torso, turn, put them on the floor. Capture starts here.",
                AnimKind.ClinchThrow, 20, 14, 0.7f, 0, 10, 0, "Mid", [], ["grab"]),
            ["hook", "uppercut", "frontkick", "roundhouse"]),
        new("spear", "Spear", "Polearms", 745, 430, false, "Spear master",
            M("spearthrust", "Spear Thrust", "Two hands, one point, all the reach. Keep them at the end of it.",
                AnimKind.SpearThrust, 15, 10, 2.6f, 14, 4, -2, "Mid", ["tracking"], ["reach"]),
            ["fundamentals", "staff", "sword"]),
        new("staff", "Staff", "Polearms", 850, 320, false, "Staff master",
            M("staffsweep", "Staff Sweep", "Low sweep with the whole length of the staff. Feet go, then the rest.",
                AnimKind.StaffSweep, 17, 11, 2.4f, 16, 6, -3, "Low", ["low"], ["reach", "low"]),
            ["spear", "freerunning", "sword"]),
        new("sword", "Sword", "Blades", 850, 520, false, "Sword master",
            M("swordslash", "Sword Slash", "A committed cut. The Spectrum Blade does the steering; you do the timing.",
                AnimKind.SwordSlash, 16, 12, 1.8f, 20, 5, -3, "Mid", ["guard-break"], ["power"]),
            ["spear", "staff"]),
        new("parry", "Parrying", "Defense", 460, 495, false, "Dueling master",
            M("parry", "Parry", "Deflect at the last moment. Poor and unreliable until the keystone — then it is a wall that bites.",
                AnimKind.Parry, 6, 4, 0.9f, 0, 12, 0, "Mid", [], ["guard"]),
            ["fundamentals", "fist"],
            "Keystone: True Parry", "Parry window doubles and a successful parry always opens a counter. Before this, parrying is a gamble."),
        new("avoid", "Avoiding", "Defense", 590, 495, false, "Dueling master",
            M("avoid", "Avoid", "Slip past the strike instead of meeting it. Clumsy until the keystone makes it clean.",
                AnimKind.Avoid, 7, 5, 1.0f, 0, 8, 0, "—", ["evasive"], ["evasive"]),
            ["fundamentals", "parkour", "frontkick"],
            "Keystone: Clean Avoid", "Avoid gains real i-frames and keeps your momentum. Before this, you mostly get clipped."),
    ];

    private static readonly (string Name, string Blurb, string Effect, float DX, float DY)[] MinorTemplates =
    [
        ("Quick Hands", "Startup 2 frames faster.", "startup-2", -46, -34),
        ("Light Feet", "Stamina cost down 20%.", "stamina-20%", 46, -34),
        ("Heavy Impact", "Guard impact up 25%.", "guard+25%", -46, 34),
        ("Long Reach", "Range up 0.3 m.", "range+0.3", 46, 34),
    ];

    public static readonly NodeDef[] Nodes = BuildNodes();
    public static ClusterDef Cluster(string id) => Clusters.FirstOrDefault(c => c.Id == id);
    public static NodeDef Node(string id) => Nodes.FirstOrDefault(n => n.Id == id);
    public static MoveDef Move(string id) => Clusters.Select(c => c.Move).FirstOrDefault(m => m.Id == id);
    public static ClusterDef ClusterOfMove(string moveId) => Clusters.FirstOrDefault(c => c.Move.Id == moveId);

    private static NodeDef[] BuildNodes()
    {
        var nodes = new List<NodeDef>();
        foreach (var c in Clusters)
        {
            nodes.Add(new NodeDef(c.Id + ".move", c.Id, NodeKind.Move, c.Move.Name, c.Move.Blurb, 1, 0, 0));
            for (int i = 0; i < MinorTemplates.Length; i++)
            {
                var t = MinorTemplates[i];
                nodes.Add(new NodeDef($"{c.Id}.minor{i}", c.Id, NodeKind.Minor, t.Name, t.Blurb, 1, t.DX, t.DY, t.Effect));
            }
            if (c.KeystoneName != "")
                nodes.Add(new NodeDef(c.Id + ".keystone", c.Id, NodeKind.Keystone, c.KeystoneName, c.KeystoneBlurb, 2, 0, 58));
        }
        return nodes.ToArray();
    }

    // --- Reveal: adjacent clusters show name + main move; the rest are
    // family-colored silhouettes. Planner mode shows everything.
    public static bool IsRevealed(SkillTreeState s, ClusterDef c, bool planner) =>
        planner || c.Fundamental || s.Taught.Contains(c.Id) ||
        c.Adjacent.Any(a => s.Owned.Contains(a + ".move")) ||
        Clusters.Any(o => o.Adjacent.Contains(c.Id) && s.Owned.Contains(o.Id + ".move"));

    public static bool CanBuy(SkillTreeState s, NodeDef n, out string why)
    {
        var c = Cluster(n.ClusterId);
        why = "";
        if (s.Owned.Contains(n.Id)) { why = "Already known."; return false; }
        if (!c.Fundamental && !s.Taught.Contains(c.Id))
        { why = $"A trainer must teach this first ({c.Trainer})."; return false; }
        if (n.Kind != NodeKind.Move && !s.Owned.Contains(c.Id + ".move"))
        { why = "Learn the move before tuning it."; return false; }
        if (n.Kind == NodeKind.Move && !c.Fundamental &&
            !c.Adjacent.Any(a => s.Owned.Contains(a + ".move")) &&
            !Clusters.Any(o => o.Adjacent.Contains(c.Id) && s.Owned.Contains(o.Id + ".move")))
        { why = "No path here yet — learn a neighboring discipline first."; return false; }
        if (s.Points < n.Cost) { why = "Not enough skill points."; return false; }
        return true;
    }

    public static bool Buy(SkillTreeState s, string nodeId)
    {
        var n = Node(nodeId);
        string why = "No such node.";
        if (n == null || !CanBuy(s, n, out why)) { s.LastMessage = why; return false; }
        s.Points -= n.Cost;
        s.Owned.Add(n.Id);
        s.History.Add((n.Id, s.NextSeq++));
        s.LastMessage = $"Learned {n.Name}.";
        return true;
    }

    // Only the 5 most recent purchases can be refunded; older is permanent.
    // The window is anchored to the highest sequence ever issued, so
    // refunding does not slide it back over permanent purchases.
    public static bool CanRefund(SkillTreeState s, out string why)
    {
        why = "";
        if (s.History.Count == 0) { why = "Nothing to refund."; return false; }
        var last = s.History[^1];
        if (last.Seq <= s.NextSeq - 1 - RespecWindow)
        { why = "That purchase is permanent — only the 5 most recent can be refunded."; return false; }
        return true;
    }

    public static bool RefundLast(SkillTreeState s)
    {
        if (!CanRefund(s, out var why)) { s.LastMessage = why; return false; }
        var last = s.History[^1];
        s.History.RemoveAt(s.History.Count - 1);
        s.Owned.Remove(last.NodeId);
        s.Points += Node(last.NodeId).Cost;
        var moveId = Cluster(Node(last.NodeId).ClusterId).Move.Id;
        foreach (var slot in s.Loadout.Where(kv => kv.Value == moveId).Select(kv => kv.Key).ToList())
            if (!s.Owned.Contains(Node(last.NodeId).ClusterId + ".move")) s.Loadout.Remove(slot);
        s.LastMessage = $"Refunded {Node(last.NodeId).Name}.";
        return true;
    }

    public static bool Teach(SkillTreeState s, string clusterId)
    {
        var c = Cluster(clusterId);
        if (c == null || c.Fundamental) { s.LastMessage = "Fundamentals need no trainer."; return false; }
        if (!s.Taught.Add(clusterId)) { s.LastMessage = $"{c.Trainer} has already taught you this."; return false; }
        s.LastMessage = $"{c.Trainer} teaches you: {c.Name}. Spend points to learn it.";
        return true;
    }

    public static bool Assign(SkillTreeState s, string slot, string moveId)
    {
        if (!Slots.Contains(slot)) { s.LastMessage = "No such input slot."; return false; }
        var c = ClusterOfMove(moveId);
        if (c == null || !s.Owned.Contains(c.Id + ".move"))
        { s.LastMessage = "You have not learned that move."; return false; }
        s.Loadout[slot] = moveId;
        s.LastMessage = $"{c.Move.Name} assigned to {slot}.";
        return true;
    }

    // Base stats plus owned tuning minors in the move's cluster.
    public static MoveDef EffectiveStats(SkillTreeState s, string moveId)
    {
        var c = ClusterOfMove(moveId);
        var m = c.Move;
        int startup = m.Startup; float stam = m.Stamina, range = m.Range, guard = m.GuardImpact;
        foreach (var n in Nodes.Where(n => n.ClusterId == c.Id && n.Kind == NodeKind.Minor && s.Owned.Contains(n.Id)))
            switch (n.Effect)
            {
                case "startup-2": startup = Math.Max(1, startup - 2); break;
                case "stamina-20%": stam *= 0.8f; break;
                case "guard+25%": guard *= 1.25f; break;
                case "range+0.3": range += 0.3f; break;
            }
        return m with { Startup = startup, Stamina = stam, Range = range, GuardImpact = guard };
    }

    public static bool MatchesFilter(ClusterDef c, string tag) =>
        tag == "all" || c.Move.Tags.Contains(tag);

    // --- Persistence (JSON; path supplied by the screen as user://...) ---
    private sealed class SaveDto
    {
        public int Points { get; set; }
        public string[] Owned { get; set; } = [];
        public string[] Taught { get; set; } = [];
        public Dictionary<string, string> Loadout { get; set; } = new();
        public string[] HistoryNodes { get; set; } = [];
        public int[] HistorySeqs { get; set; } = [];
        public int NextSeq { get; set; } = 1;
    }

    public static void Save(SkillTreeState s, string path)
    {
        var dto = new SaveDto
        {
            Points = s.Points, Owned = s.Owned.ToArray(), Taught = s.Taught.ToArray(),
            Loadout = new Dictionary<string, string>(s.Loadout),
            HistoryNodes = s.History.Select(h => h.NodeId).ToArray(),
            HistorySeqs = s.History.Select(h => h.Seq).ToArray(), NextSeq = s.NextSeq,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(dto));
    }

    public static SkillTreeState Load(string path)
    {
        if (!File.Exists(path)) return new SkillTreeState();
        try
        {
            var dto = JsonSerializer.Deserialize<SaveDto>(File.ReadAllText(path));
            var s = new SkillTreeState
            {
                Points = dto.Points, Owned = new HashSet<string>(dto.Owned),
                Taught = new HashSet<string>(dto.Taught), Loadout = dto.Loadout, NextSeq = dto.NextSeq,
            };
            for (int i = 0; i < dto.HistoryNodes.Length; i++)
                s.History.Add((dto.HistoryNodes[i], dto.HistorySeqs[i]));
            s.Owned.Add("fundamentals.move");
            return s;
        }
        catch { return new SkillTreeState(); }
    }
}

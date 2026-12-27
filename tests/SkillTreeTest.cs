using System.IO;
using System.Linq;
using Godot;
using SkillTree;

// Run: godot --headless --fixed-fps 60 --path . res://tests/skill_tree_test.tscn
// Move-selection / skill-tree rules: fundamentals known, trainer gating,
// pathing, hidden vs revealed clusters, loadout, tuning minors, and the
// 5-purchase respec window (older purchases permanent).
public partial class SkillTreeTest : Node
{
    private int _failures, _checks;

    private void Check(string what, bool ok, string saw = "")
    {
        _checks++;
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : $"  ({saw})")}");
    }

    public override void _Ready()
    {
        Content();
        Fundamentals();
        TrainerGate();
        Pathing();
        Reveal();
        LoadoutAndMinors();
        RespecWindow();
        Persistence();
        GD.Print(_failures == 0 ? $"ALL PASSED ({_checks} checks)" : $"{_failures} of {_checks} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Content()
    {
        Check("Every cluster is 1 move + 4 minors (+keystone where named)",
            SkillTreeData.Clusters.All(c =>
                SkillTreeData.Nodes.Count(n => n.ClusterId == c.Id && n.Kind == NodeKind.Move) == 1 &&
                SkillTreeData.Nodes.Count(n => n.ClusterId == c.Id && n.Kind == NodeKind.Minor) == 4 &&
                SkillTreeData.Nodes.Count(n => n.ClusterId == c.Id && n.Kind == NodeKind.Keystone) == (c.KeystoneName == "" ? 0 : 1)));
        Check("Parkour and free running are separate clusters",
            SkillTreeData.Cluster("parkour") != null && SkillTreeData.Cluster("freerunning") != null);
        Check("Fist beside kick, spear beside staff (kinship adjacency)",
            SkillTreeData.Cluster("fist").Adjacent.Contains("frontkick") &&
            SkillTreeData.Cluster("spear").Adjacent.Contains("staff"));
        Check("Parry and avoid carry keystones",
            SkillTreeData.Cluster("parry").KeystoneName != "" && SkillTreeData.Cluster("avoid").KeystoneName != "");
        Check("Boxing seed moves exist",
            new[] { "jab", "cross", "hook", "uppercut" }.All(id => SkillTreeData.Move(id) != null));
    }

    private void Fundamentals()
    {
        var s = new SkillTreeState();
        Check("Blocking known from the start", s.Owned.Contains("fundamentals.move"));
        Check("Fundamentals need no trainer", !SkillTreeData.Teach(s, "fundamentals"));
        Check("Fundamental minors buyable immediately", SkillTreeData.Buy(s, "fundamentals.minor0"));
    }

    private void TrainerGate()
    {
        var s = new SkillTreeState();
        Check("Specialized move refused before trainer", !SkillTreeData.Buy(s, "fist.move") &&
            s.LastMessage.Contains("trainer"));
        Check("Trainer teaches the cluster", SkillTreeData.Teach(s, "fist"));
        Check("Teaching twice refused", !SkillTreeData.Teach(s, "fist"));
        Check("Move buyable after trainer", SkillTreeData.Buy(s, "fist.move"));
        Check("Minor refused before its move", !SkillTreeData.Buy(s, "cross.minor0"));
    }

    private void Pathing()
    {
        var s = new SkillTreeState();
        SkillTreeData.Teach(s, "uppercut");
        Check("Far cluster refused without a path", !SkillTreeData.Buy(s, "uppercut.move") &&
            s.LastMessage.Contains("path"));
        SkillTreeData.Teach(s, "fist"); SkillTreeData.Buy(s, "fist.move");
        SkillTreeData.Teach(s, "cross"); SkillTreeData.Buy(s, "cross.move");
        SkillTreeData.Teach(s, "hook"); SkillTreeData.Buy(s, "hook.move");
        Check("Path opens through kinship chain", SkillTreeData.Buy(s, "uppercut.move"));
    }

    private void Reveal()
    {
        var s = new SkillTreeState();
        Check("Adjacent cluster revealed (fist next to fundamentals)",
            SkillTreeData.IsRevealed(s, SkillTreeData.Cluster("fist"), false));
        Check("Far cluster hidden (uppercut)", !SkillTreeData.IsRevealed(s, SkillTreeData.Cluster("uppercut"), false));
        Check("Planner reveals everything", SkillTreeData.IsRevealed(s, SkillTreeData.Cluster("uppercut"), true));
        SkillTreeData.Teach(s, "uppercut");
        Check("Trainer-taught cluster revealed", SkillTreeData.IsRevealed(s, SkillTreeData.Cluster("uppercut"), false));
        Check("Tag filter matches low moves",
            SkillTreeData.MatchesFilter(SkillTreeData.Cluster("roundhouse"), "low") &&
            !SkillTreeData.MatchesFilter(SkillTreeData.Cluster("fist"), "low"));
    }

    private void LoadoutAndMinors()
    {
        var s = new SkillTreeState();
        Check("Unlearned move cannot be assigned", !SkillTreeData.Assign(s, "Light", "jab"));
        SkillTreeData.Teach(s, "fist"); SkillTreeData.Buy(s, "fist.move");
        Check("Learned move assigns to a slot", SkillTreeData.Assign(s, "Light", "jab") && s.Loadout["Light"] == "jab");
        int startupBefore = SkillTreeData.EffectiveStats(s, "jab").Startup;
        SkillTreeData.Buy(s, "fist.minor0"); // Quick Hands
        Check("Tuning minor changes effective stats",
            SkillTreeData.EffectiveStats(s, "jab").Startup == startupBefore - 2);
    }

    private void RespecWindow()
    {
        var s = new SkillTreeState { Points = 30 };
        SkillTreeData.Teach(s, "fist"); SkillTreeData.Buy(s, "fist.move");          // 1
        SkillTreeData.Buy(s, "fist.minor0");                                        // 2
        SkillTreeData.Buy(s, "fist.minor1");                                        // 3
        SkillTreeData.Buy(s, "fist.minor2");                                        // 4
        SkillTreeData.Buy(s, "fist.minor3");                                        // 5
        SkillTreeData.Teach(s, "cross"); SkillTreeData.Buy(s, "cross.move");        // 6
        SkillTreeData.Assign(s, "Light", "jab");
        for (int i = 0; i < 5; i++)
            Check($"Refund {i + 1} of 5 allowed", SkillTreeData.RefundLast(s));
        Check("6th refund refused: oldest purchase is permanent",
            !SkillTreeData.RefundLast(s) && s.Owned.Contains("fist.move"));
        Check("Points refunded for the 5", s.Points == 30 - 1);
        SkillTreeData.Buy(s, "fist.minor0");                                        // new purchase, window slides
        Check("New purchase refundable", SkillTreeData.RefundLast(s));
        Check("Permanent purchase still permanent after sliding",
            !SkillTreeData.RefundLast(s) && s.Owned.Contains("fist.move"));
    }

    private void Persistence()
    {
        string path = ProjectSettings.GlobalizePath("user://skill_tree_test.json");
        var s = new SkillTreeState();
        SkillTreeData.Teach(s, "fist"); SkillTreeData.Buy(s, "fist.move");
        SkillTreeData.Assign(s, "Heavy", "jab");
        SkillTreeData.Save(s, path);
        var loaded = SkillTreeData.Load(path);
        Check("Save/load round-trips points, owned, taught, loadout, history",
            loaded.Points == s.Points && loaded.Owned.Contains("fist.move") &&
            loaded.Taught.Contains("fist") && loaded.Loadout["Heavy"] == "jab" &&
            loaded.History.Count == 1 && loaded.NextSeq == s.NextSeq);
        if (File.Exists(path)) File.Delete(path);
    }
}

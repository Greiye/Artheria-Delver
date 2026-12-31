using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using SkillTree;

// Every skill of the tree as a Markdown page. Run: godot --headless --path . res://tests/skill_list.tscn -- <file>
public partial class SkillList : Node
{
    public override void _Ready()
    {
        ClassController.BindSword();
        var text = new System.Text.StringBuilder($"# Skill tree: all {SkillTreeData.Nodes.Count(n => n.IsSkill)} skills\n\n{SkillTreeData.Nodes.Length} nodes: the skills, {SkillTreeData.Gains.Length} small ones that each make one skill {SkillTreeData.GainStep * 100f:0}% better, and {SkillTreeData.Attributes.Nodes.Length} for the attributes ({string.Join(", ", SkillTreeData.Stats.Select(a => a.Name))}, {SkillTreeData.AttributePoints} each).\n\n**{SkillTreeData.Core.Root.Name}**: known from the start, never locked. {Line(SkillTreeData.Core.Root.Text)}\n");
        foreach (var type in SkillTreeData.Disciplines.GroupBy(d => d.Type))
        {
            text.Append($"\n## {type.Key}\n");
            foreach (var d in type)
            {
                text.Append($"\n### {SkillTreeData.Label(d)}\n\nTaught by {d.Trainer}.\n\n| Skill | {(d.Root.Slot != null ? "Button" : "Agility")} | Cost | Small nodes | What it does |\n|---|---|---|---|---|\n");
                foreach (var n in d.Nodes)
                    text.Append($"| {n.Name} | {(n.Slot is { } slot ? slot.ToString() : n.Agility.ToString())} | {n.Cost} | {string.Join(", ", SkillTreeData.Gains.Where(g => g.For == n.Id).GroupBy(g => g.Gain).Select(g => g.Key.ToString().ToLower() + (g.Count() > 1 ? $" x{g.Count()}" : "")))} | {Line(n.Text)} |\n");
            }
        }
        System.IO.File.WriteAllText(OS.GetCmdlineUserArgs().First(), text.ToString());
        GetTree().Quit();
    }

    private static string Line(string s) => MoveList.Fill(s, true).Replace("\n", ". ").Replace("|", "/").Replace("..", ".");
}

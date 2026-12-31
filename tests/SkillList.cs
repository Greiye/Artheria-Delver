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
        var text = new System.Text.StringBuilder($"# Skill tree: all {SkillTreeData.Nodes.Length} skills\n\n**{SkillTreeData.Core.Root.Name}**: known from the start, never locked. {Line(SkillTreeData.Core.Root.Text)}\n");
        foreach (var type in SkillTreeData.Disciplines.GroupBy(d => d.Type))
        {
            text.Append($"\n## {type.Key}\n");
            foreach (var d in type)
            {
                text.Append($"\n### {SkillTreeData.Label(d)}\n\nTaught by {d.Trainer}.\n\n| Skill | {(d.Root.Slot != null ? "Button" : "Agility")} | Cost | After | What it does |\n|---|---|---|---|---|\n");
                foreach (var n in d.Nodes)
                    text.Append($"| {n.Name} | {(n.Slot is { } slot ? slot.ToString() : n.Agility.ToString())} | {n.Cost} | {string.Join(" or ", n.Needs.Select(id => SkillTreeData.Node(id).Name))} | {Line(n.Text)} |\n");
            }
        }
        System.IO.File.WriteAllText(OS.GetCmdlineUserArgs().First(), text.ToString());
        GetTree().Quit();
    }

    private static string Line(string s) => MoveList.Fill(s, true).Replace("\n", ". ").Replace("|", "/").Replace("..", ".");
}

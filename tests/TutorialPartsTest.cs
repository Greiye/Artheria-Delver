using System.Linq;
using Godot;

// Tutorial full completion (step 7 regression) + Chapter 1 menu parts.
// Run: godot --headless --fixed-fps 60 --path . res://tests/tutorial_parts_test.tscn
public partial class TutorialPartsTest : Node
{
    private int _failures;
    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        try
        {
            // Menu parts exist, campaign entry replaced by Part 1.
            var ids = StartMenu.Modules.Select(m => m.Id).ToArray();
            foreach (string id in new[] { "chapter1", "chapter1-part1", "chapter1-part2", "chapter1-part3", "chapter1-part4" })
                Check($"Menu {id}", ids.Contains(id));
            Check("Menu titles", StartMenu.Modules.First(m => m.Id == "chapter1-part3").Title == "Part 3: The Dungeon Belly");
            Check("No standalone campaign entry", !ids.Contains("campaign"));

            var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
            AddChild(map);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var player = map.GetNode<DemoPlayer>("Player");

            // Tutorial: every step completable, incl. step 7 checklist.
            var tutorial = new Tutorial { Name = "Tutorial", Player = player };
            map.AddChild(tutorial);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            for (int step = 0; step < tutorial.Count; step++)
            {
                Check($"Tutorial step {step + 1} reached", tutorial.Step == step, tutorial.Text);
                tutorial.MarkDoneForTest();
                player.GlobalPosition += new Vector3(4f, 0f, 0f); player.Rotation = new Vector3(0f, player.Rotation.Y + 1f, 0f);
                tutorial.SkipPraiseForTest();
                for (int i = 0; i < 200 && tutorial.Step == step && !tutorial.Finished; i++) { tutorial.SkipPraiseForTest();
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
            }
            Check("Tutorial finished", tutorial.Finished, $"step {tutorial.Step}/{tutorial.Count}");

            // Part starts set skip-state defaults.
            foreach (int part in new[] { 2, 3, 4 })
            {
                var ch = Chapter1.Open(player, part);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Check($"Part {part} phase", ch.Now == (part == 2 ? Chapter1.Phase.Floor1 : part == 3 ? Chapter1.Phase.Floor2 : Chapter1.Phase.Floor3), ch.Now.ToString());
                Check($"Part {part} loan", ch.Loan.Length == 3, string.Join(",", ch.Loan));
                if (part >= 3) Check($"Part {part} artifact", ch.HasArtifact);
                if (part == 4) Check("Part 4 gold", ch.Gold == 500);
                ch.QueueFree();
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }
        }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}

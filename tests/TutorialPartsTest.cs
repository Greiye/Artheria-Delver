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
            foreach (string id in new[] { "chapter1-part1", "chapter1-part2", "chapter1-part3", "chapter1-part4" })
                Check($"Menu {id}", ids.Contains(id));
            Check("Menu titles", StartMenu.Modules.First(m => m.Id == "chapter1-part3").Title == "Part 3: The Dungeon Belly");
            Check("One campaign", !ids.Contains("campaign") && !ids.Contains("chapter1") && ids.Count(id => id.StartsWith("chapter1")) == 4);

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

            // Step 6 real detection (regression: Fighter/pad BlocksJump never set, lesson stuck):
            // draw weapons, try jump, lesson must advance without test hooks.
            tutorial.Begin(5);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Input.ActionPress("shared_lock");
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Input.ActionRelease("shared_lock");
            for (int i = 0; i < 30 && !player.Classes.InCombat; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check("Step 6 weapons out", player.Classes.InCombat);
            Input.ActionPress("jump");
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Input.ActionRelease("jump");
            tutorial.SkipPraiseForTest();
            for (int i = 0; i < 200 && tutorial.Step == 5; i++) { tutorial.SkipPraiseForTest();
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
            Check("Step 6 advances on jump try", tutorial.Step == 6, tutorial.Text);
            tutorial.QueueFree();

            // Timed push: sprint contact alone never pushes; timed dash does.
            player.Classes.StandDown();
            player.GlobalPosition = new Vector3(54f, 0.1f, 34f); player.Rotation = Vector3.Zero;
            var foe = new CombatDummy { Mode = DummyMode.Idle, Position = new Vector3(54f, 0.1f, 29f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
            map.AddChild(foe);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            bool pushed = false;
            player.Classes.Shover.Shoved += _ => pushed = true;
            Vector3 stood = foe.GlobalPosition;
            Input.ActionPress("forward"); Input.ActionPress("sprint");
            for (int i = 0; i < 240 && player.GlobalPosition.DistanceTo(foe.GlobalPosition) > 2.2f; i++)
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check("Sprint approach does not push", !pushed, $"{player.GlobalPosition.DistanceTo(foe.GlobalPosition):0.0} m apart");
            Input.ActionPress("dash");   // timed shoulder push
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Input.ActionRelease("dash");
            for (int i = 0; i < 120 && !pushed; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Input.ActionRelease("forward"); Input.ActionRelease("sprint");
            Check("Timed dash push shoves", pushed, $"{foe.GlobalPosition.DistanceTo(stood):0.0} m player {player.GlobalPosition} foe {foe.GlobalPosition}");
            foe.QueueFree();

            // Part starts set skip-state defaults.
            foreach (int part in new[] { 2, 3, 4 })
            {
                var ch = Chapter1.Open(player, part);
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                Check($"Part {part} phase", ch.Now == (part == 2 ? Chapter1.Phase.Intro : part == 3 ? Chapter1.Phase.Floor2 : Chapter1.Phase.Gold), ch.Now.ToString());
                Check($"Part {part} loan", ch.Loan.Length == 3, string.Join(",", ch.Loan));
                if (part >= 3) Check($"Part {part} artifact", ch.HasArtifact);
                if (part == 4) Check("Part 4 has the gold still to find", ch.Gold == 0);
                map.GetNodeOrNull<DelveIntro>("DelveIntro")?.QueueFree();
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

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using SkillTree;

// The skill tree: what is in it, its rules, zoom and tooltips on the screen, and that the campaign's locks hold in play and nowhere else.
// Run: godot --headless --fixed-fps 60 --path . res://tests/skill_tree_test.tscn
public partial class SkillTreeTest : Node
{
    private int _checks, _failures;

    private void Check(string what, bool ok, string saw = "")
    {
        _checks++;
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : $"  ({saw})")}");
    }

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        try
        {
            Content();
            Rules();
            RespecWindow();
            Persistence();
            Campaign();
            await Screen();
            await InPlay();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? $"ALL PASSED ({_checks} checks)" : $"{_failures} of {_checks} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private async Task Steps(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Content()
    {
        var nodes = SkillTreeData.Nodes;
        var missing = DemoPlayer.Skills.Value.Where(s => SkillTreeData.Node(s.Id) == null).Select(s => s.Id).ToArray();
        Check("Every class's every skill is in it", missing.Length == 0, $"{nodes.Count(n => n.Slot != null)} skills. Missing: {string.Join(", ", missing)}");
        var moves = Enum.GetValues<Maneuver>().Where(m => SkillTreeData.Node(SkillTreeData.IdOf(m)) == null).ToArray();
        Check("And every parkour move", moves.Length == 0, $"{nodes.Count(n => n.Move != null)} moves. Missing: {string.Join(", ", moves)}");
        Check("Every move says how it is done", nodes.All(n => n.Move == null || n.Text != "") && SkillTreeData.Core.Root.Text != "", string.Join(", ", nodes.Where(n => n.Move != null && n.Text == "").Select(n => n.Name)));
        var stuck = nodes.Where(n => !Reaches(n, 0)).Select(n => n.Id).ToArray();
        Check("Every skill can be reached from its discipline's first", stuck.Length == 0, string.Join(", ", stuck));
        var close = nodes.SelectMany((a, i) => nodes.Skip(i + 1).Where(b => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)) < 56f).Select(b => $"{a.Id}/{b.Id}")).ToArray();
        Check("No two are on top of each other", close.Length == 0, $"{nodes.Length} nodes. {string.Join(", ", close.Take(4))}");
        GD.Print($"      {SkillTreeData.Disciplines.Length} disciplines, {nodes.Sum(n => n.Cost)} points for all of it");
        bool Reaches(NodeDef n, int deep) => deep < 12 && (n.Needs.Length == 0 ? n == SkillTreeData.Of(n).Root : n.Needs.Any(id => SkillTreeData.Node(id) is { } o && o.Discipline == n.Discipline && Reaches(o, deep + 1)));
    }

    private void Rules()
    {
        var s = new SkillTreeState { Points = 4, Agility = 9 };
        Check("Refused before a trainer has taught it", !SkillTreeData.Buy(s, "Fighter.X") && s.LastMessage.Contains("sword master"), s.LastMessage);
        var weapons = SkillTreeData.Discipline("Rogue");
        Check("An unknown discipline is a silhouette, but not to the planner", !SkillTreeData.IsRevealed(s, weapons, false) && SkillTreeData.IsRevealed(s, weapons, true));
        Check("A lesson, and only once", SkillTreeData.Teach(s, "Fighter") && !SkillTreeData.Teach(s, "Fighter"));
        Check("Then its kin are known of", SkillTreeData.IsRevealed(s, weapons, false));
        Check("Not before the one it grows from", !SkillTreeData.Buy(s, "Fighter.Y") && s.LastMessage.Contains("Light attack"), s.LastMessage);
        Check("Then the first, then the next", SkillTreeData.Buy(s, "Fighter.X") && SkillTreeData.Buy(s, "Fighter.Y") && s.Points == 1, $"{s.Points} left");
        Check("Not twice", !SkillTreeData.Buy(s, "Fighter.X"));
        Check("Not without the points", !SkillTreeData.Buy(s, "Fighter.RT") && s.LastMessage.StartsWith("Costs"), s.LastMessage);
        s.Points = 50;
        SkillTreeData.Teach(s, "Parkour");
        foreach (var m in new[] { Maneuver.Vault, Maneuver.WallClimb }) SkillTreeData.Buy(s, SkillTreeData.IdOf(m));
        Check("Not beyond the body's agility", !SkillTreeData.Buy(s, SkillTreeData.IdOf(Maneuver.TicTac)) && s.LastMessage.Contains("agility 10"), s.LastMessage);
    }

    private void RespecWindow()
    {
        var s = new SkillTreeState();
        SkillTreeData.Teach(s, "Fighter");
        foreach (string slot in new[] { "X", "Y", "B", "RB", "LB", "LT" }) SkillTreeData.Buy(s, "Fighter." + slot);
        int spent = 30 - s.Points, back = 0;
        while (SkillTreeData.RefundLast(s)) back++;
        Check("The last 5 can be taken back, the oldest is permanent", back == 5 && s.Owned.SetEquals(["Fighter.X"]) && s.Points == 29 && spent == 7, $"{back} back, {s.Points} points");
        SkillTreeData.Buy(s, "Fighter.Y");
        Check("A new one can be, the permanent one still not", SkillTreeData.RefundLast(s) && !SkillTreeData.RefundLast(s) && s.Owned.Contains("Fighter.X"));
    }

    private void Persistence()
    {
        string path = ProjectSettings.GlobalizePath("user://skill_tree_test.json");
        var s = new SkillTreeState();
        SkillTreeData.Teach(s, "Monk"); SkillTreeData.Buy(s, "Monk.X");
        SkillTreeData.Save(s, path);
        var loaded = SkillTreeData.Load(path);
        Check("Saved and loaded again", loaded.Points == 29 && loaded.Owned.SetEquals(s.Owned) && loaded.Taught.SetEquals(s.Taught) && loaded.History.Count == 1 && loaded.NextSeq == s.NextSeq);
        File.Delete(path);
    }

    private void Campaign()
    {
        var c = new CampaignSkills();
        Check("The campaign starts with nothing", c.State.Points == 0 && c.State.Owned.Count == 0);
        foreach (var ware in DelveIntro.Wares)
        {
            var got = new CampaignSkills();
            got.Hand(ware.Class);
            Check($"The {ware.Name} comes with its first steps", got.Skills.Count == 3 && got.Skills.All(k => k.Item1 == ware.Class), string.Join(", ", got.State.Owned.Select(id => SkillTreeData.Node(id).Name)));
        }
        Check("A milestone pays once", c.Reach("dealbreaker") != null && c.Reach("dealbreaker") == null && c.State.Points == 2);
        c = new();
        c.ReachedAlready("artifact");
        Check("A later part starts with what was earned before it", c.State.Points == 8, $"{c.State.Points}");
        c.ReachedAlready("escape");
        Check("14 points in chapter 1", c.State.Points == 14, $"{c.State.Points}");
    }

    private async Task Screen()
    {
        GetWindow().Size = new Vector2I(1600, 900);      // headless starts at 64 by 64
        await Frames(3);
        var tree = GD.Load<PackedScene>("res://demo/skilltree/skill_tree.tscn").Instantiate<SkillTreeScreen>();
        AddChild(tree);
        await Frames(6);
        float whole = tree.Zoom;
        Check("It opens on the whole tree", Mathf.IsEqualApprox(whole, tree.Furthest) && SkillTreeData.Nodes.All(n => new Rect2(Vector2.Zero, tree.Size).HasPoint(tree.OnScreen(n))), $"zoom {whole:0.00}");

        var node = SkillTreeData.Node("Fighter.Y");
        Vector2 at = tree.OnScreen(node);
        for (int i = 0; i < 12; i++) { Mouse(new InputEventMouseButton { ButtonIndex = MouseButton.WheelUp, Pressed = true, Position = at }); await Frames(1); }
        Check("The wheel zooms in on what is under it", tree.Zoom > whole * 4f && tree.OnScreen(node).DistanceTo(at) < 2f, $"zoom {tree.Zoom:0.00}, moved {tree.OnScreen(node).DistanceTo(at):0.0} px");
        Mouse(new InputEventMouseMotion { Position = at }); await Frames(2);
        Check("Pointing at it opens its tooltip", tree.Hovered == node.Id && tree.TooltipText.Contains("Heavy attack") && tree.TooltipText.Contains("Cost: 2"), tree.TooltipText.Replace("\n", " | "));

        Mouse(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at });
        Mouse(new InputEventMouseMotion { Position = at + new Vector2(80f, 0f), Relative = new Vector2(80f, 0f) });
        Mouse(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = at + new Vector2(80f, 0f) }); await Frames(1);
        Check("Dragging moves it", Mathf.Abs(tree.OnScreen(node).X - at.X - 80f) < 2f, $"{tree.OnScreen(node).X - at.X:0}");

        string without = "";
        foreach (var n in SkillTreeData.Nodes)
        {
            tree.Look(new Vector2(n.X, n.Y), 1f);
            Mouse(new InputEventMouseMotion { Position = tree.OnScreen(n) });
            await Frames(1);
            if (tree.Hovered != n.Id || !tree.TooltipText.StartsWith(n.Name) || tree.TooltipText.Contains('{')) without += $"{n.Id} ";
        }
        Check("Every node has a tooltip", without == "", without);

        for (int i = 0; i < 30; i++) Mouse(new InputEventMouseButton { ButtonIndex = MouseButton.WheelDown, Pressed = true, Position = at });
        Check("Out again as far as the whole tree, no further", Mathf.IsEqualApprox(tree.Zoom, tree.Furthest));
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 1f }); await Frames(30);
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 0f }); await Frames(2);
        Check("RT zooms in", tree.Zoom > tree.Furthest * 1.2f, $"{tree.Zoom:0.00}");
        string before = tree.Selected;
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.DpadRight, Pressed = true }); await Frames(2);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.DpadRight, Pressed = false }); await Frames(2);
        Check("D-pad goes to the next, with its tooltip", tree.Selected != before && tree.TooltipText.StartsWith(SkillTreeData.Node(tree.Selected).Name), $"{before} to {tree.Selected}");
        tree.QueueFree();
        await Frames(2);
    }

    private void Mouse(InputEventMouse e) { e.GlobalPosition = e.Position; GetViewport().PushInput(e, true); }

    private async Task InPlay()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        map.ProcessMode = ProcessModeEnum.Pausable;
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Steps(20);
        DelveIntro.Equip(player, DelveIntro.WareNamed("longsword"));
        var (classes, motor) = (player.Classes, player.Motor);
        var foe = player.MakeFoe("Fighter", player.GlobalPosition + new Vector3(1.6f, 0f, 0f), new EnemySquad(new EnemyTuning { Attack = false }), Mathf.Pi); await Steps(3);
        string last = "";
        classes.Striker.Started += st => last = st.Clip;
        // The specialized layout hears the class's own actions, the fighting one the shared buttons
        async Task<string> Swing(PadSlot slot)
        {
            string action = classes.Fighting ? PadLayout.ActionOf(slot) : classes.Kit.Actions.First(a => a.Slot == slot).Name;
            last = "";
            classes.Engage(foe.Combatant); await Steps(20);
            Input.ActionPress(action); await Steps(8); Input.ActionRelease(action); await Steps(6);
            await Steps(150);
            return last;
        }
        string probe = await Swing(PadSlot.Y);
        Check("In the training hall everything works", player.Learning == null && probe != "" && motor.Allows(Maneuver.Vault) && !classes.IsLocked(PadSlot.Y), $"kit {classes.Kit?.Definition.Name}, strike '{probe}', draws {classes.InCombat}, weapon {player.Weapons.Current}, learning {player.Learning != null}, locked {classes.IsLocked(PadSlot.Y)}");
        var hall = SkillTreeScreen.Open(player); await Frames(3);
        Check("Its tree shows everything open", hall.State.Open && GetTree().Paused);
        await Close(hall);
        Check("Closing it goes on with the game", !GetTree().Paused);

        player.Learning = new CampaignSkills();
        classes.Engage(null); await Steps(20);
        Check("In the campaign the first blow works", await Swing(PadSlot.X) != "");
        Check("One that isn't learned doesn't, and says so", await Swing(PadSlot.Y) == "" && classes.IsLocked(PadSlot.Y) && player.Pad.TextFor(PadSlot.Y) == ClassController.Unlearned, player.Pad.TextFor(PadSlot.Y));
        // Directional attack comes before all of it: it works with not one skill learned
        var known = classes.Learned;
        classes.Learned = new System.Collections.Generic.HashSet<(string, PadSlot)>();
        foreach (bool shared in new[] { false, true })
        {
            classes.UseFighting(shared);
            foe.GlobalPosition = player.GlobalPosition + player.GlobalBasis * new Vector3(0f, 0f, -1.6f);
            foe.Combatant.Health = foe.Combatant.MaxHealth;
            classes.Hold(classes.Carried.First());
            classes.Engage(foe.Combatant); await Steps(40);
            int swung = 0;
            Action<bool> count = _ => swung++;
            classes.Sword.Swung += count;
            string steer = shared ? PadLayout.ActionOf(PadSlot.LT) : ClassController.SteerAction, swing = shared ? PadLayout.ActionOf(PadSlot.X) : ClassController.SwingAction;
            Input.ActionPress(steer); Input.ActionPress("look_right"); await Steps(25);
            bool steers = classes.Sword.Steering;
            float side = classes.Sword.Spot.X;
            Input.ActionPress(swing); await Steps(6); Input.ActionRelease(swing); await Steps(50);
            Input.ActionRelease("look_right"); Input.ActionRelease(steer); await Steps(10);
            classes.Sword.Swung -= count;
            Check($"Directional attack is never locked, {(shared ? "fighting" : "specialized")} buttons", classes.SwordOut && steers && swung == 1, $"out {classes.SwordOut}, steers {steers} to {side:0.00}, {swung} swings, foe at {foe.Combatant.Health:0}");
        }
        classes.UseFighting(false);
        classes.Hold(null); await Steps(20);
        classes.Learned = known;
        Check("Nor do the parkour moves", Enum.GetValues<Maneuver>().All(m => !motor.Allows(m)));
        classes.UseFighting(true); await Steps(5);
        Check("The same in the fighting layout", classes.Fighting && await Swing(PadSlot.Y) == "" && await Swing(PadSlot.X) != "");
        player.Reach("dealbreaker");
        var tree = SkillTreeScreen.Open(player); await Frames(3);
        Check("The pause menu's tree has the points", tree.State.Points == 2 && tree.Selected == "Fighter.X", $"{tree.State.Points}");
        typeof(SkillTreeScreen).GetProperty("Selected").SetValue(tree, "Fighter.Y");
        tree.Buy();
        await Close(tree);
        Check("Bought, it works", player.Learning.State.Points == 0 && !classes.IsLocked(PadSlot.Y) && await Swing(PadSlot.Y) != "");
        player.Learning.ShowMoves(); player.Relearn();
        Check("The companion shows the moves the temple needs", new[] { Maneuver.Mantle, Maneuver.LedgeGrab, Maneuver.Vault, Maneuver.Slide, Maneuver.CatLeap }.All(motor.Allows) && !motor.Allows(Maneuver.PoleClimb) && motor.Row.Has(Maneuver.Vault) && !motor.Row.Has(Maneuver.WallRun));
        var other = player.MakeFoe("Boxer", player.GlobalPosition + new Vector3(8f, 0f, 0f), new EnemySquad(new EnemyTuning { Attack = false }), 0f); await Steps(3);
        Check("Enemies keep all of theirs", other.Classes.Learned == null && !other.Classes.IsLocked(PadSlot.Y));
        player.Learning = null;
        Check("After it everything is open again", motor.Allows(Maneuver.PoleClimb) && !classes.IsLocked(PadSlot.B));
        map.QueueFree();
        await Frames(3);
    }

    private async Task Close(SkillTreeScreen screen)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = true }); await Frames(3);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = false }); await Frames(4);
        if (IsInstanceValid(screen)) Check("Closed", false);
    }
}

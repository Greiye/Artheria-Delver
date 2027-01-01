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
        // Any road goes: everything hangs together, from the directional attack out
        var reached = new System.Collections.Generic.HashSet<string> { SkillTreeData.Core.Root.Id };
        var next = new System.Collections.Generic.Queue<NodeDef>([SkillTreeData.Core.Root]);
        while (next.TryDequeue(out var on)) foreach (var o in SkillTreeData.Beside(on)) if (reached.Add(o.Id)) next.Enqueue(o);
        Check("Every node can be reached from the middle", reached.Count == nodes.Length, string.Join(", ", nodes.Where(n => !reached.Contains(n.Id)).Take(8).Select(n => n.Id)));
        static Vector2 At(NodeDef n) => new(n.X, n.Y);
        var close = nodes.SelectMany((a, i) => nodes.Skip(i + 1).Where(b => At(a).DistanceTo(At(b)) < 46f).Select(b => $"{a.Id}/{b.Id}")).ToArray();
        Check("No two are on top of each other", close.Length == 0, $"{nodes.Length} nodes, {close.Length} too close. {string.Join(", ", close.Take(4))}");
        // Roads round the middle are arcs, so they are walked in small steps
        var through = SkillTreeData.Links.SelectMany(l =>
        {
            Vector2 a = At(l.From), b = At(l.To), m = l.Round is { } r ? new Vector2(r.X, r.Y) : default;
            float start = (a - m).Angle(), turn = Mathf.AngleDifference(start, (b - m).Angle()), far = a.DistanceTo(m);
            var steps = Enumerable.Range(0, 41).Select(i => l.Round == null ? a.Lerp(b, i / 40f) : m + Vector2.FromAngle(start + turn * i / 40f) * far).ToArray();
            return nodes.Where(n => n != l.From && n != l.To && steps.Any(p => p.DistanceTo(At(n)) < 20f)).Select(n => $"{l.From.Id}-{l.To.Id} by {n.Id}");
        }).ToArray();
        Check("No road runs through a node it isn't for", through.Length == 0, $"{SkillTreeData.Links.Length} roads, {through.Length} do. {string.Join(", ", through.Take(4))}");
        Check("What improves a skill is for one that is there, and of use", SkillTreeData.Gains.All(g => SkillTreeData.Node(g.For) is { IsSkill: true }) && SkillTreeData.Gains.Length > 300, $"{SkillTreeData.Gains.Length}");
        Check("Seven attributes, 12 of each", SkillTreeData.Attributes.Nodes.GroupBy(n => n.For).All(g => g.Count() == 12) && SkillTreeData.Attributes.Nodes.Length == 84);
        GD.Print($"      {SkillTreeData.Disciplines.Length} disciplines, {nodes.Count(n => n.IsSkill)} skills, {SkillTreeData.Gains.Length} gains, {nodes.Sum(n => n.Cost)} points for all of it");
    }

    // Buys the shortest way there, without a skill nobody has taught
    private static bool BuyTo(SkillTreeState s, string id)
    {
        var from = new System.Collections.Generic.Dictionary<string, NodeDef>();
        var next = new System.Collections.Generic.Queue<NodeDef>(SkillTreeData.Nodes.Where(s.Has));
        foreach (var n in next) from[n.Id] = null;
        while (next.TryDequeue(out var on))
            foreach (var o in SkillTreeData.Beside(on))
                if ((!o.IsSkill || s.Knows(SkillTreeData.Of(o)) && o.Agility <= s.Agility) && from.TryAdd(o.Id, on)) next.Enqueue(o);
        if (!from.ContainsKey(id)) return false;
        var way = new System.Collections.Generic.List<string>();
        for (var n = SkillTreeData.Node(id); n != null && !s.Has(n); n = from[n.Id]) way.Insert(0, n.Id);
        return way.All(n => SkillTreeData.Buy(s, n));
    }

    private void Rules()
    {
        var s = new SkillTreeState { Points = 4, Agility = 9 };
        Check("Refused before a trainer has taught it", !SkillTreeData.Buy(s, "Fighter.X") && s.LastMessage.Contains("sword master"), s.LastMessage);
        var weapons = SkillTreeData.Discipline("Rogue");
        Check("An unknown discipline is a silhouette, but not to the planner", !SkillTreeData.IsRevealed(s, weapons, false) && SkillTreeData.IsRevealed(s, weapons, true));
        Check("A lesson, and only once", SkillTreeData.Teach(s, "Fighter") && !SkillTreeData.Teach(s, "Fighter"));
        Check("Then its kin are known of", SkillTreeData.IsRevealed(s, weapons, false));
        Check("Not before the one it grows from", !SkillTreeData.Buy(s, "Fighter.Y") && s.LastMessage.Contains("beside"), s.LastMessage);
        Check("The trainer shows the first, wherever it stands", SkillTreeData.Buy(s, "Fighter.X") && s.Points == 3, $"{s.Points} left");
        Check("What is beside it is open then", SkillTreeData.Beside(SkillTreeData.Node("Fighter.X")).Where(n => !n.IsSkill).All(n => SkillTreeData.CanBuy(s, n, out _)));
        Check("And small ones round the middle, for everyone", SkillTreeData.Buy(new SkillTreeState { Points = 1 }, SkillTreeData.Beside(SkillTreeData.Core.Root).First().Id));
        Check("Not twice", !SkillTreeData.Buy(s, "Fighter.X"));
        s.Points = 0;
        Check("Not without the points", !SkillTreeData.Buy(s, SkillTreeData.Beside(SkillTreeData.Node("Fighter.X")).First(n => !n.IsSkill).Id) && s.LastMessage.StartsWith("Costs"), s.LastMessage);
        s.Points = 200;
        Check("Any connected road leads to the big one", BuyTo(s, "Fighter.Y"), s.LastMessage);
        SkillTreeData.Teach(s, "Parkour");
        SkillTreeData.Buy(s, SkillTreeData.IdOf(Maneuver.Vault));
        foreach (var n in SkillTreeData.Beside(SkillTreeData.Node(SkillTreeData.IdOf(Maneuver.TicTac)))) if (!n.IsSkill || n.Agility <= s.Agility) { BuyTo(s, n.Id); break; }
        Check("Not beyond the body's agility", !SkillTreeData.Buy(s, SkillTreeData.IdOf(Maneuver.TicTac)) && s.LastMessage.Contains("agility 10"), s.LastMessage);
    }

    private void RespecWindow()
    {
        var s = new SkillTreeState();
        SkillTreeData.Teach(s, "Fighter");
        SkillTreeData.Buy(s, "Fighter.X");
        string next = SkillTreeData.Beside(SkillTreeData.Node("Fighter.X")).First(n => !n.IsSkill).Id;
        while (s.Owned.Count < 6) SkillTreeData.Buy(s, SkillTreeData.Nodes.First(n => !n.IsSkill && SkillTreeData.CanBuy(s, n, out _)).Id);
        int spent = 100 - s.Points, back = 0;
        while (SkillTreeData.RefundLast(s)) back++;
        Check("The last 5 can be taken back, the oldest is permanent", back == 5 && s.Owned.SetEquals(["Fighter.X"]) && s.Points == 99 && spent == 6, $"{back} back, {s.Points} points");
        SkillTreeData.Buy(s, next);
        Check("A new one can be, the permanent one still not", SkillTreeData.RefundLast(s) && !SkillTreeData.RefundLast(s) && s.Owned.Contains("Fighter.X"));
    }

    private void Persistence()
    {
        string path = ProjectSettings.GlobalizePath("user://skill_tree_test.json");
        var s = new SkillTreeState();
        SkillTreeData.Teach(s, "Monk"); SkillTreeData.Buy(s, "Monk.X");
        SkillTreeData.Save(s, path);
        var loaded = SkillTreeData.Load(path);
        Check("Saved and loaded again", loaded.Points == 99 && loaded.Owned.SetEquals(s.Owned) && loaded.Taught.SetEquals(s.Taught) && loaded.History.Count == 1 && loaded.NextSeq == s.NextSeq);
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
            Check($"The {ware.Name} comes with its first steps", got.Skills.Count == (ware.Class == "Taekwondo" ? 4 : 3) && got.Skills.All(k => k.Item1 == ware.Class), string.Join(", ", got.State.Owned.Select(id => SkillTreeData.Node(id).Name)));
        }
        Check("A milestone pays once", c.Reach("dealbreaker") != null && c.Reach("dealbreaker") == null && c.State.Points == 8);
        c = new();
        c.ReachedAlready("artifact");
        Check("A later part starts with what was earned before it", c.State.Points == 34, $"{c.State.Points}");
        c.ReachedAlready("escape");
        Check("60 points in chapter 1", c.State.Points == 60, $"{c.State.Points}");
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
        Check("The wheel zooms in on what is under it", tree.Zoom > whole * 3f && tree.OnScreen(node).DistanceTo(at) < 2f, $"zoom {tree.Zoom:0.00}, moved {tree.OnScreen(node).DistanceTo(at):0.0} px");
        Mouse(new InputEventMouseMotion { Position = at }); await Frames(2);
        Check("Pointing at it opens its tooltip", tree.Hovered == node.Id && tree.TooltipText.Contains("Heavy attack") && tree.TooltipText.Contains("Cost: 2"), tree.TooltipText.Replace("\n", " | "));

        Mouse(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at });
        Mouse(new InputEventMouseMotion { Position = at + new Vector2(80f, 0f), Relative = new Vector2(80f, 0f) });
        Mouse(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Position = at + new Vector2(80f, 0f) }); await Frames(1);
        Check("Dragging moves it", Mathf.Abs(tree.OnScreen(node).X - at.X - 80f) < 2f, $"{tree.OnScreen(node).X - at.X:0}");

        string without = "";
        // Every skill, and one small one of each kind
        foreach (var n in SkillTreeData.Nodes.Where(n => n.IsSkill).Concat(SkillTreeData.Nodes.Where(n => !n.IsSkill).DistinctBy(n => n.Gain?.ToString() ?? n.For)))
        {
            tree.Look(new Vector2(n.X, n.Y), 1f);
            Mouse(new InputEventMouseMotion { Position = tree.OnScreen(n) });
            await Frames(1);
            if (tree.Hovered != n.Id || !tree.TooltipText.StartsWith(n.Name) || tree.TooltipText.Contains('{')) without += $"{n.Id} ";
        }
        Check("Every skill and every kind of small one has a tooltip", without == "", without);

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
        Check("The pause menu's tree has the points", tree.State.Points == 8 && tree.Selected == "Fighter.X", $"{tree.State.Points}");
        tree.State.Points = 30;
        BuyTo(tree.State, SkillTreeData.Beside(SkillTreeData.Node("Fighter.Y")).First(n => n.For == "Fighter.Y").Id);
        typeof(SkillTreeScreen).GetProperty("Selected").SetValue(tree, "Fighter.Y");
        tree.Buy();
        await Close(tree);
        Check("Bought, it works", !classes.IsLocked(PadSlot.Y) && await Swing(PadSlot.Y) != "");
        // What the small ones say is what happens
        var (self, plain) = (classes.Self, new CampaignSkills());
        foreach (var n in SkillTreeData.Gains.Where(g => g.For == "Fighter.Y" || g.For == SkillTreeData.IdOf(Maneuver.WallRun) || g.For == SkillTreeData.Core.Root.Id)) plain.State.Owned.Add(n.Id);
        async Task<(float Damage, float Force, float Stamina)> Heavy()
        {
            self.Stamina = self.FullStamina;
            float full = self.Stamina, least = full;
            HitInfo hit = null;
            void Saw(HitInfo h, HitResult r, float taken) => hit ??= h;
            foe.Combatant.Struck += Saw;
            foe.GlobalPosition = player.GlobalPosition + player.GlobalBasis * new Vector3(0f, 0f, -1.3f);
            classes.Engage(foe.Combatant); await Steps(20);
            string action = classes.Fighting ? PadLayout.ActionOf(PadSlot.Y) : classes.Kit.Actions.First(a => a.Slot == PadSlot.Y).Name;
            Input.ActionPress(action); await Steps(8); Input.ActionRelease(action);
            for (int i = 0; i < 150; i++) { await Steps(1); least = Mathf.Min(least, self.Stamina); }
            foe.Combatant.Struck -= Saw;
            return (hit?.Damage ?? 0f, hit?.Poise ?? 0f, full - least);
        }
        float strength = self.Stats.Strength, agility = motor.Agility.Whole;
        var had = player.Learning;
        player.Learning = new CampaignSkills();
        foreach (string id in new[] { "Fighter.X", "Fighter.Y" }) player.Learning.State.Owned.Add(id);
        player.Learning.Refresh(); player.Relearn();
        // A swing can miss, and then it says nothing
        async Task<(float Damage, float Force, float Stamina)> Landed()
        {
            var got = await Heavy();
            for (int i = 0; i < 4 && got.Damage == 0f; i++) got = await Heavy();
            return got;
        }
        await Landed();
        var before = await Landed();
        foreach (string id in plain.State.Owned) player.Learning.State.Owned.Add(id);
        player.Learning.Refresh(); player.Relearn();
        var after = await Landed();
        Check("3% more damage and force for 3% less stamina", before.Damage > 0f && Mathf.Abs(after.Damage / before.Damage - 1.03f) < 0.012f && Mathf.Abs(after.Force / before.Force - 1.03f) < 0.012f && Mathf.Abs(after.Stamina / before.Stamina - 0.97f) < 0.02f, $"{before} to {after}");
        Check("The rest of the class is as it was", self.Gains(("Fighter", PadSlot.X), Gain.Damage) == 0f && Mathf.IsEqualApprox(self.Gains(("Fighter", PadSlot.Y), Gain.Force), 0.03f));
        Check("So is the directional attack's, 6% with both", Mathf.IsEqualApprox(self.SteeredGain(Gain.Damage), 0.06f), $"{self.SteeredGain(Gain.Damage)}");
        Check("And a parkour move's", Mathf.IsEqualApprox(motor.Practice(Maneuver.WallRun), 0.06f) && motor.Practice(Maneuver.Vault) == 0f);
        foreach (string id in new[] { "Strength+1", "Strength+2", "Agility+1" }) player.Learning.State.Owned.Add(id);
        player.Learning.Refresh(); player.Relearn();
        Check("Attributes raise the body", self.Stats.Strength == strength + 2 && motor.Agility.Whole == agility + 1, $"strength {strength} to {self.Stats.Strength}, agility {agility} to {motor.Agility.Whole}");
        player.Learning = had;
        player.Learning.ShowMoves(); player.Relearn();
        Check("The companion shows the moves the temple needs", new[] { Maneuver.Mantle, Maneuver.LedgeGrab, Maneuver.Vault, Maneuver.Slide, Maneuver.CatLeap }.All(motor.Allows) && !motor.Allows(Maneuver.PoleClimb) && motor.Row.Has(Maneuver.Vault) && !motor.Row.Has(Maneuver.WallRun));
        var other = player.MakeFoe("Boxer", player.GlobalPosition + new Vector3(8f, 0f, 0f), new EnemySquad(new EnemyTuning { Attack = false }), 0f); await Steps(3);
        Check("Enemies keep all of theirs", other.Classes.Learned == null && !other.Classes.IsLocked(PadSlot.Y));
        player.Learning = null;
        Check("After it everything is open again", motor.Allows(Maneuver.PoleClimb) && !classes.IsLocked(PadSlot.B));
        Check("And nothing gained is left", self.Gains == null && motor.Practice == null && self.Stats.Strength == strength && motor.Agility.Whole == agility);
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

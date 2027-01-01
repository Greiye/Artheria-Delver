using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The training grounds as the game has them (DemoPlayer.YardRules): a class from the start, empty hands, weapons from the racks, and nobody to fight
// until they are called. Run: godot --headless --fixed-fps 60 --path . res://tests/yard_test.tscn (-- --only=weapons,foes)
public partial class YardTest : Node
{
    private static readonly string[] Only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..].Split(',');
    private DemoPlayer _player;
    private int _failures;
    private ClassController Classes => _player.Classes;

    public override async void _Ready()
    {
        ClassController.SharedControls = DemoPlayer.YardRules = true;
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(6);
        try
        {
            if (Wants("weapons")) await Weapons_();
            if (Wants("foes")) await Foes();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        foreach (string action in new[] { "a" }) Release();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static bool Wants(string part) => Only == null || Only.Contains(part);

    private async Task Weapons_()
    {
        Check("The Default Fighter is there from the start", Classes.Kit is FighterKit, $"{Classes.Kit?.Definition.Name}");
        Check("No Class is on no list", !DemoPlayer.PickNames.Contains("None") && DemoPlayer.PickNames.Contains("Gymnast") && _player.GetParent().GetNode<PauseMenu>("PauseMenu").ClassPicker.ItemCount == DemoPlayer.PickNames.Length, "");
        Check("Empty hands at the start", Classes.Carried.Count == 0 && _player.Weapons.Items.Count == 0 && _player.Bags.Count > 0, $"carried {Classes.Carried.Count}, {_player.Weapons.Items.Count}");

        var wrong = new List<string>();
        foreach (string name in DemoPlayer.FighterNames)
        {
            _player.UseClass(name);
            await Frames(3);
            var tool = DemoPlayer.ToolOf(Classes.Kit);
            string own = tool?.Id ?? Classes.Kit.SteersWith;
            Classes.TakeUp();
            await Frames(25);
            bool empty = !Classes.Sword.Drawn && _player.Weapons.Current == Weapon.None && Classes.Carried.Count == 0;
            if (!empty) wrong.Add($"{name} has a weapon from nowhere");
            if (tool != null && (Classes.Lacks == null || Classes.CanAct)) wrong.Add($"{name} can use its {tool.Name} without it");
            Axis(JoyAxis.TriggerLeft, 1f);
            await Frames(20);
            bool fists = Classes.BladeHeld && !Classes.Sword.Drawn;
            Axis(JoyAxis.TriggerLeft, 0f);
            await Frames(5);
            if (!fists && Classes.Kit is not (SorcererKit or TinkererKit { })) wrong.Add($"{name}: LT steers nothing with empty hands");
            Classes.StandDown();
            if (own == null) continue;
            // From the rack
            var spot = _player.GetParent().FindChild(own, true, false)?.GetNodeOrNull<Interactable>("Use");
            if (spot == null) { wrong.Add($"no {own} on a rack"); continue; }
            spot.Act();
            await Frames(4);
            if (!_player.Has(own) || Classes.Lacks != null) wrong.Add($"{name} took the {own} and still lacks {Classes.Lacks}");
            Classes.TakeUp();
            await Frames(30);
            if (tool != null && !Classes.CanAct) wrong.Add($"{name} can't act with the {own}");
            Classes.StandDown();
            spot.Act();
            await Frames(3);
            if (_player.Has(own)) wrong.Add($"the {own} doesn't go back");
            _player.Discard("light_pack");
        }
        Check("Every class starts with nothing and is whole again with its weapon from the rack", wrong.Count == 0, string.Join("; ", wrong));
        _player.UseClass("Fighter");
    }

    private async Task Foes()
    {
        int There() => _player.GetParent().FindChildren("*", "CharacterBody3D", true, false).OfType<CombatDummy>().Count(d => !d.IsQueuedForDeletion());
        Check("Nobody to fight at the start", There() == 0, $"{There()}");
        var stations = _player.GetParent().GetNode<TestStations>("Stations");
        foreach (var at in new[] { DemoPlayer.Arena, DemoPlayer.FoeArena, DemoPlayer.AllyArena, DemoPlayer.SwordYard }) { stations.Go(Array.FindIndex(TestStations.All, s => s.Position == at)); await Frames(4); }
        Check("Nor after going to where they fight", There() == 0, $"{There()}");
        var posts = _player.GetParent().FindChildren("*", "", true, false).OfType<SummonPost>().ToArray();
        foreach (var post in posts)
        {
            var use = post.GetNode<Interactable>("Use");
            use.Act();
            await Frames(4);
            int came = There();
            bool there = post.There();
            use.Act();
            await Frames(4);
            Check($"The button calls {post.What}, and sends them away", came > 0 && there && There() == 0, $"{came}, then {There()}");
        }
        posts[0].GetNode<Interactable>("Use").Act();
        await Frames(4);
        var one = _player.Dummies[0];
        one.Combatant.Suffer(9999f, null, true);
        await Frames(60);
        bool fell = !one.Combatant.IsAlive;
        await Frames(60 * 4);
        Check("Killed, they stay down and fade away", fell && (!IsInstanceValid(one) || one.IsQueuedForDeletion()), $"fell {fell}");
        _player.Enemies = false;
    }

    private void Axis(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });
    private void Release() { foreach (var axis in new[] { JoyAxis.TriggerLeft, JoyAxis.TriggerRight, JoyAxis.LeftX, JoyAxis.LeftY, JoyAxis.RightX, JoyAxis.RightY }) Axis(axis, 0f); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool good, string detail = "")
    {
        GD.Print($"{(good ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $": {detail}")}");
        if (!good) _failures++;
    }
}

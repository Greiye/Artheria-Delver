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
            if (Wants("buttons")) Buttons_();
            if (Wants("start")) await Start();
            if (Wants("moves")) await Moves();
            if (Wants("landing")) await Landing();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        foreach (string action in new[] { "a" }) Release();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static bool Wants(string part) => Only == null || Only.Contains(part);

    private void Buttons_()
    {
        foreach (bool pad in new[] { true, false })
        {
            var doubles = ButtonMap.Doubles(pad).ToArray();
            Check($"{(pad ? "Pad" : "Keys and mouse")}: no button does two things at once", doubles.Length == 0, string.Join(", ", doubles.Select(d => $"{d.Button}: {d.A} + {d.B}")));
        }
    }

    private async Task Press(JoyButton button, int frames, int after = 4)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true }); await Frames(frames);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false }); await Frames(after);
    }

    private async Task Start()
    {
        var menu = _player.GetParent().GetNode<PauseMenu>("PauseMenu");
        var view = _player.Camera.View;
        ProcessMode = ProcessModeEnum.Always;
        await Press(JoyButton.Start, 8);
        bool opened = menu.Visible;
        await Press(JoyButton.Start, 8);
        Check("Start tapped opens the menu, and again closes it", opened && !menu.Visible && _player.Camera.View == view);
        await Press(JoyButton.Start, 32);
        Check("Held it is the next view", !menu.Visible && _player.Camera.View != view && !_player.Camera.OverLeft, $"{view} to {_player.Camera.View}");
        view = _player.Camera.View;
        await Press(JoyButton.Start, 62, 40);
        Check("Held longer, the other shoulder, and no view or menu besides", !menu.Visible && _player.Camera.View == view && _player.Camera.OverLeft && _player.Camera.Arm.Position.X < -0.2f, $"{_player.Camera.View}, {_player.Camera.Arm.Position.X:0.00} m");
        await Press(JoyButton.Start, 62);
        await Press(JoyButton.Back, 4);
        var pack = GetTree().Root.FindChild("PackScreen", true, false) ?? _player.GetTree().GetNodesInGroup("none").FirstOrDefault();
        Check("Back opens the pack", GetTree().Paused, $"{pack?.Name}");
        await Press(JoyButton.B, 4, 8);
        Check("And B leaves it", !GetTree().Paused);
    }

    // Only Parkour and the Gymnast have parkour. Everybody still dodges in a fight
    private async Task Moves()
    {
        var wrong = new List<string>();
        foreach (string name in DemoPlayer.PickNames)
        {
            _player.UseClass(name);
            await Frames(3);
            bool has = new[] { Maneuver.Vault, Maneuver.WallRun, Maneuver.Slide, Maneuver.Dash, Maneuver.Mantle, Maneuver.Backflip }.Any(_player.Motor.Allows);
            if (has != name is "Parkour" or "Gymnast") wrong.Add($"{name} {(has ? "has" : "lacks")} parkour");
            if (Classes.Kit.NonCombat) continue;
            Classes.Engage(null);
            (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (new(20f, 0.05f, 28f), Vector3.Zero, Vector3.Zero);
            await Frames(40);
            foreach (bool held in new[] { false, true })
            {
                Vector3 from = _player.GlobalPosition;
                Axis(JoyAxis.LeftX, held ? 1f : -1f);
                await Frames(2);
                bool rolled = false;
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.RightShoulder, Pressed = true });
                for (int i = 0; i < 40; i++)
                {
                    if (i == (held ? 30 : 13)) Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.RightShoulder, Pressed = false });
                    if (i == 4) Axis(JoyAxis.LeftX, 0f);
                    await Frames(1);
                    rolled |= _player.Motor.IsRolling;
                }
                if (rolled != held || _player.GlobalPosition.DistanceTo(from) < 0.4f) wrong.Add($"{name}: RB for {(held ? 0.5f : 0.22f)} s {(rolled ? "rolled" : "stepped")} {_player.GlobalPosition.DistanceTo(from):0.00} m");
                await Frames(40);
            }
            Classes.StandDown();
        }
        Check("Parkour is for Parkour and the Gymnast, and everybody steps on 0.22 s of RB and rolls on 0.5 s", wrong.Count == 0, string.Join("; ", wrong));
    }

    private async Task Landing()
    {
        foreach (string name in new[] { "Parkour", "Gymnast", "Fighter" })
            foreach (float early in new[] { 0.05f, 0.18f, 0.4f, -1f })
            {
                _player.UseClass(name);
                Classes.Self.Restore();
                (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (new(20f, 6f, 28f), new(0f, 0f, -4f), Vector3.Zero);
                _player.Motor.CancelAll();
                float health = Classes.Self.Health, seen = 0f, speed = 0f;
                bool rolled = false, pressed = false;
                int after = 0;
                for (int i = 0; i < 120 && after < 25; i++)
                {
                    float vy = -_player.Velocity.Y, left = (-vy + Mathf.Sqrt(vy * vy + 19.6f * Mathf.Max(_player.GlobalPosition.Y - 0.02f, 0f))) / 9.8f;
                    if (early > 0f && !pressed && left <= early && vy > 1f) { pressed = true; Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = true }); }
                    Axis(JoyAxis.LeftY, -1f);
                    await Frames(1);
                    seen = Mathf.Max(seen, _player.Motor.LandingCue);
                    rolled |= _player.Motor.IsRolling;
                    if (_player.IsOnFloor() && i > 5) { after++; if (after == 12) speed = (_player.Velocity with { Y = 0f }).Length(); }
                }
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = false });
                Axis(JoyAxis.LeftY, 0f);
                await Frames(30);
                float lost = health - Classes.Self.Health;
                string what = $"{lost:0} lost, {(rolled ? "rolled" : "no roll")}, {speed:0.0} m/s after, cue {seen:0.00}";
                bool trained = name != "Fighter";
                if (!trained) { Check($"{name}, {(early < 0f ? "no press" : $"B {early} s before")}: no roll and no ring", !rolled && seen == 0f && lost > 3f, what); continue; }
                Check($"{name}, {(early < 0f ? "no press" : $"B {early} s before landing")}", early switch { 0.05f => rolled && lost == 0f && speed > 3.9f, 0.18f => rolled && lost is > 0f and < 8f, _ => !rolled && lost > 8f } && seen > 0f, what);
            }
    }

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

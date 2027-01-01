using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The rule every combat class keeps on a pad (ClassController.SharedControls): no button is a melee attack by itself, and the screen names none.
// Every button is pressed as every class, with weapons away and with one drawn, LT up. Only LT with RT strikes.
// Run: godot --headless --fixed-fps 60 --path . res://tests/button_rules_test.tscn (-- --class=Boxer,Fighter for only those)
public partial class ButtonRulesTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private static readonly (string Name, JoyButton? Button, JoyAxis Axis)[] Pressed =
    [
        ("X", JoyButton.X, 0), ("Y", JoyButton.Y, 0), ("B", JoyButton.B, 0), ("A", JoyButton.A, 0), ("L3", JoyButton.LeftStick, 0), ("RT", null, JoyAxis.TriggerRight),
    ];
    private static readonly string[] Holds = ["grab", "arm bar", "double leg"];
    private static readonly string[] Only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--class="))?[8..].Split(',');
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;
    private readonly List<string> _blows = [];

    private ClassController Classes => _player.Classes;

    public override async void _Ready()
    {
        ClassController.SharedControls = true;
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        (_player.UseFamiliarity, _player.Motor.ClumsyMovement, _player.BodyParts, _player.Enemies) = (false, false, false, false);
        foreach (var sword in new[] { Classes.Sword, Classes.Off, Classes.Limb, Classes.OffLimb }) sword.Swung += _ => _blows.Add($"steered {sword.Kind.Id}");
        Classes.Striker.Started += s => { if (s.Range < 4f && !s.Cry && s.Damage > 0f) _blows.Add($"{s.Clip ?? "blow"} {s.Damage:0}"); };      // from further off it is a shot or a throw
        try
        {
            foreach (string name in FightingLayout.Classes.Order().Where(n => Only == null || Only.Contains(n)))
            {
                await Each(name, false);
                await Each(name, true);
            }
            if (Only == null || Only.Contains("mixed")) await Mixed();
            if (Only == null || Only.Contains("first"))
            {
                var got = new List<string>();
                foreach (string name in new[] { "Fighter", "Rogue", "Staff Fighter", "Stick Fighter", "Trapper", "Boxer" })
                {
                    _player.UseClass(name);
                    _player.TakeFirstWeapon();
                    await Frames(10);
                    string kind = Classes.Kit.SteersWith;
                    string was = kind;
                    got.Add($"{name} {(kind == null ? "" : Classes.Carried.Exists(i => i.Id == kind) ? kind : $"no {kind} ({_player.PlaceOf(kind)?.Id ?? "not in the pack"})")}");
                    if (was != null) { _player.Discard(was); await Frames(3); }
                }
                Check("Each class that fights with a weapon starts with its own kind, from the pack", got.SequenceEqual(["Fighter sword", "Rogue daggers", "Staff Fighter staff", "Stick Fighter sticks", "Trapper axe", "Boxer "]), string.Join(", ", got) + $" pack {_player.HasPack}");
            }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Another class's skill on one of the four: the same rules, and LT still steers the body's own fists
    private (PadSlot Slot, string Skill)? _lent;
    private async Task Mixed()
    {
        _lent = (PadSlot.X, "Grappler.B");
        await Each("Boxer", false);
        await Ready("Boxer", false);
        string says = string.Join(", ", Classes.Skills.Select(Classes.SkillText));
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerLeft, AxisValue = 1f });
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.RightX, AxisValue = 1f });
        await Frames(40);
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 1f });
        await Frames(5);
        Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 0f });
        await Frames(50);
        Check("A Boxer with the Grappler's grab: it is on the wheel, and LT with RT still punches", says.Contains("Grab") && _blows.Count == 1 && _blows[0] == "steered gloves", $"'{says}', {string.Join('/', _blows)}");
        foreach (var axis in new[] { JoyAxis.TriggerLeft, JoyAxis.RightX }) Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = 0f });
        _lent = null;
        await Frames(10);
    }

    private async Task Wheel(int at, int count)
    {
        void LB(bool down) => Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.LeftShoulder, Pressed = down });
        void Stick(Vector2 to) { Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.RightX, AxisValue = to.X }); Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.RightY, AxisValue = to.Y }); }
        LB(true); await Frames(16);
        Stick(Vector2.Up.Rotated(Mathf.Tau * at / count)); await Frames(4);
        LB(false); await Frames(2);
        Stick(Vector2.Zero);
    }

    private async Task Each(string who, bool drawn)
    {
        var wrong = new List<string>();
        var named = new List<string>();
        foreach (var (name, button, axis) in Pressed)
        {
            await Ready(who, drawn);
            var slot = Enum.Parse<PadSlot>(name);
            // What the class's own sheet calls the buttons that strike: none of them may be on the screen
            var strikes = Enum.GetValues<PadSlot>().Where(s => ClassController.AlwaysStrikes(who, s)).Select(s => ((Classes.Kit as MixKit)?.Kits.First(k => k.Definition.Name == who) ?? Classes.Kit).TextFor(s)).Where(t => t != "").ToHashSet();
            string says = _player.Pad.TextFor(slot);
            bool punches = slot == PadSlot.RT && Classes.QuickHands;        // a boxer who is locked on, and nobody else
            if (!punches && strikes.Contains(says)) wrong.Add($"{name} says '{says}'");
            // A tap, and if that is nothing, held: some skills are the one and some the other
            bool acted = false;
            foreach (int held in new[] { 6, 30 })
            {
                string before = Seen();
                Push(true);
                for (int i = 0; i < held; i++) { await Frames(1); acted |= Seen() != before; }
                Push(false);
                for (int i = 0; i < 40; i++) { await Frames(1); acted |= Seen() != before; }
                if (acted || says == "") break;
            }
            void Push(bool down) { if (button is { } b) Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = b, Pressed = down }); else Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = down ? 1f : 0f }); }
            if (slot is PadSlot.X or PadSlot.Y or PadSlot.B && says != "") wrong.Add($"{name} says '{says}': skills are on the wheel");
            if (!drawn) named.Add($"{name} {says}");
            if (Holds.Any(h => says.Contains(h, StringComparison.OrdinalIgnoreCase))) _blows.Clear();      // a grab or a takedown is a skill
            if (punches && says != "") _blows.RemoveAll(b => b == "steered gloves");
            if (_blows.Count > 0) wrong.Add($"{name} ('{says}') strikes: {string.Join('/', _blows.Distinct())}");
            int inHand = (Classes.Sword.Drawn ? 1 : 0) + (Classes.HandTaken ? 1 : 0) + (_player.Weapons.IsRaised ? 1 : 0);
            if (inHand > 1) wrong.Add($"{name}: {inHand} things in the hands");
        }
        // LB: every skill of the wheel, picked with the right stick, and the last one again with a tap
        await Ready(who, drawn);
        int count = Classes.Skills.Count;
        for (int i = 0; i < count; i++)
        {
            await Ready(who, drawn);
            string says = Classes.SkillText(Classes.Skills[i]), before = Seen();
            bool acted = false;
            await Wheel(i, count);
            string picked = Classes.SkillText(Classes.LastSkill);
            for (int f = 0; f < 90; f++) { await Frames(1); acted |= Seen() != before; }
            if (!acted) wrong.Add($"skill '{says}' does nothing");
            if (picked != says && Classes.LastSkill != Classes.Skills[i]) wrong.Add($"the wheel gave '{picked}' for '{says}' ({i} of {count}, at {Classes.SkillPicked}, {Classes.SkillsOnLB}, {Classes.InCombat})");
            if (Holds.Any(h => says.Contains(h, StringComparison.OrdinalIgnoreCase))) _blows.Clear();      // a grab or a takedown is a skill
            if (_blows.Count > 0) wrong.Add($"skill '{says}' strikes: {string.Join('/', _blows.Distinct())}");
            int inHand = (Classes.Sword.Drawn ? 1 : 0) + (Classes.HandTaken ? 1 : 0) + (_player.Weapons.IsRaised ? 1 : 0);
            if (inHand > 1) wrong.Add($"skill '{says}': {inHand} things in the hands");
            if (!drawn) named.Add($"LB {says}");
        }
        if (!drawn) GD.Print($"      {who}: {string.Join(", ", named)}");
        Check($"{who}, {(drawn ? "weapon drawn" : "weapons away")}: no button strikes or says it does", wrong.Count == 0, string.Join("; ", wrong));
    }

    // In a fight, a step from someone to hit, who has just been dodged and stands at no wall
    private async Task Ready(string who, bool drawn)
    {
        _foe?.QueueFree();
        if (Classes.InCombat) Classes.StandDown();
        _player.UseClass(who);
        if (_lent is { } lent) { _player.Loadout.Put(lent.Slot, DemoPlayer.Skills.Value.First(k => k.Id == lent.Skill)); _player.UseLoadout(_player.Loadout); }
        _player.CarrySteered(WeaponFamiliarity.Sword);
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
        Classes.Self.Restore();
        _foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + new Vector3(0f, 0f, -1.3f), Rotation = new(0f, Mathf.Pi, 0f) };
        _player.GetParent().AddChild(_foe);
        await Frames(3);
        _player.Motor.CancelAll();
        for (int i = 0; i < 90 && !(Classes.InCombat && Classes.KitListens && _player.Motor.FreeToAct); i++) { Classes.Engage(_foe.Combatant); await Frames(1); }
        await Frames(10);
        if (drawn) { Classes.Hold(Classes.Carried[0]); await Frames(50); }
        await Frames(5);
        _blows.Clear();
    }

    // Anything a skill can be told by: where the player is and what the class, the body and the hands are up to
    private string Seen() => $"{_player.GlobalPosition:0.0} {Classes.Kit.Status} {Classes.Kit.Pose.Kind} {Classes.Striker.IsBusy} {Classes.Self.Guarding} {Classes.Self.Hidden} {Classes.Kit.Hold?.Victim != null} {_player.Weapons.IsRaised} {Classes.Kit.Prop} {Classes.Kit.Performing} {_player.Motor.FreeToAct} {_player.Motor.IsHandstanding} {_player.GetParent().GetChildCount()} {Classes.Notice} {Classes.Self.Stamina:0} {string.Join('/', FightingLayout.SkillSlots.Select(_player.Pad.TextFor))}";

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool ok, string seen = "")
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(seen == "" ? "" : $"   [{seen}]")}");
    }
}

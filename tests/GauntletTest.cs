using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// The stall's steel gauntlets: with LT held they stop an edge that meets a forearm, steered or not, and bare arms don't. Never a shot.
// Run: godot --headless --fixed-fps 60 --path . res://tests/gauntlet_test.tscn
public partial class GauntletTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;

    private Combatant Self => _player.Classes.Self;

    public override async void _Ready()
    {
        ClassController.SharedControls = true;
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        (_player.UseFamiliarity, _player.Motor.ClumsyMovement, _player.BodyParts, _player.Enemies) = (false, false, false, false);
        try { await Run(); } catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Run()
    {
        DelveIntro.Equip(_player, DelveIntro.WareNamed("gauntlets"));
        Check("They are worn", Self.Bracers && _player.Weapons.Skeleton.GetChildren().Count(c => c.Name.ToString().StartsWith("Gauntlet_")) == 12, "");
        var steel = new List<Vector2>();
        foreach (var from in new Vector2[] { new(1f, 0f), new(-1f, 0f), new(0f, 1f), Vector2.Zero })
        {
            Vector2 guard = new(-from.X, from.Y);
            Self.Bracers = true;
            bool met = await TheyCut(from, guard, true);
            Check($"Steel stops a sword from {from}", Self.Health >= Self.MaxHealth && met, $"{Self.MaxHealth - Self.Health} taken, met {met}");
            Self.Bracers = false;
            await TheyCut(from, guard, true);
            Check($"A bare arm doesn't, from {from}", Self.Health < Self.MaxHealth, $"{Self.Health}");
            Self.Bracers = true;
            await TheyCut(from, guard, false);
            Check($"Nor does steel that isn't held up, from {from}", Self.Health < Self.MaxHealth, $"{Self.Health}");
        }
        // Blows that nobody steers: an edge, and a shot
        foreach (var (what, hit, stops) in new (string, HitInfo, bool)[] { ("an axe", new HitInfo { Damage = 30f, Cuts = true }, true), ("a club", new HitInfo { Damage = 30f }, true), ("a shot", new HitInfo { Damage = 30f, Ranged = true }, false) })
            foreach (bool bracers in new[] { true, false })
            {
                await Ready();
                Self.Bracers = bracers;
                Hold(true, Vector2.Zero);
                await Frames(30);
                Self.Take(hit with { Source = _foe.Combatant, Direction = Vector3.Back });
                float took = Self.MaxHealth - Self.Health;
                Check($"{(bracers ? "Steel" : "A bare arm")} {(stops && bracers ? "takes most of" : "lets through")} {what}", stops && bracers ? took <= 30f * CombatRules.BlockedDamage + 0.5f : took > 15f, $"{took} of 30");
                Hold(false, Vector2.Zero);
            }
        DelveIntro.Equip(_player, DelveIntro.WareNamed("boots"));
        Check("Boots take their place", !Self.Bracers && _player.Weapons.Skeleton.GetChildren().All(c => !c.Name.ToString().StartsWith("Gauntlet_")) && _player.Weapons.Skeleton.GetChildren().Count(c => c.Name.ToString().StartsWith("Boot_")) == 4, "");
    }

    private async Task<bool> TheyCut(Vector2 from, Vector2 guard, bool held)
    {
        await Ready();
        bool met = false;
        void Heard(BladeMeeting kind, bool mine, Vector3 at) => met = true;
        Hold(held, guard);
        (_foe.Sword.Steering, _foe.Sword.Steer) = (true, from);
        await Frames(35);
        _foe.Sword.Met += Heard;
        _foe.Sword.Swing();
        for (int i = 0; i < 40 && _foe.Sword.State != SwordState.Swing; i++) await Frames(1);
        for (int i = 0; i < 60 && _foe.Sword.State == SwordState.Swing; i++) await Frames(1);
        _foe.Sword.Met -= Heard;
        Hold(false, Vector2.Zero);
        return met;
    }

    private async Task Ready()
    {
        _foe?.QueueFree();
        await Frames(3);
        _foe = new CombatDummy { Mode = DummyMode.Sword, Position = Open + Vector3.Forward * 1.35f, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        if (_foe.Drill != null) _foe.Drill.On = false;
        Self.Restore();
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
        await Frames(25);
    }

    private static void Hold(bool on, Vector2 stick)
    {
        Axis(JoyAxis.TriggerLeft, on ? 1f : 0f);
        Axis(JoyAxis.RightX, on ? stick.X : 0f);
        Axis(JoyAxis.RightY, on ? -stick.Y : 0f);
    }
    private static void Axis(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool ok, string detail)
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "ok  " : "FAIL")} {name}{(detail == "" ? "" : $": {detail}")}");
    }
}

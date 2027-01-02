using System;
using System.Threading.Tasks;
using Godot;
using ParkourWeapons;
using SpellOrbs;

// Spell orbs: mana, cone bounds, the wheel, darkness, dots that expire and the missile.
// Run: godot --headless --fixed-fps 60 --path . res://tests/spell_orb_test.tscn
public partial class SpellOrbTest : Node
{
    private DemoPlayer _player;
    private int _failures;
    private SpellOrbRig Orbs => _player.Orbs;

    public override async void _Ready()
    {
        GD.Seed(7);
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        await Frames(10);
        foreach (var orb in PackKind.Orbs) _player.Pocket(orb);
        try { Rules(); await Play(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Rules()
    {
        var mana = new OrbMana();
        Check("Mana pays for three sonar pings, not four", mana.Spend(OrbKind.Sonar) && mana.Spend(OrbKind.Sonar) && mana.Spend(OrbKind.Sonar) && !mana.Spend(OrbKind.Sonar), $"{mana.Now}");
        mana.Tick(1000f);
        Check("Regrowth stops at the most", mana.Now == OrbMana.Most, $"{mana.Now}");
        float widest = 0f;
        for (int i = 0; i <= 20; i++)
            for (int j = 0; j <= 20; j++)
                widest = Mathf.Max(widest, Mathf.RadToDeg(LidarCast.InCone(i / 20f, j / 20f).AngleTo(Vector3.Forward)));
        Check("Every ray is inside the cone", widest <= LidarCast.HalfAngle + 0.1f, $"{widest}");
    }

    private async Task Play()
    {
        await Pick(1);
        Check("LB held, RB turns the page, the stick picks the Sonar Orb", Orbs.Held == OrbKind.Sonar, $"{Orbs.Held}");
        Check("It is dark with an orb in hand", Orbs.Sonar.Visible && _player.Weapons.Current == Weapon.None, "");
        await Use();
        Check("Letting go of RT pings and costs mana", Orbs.Sonar.Radius > 0f && Orbs.Mana.Now < 75f, $"radius {Orbs.Sonar.Radius}, mana {Orbs.Mana.Now}");
        await Tap("grapple_throw");
        Check("A tap of LB holsters and the light comes back", Orbs.Held == OrbKind.None && !Orbs.Sonar.Visible, $"{Orbs.Held}");
        await Tap("grapple_throw");
        Check("Another tap draws it again", Orbs.Held == OrbKind.Sonar, $"{Orbs.Held}");
        await Tap("grapple_throw");
        await Pick(2);
        Check("The Lidar Orb is picked", Orbs.Held == OrbKind.Lidar, $"{Orbs.Held}");
        await Use();
        await Frames(15);
        int dots = Orbs.Lidar.Alive;
        Check("A burst leaves dots", dots > 100 && dots <= LidarCast.PerBurst, $"{dots}");
        var foe = new CombatDummy { Mode = DummyMode.Idle, Position = _player.GlobalPosition - _player.Camera.GlobalBasis.Z with { Y = 0f } * 6f };
        _player.GetParent().AddChild(foe);
        await Frames(10);
        await Use();
        await Frames(15);
        var mesh = Orbs.Lidar.Multimesh;
        int red = 0;
        for (int i = 0; i < mesh.VisibleInstanceCount; i++) if (mesh.GetInstanceColor(i).G < 0.2f) red++;
        Check("A foe's dots are red", red > 0, $"{red}");
        foe.QueueFree();
        await Frames((int)(LidarCast.Life * 60f) + 10);
        Check("Dots are gone after their life", Orbs.Lidar.Alive == 0, $"{Orbs.Lidar.Alive}");
        await Missile();
        Elsewhere();
    }

    private async Task Missile()
    {
        await Tap("grapple_throw");
        await Pick(3);
        Check("The Magic Missile Orb is picked, and it stays light", Orbs.Held == OrbKind.Missile && !Orbs.Sonar.Visible, $"{Orbs.Held}");
        // 12 degrees to the left, past where a straight shot would touch them
        Vector3 ahead = (-_player.Camera.GlobalBasis.Z with { Y = 0f }).Normalized();
        var foe = new CombatDummy { Mode = DummyMode.Idle, Position = _player.GlobalPosition + ahead.Rotated(Vector3.Up, Mathf.DegToRad(12f)) * 5.5f };
        _player.GetParent().AddChild(foe);
        await Frames(10);
        float health = foe.Combatant.Health, mana = Orbs.Mana.Now;
        await Use();
        Check("A cast costs its mana", Mathf.Abs(mana - Orbs.Mana.Now - MissileSpell.Magic.Mana) < 2f, $"{mana} to {Orbs.Mana.Now}");
        await Frames(60);
        Check("It bends to somebody beside the aim and hurts them", foe.Combatant.Health < health, $"{health} to {foe.Combatant.Health}");
        var wall = new StaticBody3D { Position = _player.GlobalPosition + ahead * 3f + Vector3.Up, CollisionLayer = 1 };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(6f, 5f, 0.3f) } });
        _player.GetParent().AddChild(wall);
        wall.LookAt(_player.GlobalPosition + Vector3.Up, Vector3.Up);
        await Frames(5);
        health = foe.Combatant.Health;
        await Use();
        await Frames(60);
        Check("A wall stops it", foe.Combatant.Health >= health, $"{health} to {foe.Combatant.Health}");
        wall.QueueFree();
        foe.QueueFree();
        while (Orbs.Mana.Spend(OrbKind.Missile)) { }
        int shots = 0;
        var fly = Orbs.Cast;
        Orbs.Cast = spell => { shots++; fly(spell); };
        await Use();
        Check("No mana, no missile", shots == 0, $"{shots}");
        // The classes that draw a weapon of their own as a fight begins
        var equip = typeof(DemoPlayer).GetMethod("EquipOrb", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        foreach (string name in new[] { "Fighter", "Rogue", "Gunslinger" })
        {
            _player.UseClass(name);
            await Frames(5);
            equip.Invoke(_player, [OrbKind.Missile]);
            typeof(ParkourClasses.ClassController).GetMethod("Draw", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(_player.Classes, []);
            Orbs.Mana.Tick(100f);
            shots = 0;
            await Use();
            await Frames(30);
            Check($"A {name} casts, and the orb stays in hand as the fight begins", shots == 1 && Orbs.Held == OrbKind.Missile && _player.Classes.InCombat, $"{shots} cast, holds {Orbs.Held}, {_player.Weapons.Current}");
        }
    }

    // A story or the open world on the same map, with the orb still in the pack
    private void Elsewhere()
    {
        bool rules = DemoPlayer.YardRules;
        DemoPlayer.YardRules = true;
        _player.LeaveYard();
        DemoPlayer.YardRules = rules;
        Check("Away from the training grounds the missile is put away", Orbs.Held == OrbKind.None && _player.Has("orb_missile"), $"{Orbs.Held}");
        var has = (System.Collections.Generic.IEnumerable<WeaponItem>)typeof(DemoPlayer).GetProperty("OrbsToHand", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(_player);
        string left = string.Join(", ", System.Linq.Enumerable.Select(has, i => i.Id));
        Check("It is not on the wheel there, and the other orbs still are", left == "orb_sonar, orb_lidar", left);
    }

    // The stick at the middle of a slot, clockwise from the top
    private async Task Pick(int slot)
    {
        Input.ActionPress("grapple_throw");
        await Frames(25);
        if (!_player.Wheel.Items[1]?.Id.StartsWith("orb") ?? true) await Tap(DemoPlayer.WheelPageAction);
        float turn = Mathf.Tau * slot / _player.Wheel.Items.Length;
        string way = Mathf.Cos(turn) > 0f ? "look_up" : "look_down";
        Input.ActionPress("look_right", Mathf.Sin(turn));
        Input.ActionPress(way, Mathf.Abs(Mathf.Cos(turn)));
        await Frames(5);
        Input.ActionRelease("look_right");
        Input.ActionRelease(way);
        Input.ActionRelease("grapple_throw");
        await Frames(5);
    }

    private async Task Use()
    {
        Input.ActionPress(DemoPlayer.UseOrbAction);
        await Frames(10);
        Input.ActionRelease(DemoPlayer.UseOrbAction);
        await Frames(3);
    }

    private async Task Tap(string action)
    {
        Input.ActionPress(action);
        await Frames(3);
        Input.ActionRelease(action);
        await Frames(5);
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string what, bool passed, string detail)
    {
        if (!passed) _failures++;
        GD.Print($"{(passed ? "PASS" : "FAIL")}  {what}  {detail}");
    }
}

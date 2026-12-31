using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// A Boxer's and a Taekwondo fighter's dodge from the same cuts of a sword, in the fighting layout, and how near the real blade comes.
// Run: godot --headless --fixed-fps 60 --path . res://tests/dodge_blade_test.tscn (-- table for every measurement)
public partial class DodgeBladeTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private static readonly (string Name, Vector2 From)[] Cuts = [("thrust", Vector2.Zero), ("overhead", new(0f, 1f)), ("flat, their right", new(1f, 0f)), ("flat, their left", new(-1f, 0f)),
        ("falling", new(0.7f, 0.7f)), ("falling, left", new(-0.7f, 0.7f)), ("rising", new(0.7f, -0.7f)), ("rising, left", new(-0.7f, -0.7f)), ("from below", new(0f, -1f))];
    private readonly string _step = PadLayout.ActionOf(PadSlot.RB);
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;
    private bool _table;
    private string _feetAt;
    private BoneAttachment3D _head;
    private readonly BoneAttachment3D[] _feet = new BoneAttachment3D[2];

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;

    private sealed record Seen(DodgeTry? Way, float Gap, float Planned, float Lost, float Moved, float Apart, Vector3 Off, bool Counter);

    public override async void _Ready()
    {
        _table = OS.GetCmdlineUserArgs().Contains("table");
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        _player.Motor.ClumsyMovement = false;
        _player.BodyParts = false;
        _player.Enemies = false;
        var skeleton = _player.Animator.Slip.GetSkeleton();
        skeleton.AddChild(_head = new BoneAttachment3D { BoneName = Enumerable.Range(0, skeleton.GetBoneCount()).Select(i => skeleton.GetBoneName(i)).First(b => b.EndsWith("Head")) });
        for (int f = 0; f < 2; f++) skeleton.AddChild(_feet[f] = new BoneAttachment3D { BoneName = Enumerable.Range(0, skeleton.GetBoneCount()).Select(i => skeleton.GetBoneName(i)).First(b => b.EndsWith(f == 0 ? "LeftFoot" : "RightFoot")) });
        try
        {
            var boxer = await Style("Boxer", 1.25f);
            var kicker = await Style("Taekwondo", 1.25f);
            Check("The Boxer lets it by within a hand's breadth", boxer.All(s => s.Gap < 0.2f) && boxer.Average(s => s.Gap) < 0.1f, $"{boxer.Average(s => s.Gap) * 100f:0} cm on average, {boxer.Max(s => s.Gap) * 100f:0} at most");
            Check("The Taekwondo fighter leaves it air", kicker.Average(s => s.Gap) > boxer.Average(s => s.Gap) + 0.08f, $"{kicker.Average(s => s.Gap) * 100f:0} cm on average");
            Check("The Boxer hardly leaves the spot", boxer.Average(s => s.Moved) < kicker.Average(s => s.Moved) * 0.5f, $"{boxer.Average(s => s.Moved):0.00} m against {kicker.Average(s => s.Moved):0.00}");
            Check("Slips what comes straight, goes under what comes flat", boxer[0].Way?.Shape == DodgeShape.Slip && boxer[1].Way?.Shape == DodgeShape.Slip && boxer[2].Way?.Shape == DodgeShape.Under && boxer[3].Way?.Shape == DodgeShape.Under, string.Join(", ", boxer.Select(s => s.Way?.Shape)));
            Check("And his counter is open each time", boxer.All(s => s.Counter), "");
            Check("The kicker ends up a kick away", kicker.All(s => s.Apart is > 1f and < 2.3f), string.Join(", ", kicker.Select(s => $"{s.Apart:0.0}")));
            await Sides();
            await Otherwise();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task<List<Seen>> Style(string name, float away)
    {
        _player.UseClass(name);
        Classes.UseFighting(true);
        var all = new List<Seen>();
        foreach (var (cut, from) in Cuts)
        {
            var seen = await Dodge(from, away, 4);
            all.Add(seen);
            if (_table) GD.Print($"      {name,-10}{cut,-18}{seen.Way?.Shape,-6} side {seen.Way?.Side,2} step {seen.Way?.Step:0.00} sink {seen.Way?.Lean.Sink:0.00} | planned {seen.Planned * 100f,4:0} cm, was {seen.Gap * 100f,4:0} cm | drawn head off: right {seen.Off.X * 100f:0} up {seen.Off.Y * 100f:0} ahead {seen.Off.Z * -100f:0} | feet up {_feetAt} | apart {seen.Apart:0.00}");
            Check($"{name}, {cut}: misses", seen.Way != null && seen.Gap > 0f && seen.Lost <= 0f && seen.Counter, $"{seen.Way?.Shape}, by {seen.Gap * 100f:0} cm, {seen.Lost} lost");
        }
        return all;
    }

    // One cut, the dodge pressed so many frames after it began, and the nearest the blade came to the body
    private async Task<Seen> Dodge(Vector2 from, float away, int after, string stick = null)
    {
        await Ready(away);
        float health = Self.Health, gap = 9f, furthest = 0f;
        Vector3 off = default;
        Vector3 start = _player.GlobalPosition;
        (_foe.Sword.Steering, _foe.Sword.Steer) = (true, from);
        await Frames(40);
        Vector3 Astray() => _head.GlobalPosition - Self.HeadAt;
        Vector3 before = Astray();
        _foe.Sword.Swing();
        await Frames(after);
        if (stick != null) Input.ActionPress(stick);
        if (after >= 0) Input.ActionPress(_step);
        await Frames(2);
        Input.ActionRelease(_step);
        var way = Classes.Dodging;
        float planned = Classes.DodgeClears;
        bool counter = false;
        for (int i = 0; i < 90 && _foe.Sword.IsBusy; i++)
        {
            await Frames(1);
            if (_foe.Sword.State == SwordState.Swing) gap = Mathf.Min(gap, Self.Clearance(_foe.Sword.On(0f), _foe.Sword.On(1f), Vector3.Zero, Self.HeadShift));
            if (Self.HeadShift.Length() > furthest) (furthest, off, _feetAt) = (Self.HeadShift.Length(), Astray() - before, string.Join("/", _feet.Select(f => $"{(f.GlobalPosition.Y - _player.GlobalPosition.Y) * 100f:0}")));
            counter |= Classes.Kit.Label(PadSlot.X).StartsWith("Counter") || Classes.Kit.Status.Contains("OPENING");
        }
        if (stick != null) Input.ActionRelease(stick);
        Vector3 moved = (_player.GlobalPosition - start) with { Y = 0f };
        return new(way, gap, planned, health - Self.Health, moved.Length(), _player.GlobalPosition.DistanceTo(_foe.GlobalPosition), off, counter);
    }

    private async Task Sides()
    {
        foreach (string name in new[] { "Boxer", "Taekwondo" })
        {
            _player.UseClass(name);
            Classes.UseFighting(true);
            var left = await Dodge(new(0f, 1f), 1.25f, 4, "left");
            var right = await Dodge(new(0f, 1f), 1.25f, 4, "right");
            Check($"{name}: the stick says which side", left.Way?.Side < 0f && right.Way?.Side > 0f && left.Lost + right.Lost <= 0f, $"{left.Way?.Side}, {right.Way?.Side}");
        }
    }

    private async Task Otherwise()
    {
        foreach (string name in new[] { "Boxer", "Taekwondo", "Karate" })
        {
            _player.UseClass(name);
            Classes.UseFighting(true);
            await Ready(1.25f);
            Vector3 start = _player.GlobalPosition;
            Input.ActionPress("left"); Input.ActionPress(_step); await Frames(2); Input.ActionRelease(_step);
            bool fitted = Classes.Dodging != null;
            await Frames(25); Input.ActionRelease("left");
            Check($"{name}: with nothing coming, the dodge from before", !fitted && _player.GlobalPosition.DistanceTo(start) > 0.3f, $"{_player.GlobalPosition.DistanceTo(start):0.00} m");
        }
        var karate = await Dodge(Vector2.Zero, 1.25f, 4);
        Check("Styles that have none of their own keep the old one", karate.Way == null, "");
        _player.UseClass("Boxer");
        Classes.UseFighting(true);
        var none = await Dodge(Vector2.Zero, 1.25f, -1);
        Check("Standing still it lands", none.Lost > 0f, $"{none.Lost}");
        Classes.UseFighting(false);
        await Ready(1.25f);
        await Frames(5);
        (_foe.Sword.Steering, _foe.Sword.Steer) = (true, Vector2.Zero);
        await Frames(40);
        _foe.Sword.Swing();
        await Frames(4);
        Input.ActionPress("lean_dodge"); Input.ActionPress("look_right"); await Frames(3);
        var way = Classes.Dodging;
        float health = Self.Health;
        await Frames(40);
        Input.ActionRelease("lean_dodge"); Input.ActionRelease("look_right");
        Check("The Boxer's own layout: RB and the right stick slip it too", way is { Shape: DodgeShape.Slip, Side: > 0f } && Self.Health >= health, $"{way?.Shape} {way?.Side}");
    }

    private async Task Ready(float away)
    {
        Classes.StandDown();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        _foe = new CombatDummy { Mode = DummyMode.Sword, Position = Open + Vector3.Forward * away, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        _foe.Drill.On = false;
        Self.Restore();
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        await Frames(5);
        if (Classes.Target == null) { Input.ActionPress("shared_lock"); await Frames(1); Input.ActionRelease("shared_lock"); }
        await Frames(25);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

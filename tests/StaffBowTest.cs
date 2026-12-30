using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;
using WeaponCrafting;
using Made = WeaponCrafting.Weapon;
using Slot = ParkourWeapons.Weapon;

// Run: godot --headless --fixed-fps 60 --path . res://tests/staff_bow_test.tscn
// Crafted staffs, long clubs and bows in fights: both hands, each move, the back, arrows, strings, and the pad
public partial class StaffBowTest : Node
{
    private static readonly Vector3 Open = new(54f, 0.1f, 34f);
    private DemoPlayer _player; private Node3D _scene; private CraftedWeapons _crafted; private int _bad;
    private readonly List<CombatDummy> _foes = [];
    private ParkourWeapons.ParkourWeapons Weapons => _player.Weapons;

    public override async void _Ready()
    {
        CraftedWeapons.Folder = "user://test_staff_bow"; Clear();
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>(); AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player"); GetTree().Root.Size = new Vector2I(1152, 648);
        await Frames(5);
        _player.Enemies = false; _player.BodyParts = false; _player.Motor.ClumsyMovement = false; _player.Camera.AimSway = false; _player.UseFamiliarity = false;
        _scene.AddChild(_crafted = new CraftedWeapons { Name = "CraftedWeapons", Player = _player });
        for (int i = 0; i < 3; i++) { var k = Weapons.Skeleton; string end = i == 0 ? "LeftHand" : i == 1 ? "RightHand" : "Spine2"; k.AddChild(_wrists[i] = new BoneAttachment3D { BoneName = Enumerable.Range(0, k.GetBoneCount()).Select(b => k.GetBoneName(b).ToString()).First(n => n.EndsWith(end)) }); }
        try { await Staffs(); await Clubs(); await Back(); await Shots(); await Arrows(); await Strings(); await Buttons(); await Ranger(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        Clear();
        GD.Print(_bad == 0 ? "ALL PASSED" : $"{_bad} FAILED"); GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private async Task Staffs()
    {
        var staff = Stick(1.7, 5, 0.016); var item = _crafted.Carry(staff); var heavy = _crafted.Carry(Stick(1.95, 6, 0.021));
        await Fresh(item); await Frames(40);
        Check("A staff takes both hands", item.Made.Long != null && item.Slot == Slot.Hammer && Gap(1) < 0.13f && Gap(0) < 0.13f, $"right {Gap(1):F2} m, left {Gap(0):F2} m from it");
        Check("Its ends are its own length apart", Mathf.Abs(item.Made.Long.Tip + item.Made.Long.Butt - 1.7f) < 0.02f, $"{item.Made.Long.Tip:F2} + {item.Made.Long.Butt:F2}");
        Check("A longer, thicker one is slower and reaches further", heavy.Made.Pace > item.Made.Pace && heavy.Made.Long.Tip > item.Made.Long.Tip + 0.05f && heavy.Made.Swing > item.Made.Swing, $"pace {item.Made.Pace:F2} and {heavy.Made.Pace:F2}, swing {item.Made.Swing:F0} and {heavy.Made.Swing:F0}");

        var seen = new List<string>(); int hits = staff.Hits;
        foreach (var (name, times) in new[] { ("Spin", 0.9f), ("Thrust", 1f), ("Sweep", 1.1f) })
        {
            await Frames(3); var foe = Foe(Vector3.Forward * 1.5f); await Frames(2);
            float worth = item.Made.Swing * times, held = 0f; await Tap("attack"); seen.Add(Weapons.Move?.Name);
            for (int i = 0; i < 90 && Weapons.Move != null; i++) { held = Mathf.Max(held, Gap(1)); await Frames(1); }
            Check($"{name}: hits for its share, and stays in the hand", seen[^1] == name && Mathf.Abs(100f - foe.Combatant.Health - worth) < 1.1f && held < 0.2f, $"{seen[^1]}, {100f - foe.Combatant.Health:F0} of {worth:F1}, {held:F2} m off");
            Gone();
        }
        Check("One wear for each", staff.Hits == hits + 3, $"{staff.Hits - hits}");

        async Task<float> Reach(string held)
        {
            for (float far = 1.2f; far < 3.2f; far += 0.1f)
            {
                await Fresh(item, false); var foe = Foe(Vector3.Forward * far); await Frames(20);
                if (held != null) Input.ActionPress(held); await Frames(2); await Tap("attack"); await Frames(70); if (held != null) Input.ActionRelease(held);
                bool hit = foe.Combatant.Health < 100f; Gone(); if (!hit) return far - 0.1f;
            }
            return 9f;
        }
        float thrust = await Reach("aim");
        Check("Aimed, it thrusts as far as it looks", thrust is > 1.8f and < 2.6f, $"{thrust:F1} m");

        _player.BodyParts = true; await Fresh(item); await Frames(20);
        var low = Foe(Vector3.Forward * 1.4f); await Tap("slide"); await Frames(25); await Tap("attack"); string move = Weapons.Move?.Name; await Frames(60);
        Check("Crouched, it sweeps the legs", _player.Motor.IsCrouching && move == "Sweep" && low.Combatant.LastHit is BodyZone.LeftLeg or BodyZone.RightLeg, $"{move}, {low.Combatant.LastHit}");
        _player.BodyParts = false; Gone(); await Fresh(item);

        // Two side by side
        var one = Foe(new(-0.7f, 0f, -1.3f)); var two = Foe(new(0.7f, 0f, -1.3f)); await Frames(20);
        for (int i = 0; i < 3; i++) { await Tap("attack"); await Frames(70); }
        Check("Its moves go round more than one", one.Combatant.Health < 100f && two.Combatant.Health < 100f, $"{one.Combatant.Health:F0}, {two.Combatant.Health:F0}");
        Gone(); var guard = Foe(Vector3.Forward * 1.5f, DummyMode.Guard); await Frames(10); await Tap("attack"); await Frames(60);
        Check("A guard still stops most of it", guard.Combatant.Health > 100f - item.Made.Swing * 0.9f * 0.5f, $"{guard.Combatant.Health:F0}"); Gone();
    }

    private async Task Clubs()
    {
        var club = Stick(1.05, 7, 0.018); var item = _crafted.Carry(club); await Fresh(item); await Frames(40);
        Check("A long club takes both hands", club.Form.Name == "long club" && Gap(1) < 0.13f && Gap(0) < 0.2f, $"{Gap(1):F2}, {Gap(0):F2} m");
        var foe = Foe(Vector3.Forward * 1.2f); await Frames(5); Input.ActionPress("aim"); await Frames(2); await Tap("attack"); string name = Weapons.Move?.Name; await Frames(80); Input.ActionRelease("aim");
        Check("Aimed, it is the two-handed swing", name == "Two-handed swing" && Mathf.Abs(100f - foe.Combatant.Health - item.Made.Swing * 1.25f) < 1.1f, $"{name}, {100f - foe.Combatant.Health:F0} of {item.Made.Swing * 1.25f:F1}"); Gone();
        var shortOne = _crafted.Carry(Stick(0.6, 8, 0.017));
        Check("A short one stays in one hand", shortOne.Made.Long == null);
        club.Handle.Crack = 0.99999; foe = Foe(Vector3.Forward * 1.2f); await Frames(5);
        for (int i = 0; i < 6 && !club.Snapped; i++) { foe.Combatant.Restore(); await Tap("attack"); await Frames(80); }
        Check("A cracked one snaps, and is worth less", club.Snapped && item.Made.Swing < 20f, $"{item.Made.Swing:F0}"); Gone();
    }

    private async Task Back()
    {
        var item = _crafted.Carried.Values.First(i => i.Id.StartsWith("staff#")); var bow = _crafted.Carry(new Bow("back", "ash", 1.45));
        foreach (var long_ in new[] { item, bow })
        {
            string what = long_ == bow ? "bow" : "staff";
            await Fresh(long_, false); await Frames(10);
            _player.GoTo(new(-3f, 0.1f, -19.6f), 0f, 14); await Frames(20);
            Input.ActionPress("forward"); await Frames(22); await Tap("jump"); for (int i = 0; i < 60 && !_player.Motor.IsHanging; i++) await Frames(1); Input.ActionRelease("forward");
            await Frames(25); var onBack = _player.FindChildren("OnBack", "MeshInstance3D", true, false).Cast<MeshInstance3D>().First();
            float behind = (_wrists[2].GlobalPosition - onBack.GlobalPosition).Dot(Weapons.Skeleton.GlobalBasis.Z.Normalized());
            Check($"Hanging, the {what} is on the back", _player.Motor.IsHanging && Weapons.OnBack && onBack.Visible && behind > 0.08f && !Weapons.Hands.RightHandBusy, $"hanging {_player.Motor.IsHanging}, {behind:F2} m behind");
            await Tap("attack"); await Frames(5); Check($"And stays there", Weapons.OnBack && Weapons.Move == null && Weapons.Drawn == 0f);
            await Tap("slide"); await Frames(70);
            Check($"Down again, the {what} is back in hand", !Weapons.OnBack && !onBack.Visible && Weapons.IsShown);
        }
        await Fresh(item); bool rolled = false; _player.Motor.TryDodgeRoll(Vector3.Forward, 3.5f);
        for (int i = 0; i < 60; i++) { rolled |= _player.Motor.IsRolling && Weapons.OnBack; await Frames(1); }
        Check("A roll puts it on the back for as long", rolled && !Weapons.OnBack);
    }

    private async Task Shots()
    {
        var bow = new Bow("full", "ash", 1.45); var item = _crafted.Carry(bow); var s = bow.Measure(); await Fresh(item);
        var foe = Foe(Vector3.Forward * 9f); await Frames(20); Weapons.AimOverride = foe.GlobalPosition + Vector3.Up * 1.15f;
        Input.ActionPress("aim"); int took = 0; while (Weapons.Drawn < 1f && took < 200) { await Frames(1); took++; }
        Check("Aiming draws it in its own time", Mathf.Abs(took / 60f - (float)s.DrawTime) < 0.08f, $"{took / 60f:F2} of {s.DrawTime:F2} s");
        await Frames(3); Check("The left hand has the string", Hand(0).DistanceTo(Hand(1)) > 0.5f && _player.FindChildren("Nocked", "MeshInstance3D", true, false).Cast<Node3D>().First().Visible, $"{Hand(0).DistanceTo(Hand(1)):F2} m apart");
        await Tap("attack"); await Frames(25); float full = 100f - foe.Combatant.Health;
        Check("A full draw does its damage", Mathf.Abs(full - (float)s.Full) < 1.1f && bow.Shots == 1 && _crafted.Quiver["broadhead"] == 11, $"{full:F0} of {s.Full:F1}, {bow.Shots} shots");
        Input.ActionRelease("aim"); await Frames(20); foe.Combatant.Restore();
        await Tap("attack"); await Frames(60); float quick = 100f - foe.Combatant.Health;
        Check("A tap is a quick shot", Mathf.Abs(quick - 8f) < 1.1f && bow.Shots == 2, $"{quick:F0}");
        Input.ActionPress("aim"); await Frames(30); Input.ActionRelease("aim"); await Frames(30);
        Check("Let down again, nothing is loosed", bow.Shots == 2 && Weapons.Drawn == 0f);
        foe.Combatant.Restore(); Input.ActionPress("attack"); await Frames(70); Input.ActionRelease("attack"); await Frames(25);
        Check("Held and let go, attack alone draws all the way", Mathf.Abs(100f - foe.Combatant.Health - (float)s.Full) < 1.1f, $"{100f - foe.Combatant.Health:F0}");

        // Crouched
        async Task<float> Low(double length)
        {
            await Fresh(_crafted.Carry(new Bow("low" + length, "ash", length))); await Tap("slide"); await Frames(25);
            Input.ActionPress("aim"); await Frames(100); float drawn = _player.Motor.IsCrouching ? Weapons.Drawn : -1f; Input.ActionRelease("aim"); await Tap("jump"); return drawn;
        }
        float small = await Low(1.0), large = await Low(1.7);
        Check("Crouched, only a short bow draws all the way", small == 1f && Mathf.Abs(large - MadeBow.Quick) < 0.01f, $"{small:F2}, {large:F2}");
        await Fresh(item); bool tired = false; Weapons.Tired += () => tired = true; Input.ActionPress("aim"); await Frames((int)((s.DrawTime + s.Hold) * 60) + 20);
        Check("Held too long, the string goes back", tired && Weapons.Drawn < 1f); Input.ActionRelease("aim"); await Frames(120);

        _player.BodyParts = true; var head = Foe(Vector3.Forward * 6f); await Frames(20); Weapons.AimOverride = head.GlobalPosition + Vector3.Up * 1.68f; Input.ActionPress("aim"); await Frames(70); await Tap("attack"); await Frames(20); Input.ActionRelease("aim");
        Check("An arrow hurts the part it hits", head.Combatant.LastHit == BodyZone.Head && 100f - head.Combatant.Health > s.Full + 3, $"{head.Combatant.LastHit}, {100f - head.Combatant.Health:F0}"); _player.BodyParts = false; Gone();
    }

    private async Task Arrows()
    {
        var item = _crafted.Bows.First(b => b.Key.Id == "full").Value;
        async Task<ArrowFlock.Arrow> Shoot(Vector3 at) { Weapons.AimOverride = at; Input.ActionPress("aim"); await Frames(70); await Tap("attack"); var a = _crafted.Arrows.All.LastOrDefault(); Input.ActionRelease("aim"); await Frames(30); return a; }
        _crafted.Arrows.Rng = new(11); await Fresh(item);
        var foe = Foe(Vector3.Forward * 5f); await Frames(20); ArrowFlock.Arrow stuck = null;
        for (int i = 0; i < 4 && stuck is not { Flying: false }; i++) { foe.Combatant.Restore(); stuck = await Shoot(foe.GlobalPosition + Vector3.Up * 1.2f); if (!_crafted.Arrows.All.Contains(stuck)) stuck = null; }
        Vector3 point = stuck == null ? default : stuck.Node.GlobalTransform * new Vector3(0, 0, -(float)BowMesh.ArrowLength);
        Check("A broadhead sticks in the body, on a bone", stuck?.Node.GetParent() is BoneAttachment3D && new Vector2(point.X - foe.GlobalPosition.X, point.Z - foe.GlobalPosition.Z).Length() < 0.2f, $"{stuck?.Node.GetParent()?.GetType().Name}, {point - foe.GlobalPosition}");
        int left = _crafted.Quiver["broadhead"]; _player.GlobalPosition = foe.GlobalPosition + Vector3.Back * 0.8f; await Frames(5);
        Check("It can't be pulled from someone still up", _crafted.Quiver["broadhead"] == left);
        foe.Combatant.Suffer(500f); await Frames(10); Check("From the fallen it can", _crafted.Quiver["broadhead"] == left + 1, $"{left} to {_crafted.Quiver["broadhead"]}"); Gone();

        // On the ground
        await Fresh(item); left = _crafted.Quiver["broadhead"]; var lying = await Shoot(Open + new Vector3(0f, -0.1f, -4f));
        Check("One that misses stands in the ground", lying is { Flying: false } && _crafted.Quiver["broadhead"] == left - 1);
        _player.GlobalPosition = lying.Node.GlobalPosition with { Y = 0.1f }; await Frames(5); Check("And is had back by walking over it", _crafted.Quiver["broadhead"] == left && !_crafted.Arrows.All.Contains(lying));

        await Fresh(item); Input.ActionPress("aim"); await Frames(10); await Tap("weapon_next"); await Frames(2);
        Check("Aiming, next weapon picks the other arrow", _crafted.Nocked.Id == "blunt" && Weapons.Item == item, _crafted.Nocked.Name); Input.ActionRelease("aim");
        foe = Foe(Vector3.Forward * 5f); await Frames(20); float poise = foe.Combatant.Poise; int blunt = _crafted.Quiver["blunt"];
        Weapons.AimOverride = foe.GlobalPosition + Vector3.Up * 1.2f; Input.ActionPress("aim"); await Frames(60); await Tap("attack"); float least = poise; for (int i = 0; i < 20; i++) { least = Mathf.Min(least, foe.Combatant.Poise); await Frames(1); }
        Input.ActionRelease("aim"); await Frames(60);
        Check("A blunt one knocks them off balance and doesn't stick", least < poise - 30f && _crafted.Quiver["blunt"] == blunt - 1 && _crafted.Arrows.All.All(a => a.Node.GetParent() is not BoneAttachment3D), $"{poise:F0} to {least:F0}");
        _crafted.Nock("broadhead"); Gone();
        var guard = Foe(Vector3.Forward * 5f, DummyMode.Guard); await Frames(20); await Shoot(guard.GlobalPosition + Vector3.Up * 1.2f); await Frames(40);
        Check("A guard turns an arrow", guard.Combatant.Health > 85f && _crafted.Arrows.All.All(a => a.Node.GetParent() is not BoneAttachment3D), $"{guard.Combatant.Health:F0}"); Gone();
        _crafted.Quiver["broadhead"] = 0; bool none = false; Weapons.CantShoot += noString => none = !noString; await Fresh(item, false); await Tap("attack"); await Frames(30);
        Check("With none left it says so", none); _player.GoTo(Open, 0f, 14); await Frames(3); Check("Starting over fills the quiver", _crafted.Quiver["broadhead"] == 12);
    }

    private async Task Strings()
    {
        var bow = new Bow("worn", "ash", 1.45) { Shots = 119 }; var item = _crafted.Carry(bow); await Fresh(item); bool noString = false; Weapons.CantShoot += s => noString = s;
        await Tap("attack"); await Frames(45); Check("The last shot wears the string through", bow.Broken);
        await Tap("attack"); await Frames(45); Check("Then it doesn't shoot", noString && bow.Shots == 120, $"{bow.Shots}");
        _player.UseFamiliarity = true; var fresh = _crafted.Bows.First(b => b.Key.Id == "full").Value; await Fresh(fresh); var foe = Foe(Vector3.Forward * 5f); await Frames(20);
        float before = _player.Familiarity.Xp.GetValueOrDefault(fresh.Id); Weapons.AimOverride = foe.GlobalPosition + Vector3.Up * 1.1f; Input.ActionPress("aim"); await Frames(20); float wide = Weapons.Spread; await Frames(100); float narrow = Weapons.Spread;
        await Tap("attack"); await Frames(20); Input.ActionRelease("aim");
        Check("The circle closes as it is drawn, and a hit teaches the hands", narrow < wide && _player.Familiarity.Xp.GetValueOrDefault(fresh.Id) > before, $"{wide:F1} to {narrow:F1} degrees, {before:F0} to {_player.Familiarity.Xp.GetValueOrDefault(fresh.Id):F0} XP");
        _player.UseFamiliarity = false; Gone();
    }

    private async Task Buttons()
    {
        async Task Pad(JoyButton b) { Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = b, Pressed = true }); await Frames(3); Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = b, Pressed = false }); await Frames(3); }
        void Pull(JoyAxis a, float v) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = a, AxisValue = v });
        async Task KeyTap(Key k) { foreach (bool on in new[] { true, false }) { Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = k, Pressed = on }); await Frames(3); } }
        await Fresh(null); await KeyTap(Key.Key5); Check("Key 5 takes the bow", Weapons.Current == Slot.Bow); await KeyTap(Key.Key5); Check("And puts it away", Weapons.Current == Slot.None);
        for (int i = 0; i < 20 && Weapons.Current != Slot.Bow; i++) await Pad(JoyButton.DpadRight); Check("D-pad right gets to it", Weapons.Current == Slot.Bow);
        var bow = _crafted.Bows.First(b => b.Value == Weapons.Item).Key; bow.Fit("string", "sinew"); int shots = bow.Shots; await Frames(20);
        Pull(JoyAxis.TriggerLeft, 1f); await Frames(80); float drawn = Weapons.Drawn; await Pad(JoyButton.DpadRight); bool blunt = _crafted.Nocked.Id == "blunt"; Pull(JoyAxis.TriggerRight, 1f); await Frames(3); Pull(JoyAxis.TriggerRight, 0f); Pull(JoyAxis.TriggerLeft, 0f); await Frames(10);
        Check("LT draws, D-pad right changes the arrow, RT looses", drawn > 0.3f && blunt && bow.Shots == shots + 1, $"{drawn:F2}, {_crafted.Nocked.Name}, {bow.Shots - shots}"); _crafted.Nock("broadhead");
        await Fresh(_crafted.Carried.Values.First(i => i.Id.StartsWith("staff#"))); await Frames(20); Pull(JoyAxis.TriggerRight, 1f); await Frames(3); string move = Weapons.Move?.Name; Pull(JoyAxis.TriggerRight, 0f); await Frames(70); Check("RT swings the staff", move != null, move);
    }

    private async Task Ranger()
    {
        await Fresh(null); foreach (var old in Weapons.Items.Where(i => i.Slot == Slot.Bow).ToArray()) Weapons.Items.Remove(old);
        _player.UseClass("Ranger"); Check("Without one, the Ranger has the class's bow", _player.Classes.Kit is RangerKit { Bow: null });
        var bow = new Bow("ranger", "hickory", 1.8); var item = _crafted.Carry(bow); var s = bow.Measure(); _player.UseClass("Ranger"); var kit = (RangerKit)_player.Classes.Kit;
        Check("A crafted one is the Ranger's from then on", kit.Bow == item);
        var foe = Foe(Vector3.Forward * 8f); await Frames(5); await Tap("shared_lock"); await Frames(10);
        Input.ActionPress("ranger_draw"); int took = 0; while (kit.Drawn < 1f && took < 200) { await Frames(1); took++; }
        await Tap("ranger_loose"); await Frames(30); Input.ActionRelease("ranger_draw");
        Check("It draws and hits with its own numbers", Mathf.Abs(took / 60f - (float)s.DrawTime) < 0.1f && Mathf.Abs(100f - foe.Combatant.Health - (float)s.Full) < 1.1f && bow.Shots == 1, $"{took / 60f:F2} of {s.DrawTime:F2} s, {100f - foe.Combatant.Health:F0} of {s.Full:F1}, {bow.Shots} shot");
        Check("And keeps the Ranger's four arrows", kit.Left(RangerKit.Arrow.Broadhead) == 11 && kit.Left(RangerKit.Arrow.Piton) == 6);
        bow.Shots = bow.String.Life; int left = kit.Left(RangerKit.Arrow.Broadhead); await Tap("ranger_loose"); await Frames(20); Check("A worn string stops the Ranger too", kit.Left(RangerKit.Arrow.Broadhead) == left);
        _player.UseClass("None"); Gone();
    }

    // --- helpers
    private static void Clear() { foreach (var e in new[] { WeaponBench.Ending, WeaponBench.BowEnding }) foreach (var f in WeaponBench.Newest(CraftedWeapons.Folder, 99, e)) DirAccess.RemoveAbsolute(f); }
    private static Made Stick(double length, int seed, double r) { var p = new Part(Blank.Billet, "ash", seed); p.Pull(length); Recipes.Round(p, r, p.Ends.lo, p.Ends.hi); return Made.Plain(p, () => "test" + seed, out _); }

    private async Task Fresh(WeaponItem item, bool settle = true)
    {
        Gone(); foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a);
        Weapons.AimOverride = null; Weapons.Draw(Slot.None); _crafted.Arrows.Clear();
        _player.Rotation = Vector3.Zero; _player.GlobalPosition = Open; _player.Velocity = Vector3.Zero; _player.Motor.CancelAll(); _player.Camera.ResetPitch(); _player.Classes.Self.Restore();
        if (item != null) Weapons.Draw(item);
        await Frames(settle ? 100 : 15);    // long enough for the moves to start from the first again
    }

    private CombatDummy Foe(Vector3 from, DummyMode mode = DummyMode.Idle) { var foe = new CombatDummy { Mode = mode, Position = Open + from, Rotation = new(0f, Mathf.Pi, 0f) }; _scene.AddChild(foe); _foes.Add(foe); return foe; }
    private void Gone() { foreach (var f in _foes) if (IsInstanceValid(f)) f.QueueFree(); _foes.Clear(); }

    // As it is drawn, with the arms moved: the skeleton itself only tells where the animation had them
    private readonly BoneAttachment3D[] _wrists = new BoneAttachment3D[3];
    private Vector3 Hand(int side) => _wrists[side].GlobalPosition;
    // From a wrist to the weapon's own line
    private float Gap(int side)
    {
        var mesh = _player.FindChildren("Made", "MeshInstance3D", true, false).Cast<Node3D>().First().GlobalTransform.Orthonormalized(); var both = Weapons.Long;
        return Hand(side) is var h ? h.DistanceTo(Geometry3D.GetClosestPointToSegment(h, mesh.Origin - mesh.Basis.Z * both.Tip, mesh.Origin + mesh.Basis.Z * both.Butt)) : 0f;
    }

    private void Check(string name, bool ok, string saw = "") { if (!ok) _bad++; GD.Print($"{(ok ? "PASS" : "FAIL")}  {name}{(saw == "" ? "" : $" ({saw})")}"); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(2); Input.ActionRelease(action); }
}

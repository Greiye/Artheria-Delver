using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The tutorials, played on the pad as the texts say: each step waits for its move and goes on when it is done. Every class's lesson is played through.
// Run: godot --headless --fixed-fps 60 --path . res://tests/tutorial_test.tscn (-- --only=texts,moving,parkour,climbing,weapons,Boxer)
public partial class TutorialTest : Node
{
    private static readonly string[] Only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..].Split(',');
    private DemoPlayer _player;
    private Tutorial _now;
    private int _failures;
    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;

    public override async void _Ready()
    {
        PauseMenu.OpensBook = false;    // this is about the menu the book keeps its options in
        ProcessMode = ProcessModeEnum.Always;
        ClassController.SharedControls = DemoPlayer.YardRules = true;
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        scene.ProcessMode = ProcessModeEnum.Pausable;
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(6);
        try
        {
            if (Wants("texts")) await Texts();
            foreach (var course in Tutorial.All.Where(c => Only == null || Only.Contains(c.Id)))
                await Play(course.Id, course.Id switch { "moving" => Moving(), "parkour" => Parkour(), "climbing" => Climbing(), "weapons" => WeaponLessons(), _ => ForClass(course.Id) });
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static bool Wants(string part) => Only == null || Only.Contains(part);

    // Read on the pad and on the keyboard: no button missing, no gap where a class has nothing to say
    private async Task Texts()
    {
        var wrong = new List<string>();
        foreach (var course in Tutorial.All)
        {
            await Open(course.Id);
            foreach (bool pad in new[] { true, false })
            {
                Input.ParseInputEvent(pad ? new InputEventJoypadButton { ButtonIndex = JoyButton.Paddle1, Pressed = true } : new InputEventKey { PhysicalKeycode = Key.F12, Pressed = true });
                await Frames(2);
                if (OS.GetCmdlineUserArgs().Contains("--say")) foreach (string t in _now.Texts) GD.Print($"{course.Id}: {t}");
                wrong.AddRange(_now.Texts.Where(t => t.Contains("not bound") || t.Contains('{') || t.Contains(": .") || t.Contains("  ") || t.Length > 420).Select(t => $"{course.Id}: {t}"));
            }
        }
        Check("Every step says what to press", wrong.Count == 0, string.Join("\n", wrong));
        Check("There is one for every class that fights", Tutorial.ClassCourses.Sum(t => t.Classes.Length) == SkillBook.Types.Take(5).Sum(t => t.Classes.Length));
    }

    private async Task Open(string course)
    {
        _now?.Free();
        Rest();
        _player.GetParent().AddChild(_now = new Tutorial { Name = "Tutorial", Player = _player, Teaches = course });
        await Frames(6);
    }

    private async Task Play(string course, Func<Task>[] acts)
    {
        await Open(course);
        string stuck = acts.Length == _now.Count ? "" : $"{_now.Count} steps, {acts.Length} tried; ";
        for (int n = 0; n < acts.Length && stuck == ""; n++)
        {
            await Frames(30);
            if (_now.Step != n || _now.Text == "Good") { stuck = $"step {n + 1} passes by itself"; break; }
            await acts[n]();
            Rest();
            if (!await Until(() => _now.Step > n, 110)) stuck = _now.Text.Replace("\n", " ");
        }
        Check($"{course}: each step waits, and doing it brings the next", stuck == "", stuck == "" ? $"{_now.Count} steps" : stuck);
        _now.Free();
        _now = null;
        if (GetTree().Paused) GetTree().Paused = false;
    }

    private Func<Task>[] Moving() =>
    [
        async () => { Axis(JoyAxis.LeftY, -1f); await Frames(70); Axis(JoyAxis.LeftY, 0f); Axis(JoyAxis.RightX, 1f); await Frames(40); },
        async () => { Axis(JoyAxis.LeftY, -1f); await Frames(10); await Tap(JoyButton.LeftStick, 4, 60); },
        async () => { await Frames(40); await Tap(JoyButton.Y, 4, 40); },
        async () => { await Frames(30); await Tap(JoyButton.RightShoulder, 4, 30); },
        async () => { await Frames(30); await Tap(JoyButton.RightShoulder, 50, 30); },
        async () => { await Tap(JoyButton.Start, 32, 10); await Tap(JoyButton.Start, 62, 10); },
    ];

    private Func<Task>[] Parkour() =>
    [
        async () => { Axis(JoyAxis.LeftY, -1f); for (int i = 0; i < 12 && !Motor.IsVaulting; i++) await Tap(JoyButton.Y, 3, 12); await Frames(30); },
        async () => { for (int i = 0; i < 2; i++) await Tap(JoyButton.DpadRight, 3, 10); },
        async () =>
        {
            Axis(JoyAxis.LeftY, -1f);
            for (int i = 0; i < 12 && !Motor.IsOnLedge && !Motor.IsMantling; i++) await Tap(JoyButton.Y, 4, 20);
            await Frames(90); Rest(); await Frames(60);
            (_player.GlobalPosition, _player.Rotation) = (new(20f, 0.05f, 34f), Vector3.Zero);
            Axis(JoyAxis.LeftY, -1f); await Frames(8); await Tap(JoyButton.LeftStick, 4, 50); await Tap(JoyButton.A, 6, 20);
        },
        async () => { Axis(JoyAxis.LeftY, -1f); await Frames(6); await Tap(JoyButton.LeftStick, 4, 20); await Tap(JoyButton.Y, 6, 60); },
        async () =>
        {
            Axis(JoyAxis.LeftY, -1f);
            await Until(() => Motor.IsLandingWindow, 200);
            await Tap(JoyButton.B, 4, 40);
        },
    ];

    private Func<Task>[] Climbing() =>
    [
        async () => { Axis(JoyAxis.LeftY, -1f); await Frames(20); for (int i = 0; i < 8 && !Motor.IsOnLedge; i++) await Tap(JoyButton.Y, 4, 30); },
        async () => { Axis(JoyAxis.LeftY, -1f); await Until(() => _player.GlobalPosition.X >= 2.1f, 120); await Tap(JoyButton.Y, 4, 4); await Until(() => Motor.IsOnBar, 120); await Frames(10); },
        async () => { Axis(JoyAxis.LeftY, -1f); await Frames(20); for (int i = 0; i < 6 && !Motor.IsLimbClimbing; i++) await Tap(JoyButton.Y, 4, 30); await Frames(60); Rest(); await Frames(20); Axis(JoyAxis.TriggerLeft, 1f); await Frames(20); },
        async () => { Axis(JoyAxis.LeftY, -1f); for (int i = 0; i < 6 && !Motor.IsLimbClimbing; i++) await Tap(JoyButton.Y, 4, 30); },
        async () => { Axis(JoyAxis.LeftY, -1f); await Tap(JoyButton.LeftStick, 4, 4); await Until(() => !_player.IsOnFloor(), 200); Axis(JoyAxis.TriggerRight, 1f); await Until(() => Motor.IsRopeSwinging, 60); },
        async () =>
        {
            Vector3 tower = RopeCourse.Origin + new Vector3(3f, 6.4f, 108.5f);
            for (int i = 0; i < 60 && Motor.PullTarget == null; i++)
            {
                Vector3 view = -_player.Camera.Camera.GlobalBasis.Z, want = (tower - _player.Camera.Camera.GlobalPosition).Normalized();
                _player.Camera.AddPitch((Mathf.Asin(want.Y) - Mathf.Asin(view.Y)) * 0.5f);
                _player.RotateY(new Vector3(view.X, 0f, view.Z).SignedAngleTo(new Vector3(want.X, 0f, want.Z), Vector3.Up) * 0.5f);
                await Frames(1);
            }
            Axis(JoyAxis.TriggerLeft, 1f); await Frames(10);
        },
    ];

    private Func<Task>[] WeaponLessons() =>
    [
        async () =>
        {
            var sword = GetTree().Root.FindChildren("*", "", true, false).OfType<Interactable>().Where(i => i.Prompt?.Invoke() is { } p && p.Contains("sword", StringComparison.OrdinalIgnoreCase)).MinBy(i => i.GlobalPosition.DistanceTo(_player.GlobalPosition));
            _player.GlobalPosition = new(sword.GlobalPosition.X + 1f, 0.05f, sword.GlobalPosition.Z);
            _player.Rotation = new(0f, Mathf.Pi / 2f, 0f);
            await Frames(20); await Tap(JoyButton.X, 4, 20);
        },
        async () => { await Face(); await Tap(JoyButton.RightStick, 4, 30); },
        async () => { await Blow(0f, false); await Blow(1f, false); await Blow(1f, true); },
        async () => { Axis(JoyAxis.TriggerLeft, 1f); await Frames(10); await Tap(JoyButton.LeftShoulder, 30, 30); },
        async () => { await Tap(JoyButton.Back, 4, 10); await Tap(JoyButton.B, 4, 10); },
        async () =>
        {
            for (int i = 0; i < 4 && _player.Weapons.Current != Weapon.Pistol; i++) await Tap(JoyButton.RightStick, 4, 30);
            Axis(JoyAxis.TriggerLeft, 1f); await Frames(20); Axis(JoyAxis.TriggerRight, 1f); await Frames(8); Axis(JoyAxis.TriggerRight, 0f); await Frames(20); Rest();
            await Frames(30); await Tap(JoyButton.B, 4, 20); 
        },
    ];

    private Func<Task>[] ForClass(string name)
    {
        var acts = new List<Func<Task>>
        {
            async () => { await Face(); await Tap(JoyButton.RightStick, 4, 30); },
            async () =>
            {
                bool own = Classes.AimsOwn, spells = name is "Wizard" or "Sorcerer";
                for (int i = 0; i < 10 && _now.Text != "Good"; i++)
                {
                    await Face(spells ? 3f : own ? 5f : name == "Rogue" ? 1f : i % 2 == 0 ? 1.3f : 1.7f);
                    if (spells) await Tap(JoyButton.LeftShoulder, 30, 120);
                    else if (own) { Axis(JoyAxis.TriggerLeft, 1f); await Frames(50); Axis(JoyAxis.TriggerRight, 1f); await Frames(30); Rest(); await Frames(50); }
                    else await Blow(i % 3 == 2 ? 0f : 1f, i % 2 == 1);
                }
            },
        };
        if (name is not ("Wizard" or "Sorcerer") && ClassController.SkillsOf(name).Any()) acts.Add(async () => { await Face(); await Tap(JoyButton.LeftShoulder, 30, 60); });
        acts.Add(async () => { if (!Classes.InCombat) await Tap(JoyButton.RightStick, 4, 30); await Frames(60); _player.Enemies = false; await Frames(30); for (int i = 0; i < 4 && _now.Text != "Good"; i++) { Axis(JoyAxis.LeftX, 1f); await Frames(3); await Tap(JoyButton.RightShoulder, 5, 40); Rest(); await Frames(30); } });
        return [.. acts];
    }

    // The nearest practice enemy this far ahead
    private async Task Face(float away = 1.5f)
    {
        var foe = GetTree().Root.FindChildren("*", "", true, false).OfType<CombatDummy>().Where(d => !d.IsQueuedForDeletion() && d.Combatant.IsAlive).MinBy(d => d.GlobalPosition.DistanceTo(_player.GlobalPosition));
        if (foe == null) { Check("There is a practice enemy", false); return; }
        _player.Rotation = Vector3.Zero;
        foe.GlobalPosition = _player.GlobalPosition + Vector3.Forward * away;
        await Frames(4);
    }

    private async Task Blow(float side, bool held)
    {
        Axis(JoyAxis.TriggerLeft, 1f); await Frames(16);
        Axis(JoyAxis.RightX, side); await Frames(16);
        Axis(JoyAxis.TriggerRight, 1f); await Frames(held ? 30 : 4); Axis(JoyAxis.TriggerRight, 0f);
        await Frames(50);
        Rest();
        await Frames(6);
    }

    private static void Axis(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });
    private static void Rest() { foreach (var axis in new[] { JoyAxis.LeftX, JoyAxis.LeftY, JoyAxis.RightX, JoyAxis.RightY, JoyAxis.TriggerLeft, JoyAxis.TriggerRight }) Axis(axis, 0f); }
    private async Task Tap(JoyButton button, int frames, int after)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true }); await Frames(frames);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false }); await Frames(after);
    }
    private async Task<bool> Until(Func<bool> done, int most) { for (int i = 0; i < most && !done(); i++) await Frames(1); return done(); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private void Check(string what, bool good, string detail = "") { GD.Print($"{(good ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $" ({detail})")}"); if (!good) _failures++; }
}

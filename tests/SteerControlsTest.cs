using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The controls every combat class shares (ClassController.SharedControls), on a pad: LT steers, RT strikes, RB is the feet, and nothing else hits.
// Run: godot --headless --fixed-fps 60 --path . res://tests/steer_controls_test.tscn (-- --class=Boxer,rest for only those)
public partial class SteerControlsTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private static readonly PadSlot[] Others = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.A, PadSlot.LB, PadSlot.L3];
    private static readonly JoyButton[] Rest = [JoyButton.RightStick, JoyButton.DpadUp, JoyButton.DpadRight, JoyButton.DpadLeft, JoyButton.DpadDown];
    private static readonly string[] Only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--class="))?[8..].Split(',');
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures, _swings, _thrusts;
    private readonly List<string> _strikes = [];
    private Sword _last;

    private ClassController Classes => _player.Classes;
    private Sword Mine => Classes.Sword;

    public override async void _Ready()
    {
        ClassController.SharedControls = true;
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        (_player.UseFamiliarity, _player.Motor.ClumsyMovement, _player.BodyParts, _player.Enemies) = (false, false, false, false);
        foreach (var sword in new[] { Mine, Classes.Off, Classes.Limb, Classes.OffLimb }) Hear(sword);
        Classes.Striker.Started += s => _strikes.Add($"{s.Clip ?? "blow"} {s.Damage:0}");
        try
        {
            foreach (string name in FightingLayout.Classes.Order().Where(n => Only == null || Only.Contains(n))) await Each(name);
            if (Only == null || Only.Contains("rest"))
            {
                foreach (var kind in SteeredWeapon.All) await Power(kind);
                foreach (string name in new[] { "Boxer", "Taekwondo" }) await Body(name);
                await Keys();
                await Still();
            }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Ready(string name, string weapon, bool draw)
    {
        LetGo();
        _foe?.QueueFree();
        _foe = null;
        if (Classes.InCombat) Classes.StandDown();
        _player.UseClass(name);
        _player.CarrySteered(weapon);
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
        Classes.Self.Restore();
        await Frames(3);
        if (draw) { Classes.Hold(Classes.Carried.Find(i => i.Id == weapon)); await Frames(50); }
        Forget();
    }
    private void Forget() { (_swings, _thrusts) = (0, 0); _strikes.Clear(); }

    private void Hear(Sword sword) => sword.Swung += thrust => { (_last, _swings) = (sword, _swings + 1); if (thrust) _thrusts++; };

    private async Task Each(string who)
    {
        // From weapons away. Those whose LT aims or casts have to draw a weapon first
        bool own = who is "Ranger" or "Gunslinger" or "Wizard" or "Sorcerer";
        await Ready(who, WeaponFamiliarity.Sword, own);
        string want = who switch { "Taekwondo" or "Capoeirista" => "leg", "Boxer" or "Karate" or "Monk" or "Brawler" or "Grappler" or "Jiu-Jitsu Fighter" or "Luchador" => "gloves", "Duelist" => WeaponFamiliarity.Foil, _ => WeaponFamiliarity.Sword };
        Axis(JoyAxis.TriggerLeft, 1f);
        Stick(1f, 0f);
        await Frames(50);
        bool body = want is "leg" or "gloves";
        Sword Held() => body ? Classes.Limb : Mine;
        bool Steers() => Classes.BladeHeld && Held() is { Drawn: true, Steering: true, Spot.X: > 0.8f };
        Check($"{who}: LT steers", Steers() && Held().Kind.Id == want, $"held {Classes.BladeHeld}, {Held().Kind.Id}, drawn {Held().Drawn}, steers {Held().Steering}, {Held().Spot:0.00}");

        // Every other button but RB, held to the right
        Vector3 at = _player.GlobalPosition;
        var lost = new List<string>();
        foreach (var button in Others.Select(o => PadLayout.For(o).Button).Concat(Rest))
        {
            Button(button, true); await Frames(5);
            Button(button, false); await Frames(8);
            if (_strikes.Count > 0 || _swings > 0 || !Steers() || Held().IsBusy || Classes.Self.Guarding || _player.GlobalPosition.DistanceTo(at) > 0.05f || Classes.Avoiding != Avoid.None)
                lost.Add($"{button} ({string.Join('/', _strikes)}, {_swings} swings, steers {Steers()}, {_player.GlobalPosition - at:0.00} m)");
            Forget();
        }
        Check($"{who}: no other button does anything", lost.Count == 0, string.Join(' ', lost));
        Check($"{who}: nor says it does", Others.All(s => Classes.SwordLabel(s) == "") && Classes.SwordLabel(PadSlot.RT).Contains("power"), Classes.SwordLabel(PadSlot.RT));

        await Pull(4, 75);
        Check($"{who}: RT strikes from the stick's side", _swings == 1 && _thrusts == 0 && !_last.Left && _last.From.X > 0.8f && !_last.Work.Strong && _strikes.Count == 0, $"{_swings} swings, {_thrusts} thrusts, {string.Join('/', _strikes)}");
        Stick(0f, 0f);
        await Frames(12);
        await Pull(4, 60);
        Check($"{who}: RT with the stick in the middle is straight", _swings == 2 && _thrusts == 1 && _strikes.Count == 0, $"{_swings} swings, {_thrusts} thrusts, {string.Join('/', _strikes)}");
        Stick(-1f, 0f);
        await Frames(25);
        await Pull(60, 75);
        Check($"{who}: RT kept down is a strong one, once", _swings == 3 && _last.Work.Strong && (body ? _last.Left : _last.From.X < -0.8f), $"{_swings} swings, strong {_last.Work.Strong}, left {_last.Left}");

        // The feet, while steering and not
        await Feet($"{who}, steering", true);
        LetGo();
        await Frames(30);
        await Feet(who, false);

        // No button strikes by itself, with what the class has in its hands
        if (Classes.SwordOut && who != "Duelist") { Classes.ToggleSword(); await Frames(30); }
        _foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + new Vector3(0f, 0f, -1.1f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _player.GetParent().AddChild(_foe);
        foreach (bool rt in new[] { false, true })
            foreach (var button in new[] { PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.LB, PadSlot.A, PadSlot.RT })
            {
                if (rt && button == PadSlot.RT) continue;
                if (!Classes.InCombat) Classes.Engage(null);
                Classes.Self.Restore(); _foe.Combatant.Restore();
                (_player.GlobalPosition, _player.Velocity, _player.Rotation, _foe.GlobalPosition) = (Open, Vector3.Zero, Vector3.Zero, Open + new Vector3(0f, 0f, -1.1f));
                await Frames(4);
                Forget();
                string says = Classes.FightText(button);
                if (rt) { Axis(JoyAxis.TriggerRight, 1f); await Frames(10); says = Classes.FightText(button); }
                if (button == PadSlot.RT) Axis(JoyAxis.TriggerRight, 1f); else Button(PadLayout.For(button).Button, true);
                await Frames(6);
                if (button == PadSlot.RT) Axis(JoyAxis.TriggerRight, 0f); else Button(PadLayout.For(button).Button, false);
                if (rt) Axis(JoyAxis.TriggerRight, 0f);
                await Frames(40);
                if (_strikes.Count + _swings > 0)
                    Check($"{who}: {(rt ? "RT + " : "")}{button} doesn't strike", Allowed.Any(a => a.Item1 == who && says.StartsWith(a.Item2)) || _strikes.All(s => s.EndsWith(" 0")), $"{says}: {string.Join(", ", _strikes)}, {_swings} swings");
                Classes.Kit.Hold?.Release();
                await Frames(30);
            }
        LetGo();
    }
    // Grabs, which go through the same striker
    private static readonly (string, string)[] Allowed = [("Brawler", "Grab"), ("Grappler", "Grab"), ("Grappler", "Command grab"), ("Jiu-Jitsu Fighter", "Grab"), ("Jiu-Jitsu Fighter", "Double leg"), ("Jiu-Jitsu Fighter", "Flying arm bar")];

    private async Task Feet(string who, bool steering)
    {
        async Task<(Vector3 Went, float Up, bool Rolled)> Press(float left, int held)
        {
            LetGo();
            await Frames(60);
            if (!Classes.InCombat) Classes.Engage(null);
            Classes.Self.Restore();
            (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
            if (steering) { Axis(JoyAxis.TriggerLeft, 1f); Stick(1f, 0f); }
            await Frames(20);
            Vector3 from = _player.GlobalPosition;
            Axis(JoyAxis.LeftX, left);
            await Frames(1);
            Button(PadLayout.For(PadSlot.RB).Button, true);
            float up = 0f;
            bool rolled = false;
            for (int i = 0; i < held + 50; i++)
            {
                if (i == held) Button(PadLayout.For(PadSlot.RB).Button, false);
                if (i == 20) Axis(JoyAxis.LeftX, 0f);
                await Frames(1);
                up = Mathf.Max(up, _player.GlobalPosition.Y - from.Y);
                rolled |= _player.Motor.IsRolling;
            }
            return (_player.GlobalPosition - from, up, rolled);
        }
        Forget();
        var step = await Press(-1f, 4);
        var roll = await Press(-1f, 40);
        var jump = await Press(0f, 4);
        bool stillSteers = !steering || Classes.BladeHeld;
        var power = await Press(0f, 50);
        Check($"{who}: RB steps, kept down it rolls", step.Went.X is < -0.5f and > -1.9f && !step.Rolled && step.Up < 0.1f && roll.Rolled && roll.Went.X < step.Went.X - 0.5f, $"{step.Went.X:0.00} m, rolled {step.Rolled}; {roll.Went.X:0.00} m, rolled {roll.Rolled}");
        Check($"{who}: RB standing still jumps, kept down higher", jump.Up is > 0.3f and < 2f && power.Up > jump.Up * 1.5f && stillSteers, $"{jump.Up:0.00} m, {power.Up:0.00} m");
    }

    // Hit with the same swing, short and long
    private async Task Power(SteeredWeapon kind)
    {
        async Task<(float Dealt, int Frames)> Hit(int held)
        {
            await Ready("Fighter", kind.Id, true);
            _foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + new Vector3(0f, 0f, -Mathf.Clamp(kind.Tip + 0.5f, 0.8f, 1.35f)), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
            _player.GetParent().AddChild(_foe);
            await Frames(10);
            Classes.Self.Stamina = Classes.Self.MostStamina;
            Axis(JoyAxis.TriggerLeft, 1f);
            Stick(1f, 0f);
            await Frames(30);
            float before = _foe.Combatant.Health;
            Axis(JoyAxis.TriggerRight, 1f);
            int took = 0;
            while (took < 150 && _foe.Combatant.Health >= before) { await Frames(1); if (++took == held) Axis(JoyAxis.TriggerRight, 0f); }
            return (before - _foe.Combatant.Health, took);
        }
        var tap = await Hit(4);
        var hold = await Hit(200);
        Check($"{kind.Name}: kept down it is slower and harder", tap.Dealt > 5f && hold.Dealt > tap.Dealt * 1.4f && hold.Dealt < tap.Dealt * 1.8f && hold.Frames > tap.Frames * 1.25f, $"{tap.Dealt:0.0} after {tap.Frames} frames, {hold.Dealt:0.0} after {hold.Frames}");
        LetGo();
    }

    // Each punch or kick there is, tapped and kept down, on somebody
    private async Task Body(string name)
    {
        foreach (var (x, up) in new[] { (0f, 0f), (1f, 0f), (-1f, 0f), (0.7f, -0.7f), (0f, 1f), (0f, -1f) })
        {
            async Task<(float Dealt, int Frames, string What)> Hit(int held)
            {
                await Ready(name, WeaponFamiliarity.Sword, false);
                _foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + new Vector3(0f, 0f, -1.1f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
                _player.GetParent().AddChild(_foe);
                Axis(JoyAxis.TriggerLeft, 1f);
                Stick(x, up);
                await Frames(40);
                string what = Classes.LimbStrike(Classes.LimbSpot);
                float before = _foe.Combatant.Health;
                Axis(JoyAxis.TriggerRight, 1f);
                int took = 0;
                while (took < 120 && _foe.Combatant.Health >= before) { await Frames(1); if (++took == held) Axis(JoyAxis.TriggerRight, 0f); }
                return (before - _foe.Combatant.Health, took, what);
            }
            var tap = await Hit(5);
            var hold = await Hit(200);
            bool strong = x != 0f || up != 0f;
            Check($"{name}: {tap.What} lands{(strong ? ", kept down slower and harder" : "")}", tap.Dealt > 2f && (!strong || (hold.Dealt > tap.Dealt * 1.3f && hold.Frames > tap.Frames + 5)), $"{tap.Dealt:0.0} after {tap.Frames} frames, {hold.Dealt:0.0} after {hold.Frames}");
        }
        LetGo();
    }

    // With a mouse the left button swings while the right one steers
    private async Task Keys()
    {
        await Ready("Fighter", WeaponFamiliarity.Sword, true);
        Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.F13, Pressed = true });
        void Mouse(MouseButton button, bool down) => Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = down });
        Mouse(MouseButton.Right, true);
        await Frames(10);
        Mouse(MouseButton.Left, true); await Frames(4); Mouse(MouseButton.Left, false);
        await Frames(60);
        Check("Mouse: the left button strikes while the right one steers", Mine.Steering && _swings == 1 && _strikes.Count == 0, $"steers {Mine.Steering}, {_swings} blows, {string.Join('/', _strikes)}");
        Mouse(MouseButton.Right, false);
        await Frames(5);
    }

    // Through the pad's own events, as a real one's come
    private static void Button(JoyButton button, bool down) => Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = down });
    private static void Axis(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });
    private static void Stick(float x, float up) { Axis(JoyAxis.RightX, x); Axis(JoyAxis.RightY, -up); }
    // At 30 frames a second too, a weapon held still is shown still
    private async Task Still()
    {
        await Ready("Fighter", WeaponFamiliarity.Sword, true);
        Axis(JoyAxis.TriggerLeft, 1f);
        Stick(1f, 0f);
        await Frames(60);
        foreach (var kind in SteeredWeapon.All)
        {
            Mine.Kind = kind;
            await Frames(30);
            Vector3 was = default;
            float most = 0f;
            for (int i = 0; i < 90; i++)
            {
                _player.SwordArms._Process(1.0 / 30.0);
                Vector3 now = _player.Weapons.Ik.Right.Target;
                if (i > 60) most = Mathf.Max(most, now.DistanceTo(was));
                was = now;
            }
            Check($"{kind.Name}: still in the hand at 30 frames a second", most < 0.005f, $"{most * 1000f:0.0} mm a frame");
        }
        LetGo();
    }

    private async Task Pull(int frames, int after) { Axis(JoyAxis.TriggerRight, 1f); await Frames(frames); Axis(JoyAxis.TriggerRight, 0f); await Frames(after); }
    private static void LetGo() { Stick(0f, 0f); Axis(JoyAxis.LeftX, 0f); Axis(JoyAxis.TriggerLeft, 0f); Axis(JoyAxis.TriggerRight, 0f); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool ok, string seen = "")
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}{(seen == "" ? "" : $"   [{seen}]")}");
    }
}

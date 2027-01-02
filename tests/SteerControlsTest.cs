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
            foreach (var kind in SteeredWeapon.All.Where(k => k.Pulls && (Only == null || Only.Contains("hauls")))) await Hauls(kind);
            if (Only == null || Only.Contains("quick")) await Quick();
            if (Only == null || Only.Contains("items")) { foreach (string name in new[] { "Fighter", "Boxer" }) await Throws(name); await Smokes(); await DPad(); }
            if (Only?.Contains("faces") == true) await Faces();
            if (Only?.Contains("turns") == true) await TurnsOver();
            if (Only?.Contains("kicks") == true) foreach (string name in new[] { "Karate", "Monk" }) await KicksBelow(name);
            if (Only?.Contains("skills") == true) await Practised();
            if (Only == null || Only.Contains("rest"))
            {
                foreach (var kind in SteeredWeapon.All) await Power(kind);
                foreach (string name in new[] { "Boxer", "Taekwondo" }) await Body(name);
                await Keys();
                await Still();
                await Faces();
                await TurnsOver();
                foreach (string name in new[] { "Karate", "Monk" }) await KicksBelow(name);
                await Practised();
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
        _player.Motor.CancelAll();      // on its feet, whatever the class before was in the middle of: the Capoeirista's last press is a handstand
        _player.UseClass(name);
        if (weapon != null) _player.CarrySteered(weapon); else _player.CarrySteered();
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

        // Every other button but RB, and LB, which throws (Throws), held to the right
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
        Check($"{who}: nor says it does", Others.All(s => Classes.SwordLabel(s) is var says && (says == "" || (s == PadSlot.LB && says.StartsWith("Hold: throw")))) && Classes.SwordLabel(PadSlot.RT).Contains("power"), Classes.SwordLabel(PadSlot.RT));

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
            _ducked = false;
            for (int i = 0; i < held + 50; i++)
            {
                if (i == held) Button(PadLayout.For(PadSlot.RB).Button, false);
                if (i == 20) Axis(JoyAxis.LeftX, 0f);
                await Frames(1);
                up = Mathf.Max(up, _player.GlobalPosition.Y - from.Y);
                rolled |= _player.Motor.IsRolling;
                _ducked |= Classes.Avoiding != Avoid.None;
            }
            return (_player.GlobalPosition - from, up, rolled);
        }
        Forget();
        var step = await Press(-1f, 4);
        var roll = await Press(-1f, 40);
        var duck = await Press(0f, 4);
        bool low = _ducked;
        var jump = await Press(0f, 14);
        bool stillSteers = !steering || Classes.BladeHeld;
        var power = await Press(0f, 50);
        Check($"{who}: RB steps, kept down it rolls", step.Went.X is < -0.5f and > -1.9f && !step.Rolled && step.Up < 0.1f && roll.Rolled && roll.Went.X < step.Went.X - 0.5f, $"{step.Went.X:0.00} m, rolled {step.Rolled}; {roll.Went.X:0.00} m, rolled {roll.Rolled}");
        Check($"{who}: RB standing still ducks, kept down it jumps, and longer higher", low && duck.Up < 0.1f && jump.Up is > 0.3f and < 2f && power.Up > jump.Up * 1.5f && stillSteers, $"ducks {low}, {duck.Up:0.00} m; {jump.Up:0.00} m, {power.Up:0.00} m");
    }
    private bool _ducked;

    // Hit with the same swing, short and long
    // A boxer locked on: the right stick and RT, with LT never touched. Quicker than out of the guard, and open meanwhile
    private async Task Quick()
    {
        async Task<(float Dealt, int Frames, float Taken, bool Strong, string Said)> Go(bool guard, float x, float y, int held, bool struck)
        {
            await Ready("Boxer", null, false);
            _foe = Foe(new(0f, 0f, -0.95f));
            await Frames(5);
            if (!guard) Classes.Engage(_foe.Combatant);
            Classes.Self.Restore();
            if (guard) Axis(JoyAxis.TriggerLeft, 1f);
            await Frames(20);
            Stick(x, y); await Frames(20);
            string said = Classes.FightText(PadSlot.RT);
            float before = _foe.Combatant.Health, mine = Classes.Self.Health;
            bool strong = false;
            Axis(JoyAxis.TriggerRight, 1f);
            int took = 0;
            while (took < 90 && _foe.Combatant.Health >= before)
            {
                await Frames(1);
                if (++took == held) Axis(JoyAxis.TriggerRight, 0f);
                if (struck && took == 4) Classes.Self.Take(new HitInfo { Source = _foe.Combatant, Damage = 20f, Direction = Vector3.Back });
                strong |= Classes.LimbPower >= 1f;
            }
            var result = (before - _foe.Combatant.Health, took, mine - Classes.Self.Health, strong, said);
            LetGo(); await Frames(30);
            return result;
        }
        var jab = await Go(false, 0f, 0f, 3, false);
        var quick = await Go(false, 1f, 0f, 3, false);
        var guarded = await Go(true, 1f, 0f, 3, false);
        Check("Boxer, locked on: RT alone is a jab or a cross, and a hook lands sooner than out of the guard and as hard", jab.Dealt > 2f && quick.Dealt > 2f && Mathf.Abs(quick.Dealt - guarded.Dealt) < 1.5f && quick.Frames < guarded.Frames, $"jab {jab.Dealt:0.0} after {jab.Frames}, {quick.Dealt:0.0} after {quick.Frames} frames, {guarded.Dealt:0.0} after {guarded.Frames}");
        var hook = await Go(false, 1f, 0f, 60, false);
        var hookHeld = await Go(true, 1f, 0f, 60, false);
        Check("The stick out to the right is a right hook, and kept down it is no stronger", hook.Said.Contains("Right hook") && hook.Dealt > 5f && !hook.Strong && hookHeld.Strong && hookHeld.Dealt > hook.Dealt * 1.3f, $"{hook.Said}: {hook.Dealt:0.0}, out of the guard {hookHeld.Dealt:0.0}");
        var hit = await Go(false, 1f, 0f, 3, true);
        await Ready("Boxer", null, false); _foe = Foe(new(0f, 0f, -0.95f)); await Frames(5); Classes.Engage(_foe.Combatant); Classes.Self.Restore(); await Frames(20);
        float had = Classes.Self.Health;
        Classes.Self.Take(new HitInfo { Source = _foe.Combatant, Damage = 20f, Direction = Vector3.Back });
        float plain = had - Classes.Self.Health;
        Check("Struck in the middle of one, it hurts 30% more", plain > 5f && Mathf.Abs(hit.Taken / plain - ClassController.QuickOpen) < 0.06f, $"{hit.Taken:0.0} and {plain:0.0}");
        Classes.Self.Restore(); Stick(1f, 0f); await Frames(20);
        var target = Classes.Target;
        Check("The stick turns neither the view nor to somebody else", target == _foe.Combatant && Mathf.Abs(Classes.Self.Facing.AngleTo(Vector3.Forward)) < 0.1f);
        LetGo(); await Frames(5);
    }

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

    private async Task Press(JoyButton button, int frames, int after = 4) { Button(button, true); await Frames(frames); Button(button, false); await Frames(after); }

    // LT + LB: aimed with the right stick, thrown when LB is let go, kept when LT is let go first
    private async Task Throws(string name)
    {
        await Ready(name, WeaponFamiliarity.Sword, name == "Fighter");
        var items = Classes.Items;
        items.Refill(); items.Index = 0;
        _foe = Foe(new(0f, 0f, -5f));
        var other = Foe(new(3.2f, 0f, -5f));
        Axis(JoyAxis.TriggerLeft, 1f); await Frames(30);
        Button(JoyButton.LeftShoulder, true); await Frames(20);
        Check($"{name}: LT + LB readies the net on whoever is faced", Classes.Throwing && Classes.Target == _foe.Combatant && Classes.ThrowsTo.DistanceTo(_foe.GlobalPosition) < 0.3f && items.Left[0] == Throwables.Most, $"{Classes.Throwing}, {Classes.ThrowsTo.DistanceTo(_foe.GlobalPosition):0.00} m off");
        float At() => (Classes.ThrowsTo - _player.GlobalPosition).Length();
        Stick(0f, 1f); await Frames(3); float far = At();
        Stick(0f, -1f); await Frames(3); float near = At();
        Stick(1f, 0f); await Frames(3); Vector3 right = Classes.ThrowsTo - _player.GlobalPosition;
        var spot = name == "Fighter" ? Mine.Steer : Classes.LimbSpot;
        Check($"{name}: up throws further, down nearer, right to the right, and the weapon stays put", far > 12f && near < 1.8f && right.X > 3f && spot == Vector2.Zero, $"{far:0.0} m, {near:0.0} m, {right.X:0.0} m aside, weapon at {spot}");
        Axis(JoyAxis.TriggerRight, 1f); await Frames(4); Axis(JoyAxis.TriggerRight, 0f); await Frames(4);
        Check($"{name}: RT does nothing meanwhile", !Mine.IsBusy && !Classes.LimbsBusy);
        Axis(JoyAxis.TriggerLeft, 0f); await Frames(4); Button(JoyButton.LeftShoulder, false); await Frames(30);
        Check($"{name}: LT let go first keeps it", !Classes.Throwing && items.Left[0] == Throwables.Most);
        Stick(0f, 0f); Axis(JoyAxis.TriggerLeft, 1f); await Frames(30);
        Button(JoyButton.LeftShoulder, true); await Frames(15); Button(JoyButton.LeftShoulder, false); await Frames(60);
        Check($"{name}: thrown, it holds them and nobody beside them", _foe.Combatant.Rooted > 1f && _foe.Combatant.Pace == 0f && other.Combatant.Rooted <= 0f && items.Left[0] == Throwables.Most - 1, $"held for {_foe.Combatant.Rooted:0.0} s more, {items.Left[0]} left");
        await Frames(190);
        Check($"{name}: and lets them go again", _foe.Combatant.Rooted <= 0f && _foe.Combatant.Health >= 99f);
        items.Left[0] = 0;
        Button(JoyButton.LeftShoulder, true); await Frames(10);
        Check($"{name}: with none left there is nothing to throw", !Classes.Throwing);
        Button(JoyButton.LeftShoulder, false); items.Refill(); other.QueueFree(); LetGo(); await Frames(5);
    }

    private async Task Smokes()
    {
        await Ready("Fighter", WeaponFamiliarity.Sword, true);
        Classes.Items.Refill(); Classes.Items.Index = 1;
        _foe = Foe(new(0f, 0f, -8f));
        await Frames(5);
        bool before = Classes.Striker.CanSee(_foe.Combatant);
        Axis(JoyAxis.TriggerLeft, 1f); await Frames(20);
        Stick(0f, -0.6f); await Frames(3);
        Button(JoyButton.LeftShoulder, true); await Frames(10); Button(JoyButton.LeftShoulder, false); await Frames(100);
        bool during = Classes.Striker.CanSee(_foe.Combatant);
        _foe.GlobalPosition = Open + new Vector3(0f, 0f, -1.3f);
        bool close = Classes.Striker.CanSee(_foe.Combatant);
        _foe.GlobalPosition = Open + new Vector3(0f, 0f, -8f);
        LetGo(); await Frames(460);
        Check("Nobody sees through the smoke, whoever is at arm's length is still seen, and it clears", before && !during && close && Classes.Striker.CanSee(_foe.Combatant) && Classes.Items.Left[1] == Throwables.Most - 1, $"{before}, {during}, {close}");

        // Somebody after the player loses them in it
        _foe.QueueFree(); _foe = null;
        var squad = new EnemySquad(new EnemyTuning());
        var hunter = _player.AddFoe("Ranger", Open + new Vector3(0f, 0f, -9f), squad);
        await Frames(60);
        bool hunts = hunter.Brain.Foe == Classes.Self && hunter.Brain.Fighting;
        SmokeCloud.Rise(_player.GetParent(), Open, 3.2f);
        bool lost = false;
        for (int i = 0; i < 120 && !lost; i++) { await Frames(1); lost = !hunter.Brain.Fighting; }
        Check("An enemy further off loses sight of whoever stands in it, and stops shooting", hunts && lost, $"after them {hunts}, lost them {lost}");
        hunter.QueueFree();
        await Frames(5);
    }

    // Left: tapped the other throwable, held a wheel. Down: tapped a video as ever, held the camera's wheel
    private async Task DPad()
    {
        await Ready("Fighter", WeaponFamiliarity.Sword, true);
        Classes.Items.Index = 0;
        await Press(JoyButton.DpadLeft, 4);
        int tapped = Classes.Items.Index;
        Button(JoyButton.DpadLeft, true); await Frames(25);
        bool open = _player.ItemWheel.IsOpen;
        Stick(0f, 1f); await Frames(5); Stick(0f, 0f); Button(JoyButton.DpadLeft, false); await Frames(4);
        Check("D-pad left: a tap is the next throwable, held it is a wheel", tapped == 1 && open && Classes.Items.Index == 0 && !_player.ItemWheel.IsOpen && !_player.Motor.IsRagdolling, $"{tapped}, open {open}, then {Classes.Items.Index}");

        float yaw = _player.Rotation.Y;
        Button(JoyButton.DpadDown, true); await Frames(25);
        open = _player.CaptureWheel.IsOpen;
        string[] names = _player.CaptureWheel.Names;
        Stick(0.7f, 0.7f); await Frames(10);
        string pick = names.Length > 0 ? names[_player.CaptureWheel.Index] : "";
        bool still = Mathf.Abs(Mathf.AngleDifference(yaw, _player.Rotation.Y)) < 0.01f;
        Stick(0f, 0f); await Frames(2);
        bool recording = _player.Capture.IsRecording;
        Stick(0f, 1f); await Frames(5); Stick(0f, 0f); Button(JoyButton.DpadDown, false); await Frames(4);
        Check("D-pad down held: photo, video and the rest, with the view still. Let go at the top it does nothing", open && pick == "Photo" && names.Contains("Record video") && names.Contains("Mark") && still && !recording && !_player.Capture.IsRecording && !_player.CaptureWheel.IsOpen, $"open {open}, {pick}, still {still}");
        Axis(JoyAxis.TriggerLeft, 1f); await Frames(10);
        Button(JoyButton.DpadDown, true); await Frames(25);
        Check("Not while LT steers", !_player.CaptureWheel.IsOpen);
        Button(JoyButton.DpadDown, false); LetGo(); await Frames(5);
        Check("Nor is a video started by that", !_player.Capture.IsRecording);
    }

    // Kept down, a whip and a chain bring whoever they catch nearer
    private async Task Hauls(SteeredWeapon kind)
    {
        float from = Mathf.Max(kind.Tip, kind.Far) + 0.1f;
        async Task<float> Left(int held)
        {
            await Ready("Fighter", kind.Id, true);
            _foe = Foe(new(0f, 0f, -from));
            Axis(JoyAxis.TriggerLeft, 1f); Stick(1f, 0f); await Frames(30);
            await Pull(held, 100);
            float away = _foe.GlobalPosition.DistanceTo(_player.GlobalPosition);
            return _foe.Combatant.Health < 100f ? away : -away;
        }
        float tap = Mathf.Abs(await Left(4)), hold = await Left(70);
        Check($"{kind.Name}: a power swing brings them nearer, a plain one doesn't", tap > from - 0.02f && hold > 0f && hold < from - 0.3f, $"from {from:0.00} m: {tap:0.00} m, {hold:0.00} m");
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
    private CombatDummy Foe(Vector3 at) { var foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + at, Rotation = new(0f, Mathf.Pi, 0f) }; _player.GetParent().AddChild(foe); return foe; }
    private float Off(Node3D foe) => Mathf.RadToDeg((-_player.GlobalBasis.Z).AngleTo(((foe.GlobalPosition - _player.GlobalPosition) with { Y = 0f }).Normalized()));

    // The stick has the weapon, so LT finds somebody to face
    private async Task Faces()
    {
        await Ready("Fighter", WeaponFamiliarity.Sword, false);
        Axis(JoyAxis.TriggerLeft, 1f); await Frames(40);
        float yaw = _player.Rotation.Y;
        Axis(JoyAxis.LeftX, 1f); await Frames(30); Axis(JoyAxis.LeftX, 0f);
        Check("With nobody near, the left stick turns whoever steers", Mathf.Abs(Mathf.AngleDifference(yaw, _player.Rotation.Y)) > 0.5f, $"{Mathf.RadToDeg(Mathf.AngleDifference(yaw, _player.Rotation.Y)):0} degrees");
        LetGo(); await Frames(30);
        (_player.GlobalPosition, _player.Rotation) = (Open, Vector3.Zero);
        var near = Foe(new(1.6f, 0f, 0.4f)); var far = Foe(new(-3f, 0f, 0f));
        await Frames(10);
        Axis(JoyAxis.TriggerLeft, 1f); await Frames(50);
        Check("LT faces the nearest", Classes.Target == near.Combatant && Off(near) < 5f, $"{Off(near):0} degrees off");
        near.GlobalPosition = Open + new Vector3(0f, 0f, 1.6f); await Frames(50);
        Check("And goes on facing them as they go round", Off(near) < 5f, $"{Off(near):0} degrees off");
        near.Combatant.Take(new HitInfo { Source = Classes.Self, Damage = 999f, Unblockable = true, Direction = Vector3.Back }); await Frames(60);
        Check("Then the next one", Classes.Target == far.Combatant && Off(far) < 5f, $"{Off(far):0} degrees off");
        Axis(JoyAxis.TriggerLeft, 0f); await Frames(10);
        Check("Let go of, the view is the player's again", Classes.Target == null && Classes.InCombat);
        near.QueueFree(); far.QueueFree();
        LetGo(); await Frames(5);
    }

    // Steered round in a circle it has to lie the other way at the top and the bottom, and is turned over there instead of jumping
    private async Task TurnsOver()
    {
        await Ready("Fighter", WeaponFamiliarity.Sword, true);
        Axis(JoyAxis.TriggerLeft, 1f); Stick(1f, 0f); await Frames(60);
        Vector3 Tip() => Mine.Pose.Origin - Mine.Pose.Basis.Z * Mine.Kind.Tip;
        Vector3 was = Tip(), moved = Vector3.Zero;
        float fastest = 0f, jolt = 0f;
        for (int i = 0; i < 480; i++)
        {
            var at = Vector2.FromAngle(i / 240f * Mathf.Tau) * 0.95f;
            Stick(at.X, at.Y); await Frames(1);
            Vector3 step = Tip() - was;
            was = Tip();
            (fastest, jolt, moved) = (Mathf.Max(fastest, step.Length() * 60f), i > 2 ? Mathf.Max(jolt, (step - moved).Length() * 1000f) : 0f, step);
        }
        Check("A slow circle turns the blade over without a jolt", jolt < 60f, $"tip at most {fastest:0.0} m/s, {jolt:0} mm between two steps");
        LetGo(); await Frames(5);
    }

    private async Task KicksBelow(string name)
    {
        await Ready(name, WeaponFamiliarity.Sword, false);
        var named = new List<string>();
        void Hear(string what) => named.Add(what);
        Classes.LimbStruck += Hear;
        Axis(JoyAxis.TriggerLeft, 1f); await Frames(40);
        foreach (var (at, leg) in new[] { (new Vector2(0f, -1f), true), (new(0.7f, -0.7f), true), (new(-0.7f, -0.7f), true), (new(1f, 0f), false), (Vector2.Zero, false), (new(0f, 1f), false) })
        {
            _foe?.QueueFree(); await Frames(3); (_player.GlobalPosition, _player.Rotation) = (Open, Vector3.Zero); _foe = Foe(new(0f, 0f, -1.15f));
            Stick(at.X, at.Y); await Frames(30);
            int before = named.Count;
            float health = _foe.Combatant.Health;
            await Pull(4, 60);
            Stick(0f, 0f); await Frames(50);            // nobody stands on one leg for long
            Check($"{name}: stick at {at} {(leg ? "kicks" : "punches")}", named.Count == before + 1 && (named[^1].Contains("kick") || named[^1].Contains("oundhouse")) == leg && _foe.Combatant.Health < health, $"{(named.Count > before ? named[^1] : "nothing")}, {health - _foe.Combatant.Health:0} damage, {_foe.GlobalPosition.DistanceTo(_player.GlobalPosition):0.00} m, {Off(_foe):0} degrees off, clean {Classes.LimbOn(at.X < 0f).Clean:0.00}, target {Classes.Target == _foe.Combatant}");
        }
        Classes.LimbStruck -= Hear;
        LetGo(); await Frames(20);
    }

    // What the skill tree has for the old striking buttons is of these blows
    private async Task Practised()
    {
        foreach (string name in new[] { "Fighter", "Boxer" })
        {
            await Ready(name, WeaponFamiliarity.Sword, name == "Fighter");
            async Task<float> Hit(bool held, bool straight)
            {
                _foe?.QueueFree(); await Frames(3); (_player.GlobalPosition, _player.Rotation) = (Open, Vector3.Zero); _foe = Foe(new(0f, 0f, -1.1f));
                Axis(JoyAxis.TriggerLeft, 1f); Stick(straight ? 0f : 1f, 0f); await Frames(50);
                float health = _foe.Combatant.Health;
                await Pull(held ? 60 : 4, 70);
                return health - _foe.Combatant.Health;
            }
            float swing = await Hit(false, false), power = await Hit(true, false), thrust = await Hit(false, true);
            Classes.Self.Gains = (skill, gain) => gain == Gain.Damage && skill.Class == name ? skill.Home switch { PadSlot.X => 0.5f, PadSlot.Y => 1f, _ => 0f } : 0f;
            float swing2 = await Hit(false, false), power2 = await Hit(true, false), thrust2 = await Hit(false, true);
            Classes.Self.Gains = null;
            Check($"{name}: what was learned for X goes to the swing, for Y to the power swing", swing2 > swing * 1.3f && power2 > power * 1.6f && Mathf.Abs(thrust2 - thrust) < thrust * 0.15f, $"swing {swing:0} to {swing2:0}, power {power:0} to {power2:0}, thrust {thrust:0} to {thrust2:0}");
        }
        LetGo();
    }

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

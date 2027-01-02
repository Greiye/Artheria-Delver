using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The fighting layout: each class's shared buttons do what its own buttons do in the specialized one, and a tap of D-pad up changes over.
// Run: godot --headless --fixed-fps 60 --path . res://tests/fighting_layout_test.tscn (-- Monk Bard for only those)
public partial class FightingLayoutTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;
    private readonly List<string> _strikes = new();

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private ParkourMotor Motor => _player.Motor;
    private static string Of(PadSlot slot) => PadLayout.ActionOf(slot);

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = _player.UseFamiliarity = Motor.ClumsyMovement = false;
        Wounds.Roll = () => 0.95f;
        TaekwondoKit.SteeredKicks = false;      // its own buttons are the fixed kicks then
        Classes.Striker.Started += s => _strikes.Add($"{s.Clip}/{s.Damage:0.#}/{s.Range:0.##}");
        var only = OS.GetCmdlineUserArgs();
        try
        {
            foreach (string name in FightingLayout.Classes.Where(n => only.Length == 0 || only.Contains(n))) await EveryButton(name);
            if (only.Length == 0 || only.Contains("rest"))
            {
                WhoHasOne();
                await Switch();
                await Dodging();
                await NewMoves();
                await Beaten();
                await Holding();
                await Aiming();
                await Boxing();
                await Others();
            }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // What came of one press, in the fighting layout and with the class's own buttons
    private async Task EveryButton(string name)
    {
        var layout = FightingLayout.Of(name);
        var wrong = new List<string>();
        int count = 0;
        foreach (var (slot, move, skill) in layout.Plain.Select(p => (p.Key, p.Value, false)).Concat(layout.Skills.Select(p => (p.Key, p.Value, true))))
        {
            count++;
            string where = skill ? $"RT+{slot}" : $"{slot}";
            await Stand(name, true);
            if (skill) { Input.ActionPress(Of(PadSlot.RT)); await Frames(3); if (_strikes.Count > 0) wrong.Add($"{where}: RT alone strikes"); }
            string text = _player.Pad.TextFor(slot);
            string shared = await Press(name == "Gunslinger" && slot == PadSlot.LT ? [Of(slot), "gunslinger_aim"] : [Of(slot)]);     // the pistol listens to its own action, on the same button
            if (text == "") wrong.Add($"{where}: no words");
            if (shared == "") wrong.Add($"{where} ({text}): nothing happens");
            if (name == "Boxer")     // its own way is the right stick
            {
                if (!shared.Contains(slot switch { PadSlot.X => "box_jab", PadSlot.Y => "box_cross", PadSlot.B => "box_hook", PadSlot.LT => "guard", _ => "reach_in" })) wrong.Add($"{where} ({text}): {shared}");
                continue;
            }
            if (move.Pick >= 0 || move.Own != OwnMove.None) { GD.Print($"      {name} {where} \"{text}\": {shared}"); continue; }
            await Stand(name, false);
            if (move.Power) { foreach (string action in Own(PadSlot.RT)) Input.ActionPress(action); await Frames(3); }
            string own = await Press(Own(move.Home.Value));
            foreach (string action in Own(PadSlot.RT)) Input.ActionRelease(action);
            GD.Print($"      {name} {where} \"{text}\": {shared}");
            if (name == "Cartomancer") (shared, own) = (shared.Split(' ', ',')[0], own.Split(' ', ',')[0]);     // no two hands are alike
            if (shared != own) wrong.Add($"{where} ({text}): '{shared}', but {move.Home} is '{own}'");
        }
        Check($"{name}: {count} buttons do what the class's own do", wrong.Count == 0, string.Join("; ", wrong));
    }

    private async Task<string> Press(string[] actions)
    {
        _strikes.Clear();
        string status = Classes.Kit.Status;
        float breath = Self.Stamina, high = 0f, life = _foe.Combatant.Health;
        int rounds = _player.Weapons.Ammo;
        bool guarded = false, posed = false, feinted = false;
        var from = _player.GlobalPosition;
        string said = "";
        bool busy = false, tap = _player.Pad.TextFor(PadSlot.LB).StartsWith("Next") && actions.Any(a => PadSheet.PartOf(a) == PadPart.LB);     // held it is a list
        foreach (string action in actions) Input.ActionPress(action);
        for (int i = 0; i < 45; i++)
        {
            await Frames(1);
            if (i == (tap ? 4 : 14)) foreach (string action in actions) Input.ActionRelease(action);
            guarded |= Self.Guarding || Self.Parrying > 0f || Classes.Sword.Steering;
            busy |= !Classes.CanAct || Motor.IsHandstanding || Classes.Kit.MoveScale < 1f || _player.Weapons.IsRaised || _player.Weapons.IsAiming;
            feinted |= Classes.Sword.State != ParkourClasses.SwordState.Ready;
            posed |= Classes.Kit.Aims;
            high = Mathf.Max(high, _player.GlobalPosition.Y - from.Y);
            if (Classes.Notice is not ("" or "Specialized buttons" or "Fighting buttons")) said = Classes.Notice;
        }
        Input.ActionRelease(Of(PadSlot.RT));
        var what = new List<string>(_strikes);
        if (Classes.Sword.State != ParkourClasses.SwordState.Ready && Classes.Sword.Drawn) what.Add($"sword {Classes.Sword.State}");
        if (busy) what.Add("busy");
        if (feinted) what.Add("blade");
        if (guarded) what.Add("guard");
        if (posed) what.Add("aim");
        if (high > 0.3f) what.Add("up");
        if (_player.GlobalPosition.DistanceTo(from) > 0.6f) what.Add("moved");
        if (Self.Ducking || Motor.IsCrouching) what.Add("low");
        if (breath - Self.Stamina > 1f) what.Add("breath");
        if (Self.Buffed > 0f) what.Add("buffed");
        if (Combatant.All.Count > 2 || Placed.Of(Self).Any()) what.Add("placed");
        if (_player.Weapons.Ammo < rounds) what.Add("shoots");
        if (IsInstanceValid(_foe) && _foe.Combatant.Health < life - 0.01f) what.Add("hurts");
        if (said != "") what.Add($"says {said}");
        if (Words(Classes.Kit.Status) is var now && now != Words(status)) what.Add($"now {now}");
        else if (Classes.Kit.Status != status) what.Add("counts");
        return string.Join(", ", what);
    }
    // The class's own actions on one of its buttons, and the sword's
    private string[] Own(PadSlot slot) => [.. Classes.Kit.Actions.Where(a => a.Slot == slot).Select(a => a.Name),
        .. slot switch { PadSlot.X => [ClassController.SwingAction], PadSlot.LT => [ClassController.SteerAction], PadSlot.B => [ClassController.BreakAction], _ => Array.Empty<string>() }];

    private static string Words(string status) => new([.. status.Where(c => !char.IsDigit(c) && c != '.')]);

    private void WhoHasOne()
    {
        var fighters = DemoPlayer.ClassNames.Skip(1).Where(n => SkillBook.TypeOf(n) != SkillBook.NonCombat).ToArray();
        var none = fighters.Where(n => FightingLayout.Of(n) == null && ProfessionRegistry.Make(n) == null).ToArray();
        Check("Every fighting class has the layout, and no other", none.Length == 0 && FightingLayout.Classes.Count() == 24 && FightingLayout.Of("Parkour") == null && FightingLayout.Of("Gymnast") == null, string.Join(", ", none));
    }

    private async Task Up(int frames)
    {
        Input.ActionPress("freerun");
        Input.ActionPress("heal");
        await Frames(frames);
        Input.ActionRelease("freerun");
        Input.ActionRelease("heal");
        await Frames(2);
    }

    private async Task Switch()
    {
        DemoPlayer.ForgetLayouts();     // what the classes before this were left on
        await Stand("Monk", false);
        var mode = Motor.Mode;
        await Up(5);
        bool on = Classes.Fighting;
        await Up(5);
        Check("D-pad up tapped changes over and back, and leaves the mode", on && !Classes.Fighting && Motor.Mode == mode, $"{on}, {Classes.Fighting}");
        Self.Health = 40f;
        await Up(40);
        Check("Held it is still the health kit", !Classes.Fighting && _player.Kits.IsUsing, "");
        await Frames(170);
        await Up(5);
        _player.UseClass("Boxer");
        bool other = Classes.Fighting;
        _player.UseClass("Monk");
        Check("Each class keeps its own", Classes.Fighting && !other && OptionsStore.ReadSection("layouts").TryGetValue("Monk", out var kept) && kept.AsBool(), $"{Classes.Fighting}, {other}");
        await Up(5);
        Check("With weapons away it is the mode's", Classes.Fighting && Motor.Mode != mode, $"{Motor.Mode}");
        Motor.Mode = mode;
        _player.UseClass("Parkour");
        _player.SwapLayout();
        Check("Not for one that doesn't fight", !Classes.Fighting && !Classes.HasFightingLayout, "");
        DemoPlayer.FightingFirst = true;
        _player.UseClass("Rogue");
        Check("The game starts a class with the shared buttons", Classes.Fighting, "");
        DemoPlayer.FightingFirst = false;
        _player.SwapLayout();
    }

    private async Task Dodging()
    {
        foreach (string name in new[] { "Fighter", "Rogue", "Monk", "Wizard" })
        {
            async Task<(float Far, bool Rolled)> Go(int held)
            {
                await Stand(name, true);
                await Clear();
                Input.ActionPress("right");
                Input.ActionPress(Of(PadSlot.RB));
                bool rolled = false;
                var from = _player.GlobalPosition;
                float far = 0f;
                for (int i = 0; i < 50; i++)
                {
                    await Frames(1);
                    if (i == 1) Input.ActionRelease("right");
                    if (i == held) Input.ActionRelease(Of(PadSlot.RB));
                    rolled |= Motor.IsRolling;
                    far = Mathf.Max(far, _player.GlobalPosition.DistanceTo(from));
                }
                return (far, rolled);
            }
            var (step, a) = await Go(3);
            var (roll, b) = await Go(30);
            Check($"{name}: RB tapped steps, held rolls", !a && b && step > 0.3f && roll > step + 0.5f, $"{step:0.00} m, {roll:0.00} m");
        }
        await Stand("Staff Fighter", true);
        await Tap(Of(PadSlot.A), 4);
        Check("A ducks, whatever the class has there", Classes.Avoiding != Avoid.None && _strikes.Count == 0, $"{Classes.Avoiding}");
    }

    private async Task NewMoves()
    {
        foreach (string name in new[] { "Luchador", "Generalist", "Trapper", "Tinkerer", "Bard", "Cartomancer", "Wizard" })
        {
            await Stand(name, true);
            float before = Self.Health;
            Input.ActionPress(Of(PadSlot.LT));
            await Frames(30);
            Self.Take(new HitInfo { Source = _foe.Combatant, Damage = 10f, Direction = Vector3.Back });
            float lost = before - Self.Health;
            bool up = Self.Guarding;
            Input.ActionRelease(Of(PadSlot.LT));
            await Frames(40);
            bool down = !Self.Guarding;
            Input.ActionPress(Of(PadSlot.LT));
            await Frames(4);
            Self.Take(new HitInfo { Source = _foe.Combatant, Damage = 10f, Direction = Vector3.Back });
            await Frames(2);
            bool riposte = Classes.Context != null;
            Input.ActionRelease(Of(PadSlot.LT));
            Check($"{name}: LT guards, and only while it is held", up && down && lost < 10f, $"lost {lost:0.0}, opening after a timed one: {(riposte ? Classes.Context?.Name : "none")}");
        }
        await Stand("Wizard", true);
        float mana = Classes.Kit.As<WizardKit>().Mana;
        await Tap(Of(PadSlot.X), 30);
        Check("The Wizard has a spell with none prepared, and pays for it", Classes.Kit.As<WizardKit>().Mana < mana - 10f, $"{mana:0} to {Classes.Kit.As<WizardKit>().Mana:0}");
    }

    private async Task Beaten()
    {
        Combatant.KneelsDown = true;        // the choice between the two is for someone on their knees
        foreach (var (slot, killed) in new[] { (PadSlot.X, true), (PadSlot.Y, false) })
        {
            await Stand("Gunslinger", true);
            var foe = _foe.Combatant;
            foe.Kneels = true;
            await Frames(3);
            foe.Take(new HitInfo { Source = Self, Damage = 9999f, Direction = Vector3.Forward });
            await Frames(40);
            bool down = Classes.Fallen == foe;
            _strikes.Clear();
            Input.ActionPress(Of(slot));
            await Frames(75);     // the hold and then the blow
            Input.ActionRelease(Of(slot));
            await Frames(5);
            Check($"Someone beaten: {slot} held {(killed ? "kills" : "knocks out")}", down && !foe.IsAlive && foe.KnockedOut != killed && _strikes.Count == 1, $"down {down}, alive {foe.IsAlive}, out {foe.KnockedOut}");
        }
        Combatant.KneelsDown = false;
    }

    private async Task Holding()
    {
        await Stand("Grappler", true);
        var kit = (GrapplerKit)Classes.Kit;
        await Tap(Of(PadSlot.B), 40);
        bool holding = kit.Hold.Victim != null;
        string x = _player.Pad.TextFor(PadSlot.X), rb = _player.Pad.TextFor(PadSlot.RB);
        await Tap(Of(PadSlot.RB), 5);
        Check("In a hold the buttons are the hold's", holding && x == "Throw" && rb == "Suplex" && kit.Hold.Move == HoldMove.Suplex, $"{holding}, {x}, {rb}, {kit.Hold.Move}");
        await Frames(120);
    }

    private async Task Aiming()
    {
        await Stand("Ranger", true);
        string plain = _player.Pad.TextFor(PadSlot.RT);
        Input.ActionPress(Of(PadSlot.LT));
        await Frames(50);
        string drawn = _player.Pad.TextFor(PadSlot.RT);
        string was = Classes.Kit.Status;
        await Tap(Of(PadSlot.RT), 5);
        Input.ActionRelease(Of(PadSlot.LT));
        Check("With the bow drawn RT looses", plain == "Skills (hold)" && drawn != plain && Classes.Kit.Status != was, $"{plain}, {drawn}, {was} to {Classes.Kit.Status}");
        await Stand("Trapper", true);
        await Tap(Of(PadSlot.RB), 60);
    }

    private async Task Boxing()
    {
        await Stand("Boxer", false);
        bool stick = ((BoxerKit)Classes.Kit).FullSpectrumHost;
        await Up(5);
        await Frames(3);
        bool off = !((BoxerKit)Classes.Kit).FullSpectrumHost;
        _strikes.Clear();
        await Tap(Of(PadSlot.X), 30);
        Check("The Boxer's buttons punch, and the stick is the camera's again", stick && off && !Classes.Kit.ClaimsFlick && _strikes.Count == 1 && _strikes[0].StartsWith("box_jab"), string.Join(", ", _strikes));
        await Up(5);
        await Frames(3);
        _strikes.Clear();
        bool south = _player.Southpaw;
        await Tap(Of(PadSlot.X), 20);
        Check("And back", ((BoxerKit)Classes.Kit).FullSpectrumHost && _strikes.Count == 0 && south == _player.Southpaw, "");
    }

    // Whoever has a pad of their own goes on with the class's buttons
    private async Task Others()
    {
        await Stand("Fighter", true);
        var pad = new VirtualPad();
        var foe = new ClassController { Pad = pad };
        Check("Enemies never have the layout", !foe.HasFightingLayout && !foe.Fighting, "");
        foe.Free();
        var skills = DemoPlayer.Skills.Value;
        var loadout = new Loadout("Fighter", skills);
        loadout.Put(PadSlot.X, skills.First(s => s.Id == "Boxer.X"));
        _player.UseLoadout(loadout);
        Check("Nor does a mix of classes", Classes.Kit is MixKit && !Classes.Fighting && !Classes.HasFightingLayout, "");
        await Frames(1);
    }

    private async Task Clear()
    {
        foreach (var other in Combatant.All.Where(c => c != Self).ToList()) if (IsInstanceValid(other.Body)) other.Body.QueueFree();
        await Frames(2);
    }

    private async Task Stand(string kind, bool fighting)
    {
        foreach (var slot in Enum.GetValues<PadSlot>()) Input.ActionRelease(Of(slot));
        await Clear();
        Motor.CancelAll();
        _player.UseClass(kind);
        if (Classes.Fighting != fighting) _player.SwapLayout();
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
        Self.Restore();
        Self.Buffed = 0f;
        _player.Camera.ResetPitch();     // where it looks is what a grab takes hold of
        _foe = new CombatDummy { Position = Open + Vector3.Forward * 1.3f, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        await Frames(20);
        if (!Classes.InCombat) await Tap("shared_lock", 5);
        await Frames(55);
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);     // the last move may have carried either of them off
        _foe.GlobalPosition = Open + Vector3.Forward * 1.3f;
        await Frames(2);
        _strikes.Clear();
    }

    private async Task Tap(string action, int after = 0)
    {
        Input.ActionPress(action);
        await Frames(1);
        Input.ActionRelease(action);
        await Frames(after);
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The town layout, by the buttons of a real pad: no class can hurt anyone by a press, X only uses things, the close look, the senses,
// the journal, a held R3, and what ends it.
public partial class TownLayoutTest : OpenWorldProbe
{
    private static readonly Vector3 Street = new(96f, 0.1f, 60f), Square = new(96f, 0.1f, 104f);
    private ClassController Classes => Player.Classes;
    private int _strikes;

    private static void Send(JoyButton button, bool down) => Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Pressure = down ? 1f : 0f });
    private static void Send(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });
    private async Task Press(JoyButton button, int frames = 4) { Send(button, true); await Frames(frames); Send(button, false); await Frames(4); }
    private async Task Pull(JoyAxis trigger, int frames = 4) { Send(trigger, 1f); await Frames(frames); Send(trigger, 0f); await Frames(4); }

    private async Task Stand(Vector3 at, float yaw = 0f)
    {
        Player.GoTo(World.At(at.X, at.Y, at.Z), yaw, 8);
        await Until(() => Player.InTown, 8f);
    }

    protected override async Task Run()
    {
        Classes.Striker.Started += _ => _strikes++;
        await Where();
        await EveryClass();
        await Using();
        await Looking();
        await Sensing();
        await Drawing();
        await Ending();
        await Campaign();
    }

    private async Task Where()
    {
        Player.UseClass("Fighter");
        await Stand(Street);
        Check("on by itself in the town", Player.InTown && !Classes.InCombat);
        Player.GoTo(World.At(50f, 0.1f, 200f), 0f, 8);
        await Frames(60);
        Check("not out in the fields", !Player.InTown, $"{Me}");
        await Pull(JoyAxis.TriggerLeft);
        Check("where LT draws as before", Classes.InCombat);
        Classes.StandDown();
    }

    private async Task EveryClass()
    {
        var bad = new List<string>();
        int count = 0;
        foreach (string name in DemoPlayer.ClassNames.Where(n => DemoPlayer.KitNamed(n) is { } kit && Gone(kit)).Append("None"))
        {
            count++;
            Player.UseClass(name);
            await Stand(Street);
            if (!Player.InTown) { bad.Add($"{name}: no town layout"); continue; }
            _strikes = 0;
            async Task Try(string what, Func<Task> press)
            {
                bool dashed = false;
                void Dashed() => dashed |= Player.Motor.IsDashing;
                GetTree().PhysicsFrame += Dashed;
                await press();
                GetTree().PhysicsFrame -= Dashed;
                if (Classes.InCombat || _strikes > 0 || Player.Weapons.Current != ParkourWeapons.Weapon.None || dashed || !Player.InTown) bad.Add($"{name}: {what}");
                if (Classes.InCombat || !Player.InTown) { Classes.StandDown(); await Stand(Street); }
                _strikes = 0;
            }
            await Try("X", () => Press(JoyButton.X, 20));
            await Try("LT", () => Pull(JoyAxis.TriggerLeft));
            await Try("RT", () => Pull(JoyAxis.TriggerRight));
            await Try("LB", () => Press(JoyButton.LeftShoulder, 20));
            await Try("tap of R3", () => Press(JoyButton.RightStick));
            await Try("tap of D-pad right", () => Press(JoyButton.DpadRight));
            await Try("B", () => Press(JoyButton.B, 4));
            await Frames(40);
        }
        Check($"{count} classes: no press draws, strikes or dashes", bad.Count == 0 && count > 20, string.Join("; ", bad.Take(12)));
    }
    private static bool Gone(ClassKit kit) { kit.Discard(); return true; }

    private async Task Using()
    {
        Player.UseClass("None");
        await Stand(Street);
        await Frames(10);
        Check("X says nothing with nothing near", Player.PadView.TextOf(PadPart.FaceLeft) == "", Player.PadView.TextOf(PadPart.FaceLeft));
        var was = World.Segment;
        await Stand(new(92.45f, 0.1f, 103.6f));
        await Press(JoyButton.X);
        Check("X rings the bell", World.Segment != was, Player.InteractPrompt);
        World.Segment = Segment.Market;
        Player.GoTo(World.At(50f, 0.1f, 200f), 0f, 8);
        await Frames(60);
        bool dashed = false;
        Send(JoyButton.LeftShoulder, true); await Frames(2); Send(JoyButton.LeftShoulder, false);
        for (int i = 0; i < 20; i++) { dashed |= Player.Motor.IsDashing; await Frames(1); }
        Check("and dashes again outside, without a class too", dashed && Player.Motor.DashAction == "dash", $"{Player.Motor.DashAction}");
    }

    private async Task Looking()
    {
        Player.UseClass("Monk");
        await Stand(new(92.45f, 0.1f, 105.5f));
        Aim(World.At(92.45f, 1.35f, 102f));
        Send(JoyAxis.TriggerLeft, 1f);
        await Frames(20);
        Check("LT looks closely", Player.LooksClosely && Player.TownSight.LookText.StartsWith("Market bell\n"), Player.TownSight.LookText);
        Check("too far to ring it", Player.TownSight.LookText.EndsWith("(come closer)"), Player.TownSight.LookText);
        Send(JoyAxis.TriggerLeft, 0f);
        await Frames(5);
        Check("let go, the words are gone", !Player.LooksClosely && Player.TownSight.LookText == "");
        // Somebody
        var who = World.Town.About.Where(p => !p.Body.Walking).OrderBy(p => p.Body.GlobalPosition.DistanceTo(Player.GlobalPosition)).First().Body;
        Vector3 at = Local(who.GlobalPosition) with { Y = 0.1f }, off = ((Me - at) with { Y = 0f }).Normalized();
        await Stand(at + off * 3f);
        Aim(who.GlobalPosition + Vector3.Up * 1.45f);
        Send(JoyAxis.TriggerLeft, 1f);
        await Frames(20);
        Check("a person by their name", Player.TownSight.LookText.StartsWith("Townsperson"), $"{Player.TownSight.LookText} / {who.Does}");
        Send(JoyAxis.TriggerLeft, 0f);
        await Frames(5);
    }

    private void Aim(Vector3 at)
    {
        for (int i = 0; i < 4; i++)
        {
            Vector3 to = at - Player.Camera.Camera.GlobalPosition, flat = to with { Y = 0f };
            Player.Rotation = new(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
            Player.Camera.AddPitch(Mathf.Atan2(to.Y, flat.Length()) - Player.Camera.Pitch);
            Player.ForceUpdateTransform();
        }
    }

    private async Task Sensing()
    {
        Player.UseClass("Monk");
        await Stand(Square);
        Send(JoyButton.LeftShoulder, true);
        await Frames(30);
        var marks = Player.TownSight.Marks;
        Check("LB held marks things to use", Player.TownSight.Sensing && marks.Any(m => m.Kind == TownView.Kind.Thing && m.Text == "Market bell"), string.Join(", ", marks.Select(m => $"{m.Kind} {m.Text}").Distinct()));
        Check("and edges to climb", marks.Any(m => m.Kind == TownView.Kind.Handhold), $"{marks.Count(m => m.Kind == TownView.Kind.Handhold)}");
        Send(JoyButton.LeftShoulder, false);
        await Frames(30);
        Check("let go, they fade, and no journal opened", marks.Count == 0 && !Player.TownSight.Visible && !World.Journal.IsOpen);
        await Press(JoyButton.LeftShoulder, 5);
        await Frames(10);
        Check("a tap opens the journal", World.Journal.IsOpen && !Player.InTown);
        World.Journal.Close();
        await Frames(10);
    }

    private async Task Drawing()
    {
        foreach (string name in new[] { "Fighter", "Boxer", "Monk", "None" })
        {
            Player.UseClass(name);
            await Stand(Street);
            await Press(JoyButton.RightStick, 18);
            bool early = !Player.InTown;
            await Press(JoyButton.RightStick, 30);
            Check($"{name}: R3 draws after 0.4 s, not 0.3", !early && !Player.InTown && (name == "None" ? Player.Weapons.Current != ParkourWeapons.Weapon.None : Classes.InCombat), $"{early} {Player.InTown}");
            if (name == "None") Player.Weapons.Draw(ParkourWeapons.Weapon.None); else Classes.StandDown();
            Check($"{name}: and it is back once they are away", await Until(() => Player.InTown, 5f));
        }
        // The wheel chooses, R3 brings it out
        Player.UseClass("Monk");
        Player.CarrySteered("sword", ParkourWeapons.WeaponFamiliarity.Knife, "axe");
        await Stand(Street);
        Send(JoyButton.DpadRight, true);
        await Frames(25);
        bool open = Player.Wheel.IsOpen;
        Send(JoyAxis.RightX, 1f);
        await Frames(4);
        var pick = Player.Wheel.Picked;
        Send(JoyAxis.RightX, 0f);
        Send(JoyButton.DpadRight, false);
        await Frames(6);
        Check("the wheel only chooses", open && pick != null && !Classes.InCombat && Player.InTown, pick?.Name ?? "nothing");
        await Press(JoyButton.RightStick, 30);
        Check("and R3 draws that", Classes.InCombat && Classes.Sword.Item == pick && Classes.SwordOut, Classes.Sword.Item?.Name);
        Classes.StandDown();
    }

    private async Task Ending()
    {
        Player.UseClass("Fighter");
        await Stand(Street);
        Classes.Self.Take(new HitInfo { Direction = Vector3.Forward, Damage = 3f });
        await Frames(2);
        Check("being hit ends it", !Player.InTown);
        Classes.StandDown();
        await Frames(60);
        Check("and it stays off for a while", !Player.InTown);
        Player.GoTo(World.At(96f, 0.1f, 60f), 0f, 8);
        await Until(() => Player.InTown, 8f);
        Player.GetOn(World.Horse);
        await Frames(5);
        Check("off on a horse", !Player.InTown);
        Player.ThrowOff();
    }

    private async Task Campaign()
    {
        Player.UseClass("None");
        World.QueueFree();
        await Frames(5);
        Chapter1.Open(Player);
        var intro = Map.GetNode<DelveIntro>("DelveIntro");
        await Frames(5);
        intro.Shot.End();
        await Until(() => intro.Now == DelveIntro.Beat.Street, 40f);
        await Frames(40);
        Check("with bare hands nothing changes", Player.Bare && !Player.InTown);
        DelveIntro.Equip(Player, DelveIntro.Wares[0]);
        Check("with the first weapon the street is a town", await Until(() => Player.InTown, 5f), $"{intro.Now} {Player.GlobalPosition - intro.GlobalPosition}");
        await Pull(JoyAxis.TriggerLeft);
        Check("LT doesn't draw there", !Classes.InCombat);
        await Press(JoyButton.RightStick, 30);
        Check("R3 held does", Classes.InCombat);
    }
}

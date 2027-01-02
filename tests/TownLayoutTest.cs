using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The town layout, by the buttons of a real pad: no class can hurt anyone by a press, X only uses things, the close look, the senses,
// the journal, and that there is no fighting inside and all of it outside.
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

    // Weapons go away at the edge, stay away inside and come back outside
    private async Task Drawing()
    {
        foreach (string name in new[] { "Fighter", "Boxer", "Monk", "None" })
        {
            bool Out() => name == "None" ? Player.Weapons.Current != ParkourWeapons.Weapon.None : Classes.InCombat;
            void Draw() { if (name == "None") Player.Weapons.Draw(Player.Weapons.Items[0]); else Classes.TakeUp(); }
            Player.UseClass(name);
            Player.GoTo(World.At(96f, 0.1f, 158f), 0f, 8);
            await Frames(30);
            Draw();
            await Frames(10);
            bool before = Out();
            await GoBy([new(96f, 0f, 147f)], false, 1f, 8f);
            Check($"{name}: weapons go away at the edge of town", before && !Out() && await Until(() => Player.InTown, 1f), $"{before} {Out()} {Me}");
            await Press(JoyButton.RightStick, 30);
            Check($"{name}: R3 draws nothing there", !Out() && Player.InTown);
            await GoBy([new(96f, 0f, 158f)], false, 1f, 8f);
            Draw();
            await Frames(10);
            Check($"{name}: and they draw again outside", Out() && !Player.InTown, $"{Me}");
            if (name == "None") Player.Weapons.Draw(ParkourWeapons.Weapon.None); else Classes.StandDown();
        }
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
        Player.GoTo(World.At(50f, 0.1f, 200f), 0f, 8);
        await Frames(30);
        await Press(JoyButton.DpadRight);
        await Frames(10);
        Check("and that comes out outside", Classes.InCombat && Classes.Sword.Item == pick && Classes.SwordOut, Classes.Sword.Item?.Name);
        Classes.StandDown();
    }

    // No blow, no chase and nobody limp inside. All of it outside
    private async Task Ending()
    {
        Player.UseClass("Fighter");
        var squad = new EnemySquad(Player.FoeTuning) { Spares = Player.OffLimits };
        foreach (bool town in new[] { false, true })
        {
            Vector3 at = town ? Street : new(50f, 0.1f, 200f);
            await Frames(5);
            Player.GoTo(World.At(at.X, at.Y, at.Z), 0f, 8);
            await Frames(40);
            var foe = Player.MakeFoe("Brawler", World.At(at.X, at.Y, at.Z - 4f), squad, Mathf.Pi);
            bool fought = await Until(() => foe.Brain?.Fighting ?? false, town ? 3f : 6f);
            Check(town ? "in town an enemy leaves the player be" : "outside it fights", fought != town);
            var self = Classes.Self;
            self.Health = self.MaxHealth;
            self.Invulnerable = 0f;
            var blow = self.Take(new HitInfo { Source = foe.Combatant, Direction = Vector3.Forward, Damage = 3f, Unblockable = true });
            var given = foe.Combatant.Take(new HitInfo { Source = self, Direction = Vector3.Forward, Damage = 3f, Unblockable = true });
            Check(town ? "no blow lands either way" : "blows land", (blow == HitResult.None && given == HitResult.None) == town, $"{blow} {given}");
            foe.QueueFree();
            await Frames(5);
            Classes.StandDown();
            Player.Motor.StartRagdoll(Vector3.Right);
            Check(town ? "no body goes limp" : "a body goes limp", Player.Motor.IsRagdolling != town);
            await Until(() => !Player.Motor.IsRagdolling && !Player.Motor.IsFallen, 8f);
        }
        // Followed to the edge of town
        Player.GoTo(World.At(96f, 0.1f, 160f), 0f, 8);
        await Frames(30);
        var chaser = Player.MakeFoe("Brawler", World.At(96f, 0.1f, 166f), squad, 0f);
        bool after = await Until(() => chaser.Brain?.Fighting ?? false, 6f);
        Player.GoTo(World.At(96f, 0.1f, 140f), 0f, 8);
        Check("whoever follows lets go at the edge", after && await Until(() => !chaser.Brain.Fighting && Player.InTown, 6f), $"{after} {chaser.Brain.Doing}");
        chaser.QueueFree();

        await Stand(Street);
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
        Check("nor does R3", !Classes.InCombat);
    }
}

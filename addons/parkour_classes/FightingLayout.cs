using System;
using System.Collections.Generic;
using System.Linq;

namespace ParkourClasses;

// What one button of the fighting layout does. Home is the class's own button that it presses, Power is with the class's RT held,
// Pick is told to ClassKit.QuickPick first, and Own is a move the class doesn't have. Text null: whatever the class calls it just now
public sealed record FightMove(PadSlot? Home, string Text = null, bool Power = false, int Pick = -1, OwnMove Own = OwnMove.None);
public enum OwnMove { None, Guard, Shove }

// The buttons every fighting class shares: X light, Y heavy, B makes space, LT guards, LB is the class's own tool, and RT held with X, Y, B or LB its skills.
// RB steps, or rolls when it is held. The class goes on hearing its own buttons, so what they do is the same in both layouts
public sealed class FightingLayout
{
    public IReadOnlyDictionary<PadSlot, FightMove> Plain { get; private init; }
    public IReadOnlyDictionary<PadSlot, FightMove> Skills { get; private init; }     // with RT held
    public bool Powers { get; private init; }                       // some of them are the class's own buttons with its RT held
    public bool Shoots { get; private init; }                       // with LT held RT is the trigger, not the skills

    private const PadSlot X = PadSlot.X, Y = PadSlot.Y, B = PadSlot.B, LB = PadSlot.LB, LT = PadSlot.LT, RT = PadSlot.RT, L3 = PadSlot.L3, A = PadSlot.A;
    public static readonly PadSlot[] SkillSlots = [X, Y, B, LB];

    public const string StepText = "Step. Hold: roll";

    // For the class's page of the gamepad sheet: only what differs from its own buttons, which come first on it
    public IEnumerable<PadLayer> Layers(ClassKit kit)
    {
        var own = kit.Sheet[0];
        string Text(FightMove move) => move.Text ?? own.TextOf(move.Home.Value);
        var lines = Enum.GetValues<PadSlot>().Where(s => s != L3).Select(s => (Slot: s, Text: Plain.TryGetValue(s, out var move) ? Text(move)
            : s == A ? "Duck" : s == RT ? (Skills.Count > 0 ? "Skills (hold)" : "") + (Shoots ? ". While aiming: shoot" : "") : s == PadSlot.RB && kit is not BoxerKit ? StepText : ""));
        yield return PadLayer.Of("Fighting", "fighting layout, where it differs", lines.Where(l => l.Text != "" && l.Text != own.TextOf(l.Slot)).ToArray());
        if (Skills.Count > 0) yield return PadLayer.Of("Fighting +RT", "fighting layout, RT held", Skills.Select(s => (s.Key, Text(s.Value))).ToArray());
    }

    // A mix of classes: each button as it is, and the skills that were put on it
    public static readonly FightingLayout Straight = new() { Plain = new[] { X, Y, B, LB, LT }.ToDictionary(s => s, s => To(s)), Skills = new Dictionary<PadSlot, FightMove>() };

    public static FightingLayout Of(string className) => All.GetValueOrDefault(className);
    public static IEnumerable<string> Classes => All.Keys;

    private static FightMove To(PadSlot home, string text = null) => new(home, text);
    private static FightMove Power(PadSlot home, string text) => new(home, text, Power: true);
    private static FightMove Pick(int which, PadSlot? home, string text) => new(home, text, Pick: which);
    private static FightMove Guard(string text = "Guard (hold)") => new(null, text, Own: OwnMove.Guard);

    private static FightingLayout Make(FightMove x, FightMove y, FightMove b, FightMove lt, FightMove lb, FightMove rx = null, FightMove ry = null, FightMove rb = null, FightMove rlb = null, bool shoots = false) => new()
    {
        Plain = Pairs((X, x), (Y, y), (B, b), (LT, lt), (LB, lb)), Skills = Pairs((X, rx), (Y, ry), (B, rb), (LB, rlb)), Powers = rx?.Power == true, Shoots = shoots,
    };
    private static Dictionary<PadSlot, FightMove> Pairs(params (PadSlot On, FightMove Move)[] all) => all.Where(p => p.Move != null).ToDictionary(p => p.On, p => p.Move);

    private static readonly Dictionary<string, FightingLayout> All = new()
    {
        ["Brawler"] = Make(To(X), To(Y), To(B), To(LT), To(LB), To(RT, "Shoulder rush")),
        ["Fighter"] = Make(To(X), To(Y), To(B), To(LT), To(LB), Power(X, "Spin"), Power(Y, "Leap"), Power(B, "Bash"), Power(LB, "Throw knife")),
        ["Shieldbearer"] = Make(To(X), To(Y), To(LB), To(LT), null, To(RT), To(B)),
        ["Boxer"] = Make(To(X), To(Y), To(B), To(LT, "Guard (hold), tap parries"), To(LB, "Clinch (hold). Tap: peek-a-boo"), Power(X, "Power jab"), Power(Y, "Power cross"), Power(B, "Power hook")),
        ["Karate"] = Make(To(X), To(Y), To(B), To(LT), To(LB), Power(X, "Focused lunge punch"), Power(Y, "Focused reverse punch"), Power(B, "Focused kick")),
        ["Taekwondo"] = Make(To(X), To(Y), To(B), To(LT), To(LB), Power(X, "Chambered quick kick"), Power(Y, "Chambered round kick"), Power(B, "Chambered back kick")),
        ["Monk"] = Make(To(X), To(Y), To(B), To(LT), To(LB), Power(X, "Power left"), Power(Y, "Power right, finisher"), Power(B, "Power kick")),
        ["Stick Fighter"] = Make(To(X), To(Y), To(B), To(LT), null, To(RT), To(LB)),
        ["Staff Fighter"] = Make(To(X), To(Y), To(B), To(LT), null, To(LB), To(RT), To(A)),
        ["Duelist"] = Make(To(X), To(Y), To(B), To(LT), To(LB), To(RT)),
        ["Rogue"] = Make(To(X), To(Y), To(B), To(LT), null, To(L3), shoots: true),
        ["Grappler"] = Make(To(X), To(Y), To(B), To(LT), To(LB), Pick(0, X, "Clothesline"), Pick(1, Y, "Dropkick"), To(RT, "Command grab")),
        ["Jiu-Jitsu Fighter"] = Make(To(X), To(Y), To(B), To(LT), To(LB), rb: To(RT)),
        ["Luchador"] = Make(To(X), To(Y), To(B), Guard(), To(LB), To(RT), To(LT)),
        ["Capoeirista"] = Make(To(X), To(Y), To(B), To(LT), To(LB), ry: To(RT), rb: To(A)),
        ["Ranger"] = Make(To(RT, "Snap shot"), To(Y), To(X), To(LT), To(LB), Pick(0, RT, "Shoot a broadhead"), Pick(1, RT, "Shoot a piton arrow"), Pick(2, RT, "Shoot a line arrow"), Pick(3, RT, "Shoot a blunt arrow"), shoots: true),
        ["Gunslinger"] = Make(To(RT), To(Y), To(X), To(LT), To(LB), rb: To(B), shoots: true),
        ["Generalist"] = Make(To(X), To(Y), To(B), Guard(), To(LB), Pick(0, null, "Use the bow"), Pick(1, null, "Use the blade"), Pick(2, null, "Use the bolt"), Pick(3, null, "Use the snare")),
        ["Sorcerer"] = Make(To(X), To(RT), To(B), To(LT), To(LB), Pick(0, RT, "Gather a bolt (hold)"), Pick(1, RT, "Gather a nova (hold)"), Pick(2, RT, "Gather a cone (hold)"), To(Y)),
        ["Wizard"] = Make(Pick(0, null, "Spell 1"), Pick(1, null, "Spell 2"), Pick(2, null, "Spell 3"), Guard("Ward (hold)"), null, Pick(3, null, "Spell 4")),
        ["Trapper"] = Make(To(X), To(Y), To(B), Guard(), To(LT), Pick(0, RT, "Throw a bear trap"), Pick(1, RT, "Throw a tripwire"), Pick(2, RT, "Throw a launcher"), Pick(3, RT, "Throw grease")),
        ["Tinkerer"] = Make(To(X), To(Y), To(B), Guard(), To(LT), Pick(0, B, "Fit shock"), Pick(1, B, "Fit a trap drop"), Pick(2, B, "Fit a shield"), To(RT)),
        ["Bard"] = Make(To(X), To(RT), new(null, "Shove", Own: OwnMove.Shove), Guard(), null, Pick(0, null, "Pick song 1"), Pick(1, null, "Pick song 2"), Pick(2, null, "Pick song 3"), Pick(3, null, "Pick song 4")),
        ["Cartomancer"] = Make(To(X), To(RT), To(LT), Guard(), To(LB), Pick(0, RT, "Play card 1"), Pick(1, RT, "Play card 2"), Pick(2, RT, "Play card 3"), Pick(3, RT, "Play card 4")),
    };
}

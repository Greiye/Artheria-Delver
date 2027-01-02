using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// The skills of a player on the shared controls, all on LB: held it is a wheel the right stick picks from, and letting go does the one picked. A tap does the last one again.
// While LT steers LB throws (ClassController.Items.cs), and in a hold it is the hold's.
public partial class ClassController
{
    public const float HoldForSkills = 0.2f;                        // seconds LB is down until the wheel opens
    private const float PressFor = 0.1f, KeepFor = 1f;              // how long the class's own button then stays down: a plain one, and one that is held
    private float _skillHeld = -1f, _skillFor;
    private FightMove _lastSkill, _skillNext;
    private float _skillWaits;

    public bool SkillsOnLB => Fighting && Shares && KitHasButtons && !BladeHeld && !ContextTakes && Sword.Other == null && !Kit.TakesOver(PadSlot.LB);
    public bool ChoosingSkill => _skillHeld >= HoldForSkills;
    public int SkillPicked { get; set; }                            // the host's wheel sets it
    public event System.Action<FightMove> SkillUsed;
    public FightMove LastSkill => _lastSkill ?? Skills.FirstOrDefault();

    // The four that were put first, then whatever else the class has. None that is a blow just now
    public List<FightMove> Skills
    {
        get
        {
            List<FightMove> all = [.. FightingLayout.SkillSlots.Where(_bar.ContainsKey).Select(s => _bar[s])];
            if (Kit is not (null or MixKit)) all.AddRange(SkillsOf(Kit.Definition.Name).Where(m => !all.Contains(m)));
            all.RemoveAll(m => m.Home is { } home && Shut(Kit, home));
            // Picking one by one is for those without a wheel
            if (all.Exists(m => m.Pick >= 0)) all.RemoveAll(m => m.Pick < 0 && SkillText(m).StartsWith("Next "));
            // One button for a tap and a hold is two skills here
            for (int i = 0; i < all.Count; i++)
                if (all[i].Text?.Split(". Tap: ") is [var hold, var tap])
                {
                    all[i] = all[i] with { Text = hold };
                    all.Insert(i + 1, all[i] with { Text = char.ToUpper(tap[0]) + tap[1..] });
                }
            return all;
        }
    }
    private string WheelText => LastSkill is { } last && SkillText(last) is { Length: > 0 } text ? $"{text}. Hold: skills" : Skills.Count > 0 ? "Skills (hold)" : "";

    private void ReadSkills(float dt)
    {
        // The press of the last one picked lasts a moment, whoever has LB by now
        if (_skillFor > 0f && ((_skillFor -= dt) <= 0f || BladeHeld))
        {
            _skillFor = 0f;
            if (_sent[(int)PadSlot.LB] is { } was) { _sent[(int)PadSlot.LB] = null; LetGoOf(was); }
        }
        if (_skillNext is { } next && ((_skillWaits -= dt) <= 0f || !Sword.Drawn))
        {
            _skillNext = null;
            if (_skillWaits > 0f) { _skillFor = TimeFor(next); Send(PadSlot.LB, next); }
        }
        if (!SkillsOnLB) { _skillHeld = -1f; return; }
        bool down = Down(PadSlot.LB);
        if (Input.IsActionJustPressed(IdOf(PadSlot.LB)))
        {
            _skillHeld = 0f;
            SkillPicked = System.Math.Max(0, Skills.IndexOf(LastSkill));
        }
        else if (_skillHeld >= 0f && down) _skillHeld += dt;
        if (_skillHeld < 0f || down) return;
        var all = Skills;
        var move = ChoosingSkill ? all.ElementAtOrDefault(SkillPicked) : LastSkill;
        _skillHeld = -1f;
        if (move == null) { Say("No skills"); return; }
        _lastSkill = move;
        if (_sent[(int)PadSlot.LB] is { } before) { _sent[(int)PadSlot.LB] = null; LetGoOf(before); }
        _skillFor = TimeFor(move);
        Send(PadSlot.LB, move);
        SkillUsed?.Invoke(move);
    }
    private float TimeFor(FightMove move) => SkillText(move).Contains("hold", System.StringComparison.OrdinalIgnoreCase) ? KeepFor : PressFor;
}

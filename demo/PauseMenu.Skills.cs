using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// The page to put any class's skill on any button. Grouped by class type, as the skill tree will be.
public partial class PauseMenu
{
    public Dictionary<PadSlot, OptionButton> SkillPickers { get; } = new();
    public OptionButton SkillTypes { get; private set; }

    // On the shared controls only the four skill buttons, and no skill that is a blow: those are steered
    private static PadSlot[] SkillSlots => ClassController.SharedControls ? FightingLayout.SkillSlots : [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB, PadSlot.LB, PadSlot.LT, PadSlot.RT, PadSlot.L3, PadSlot.A];
    private static bool Offered(Skill skill) => !ClassController.SharedControls || !(ClassController.AlwaysStrikes(skill.Class, skill.Home) || skill.Home is PadSlot.RB or PadSlot.A or PadSlot.L3);
    // The class's own four, while no other class's skill is among them
    private bool OwnBar => ClassController.SharedControls && Player.Loadout is { IsPlain: true } && Player.Classes.Fighting;
    private readonly Dictionary<PadSlot, List<Skill>> _offered = new();     // by line of the list. Null leaves the button empty
    private PadSlot _asked = PadSlot.X;

    private void AddSkills(Container left)
    {
        var page = Group(left, "Skills");
        IGrouping<string, Skill>[] types = [.. SkillBook.ByType(DemoPlayer.Skills.Value)];
        int type = 0;
        SkillTypes = Choice(page, () => "Show skills of", [.. types.Select(t => t.Key)], () => type, i => type = i, persist: false);   // which page of the list, not an option
        foreach (var slot in SkillSlots)
        {
            var picker = Row(page, () => ClassController.SharedControls ? $"Skills wheel {System.Array.IndexOf(SkillSlots, slot) + 1}" : PadLayout.Name(slot, _usingPad), new OptionButton { FitToLongestItem = false, ClipText = true });
            SkillPickers[slot] = picker;
            picker.ItemSelected += i => { PutSkill(slot, _offered[slot][(int)i]); Refresh(); };
            picker.FocusEntered += () => { _asked = slot; Refresh(); };
            _sync.Add(() => Offer(slot, types[type]));
        }
        var about = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(PageWidth, 80f) };
        _sync.Add(() => about.Text = About(_asked));
        page.AddChild(about);
        var plain = Press(page, "", () => { Player.UseClass(Player.Loadout?.Class ?? DemoPlayer.FirstClass); if (Player.Classes.Fighting) Player.Classes.FirstSkills(); Refresh(); });
        _sync.Add(() => (plain.Text, plain.Disabled) = Player.Loadout is { } loadout ? ($"Back to the plain {ClassDefinition.LabelOf(loadout.Class)}", loadout.IsPlain && !ClassController.SharedControls) : ("Pick a class first, on the left", true));
    }

    private void PutSkill(PadSlot slot, Skill skill)
    {
        if (OwnBar && (skill == null || skill.Class == Player.Loadout.Class))
        {
            Player.Classes.PutOnBar(slot, skill == null ? null : ClassController.SkillsOf(skill.Class).Find(m => m.Home == skill.Home && m.Pick < 0));
            return;
        }
        Player.Loadout.Put(slot, skill);
        Player.UseLoadout(Player.Loadout);
    }

    // What is on it now, nothing, and then the picked type's, class by class
    private void Offer(PadSlot slot, IEnumerable<Skill> skills)
    {
        var picker = SkillPickers[slot];
        var list = _offered[slot] = new();
        var now = Player.Loadout?.Skills.GetValueOrDefault(slot);
        string mine = OwnBar && Player.Classes.Bar.GetValueOrDefault(slot) is { } move ? Player.Classes.SkillText(move) : null;
        if (OwnBar || (now != null && !Offered(now))) now = null;
        void Add(Skill skill, string text) { picker.AddItem(text); list.Add(skill); }
        picker.Clear();
        picker.Disabled = Player.Loadout == null;
        string empty = slot == PadSlot.L3 ? "Sprint" : slot == PadSlot.A ? "Duck" : "Nothing";
        Add(now, mine ?? (now == null ? empty : $"{now.Name} ({ClassDefinition.LabelOf(now.Class)})"));
        if (now != null || mine != null) Add(null, empty);
        foreach (var of in skills.GroupBy(s => s.Class))
        {
            picker.AddSeparator(ClassDefinition.LabelOf(of.Key));
            list.Add(null);
            foreach (var skill in of.Where(Offered)) Add(skill, skill.Name);
        }
        picker.Select(0);
    }

    private string About(PadSlot slot)
    {
        if (Player.Loadout?.Skills.GetValueOrDefault(slot) is not { } skill) return "";
        string text = $"{skill.Name}: {ClassDefinition.LabelOf(skill.Class)}, {skill.Type.ToLower()}. {skill.More}";
        if (Player.Loadout.Lacks(skill))
            text += $" It has no use yet without one of these: {string.Join(", ", DemoPlayer.Skills.Value.Where(s => s.Class == skill.Class && skill.With.Contains(s.Home)).Select(s => s.Name.ToLower()))}.";
        if (skill.WorksInMotion && slot is not (PadSlot.LT or PadSlot.RT)) text += $" On {PadLayout.Name(PadSlot.LT, _usingPad)} or {PadLayout.Name(PadSlot.RT, _usingPad)} it also works in the middle of a parkour move.";
        return text;
    }
}

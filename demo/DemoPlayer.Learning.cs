using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Skills learned one by one, in the campaign. Everywhere else Learning is null, and everything is open
public partial class DemoPlayer
{
    public CampaignSkills Learning { get => _learning; set { _learning = value; Relearn(); } }
    private CampaignSkills _learning;
    private readonly System.Collections.Generic.Dictionary<(string, PadSlot), string> _ids = new();

    // Whoever has a class has at least its first steps, however they came by it
    public void Relearn()
    {
        if (Loadout != null) _learning?.Hand(Loadout.Class);
        (Classes.Learned, Motor.Learned) = (_learning?.Skills, _learning?.Moves);
        Classes.Self.Gains = _learning == null ? null : (skill, gain) => _learning.Gained(skill.Class == Combatant.Steered ? SkillTree.SkillTreeData.Core.Root.Id : _ids.TryGetValue(skill, out var id) ? id : _ids[skill] = $"{skill.Class}.{skill.Home}", gain);
        Motor.Practice = _learning == null ? null : move => _learning.Gained(SkillTree.SkillTreeData.IdOf(move), Gain.Stamina);
        foreach (var stat in AllStats) Classes.Self.Stats.Learned[stat] = _learning?.Added(stat.ToString()) ?? 0;
        Motor.Agility.Learned = _learning?.Added("Agility") ?? 0;
    }

    // What the class can do so far, for a task line. Null where nothing has to be learned
    public string LearnedTip() => _learning == null || Loadout == null ? null
        : Classes.Shares ? SharedTip() : $"{{{ClassController.SwordAction}}} draws it to steer: hold {{{ClassController.SteerAction}}} and push the right stick, {{{ClassController.StrikeAction}}} swings from there. Or "
            + string.Join(", ", new[] { PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.LT }.Where(s => _learning.Skills.Contains((Loadout.Class, s)))
            .Select(s => $"{{class_{s.ToString().ToLower()}}} {SkillTree.SkillTreeData.Node($"{Loadout.Class}.{s}").Name.ToLower()}"));

    public string SharedTip()
    {
        string body = Classes.Kit?.SteersBody != null ? $"Hold {{{ClassController.SteerAction}}} to aim your fists with {{look_up}}, or draw the weapon with {{{ClassController.SwordAction}}} and aim that" : $"Hold {{{ClassController.SteerAction}}} and aim your weapon with {{look_up}}";
        if (Classes.Kit is { OwnTrigger: true }) body = string.Join(", ", new[] { PadSlot.X, PadSlot.Y, PadSlot.B }.Select(s => (s, Text: Classes.FightText(s))).Where(m => m.Text is not ("" or ClassController.Unlearned)).Select(m => $"{{class_{m.s.ToString().ToLower()}}} {m.Text.ToLower()}")) + $". Weapon drawn with {{{ClassController.SwordAction}}}: hold {{{ClassController.SteerAction}}} and aim it with {{look_up}}";
        return $"{body}, {{{ClassController.StrikeAction}}} strikes from there. {{class_rb}} sidesteps, or jumps when you stand still";
    }

    public void Reach(string milestone)
    {
        if (_learning?.Reach(milestone) is not { } m) return;
        Toast($"{m.Said}. {m.Points} skill point{(m.Points == 1 ? "" : "s")}: {MoveList.ButtonFor("pause", _usingPad)}, Skill tree");
    }

    // Long enough to read, over whatever else is being said
    private void Toast(string text)
    {
        _toast?.QueueFree();
        AddChild(_toast = new CanvasLayer { Name = "SkillToast", Layer = 26 });
        var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        label.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        label.OffsetTop = 150f;
        label.AddThemeFontSizeOverride("font_size", 24);
        label.AddThemeConstantOverride("outline_size", 8);
        label.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        _toast.AddChild(label);
        var mine = _toast;
        CreateTween().TweenCallback(Callable.From(() => { if (_toast == mine) { mine.QueueFree(); _toast = null; } })).SetDelay(5f);
    }
    private CanvasLayer _toast;
}

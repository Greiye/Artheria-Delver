using System.Collections.Generic;

namespace ParkourClasses;

// For a game where a class's skills are learned one by one. Without a list (enemies, the training hall) all of them are known
public partial class ClassController
{
    public const string Unlearned = "Locked";

    // Class and its own button, as Skill.Class and Skill.Home
    public IReadOnlySet<(string Class, PadSlot Home)> Learned { get; set; }

    internal bool HasLearned(string name, PadSlot home) => Learned?.Contains((name, home)) != false;

    // Nothing of the class's own behind it, as with the shared guard and shove, is always known
    private bool Knows(PadSlot? home) => home is not { } slot || Learned == null || HasLearned(Kit.Definition.Name, slot) || Kit.TakesOver(slot);

    // The skill behind a button of the fighting layout. Some moves only tell the class what to pick
    private PadSlot? HomeOf(FightMove move) => move.Home ?? (move.Pick < 0 ? null
        : Kit is WizardKit ? FightingLayout.SkillSlots[move.Pick] : Kit is BardKit ? PadSlot.LT : PadSlot.RT);

    // The class has something on this button of its own layout, and it isn't learned yet
    public bool IsLocked(PadSlot slot) => Learned != null && Kit is not (null or MixKit) && Kit.ActionOn(slot) != null && !Knows(slot);
}

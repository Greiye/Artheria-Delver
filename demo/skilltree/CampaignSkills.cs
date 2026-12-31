using System.Collections.Generic;
using System.Linq;
using ParkourClasses;
using ParkourMovement;
using SkillTree;

// What has been learned in the campaign. It begins with nothing, trainers met on the way teach disciplines, and each milestone gives points
// for them. While a DemoPlayer has one, only what is learned works.
public sealed class CampaignSkills
{
    public sealed record Milestone(string Id, string Said, int Points);

    // In the order they come. 60 in all
    public static readonly Milestone[] Milestones =
    [
        new("weapon", "A weapon of your own", 3), new("brawl", "The taproom is quiet", 5), new("wave", "The second lot is down", 5), new("dealbreaker", "The Dealbreaker is beaten", 8),
        new("temple", "Up at the temple", 8), new("artifact", "The artifact is yours", 5), new("guardian", "The guardian is still", 12), new("gold", "The gold room", 5), new("escape", "Out alive", 9),
    ];

    // What the way through the temple is built for: its climb, then the gallery (over, under, over) and the chasm
    private static readonly Maneuver[] FirstMoves = [Maneuver.Mantle, Maneuver.LedgeGrab, Maneuver.Vault, Maneuver.Slide, Maneuver.CatLeap];

    public SkillTreeState State { get; } = new() { Points = 0 };
    public HashSet<(string, PadSlot)> Skills { get; private set; } = new();
    public HashSet<Maneuver> Moves { get; private set; } = new();
    private readonly Dictionary<(string Skill, Gain Gain), float> _gains = new();
    private readonly Dictionary<string, int> _attributes = new();
    private readonly HashSet<string> _reached = new();

    // Each only once, also when a fight is done over. Null when it was reached before
    public Milestone Reach(string id)
    {
        var one = Milestones.First(m => m.Id == id);
        if (!_reached.Add(id)) return null;
        State.Points += one.Points;
        return one;
    }

    // For starting in a later part: everything up to and with this one
    public void ReachedAlready(string id)
    {
        foreach (var m in Milestones) { Reach(m.Id); if (m.Id == id) return; }
    }

    // Whoever hands over a class's weapon shows the first of it
    public void Hand(string className)
    {
        if (SkillTreeData.Discipline(className) is null || !State.Taught.Add(className)) return;
        Give(SkillTreeData.StartOf(className));
    }

    // The companion shows how to climb, and what else the legs can do
    public void ShowMoves()
    {
        if (!State.Taught.Add(SkillTreeData.Climbing)) return;
        State.Taught.Add(SkillTreeData.Parkour);
        Give(FirstMoves.Select(m => SkillTreeData.Node(SkillTreeData.IdOf(m))));
    }

    // The island teacher shows how elven is read. True the first time
    public bool ShowElven() => Meet(SkillTreeData.ElvenTongue);
    // Whoever is spoken to in a language knows of it from then on, and how it is written
    public bool Meet(string language)
    {
        if (SkillTreeData.Discipline(language) is not { } tongue || !State.Taught.Add(tongue.Name)) return false;
        Give([tongue.Root]);
        return true;
    }
    // Words worked out with her cost nothing
    public void GiveWords(string group) => Give([SkillTreeData.Node(SkillTreeData.IdOfWords(group))]);
    public bool ReadsElven => State.Taught.Contains(SkillTreeData.ElvenTongue);
    public bool KnowsWords(string group, string language = SkillTreeData.ElvenTongue) => State.Owned.Contains(SkillTreeData.IdOfWords(group, language));

    // One that isn't learned by levels is read and heard with its words
    public bool Knows(string group, string language, Section section) => State.Owned.Contains(SkillTreeData.IdOf(group, language, Tongues.Of(language)?.Levels == true ? section : Section.Words));

    private void Give(IEnumerable<NodeDef> nodes)
    {
        foreach (var n in nodes.Where(n => n != null)) State.Owned.Add(n.Id);
        Refresh();
    }

    // After something was bought or taken back
    public void Refresh()
    {
        var owned = State.Owned.Select(SkillTreeData.Node).ToArray();
        Skills = [.. owned.Where(n => n.Slot != null).Select(n => (n.Discipline, n.Slot.Value))];
        Moves = [.. owned.Where(n => n.Move != null).Select(n => n.Move.Value)];
        _gains.Clear();
        _attributes.Clear();
        foreach (var n in owned)
        {
            if (n.Gain is { } gain) _gains[(n.For, gain)] = _gains.GetValueOrDefault((n.For, gain)) + SkillTreeData.GainStep;
            if (n.Kind == NodeKind.Attribute) _attributes[n.For] = _attributes.GetValueOrDefault(n.For) + 1;
        }
    }

    // How much better a skill has become, as a share, and the points an attribute has got
    public float Gained(string skillId, Gain gain) => _gains.GetValueOrDefault((skillId, gain));
    public int Added(string attribute) => _attributes.GetValueOrDefault(attribute);
}

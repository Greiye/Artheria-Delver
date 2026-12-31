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

    // In the order they come. 14 in all
    public static readonly Milestone[] Milestones =
    [
        new("weapon", "A weapon of your own", 1), new("brawl", "The taproom is quiet", 1), new("wave", "The second lot is down", 1), new("dealbreaker", "The Dealbreaker is beaten", 2),
        new("temple", "Up at the temple", 2), new("artifact", "The artifact is yours", 1), new("guardian", "The guardian is still", 3), new("gold", "The gold room", 1), new("escape", "Out alive", 2),
    ];

    // What the way through the temple is built for: its climb, then the gallery (over, under, over) and the chasm
    private static readonly Maneuver[] FirstMoves = [Maneuver.Mantle, Maneuver.LedgeGrab, Maneuver.Vault, Maneuver.Slide, Maneuver.CatLeap];

    public SkillTreeState State { get; } = new() { Points = 0 };
    public HashSet<(string, PadSlot)> Skills { get; private set; } = new();
    public HashSet<Maneuver> Moves { get; private set; } = new();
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

    private void Give(IEnumerable<NodeDef> nodes)
    {
        foreach (var n in nodes) State.Owned.Add(n.Id);
        Refresh();
    }

    // After something was bought or taken back
    public void Refresh()
    {
        var owned = State.Owned.Select(SkillTreeData.Node).ToArray();
        Skills = [.. owned.Where(n => n.Slot != null).Select(n => (n.Discipline, n.Slot.Value))];
        Moves = [.. owned.Where(n => n.Move != null).Select(n => n.Move.Value)];
    }
}

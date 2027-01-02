using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

// What there is to do, read off where the story stands. Nothing is kept here: the chapter already knows how far the player is.
public static class QuestLog
{
    public sealed record Step(string Text, bool Done);
    public sealed record Quest(string Group, string Title, string Story, string Picture, Step[] Steps)
    {
        public bool Done => Steps.Length > 0 && Steps.All(s => s.Done);
    }

    private sealed record Line(string Title, string Story, string Picture, params string[] Steps);

    private static readonly Line[] Delve =
    [
        new("Find the Dealmaker", "They say he drinks at The Last Coin, at the end of the street. His boys are in a mood tonight, so get something sharp before you go in.", "res://demo/menu/campaign.jpg",
            "Buy a weapon at the red awning", "Ask at the bar of The Last Coin", "Win the fight in the tavern", "Beat the Dealbreaker", "Agree what the Dealmaker lends you"),
        new("Climb to the temple", "There is a temple past the old road, and something in it hums. Nobody he has sent has come back up.", "res://demo/menu/climbing.jpg",
            "Leave the town behind", "Climb the wall to the temple door"),
        new("Fetch the thing that hums", "You keep what gold you can carry. He keeps the thing that hums.", "res://demo/menu/parkour.jpg",
            "Get through the ruin and the cave mouth", "Cross the causeway and the scythe gallery", "Break the guardian", "Take what it was guarding"),
        new("Get out alive", "Taking it was the easy part. The temple is coming down.", "res://demo/menu/random.jpg",
            "Climb out before the temple falls"),
    ];

    // How many of all the steps are behind the player
    private static int Behind(Chapter1 chapter, DelveIntro intro) => chapter.Now switch
    {
        Chapter1.Phase.Floor1 => 7, Chapter1.Phase.Floor2 => 8, Chapter1.Phase.Golem => 9, Chapter1.Phase.Gold => 10, Chapter1.Phase.Floor3 => 11, Chapter1.Phase.Done => 12,
        _ => intro?.Now switch
        {
            null or DelveIntro.Beat.Opening or DelveIntro.Beat.Street => 0,
            DelveIntro.Beat.Tavern => 1,
            DelveIntro.Beat.WaveOne or DelveIntro.Beat.Call or DelveIntro.Beat.WaveTwo => 2,
            DelveIntro.Beat.BossEntry or DelveIntro.Beat.Boss => 3,
            DelveIntro.Beat.Offer or DelveIntro.Beat.Haggle => 4,
            DelveIntro.Beat.Leaving => 5,
            _ => 6,
        },
    };

    public static List<Quest> Of(DemoPlayer player)
    {
        var all = new List<Quest>();
        var map = player.GetParent();
        if (map.GetNodeOrNull<Chapter1>("Chapter1") is { } chapter)
        {
            int behind = Behind(chapter, map.GetNodeOrNull<DelveIntro>("DelveIntro")), first = 0;
            foreach (var line in Delve)
            {
                // Only what has been asked of the player so far, and of that the steps up to the one they are on
                if (behind < first) break;
                var steps = line.Steps.Select((s, i) => (Text: s, At: first + i)).Where(s => s.At <= behind).Select(s => new Step(s.Text, s.At < behind)).ToArray();
                bool whole = steps.Length == line.Steps.Length && steps.All(s => s.Done);
                all.Add(new(whole ? "Done" : DelveIntro.Title, line.Title, line.Story, line.Picture, steps));
                first += line.Steps.Length;
            }
        }
        else if (player.Task != "")
        {
            string[] said = player.Task.Split(": ", 2);
            all.Add(new("Training", said[0], said.Length > 1 ? said[1] : "", null, []));
        }
        return [.. all.Where(q => q.Group != "Done"), .. all.Where(q => q.Group == "Done")];
    }

    // The line the game shows now, without its title
    public static string Now(DemoPlayer player, bool pad) => player.Task == "" ? "" : MoveList.Fill(player.Task.Split(": ", 2)[^1], pad);
}

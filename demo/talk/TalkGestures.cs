using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// What the body does with a word. For one arm: how far it comes up in front and out to the side, how far the elbow bends, and how far the forearm turns
// in across the chest, in degrees. For the head: down, and how often it shakes. Both is with two arms
public sealed record TalkGesture(string Name, float Lift = 0f, float Out = 0f, float Bend = 0f, float In = 0f, float Nod = 0f, float Shake = 0f, bool Both = false)
{
    public bool Arms => Lift != 0f || Bend != 0f;
}

// Which word goes with which gesture, and when each word of a line is heard. Words nobody knows are acted out too: that is how a player can guess them
public static class TalkGestures
{
    private static readonly Dictionary<string, TalkGesture> _words = Words(
        (new("hand on the chest", 24f, 4f, 82f, 66f), "me we our"),
        (new("hand out to you", 52f, 4f, 22f), "you stranger friend child elf"),
        (new("raised hand", 48f, 26f, 88f, -8f), "hello farewell"),
        (new("open arms", 40f, 26f, 40f, -14f, Both: true), "welcome peace free please thanks"),
        (new("who knows", 20f, 16f, 78f, -26f, Both: true), "who what where why how"),
        (new("fist", 38f, 4f, 105f, 12f, 4f), "guard danger death"),
        (new("point down", 30f, 14f, 6f, Nod: 13f), "below here water stone dark sleep"),
        (new("point up", 118f, 12f, 34f, -4f, -12f), "star light temple tree"),
        (new("point aside", 58f, 48f, 12f, Nod: 0f), "door go seek there"),
        (new("palm up", 30f, 8f, 62f, 6f), "give gold help open talk"),
        (new("hand to the head", 102f, -20f, 122f, 0f, 5f), "remember see"),
        (new("shake", Shake: 13f), "not"),
        (new("nod", Nod: 12f), "yes queen"));

    private static Dictionary<string, TalkGesture> Words(params (TalkGesture Gesture, string Words)[] all) => all.SelectMany(g => g.Words.Split(' ').Select(w => (w, g.Gesture))).ToDictionary(g => g.w, g => g.Gesture);

    // By the id of a word of our languages, or by any English word
    public static TalkGesture Of(string word) => _words.GetValueOrDefault(Vocabulary.IdOf(word) ?? word.ToLowerInvariant());
    public static IEnumerable<string> All => _words.Keys;

    // seconds: how long each run is heard. A long word takes longer to say; one of ours as long as the next
    public static List<(float At, TalkGesture Gesture)> Of(IReadOnlyList<(string Text, bool Foreign)> runs, IReadOnlyList<float> seconds)
    {
        var found = new List<(float, TalkGesture)>();
        float start = 0f;
        for (int i = 0; i < runs.Count; i++)
        {
            var words = Regex.Matches(runs[i].Text, "[A-Za-z']+").Select(m => m.Value).ToArray();
            float Long(string word) => runs[i].Foreign ? 1f : word.Length + 1f;
            float each = Math.Max(seconds[i] - SpokenLines.PauseAfter(runs[i].Text), 0f) / Math.Max(words.Sum(Long), 1f), at = start;
            foreach (string word in words)
            {
                if (Of(word) is { } gesture) found.Add((at, gesture));
                at += Long(word) * each;
            }
            start += seconds[i];
        }
        return found;
    }
}

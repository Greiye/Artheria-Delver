using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// How somebody of a people sounds: how high (Hz), how big their mouth is (over 1 is smaller, and brighter), the seconds a syllable takes, how much
// of a growl is in it, how far an r rolls, how much breath there is, and how far it goes up and down from one syllable to the next
public sealed record Timbre(float Pitch, float Mouth = 1f, float Syllable = 0.17f, float Rough = 0f, float Roll = 0f, float Breath = 1f, float Swing = 0f);

// A language: its sounds, its voice, how it is written and its words. All languages have a word for the same forty things (Elven.Words), in the same
// five groups, so a line of dialogue written once can be said in any of them. A new one is an entry in Tongues.All with a list in RaceTongues.cs.
public sealed class Tongue
{
    public string Name { get; }
    public string[] Sounds { get; }                     // what a syllable can begin with or a word end in. Each has a shape of its own in the script
    public Timbre Voice { get; }
    public string Look { get; }                         // what the writing looks like to someone who can't read it
    public GlyphWord[] Words { get; }
    public string Tint { get; }                         // of its words in a subtitle
    public bool Levels { get; init; }                   // learned in five levels of three sections, one after another. The others by a group of words at a time
    public bool Recorded { get; init; } = true;         // there are clips of it in demo/voices. Without, the voice is made in code
    public WorldTongue World { get; init; }             // what it can be swapped for
    public WorldTongue Real => Tongues.RealWorld ? World : null;
    public string Shown => Real?.Name ?? Name;
    public string Said(GlyphWord word) => Real?.Words[word.Id] ?? word.Spoken;
    private readonly Func<GlyphWord, (Godot.Vector2[] Points, bool Filled)[]> _script;
    private readonly Dictionary<string, GlyphWord> _words;
    private readonly Dictionary<GlyphWord, (Godot.Vector2[], bool)[]> _drawn = new();

    public Tongue(string name, string sounds, Timbre voice, string tint, string look, Func<Tongue, GlyphWord, (Godot.Vector2[], bool)[]> script, GlyphWord[] words)
    {
        (Name, Sounds, Voice, Tint, Look, Words) = (name, sounds.Split(' '), voice, tint, look, words);
        _script = w => script(this, w);
        _words = words.ToDictionary(w => w.Id);
    }

    public GlyphWord Word(string id) => _words.GetValueOrDefault(id);
    public IEnumerable<GlyphWord> Of(string group) => Words.Where(w => w.Group == group);
    public int Sound(string s) => Array.IndexOf(Sounds, s);
    public (Godot.Vector2[] Points, bool Filled)[] Draw(GlyphWord word) => _drawn.TryGetValue(word, out var d) ? d : _drawn[word] = _script(word);

    // "Stranger, do not seek the gold" as somebody hears it who only knows some of the words: those in English, the others as they are said.
    // The little words of English (the, do, of) have none of their own. They come with the word they stand by
    public Heard Hear(string english, Func<string, bool> knows)
    {
        if (Real?.Of(english) is { } line) return Hear(english, line, knows);
        var parts = Part.Matches(english).Select(m => (Word: m.Groups[1].Value, Tail: m.Groups[2].Value)).ToArray();
        var ids = parts.Select(p => Vocabulary.IdOf(p.Word)).ToArray();
        bool Ends(int i) => parts[i].Tail.IndexOfAny(['.', '!', '?']) >= 0;
        // Whom a little word belongs to: the next word of the sentence, and at its end the one before
        int Host(int i)
        {
            for (int k = i; k < parts.Length; k++) { if (ids[k] != null) return k; if (Ends(k)) break; }
            for (int k = i - 1; k >= 0 && !Ends(k); k--) if (ids[k] != null) return k;
            return -1;
        }
        var pieces = new List<(string Text, bool Foreign)>();
        var said = new List<GlyphWord>();
        int known = 0;
        bool first = true, going = false;
        var runs = new List<(string Text, bool Foreign)>();
        void Add(string word, string tail, bool foreign, string id = null)
        {
            pieces.Add((first ? char.ToUpper(word[0]) + word[1..] : word, foreign));
            pieces.Add((tail, false));
            string aloud = (foreign ? id : pieces[^2].Text) + (tail.Contains(',') ? "," : "");
            if (going && runs[^1].Foreign == foreign) runs[^1] = ($"{runs[^1].Text} {aloud}", foreign);
            else runs.Add((aloud, foreign));
            first = false;
            going = true;
        }
        for (int i = 0; i < parts.Length; i++)
        {
            var (word, tail) = parts[i];
            if (ids[i] is { } id)
            {
                var own = Word(id);
                bool understood = knows(own.Group);
                said.Add(own);
                if (understood) known++;
                Add(understood ? word : Said(own), tail, !understood, id);
            }
            else if (!Vocabulary.IsLittle(word) || Host(i) is var h && (h < 0 || knows(Word(ids[h]).Group))) Add(word, tail, false);
            else if (tail.Trim() != "" && pieces.Count > 0) pieces[^1] = (tail, false);         // left out, but not the comma after it
            if (!Ends(i)) continue;
            if (going) runs[^1] = (runs[^1].Text + tail.First(c => c is '.' or '!' or '?'), runs[^1].Foreign);
            (first, going) = (true, false);
            said.Add(null);
        }
        while (said.Count > 0 && said[^1] == null) said.RemoveAt(said.Count - 1);
        return new([.. pieces], [.. said], [.. runs], known, english.TrimEnd().EndsWith('?'));
    }

    // In a language of the real world a piece of the line is known when all of its words are
    private Heard Hear(string english, (string English, string Own)[] line, Func<string, bool> knows)
    {
        var pieces = new List<(string, bool)>();
        var said = new List<GlyphWord>();
        var (runs, acts) = (new List<(string Text, bool Foreign)>(), new List<(string Text, bool Foreign)>());
        var written = new List<(string, string, string[])>();
        int known = 0;
        bool going = false;
        foreach (var (words, own) in line)
        {
            var here = Part.Matches(words).Select(m => Vocabulary.IdOf(m.Groups[1].Value)).Where(id => id != null).Select(Word).ToArray();
            bool foreign = !here.All(w => knows(w.Group)), ends = words[^1] is '.' or '!' or '?';
            if (!foreign) known += here.Length;
            said.AddRange(here);
            if (ends) said.Add(null);
            written.Add((own, words, [.. here.Select(w => w.Group)]));
            pieces.Add((foreign ? own : words, foreign));
            pieces.Add((" ", false));
            string act = foreign ? string.Join(' ', here.Select(w => w.Id)) + (ends || words[^1] == ',' ? words[^1..] : "") : words;
            if (going && runs[^1].Foreign == foreign) (runs[^1], acts[^1]) = (($"{runs[^1].Text} {pieces[^2].Item1}", foreign), ($"{acts[^1].Text} {act}", foreign));
            else { runs.Add((pieces[^2].Item1, foreign)); acts.Add((act, foreign)); }
            going = !ends;
        }
        pieces.RemoveAt(pieces.Count - 1);
        if (said[^1] == null) said.RemoveAt(said.Count - 1);
        return new([.. pieces], [.. said], [.. runs], known, english.TrimEnd().EndsWith('?')) { Acts = [.. acts], Written = [.. written] };
    }
    private static readonly Regex Part = new(@"([A-Za-z']+)([^A-Za-z']*)");
}

// Words has a null where a sentence ends. Runs is what is said in one go, in English or in the other language, with the ids of the words for the latter:
// "I guard this", "door.", "Who are you?"
public sealed record Heard((string Text, bool Foreign)[] Pieces, GlyphWord[] Words, (string Text, bool Foreign)[] Runs, int Known, bool Question)
{
    // The same as Runs, but always with the ids of the words: for the hands
    public (string Text, bool Foreign)[] Acts { get => field ?? Runs; init; }
    // A line in a language of the real world as it is written, with the English of every piece and the groups its words are from. Null in one of ours
    public (string Own, string English, string[] Groups)[] Written { get; init; }
    public int Count => Words.Count(w => w != null);
    public string Plain => string.Concat(Pieces.Select(p => p.Text));
    // For a RichTextLabel
    public string Marked(string tint)
    {
        var text = new StringBuilder();
        foreach (var (piece, foreign) in Pieces)
        {
            string safe = piece.Replace("[", "[lb]");
            text.Append(foreign ? $"[color=#{tint}][i]{safe}[/i][/color]" : safe);
        }
        return text.ToString();
    }
}

// Which English words stand for one of the forty, and which are too little to be said
public static class Vocabulary
{
    private static readonly Dictionary<string, string> _forms = Forms(
        "hello hi greetings", "farewell goodbye", "thanks thank", "please", "yes", "friend friends", "peace", "welcome",
        "me i my mine", "you your yours", "we us our ours", "elf elves elven", "stranger strangers", "child children", "queen queens", "who whose",
        "go goes going went gone", "see sees saw seen look", "seek seeks sought", "help helps", "talk talks talked speak speaks", "give gives gave given", "open opens opened", "remember remembers",
        "gold", "water", "stone stones", "light lights", "door doors", "star stars", "tree trees", "temple temples",
        "danger dangerous", "not no don't isn't can't won't never", "free", "dark darkness", "death dead", "below under beneath", "guard guards", "sleep sleeps slept asleep");
    private static readonly HashSet<string> _little = [.. ("a an the is are am be was were to of in on at and or but with for from do does did will would can could may must it its this that these those there here so if as by up "
        + "down out into has have had let all more than then now very too just he she his her him they them their one what where when how").Split(' ')];

    private static Dictionary<string, string> Forms(params string[] lines) => lines.Select(l => l.Split(' ')).SelectMany(l => l.Select(w => (w, l[0]))).ToDictionary(t => t.w, t => t.Item2);

    public static string IdOf(string word) => _forms.GetValueOrDefault(word.ToLowerInvariant());
    public static bool IsLittle(string word) => _little.Contains(word.ToLowerInvariant());
    // What a line has that no language has a word for. Names are allowed: they have a capital
    public static IEnumerable<string> Unsayable(string english) => Regex.Matches(english, @"[A-Za-z']+").Select(m => m.Value).Where(w => IdOf(w) == null && !IsLittle(w) && !char.IsUpper(w[0]));
}

public static class Tongues
{
    public static readonly Tongue Elven = new("Elven", "s v n m r l y h t d k sh", new(235f), "8ff0c4", "Vines with leaves, rings and dots", (_, w) => ElvenScript.Of(w), global::Elven.Words);
    public static readonly Tongue[] All = [Elven, .. RaceTongues.All];
    // Whether those that have one give way to a language of the real world
    public static bool RealWorld { get => _realWorld; set { if (_realWorld != value) { _realWorld = value; Changed?.Invoke(); } } }
    public static event Action Changed;
    private static bool _realWorld;
    public static Tongue Of(string name) => Array.Find(All, t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

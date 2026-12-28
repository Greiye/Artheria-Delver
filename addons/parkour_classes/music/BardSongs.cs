using System;
using System.Collections.Generic;
using System.Linq;

namespace ParkourClasses;

public enum Song { March, Anthem, Lullaby, Drums }
public enum Ritual { Sleep, Mending }

// A melody by its steps in the scale, one digit each, 1 to 8. For a fight song that is the opening, which casts it, and the verse is what comes after.
public sealed record Tune(string Name, string Title, string Steps, string Does, Verse Verse = null);

public readonly record struct VerseNote(double At, int Step, double Length)
{
    public double End => At + Length;
}

// What to play once a song is cast, over and over: notes with their lengths and rests, in beats from its start. Written as in ABC, a way to write folk tunes as text:
// C to c are notes 1 to 8, z a rest, a number after it its length in beats (2, 3/2, / for a half), > a dot that the next note pays for, | a bar and || the end of a phrase.
public sealed class Verse
{
    public int Meter { get; }
    public double Pickup { get; }                   // beats before the first whole bar
    public double Length { get; }
    public VerseNote[] Notes { get; }
    public (int Step, double At, double Length)[] All { get; }      // rests too, as step 0
    public int[] Phrases { get; }                   // the index of the first note of each, and then the number of notes

    public Verse(int meter, string text, double pickup = 0)
    {
        (Meter, Pickup) = (meter, pickup);
        var all = new List<(int, double, double)>();
        var starts = new List<int> { 0 };
        double at = 0, share = 1;
        int notes = 0;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i++];
            if (c == '|')
            {
                if (i < text.Length && text[i] == '|') { i++; starts.Add(notes); }
                continue;
            }
            if (c == ' ') continue;
            int step = "zCDEFGABc".IndexOf(c);
            if (step < 0) throw new FormatException($"'{c}' is not a note in \"{text}\"");
            int from = i;
            while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '/')) i++;
            var parts = text[from..i].Split('/');
            double length = (parts[0] == "" ? 1 : int.Parse(parts[0])) / (parts.Length < 2 ? 1.0 : parts[1] == "" ? 2 : int.Parse(parts[1])) * share;
            share = 1;
            if (i < text.Length && text[i] == '>') { i++; length *= 1.5; share = 0.5; }
            all.Add((step, at, length));
            if (step > 0) notes++;
            at += length;
        }
        starts.Add(notes);
        (All, Length, Phrases) = ([.. all], at, [.. starts.Distinct()]);
        Notes = [.. All.Where(n => n.Step > 0).Select(n => new VerseNote(n.At, n.Step, n.Length))];
    }

    // The nth note, counting on into the next time round, in beats from the first start
    public VerseNote this[int n] => Notes[n % Notes.Length] is var note ? note with { At = note.At + Length * (n / Notes.Length) } : default;

    // Every push comes at least this long after the one before, once round and into the next
    public double Shortest => Enumerable.Range(0, Notes.Length).Min(i => this[i + 1].At - this[i].At);
}

public static class BardSongs
{
    public const int Phrase = 4, Meter = 3;     // notes to an opening, beats in a bar of every ritual so far
    public const float Fastest = 0.33f;         // seconds between two pushes: what a thumb can do that also has to fight

    public static readonly Tune[] Songs =
    [
        new("March", "When the Saints", "1345", "haste", new(4, "z C E F | G4 || z C E F | G4 || z C E F | G2 E2 || C2 E2 | D4")),
        new("Anthem", "Ode to Joy", "3345", "damage", new(4, "E E F G || G F E D || C C D E || E>D D2")),
        new("Lullaby", "Brahms' Lullaby", "3353", "slow", new(3, "E/E/ | G3/2 E/ E || G z E/G/ | c B3/2 A/ | A G", 1)),
        new("Drums", "Drums", "1515", "shockwaves", new(4, "C G C G || C z/G/ C G")),
    ];

    // One note to a beat, in three
    public static readonly Tune[] Rituals =
    [
        new("Sleep", "Brahms' Lullaby", "335335358765", "foes sleep"),
        new("Mending", "Amazing Grace", "14466654421", "allies heal while it goes on"),
    ];

    // What is left of a line that may still become one of these: its longest end that one of them begins with
    internal static string Trim(string line, IEnumerable<string> tunes)
    {
        while (line != "" && !tunes.Any(t => t.StartsWith(line, StringComparison.Ordinal))) line = line[1..];
        return line;
    }
}

public enum Heard { Nothing, Fits, Cast, Stronger, Kept, Weaker, Broke }

// Follows what is played in a fight: which song it is, how far along, and how strong. All times are in beats; it knows nothing of the Bard.
// A song goes on by itself. Each phrase is judged once it is over: nearly all of it right makes the song stronger, half keeps it up, less weakens it, and nothing played is no harm.
public sealed class SongRun
{
    public const int Strongest = 3;
    public const double Good = 0.8, Fair = 0.5;
    private static readonly string[] Openings = [.. BardSongs.Songs.Select(s => s.Steps)];

    private readonly Queue<bool> _strange = new();  // of the last four notes, whether each was not the verse's
    private readonly HashSet<int> _hit = new();
    private int _phrase, _round, _pushes;           // which phrase is being played, and how often it was pushed
    private bool _joined;                           // the phrase before was played too

    public SongRun(double window) => Window = window;
    public double Window { get; }                   // beats, either side of a note
    public Song? Now { get; private set; }
    public int Level { get; private set; }
    public double Start { get; private set; }       // when the verse first begins
    public string Line { get; private set; } = "";  // the last notes, if a song begins with them
    public Verse Verse => Now is { } song ? BardSongs.Songs[(int)song].Verse : null;
    private int First => _round * Verse.Notes.Length + Verse.Phrases[_phrase];
    private int Last => _round * Verse.Notes.Length + Verse.Phrases[_phrase + 1] - 1;

    public void Clear() { (Now, Level) = (null, 0); Forget(); _hit.Clear(); }
    public void Forget() { Line = ""; _strange.Clear(); }

    public VerseNote At(int n) => Verse[n] is var note ? note with { At = Start + note.At } : default;
    public bool WasHit(int n) => _hit.Contains(n);

    // On another opening the wheel shows that one: it has begun, and not with the verse's own notes
    public bool Strayed => Now != null && Line.Length > 1 && _strange.TakeLast(Line.Length).All(s => s);

    // The next note of the verse that can still be played, or was not
    public int Next(double at)
    {
        int n = First;
        while (_hit.Contains(n) || At(n).At < at - Window) n++;
        return n;
    }

    // inTime is whether it is on the beat, or halfway, for an opening
    public Heard Hear(int step, double at, bool inTime)
    {
        bool fits = false;
        if (Now != null)
        {
            _pushes++;
            for (int n = First; At(n).At <= at + Window; n++)
                if (!_hit.Contains(n) && Math.Abs(At(n).At - at) <= Window && At(n).Step == step) { _hit.Add(n); fits = true; break; }
        }
        if (!inTime) { Forget(); return fits ? Heard.Fits : Heard.Nothing; }
        _strange.Enqueue(!fits);
        if (_strange.Count > BardSongs.Phrase) _strange.Dequeue();
        Line = BardSongs.Trim(Line + step, Openings);
        // The verse may have an opening in it. A note of it has to be strange for another song, and two to begin this one again
        if (Array.IndexOf(Openings, Line) is >= 0 and var found)
        {
            if (Now == null || _strange.Count(s => s) >= (Now == (Song)found ? 2 : 1)) { Cast((Song)found, at); return Heard.Cast; }
            Line = "";
        }
        return fits || (Now == null && Line != "") ? Heard.Fits : Heard.Nothing;
    }

    private void Cast(Song song, double at)
    {
        (Level, Now) = (Now == song ? Level : 1, song);
        Start = Math.Floor(at + 0.5) + 1;
        (_phrase, _round, _pushes, _joined) = (0, 0, 0, true);
        _hit.Clear();
        Forget();
    }

    // Judges the phrase that has just ended, if one has
    public Heard Tick(double at)
    {
        if (Now == null || at <= At(Last).At + Window) return Heard.Nothing;
        int notes = Last - First + 1, hits = Enumerable.Range(First, notes).Count(_hit.Contains), pushes = _pushes;
        double share = (double)hits / Math.Max(notes, pushes);
        bool joined = _joined;
        (_joined, _pushes) = (pushes > 0, 0);
        if (++_phrase + 1 >= Verse.Phrases.Length) { (_phrase, _round) = (0, _round + 1); _hit.RemoveWhere(n => n < First - Verse.Notes.Length); }
        if (pushes == 0) return Heard.Nothing;
        if (share >= Good) { Level = Math.Min(Strongest, Level + 1); return Heard.Stronger; }
        if (share >= Fair) return Heard.Kept;
        if (!joined) return Heard.Nothing;          // came in halfway
        if (--Level > 0) return Heard.Weaker;
        Clear();
        return Heard.Broke;
    }

    // The notes that would fit now, the likeliest first: of the song that is on, then of any that has been begun
    public IEnumerable<int> Wanted(double at, int picked)
    {
        if (Now != null && !Strayed) yield return At(Next(at)).Step;
        foreach (var opening in Openings.OrderBy(o => o != Openings[picked])) if (opening.StartsWith(Line, StringComparison.Ordinal)) yield return opening[Line.Length] - '0';
    }

    // The opening to show, and how far along it is
    public (Tune Tune, int Place) Opening(int picked)
    {
        int at = Openings[picked].StartsWith(Line, StringComparison.Ordinal) ? picked : Array.FindIndex(Openings, o => o.StartsWith(Line, StringComparison.Ordinal));
        return (BardSongs.Songs[at], Line.Length);
    }
}

// The same for the rituals, which take the whole tune. A value, so a note played a moment late can be taken back.
public readonly record struct RitualRun(string Line, Ritual? Now, int Place)
{
    private static readonly string[] Tunes = [.. BardSongs.Rituals.Select(r => r.Steps)];
    public static RitualRun Empty => new("", null, 0);

    // Done is the ritual finished with this note, On the one that this note keeps going
    public (RitualRun Next, Ritual? Done, Ritual? On) Hear(int step)
    {
        if (Now is { } now && Tunes[(int)now][Place] - '0' == step) return (this with { Place = (Place + 1) % Tunes[(int)now].Length }, null, now);
        string line = BardSongs.Trim(Line + step, Tunes);
        return Array.IndexOf(Tunes, line) is >= 0 and var done ? (new("", (Ritual)done, 0), (Ritual)done, null) : (new(line, null, 0), null, null);
    }

    public IEnumerable<int> Wanted
    {
        get
        {
            if (Now is { } now) { yield return Tunes[(int)now][Place] - '0'; yield break; }
            foreach (var tune in Tunes) if (tune.StartsWith(Line, StringComparison.Ordinal)) yield return tune[Line.Length] - '0';
        }
    }

    // Null until one has been begun
    public (Tune Tune, int Place)? Shown
    {
        get
        {
            if (Now is { } now) return (BardSongs.Rituals[(int)now], Place);
            string line = Line;
            return line == "" ? null : (BardSongs.Rituals[Array.FindIndex(Tunes, t => t.StartsWith(line, StringComparison.Ordinal))], line.Length);
        }
    }
}

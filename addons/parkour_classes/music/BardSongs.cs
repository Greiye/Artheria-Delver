using System;
using System.Collections.Generic;
using System.Linq;

namespace ParkourClasses;

public enum Song { March, Anthem, Lullaby, Drums, Shanty, Rag, WarDrums, Reel }
public enum Ritual { Sleep, Mending, Dawn }

// A melody by its steps in the scale, one digit each, 1 to 8. For a fight song that is the opening, which casts it, and the verse is what comes after.
public sealed record Tune(string Name, string Title, string Steps, string Does, Verse Verse = null)
{
    public bool Quick { get; init; }                // a ritual with two notes to a beat, in 9/8
}

public readonly record struct VerseNote(double At, int Step, double Length)
{
    public bool Sharp { get; init; }                // sounds half a step up, and is pushed like the plain one
    public int Roll { get; init; } = 1;             // so many quick notes for one push
    public double End => At + Length;
}

// What to play once a song is cast, over and over: notes with their lengths and rests, in beats from its start. Written as in ABC, a way to write folk tunes as text:
// C to c are notes 1 to 8, z a rest, ^ a sharp, a number after it its length (2, 3/2, / for a half), > a dot that the next note pays for, - a tie to the next one, | a bar and || the end of a phrase.
// (3 is a triplet, three in the time of two. [ccc] is a roll: one push, and the instrument does the rest.
// The time is written as on paper. Under a 4 a length of 1 is a beat, under an 8 it is half of one, so 6/8 is three beats long and 7/8 three and a half.
public sealed class Verse
{
    public string Sign { get; }                     // "6/8"
    public double Meter { get; }                    // beats in a bar
    public double[] Groups { get; }                 // what a foot taps in a bar, in beats
    public double Pickup { get; }                   // beats before the first whole bar
    public double Length { get; }
    public VerseNote[] Notes { get; }
    public VerseNote[] All { get; }      // rests too, as step 0
    public int[] Phrases { get; }                   // the index of the first note of each, and then the number of notes

    public Verse(string sign, string text, double pickup = 0)
    {
        double unit = sign.EndsWith("/8") ? 0.5 : 1;
        Groups = sign switch { "6/8" => [1.5, 1.5], "7/8" => [1.5, 1, 1], _ => [.. Enumerable.Repeat(1.0, int.Parse(sign.Split('/')[0]))] };
        (Sign, Meter, Pickup) = (sign, Groups.Sum(), pickup);
        var all = new List<VerseNote>();
        var starts = new List<int> { 0 };
        double at = 0, share = 1;
        int notes = 0, triplet = 0, roll = 0;       // notes left of the triplet, and notes so far in the roll
        bool sharp = false, tied = false, rolling = false;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i++];
            if (c == '|')
            {
                if (i < text.Length && text[i] == '|') { i++; starts.Add(notes); }
                continue;
            }
            if (c == ' ') continue;
            if (c == '^') { sharp = true; continue; }
            if (c == '-') { tied = true; continue; }
            if (c == '(') { triplet = int.Parse(text[i++..i]); continue; }
            if (c == '[') { (rolling, roll) = (true, 0); continue; }
            if (c == ']') { rolling = false; continue; }
            int step = "zCDEFGABc".IndexOf(c);
            if (step < 0) throw new FormatException($"'{c}' is not a note in \"{text}\"");
            int from = i;
            while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '/')) i++;
            var parts = text[from..i].Split('/');
            double length = (parts[0] == "" ? 1 : int.Parse(parts[0])) / (parts.Length < 2 ? 1.0 : parts[1] == "" ? 2 : int.Parse(parts[1])) * share * unit * (triplet > 0 ? 2.0 / 3 : 1);
            (share, triplet) = (1, Math.Max(0, triplet - 1));
            if (i < text.Length && text[i] == '>') { i++; length *= 1.5; share = 0.5; }
            if (tied || (rolling && roll > 0)) all[^1] = all[^1] with { Length = all[^1].Length + length, Roll = rolling ? roll + 1 : 1 };
            else { all.Add(new(at, step, length) { Sharp = sharp }); if (step > 0) notes++; }
            if (rolling) roll++;
            (sharp, tied) = (false, false);
            at += length;
        }
        starts.Add(notes);
        (All, Length, Phrases) = ([.. all], at, [.. starts.Distinct()]);
        Notes = [.. All.Where(n => n.Step > 0)];
    }

    // The nth note, counting on into the next time round, in beats from the first start
    public VerseNote this[int n] => Notes[n % Notes.Length] is var note ? note with { At = note.At + Length * (n / Notes.Length) } : default;

    // Every push comes at least this long after the one before, once round and into the next
    public double Shortest => Enumerable.Range(0, Notes.Length).Min(i => this[i + 1].At - this[i].At);
}

public static class BardSongs
{
    public const int Phrase = 4, Meter = 3;     // notes to an opening, beats in a bar of a ritual that is not quick
    public const float Fastest = 0.33f;         // seconds between two pushes: what a thumb can do that also has to fight

    public static readonly Tune[] Songs =
    [
        new("March", "When the Saints", "1345", "haste", new("4/4", "z C E F | G4 || z C E F | G4 || z C E F | G2 E2 || C2 E2 | D4")),
        new("Anthem", "Ode to Joy", "3345", "damage", new("4/4", "E E F G || G F E D || C C D E || E>D D2")),
        new("Lullaby", "Brahms' Lullaby", "3353", "slow", new("3/4", "E/E/ | G3/2 E/ E || G z E/G/ | c B3/2 A/ | A G", 1)),
        new("Drums", "Drums", "1515", "shockwaves", new("4/4", "C G C G || C z/G/ C G")),
        new("Shanty", "Row, Row, Row Your Boat", "1112", "breath comes back", new("6/8", "C3 C3 | C2D E3 || E2D E2F | G6 || [ccc] [GGG] | [EEE] [CCC] || G2F E2D | C6")),
        new("Rag", "The Entertainer", "2238", "light feet", new("4/4", "D/^D/ | E/c E/c E/c/- | c2 z", 1)),
        new("War Drums", "Mars", "1551", "firm footing", new("5/4", "[(3C/C/C/] G G C/C/ G")),
        new("Reel", "Seven Steps", "5312", "foes stumble", new("7/8", "G3 E2 C2 | D3 F2 A2 || G3 B2 c2 | G7")),
    ];

    // One note to a beat, in three. A quick one has three to a beat and a half
    public static readonly Tune[] Rituals =
    [
        new("Sleep", "Brahms' Lullaby", "335335358765", "foes sleep"),
        new("Mending", "Amazing Grace", "14466654421", "allies heal while it goes on"),
        new("Dawn", "Jesu, Joy of Man's Desiring", "12354465587853123", "raises the fallen") { Quick = true },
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
    public static readonly Song[] Every = Enum.GetValues<Song>();

    private Song[] _of;
    private string[] _openings;
    // The songs that can be cast, no two of them with the same opening
    public Song[] Of { get => _of; set { (_of, _openings) = (value, [.. value.Select(s => BardSongs.Songs[(int)s].Steps)]); Clear(); } }
    private readonly Queue<bool> _strange = new();  // of the last four notes, whether each was not the verse's
    private readonly HashSet<int> _hit = new();
    private int _phrase, _round, _pushes;           // which phrase is being played, and how often it was pushed
    private bool _joined;                           // the phrase before was played too

    public SongRun(double window, Song[] of = null) { Window = window; Of = of ?? Every; }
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
        Line = BardSongs.Trim(Line + step, _openings);
        // The verse may have an opening in it. A note of it has to be strange for another song, and two to begin this one again
        if (Array.IndexOf(_openings, Line) is >= 0 and var place)
        {
            var found = _of[place];
            if (Now == null || _strange.Count(s => s) >= (Now == found ? 2 : 1)) { Cast(found, at); return Heard.Cast; }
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
        foreach (var opening in _openings.OrderBy(o => o != _openings[picked])) if (opening.StartsWith(Line, StringComparison.Ordinal)) yield return opening[Line.Length] - '0';
    }

    // The opening to show, and how far along it is
    public (Tune Tune, int Place) Opening(int picked)
    {
        int at = _openings[picked].StartsWith(Line, StringComparison.Ordinal) ? picked : Array.FindIndex(_openings, o => o.StartsWith(Line, StringComparison.Ordinal));
        return (BardSongs.Songs[(int)_of[at]], Line.Length);
    }
}

// The same for the rituals, which take the whole tune. A value, so a note played a moment late can be taken back.
public readonly record struct RitualRun(Ritual[] Of, string Line = "", Ritual? Now = null, int Place = 0)
{
    private static Tune TuneOf(Ritual rite) => BardSongs.Rituals[(int)rite];
    public bool Begun => Now != null || Line is { Length: > 0 };
    public RitualRun Afresh() => new(Of);

    // Done is the ritual finished with this note, On the one that this note keeps going
    public (RitualRun Next, Ritual? Done, Ritual? On) Hear(int step)
    {
        if (Now is { } now && TuneOf(now).Steps[Place] - '0' == step) return (this with { Place = (Place + 1) % TuneOf(now).Steps.Length }, null, now);
        string line = BardSongs.Trim(Line + step, Of.Select(r => TuneOf(r).Steps));
        foreach (var rite in Of) if (TuneOf(rite).Steps == line) return (new(Of, "", rite), rite, null);
        return (new(Of, line), null, null);
    }

    public IEnumerable<int> Wanted
    {
        get
        {
            if (Now is { } now) { yield return TuneOf(now).Steps[Place] - '0'; yield break; }
            foreach (var rite in Of) if (TuneOf(rite).Steps is var tune && tune.StartsWith(Line, StringComparison.Ordinal)) yield return tune[Line.Length] - '0';
        }
    }

    // Null until one has been begun
    public (Tune Tune, int Place)? Shown
    {
        get
        {
            if (Now is { } now) return (TuneOf(now), Place);
            if (Line != "") foreach (var rite in Of) if (TuneOf(rite).Steps.StartsWith(Line, StringComparison.Ordinal)) return (TuneOf(rite), Line.Length);
            return null;
        }
    }
}

// What the player's Bard has learned, and the songs prepared from it: only these can be cast. Other Bards know them all.
public static class SongBook
{
    public const int Places = 4, RitePlaces = 2;
    private static readonly Song[] First = [Song.March, Song.Anthem, Song.Lullaby, Song.Drums];
    private static readonly Ritual[] FirstRites = [Ritual.Sleep, Ritual.Mending];
    private static readonly HashSet<Song> _songs = [.. First];
    private static readonly HashSet<Ritual> _rites = [.. FirstRites];

    // A new array with every change
    public static Song[] Set { get; private set; } = First;
    public static Ritual[] Rites { get; private set; } = FirstRites;
    public static IEnumerable<Song> Songs => _songs;
    public static IEnumerable<Ritual> Rituals => _rites;
    public static event Action Changed;

    public static bool Knows(Song song) => _songs.Contains(song);
    public static bool Knows(Ritual rite) => _rites.Contains(rite);
    public static bool Learn(Song song) { bool isNew = _songs.Add(song); if (isNew) Changed?.Invoke(); return isNew; }
    public static bool Learn(Ritual rite) { bool isNew = _rites.Add(rite); if (isNew) Changed?.Invoke(); return isNew; }

    // Into this place of the set. If it is in another already, the two change places
    public static bool Prepare(Song song, int place) { if (!Knows(song)) return false; Set = Put(Set, song, place); Changed?.Invoke(); return true; }
    public static bool Prepare(Ritual rite, int place) { if (!Knows(rite)) return false; Rites = Put(Rites, rite, place); Changed?.Invoke(); return true; }

    private static T[] Put<T>(T[] set, T what, int place)
    {
        T[] now = [.. set];
        if (Array.IndexOf(now, what) is >= 0 and var at) now[at] = now[place];
        now[place] = what;
        return now;
    }

    public static void Forget()
    {
        _songs.Clear(); _songs.UnionWith(First);
        _rites.Clear(); _rites.UnionWith(FirstRites);
        (Set, Rites) = (First, FirstRites);
        Changed?.Invoke();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace ParkourClasses;

public enum Song { March, Anthem, Lullaby, Drums }
public enum Ritual { Sleep, Mending }

// A melody by its steps in the scale, one digit each, 1 to 8. The first four of a fight song are what casts it.
public sealed record Tune(string Name, string Title, string Steps, string Does);

public static class BardSongs
{
    public const int Phrase = 4, Meter = 3;     // notes to a phrase of a fight song, beats in a bar of every ritual so far

    public static readonly Tune[] Songs =
    [
        new("March", "When the Saints", "134513453132", "haste"),
        new("Anthem", "Ode to Joy", "334554321123", "damage"),
        new("Lullaby", "Brahms' Lullaby", "335335358766", "slow"),
        new("Drums", "Drums", "151515151155", "shockwaves"),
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

public enum Heard { Nothing, Fits, Cast, Phrase, Slipped, Broke }

// Follows what is played in a fight: which song it is, how far along, and how strong. Knows nothing of time or of the Bard.
public sealed class SongRun
{
    public const int Strongest = 3;
    private static readonly string[] Openings = [.. BardSongs.Songs.Select(s => s.Steps[..BardSongs.Phrase])];

    public Song? Now { get; private set; }
    public int Level { get; private set; }
    public int Place { get; private set; }          // of the next note in its tune
    public string Line { get; private set; } = "";  // the last notes, if a song begins with them
    public bool Strayed { get; private set; }       // the last note was not of the song that is on

    public void Clear() => (Now, Level, Place, Line, Strayed) = (null, 0, 0, "", false);
    public void Forget() => Line = "";

    public Heard Hear(int step, bool inTime)
    {
        if (!inTime) { Line = ""; return Now == null ? Heard.Nothing : Slip(); }
        Line = BardSongs.Trim(Line + step, Openings);
        if (Now is { } song && BardSongs.Songs[(int)song].Steps is var steps && steps[Place] - '0' == step)
        {
            Strayed = false;
            if (Line.Length == BardSongs.Phrase) Line = "";
            Place = (Place + 1) % steps.Length;
            if (Place % BardSongs.Phrase != 0) return Heard.Fits;
            Level = Math.Min(Strongest, Level + 1);
            return Heard.Phrase;
        }
        if (Array.IndexOf(Openings, Line) is >= 0 and var found)
        {
            (Now, Level, Place, Line, Strayed) = ((Song)found, Now == (Song)found ? Level : 1, BardSongs.Phrase, "", false);
            return Heard.Cast;
        }
        if (Now == null) return Line == "" ? Heard.Nothing : Heard.Fits;
        // On the way into another song only the first strange note costs anything
        if (Line.Length < 2) return Slip();
        (Strayed, Place) = (true, Place - Place % BardSongs.Phrase);
        return Heard.Fits;
    }

    private Heard Slip()
    {
        (Strayed, Place) = (Line != "", Place - Place % BardSongs.Phrase);
        if (--Level > 0) return Heard.Slipped;
        (Now, Place, Strayed) = (null, 0, false);
        return Heard.Broke;
    }

    // The notes that would fit next, the likeliest first: of the song that is on, then of any that has been begun
    public IEnumerable<int> Wanted(int picked)
    {
        if (Now is { } song && !Strayed) yield return BardSongs.Songs[(int)song].Steps[Place] - '0';
        foreach (var opening in Openings.OrderBy(o => o != Openings[picked])) if (opening.StartsWith(Line, StringComparison.Ordinal)) yield return opening[Line.Length] - '0';
    }

    // The tune to show and how far along it is
    public (Tune Tune, int Place) Shown(int picked)
    {
        if (Now is { } song && !Strayed) return (BardSongs.Songs[(int)song], Place);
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

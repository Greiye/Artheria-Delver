using System;
using System.Collections.Generic;
using System.Linq;

// The elven language: its words, how they are put together, the scenes the island teacher acts them out in, and what is written in the temple.
// Made for this game. No word is taken from Tolkien's languages or any other (checked against their dictionaries on 2026-12-31), so keep it that way
// when adding one. A word is written from its sound (ElvenScript), so a new one needs no drawing: add it to a group, and to two scenes.
//   Sounds: a syllable is a vowel (a e i o u), or one of s v n m r l y h t d k sh and a vowel. Three at most.
//   Sentences: who, (not), does, what, and a question mark last.
public sealed record GlyphWord(string Id, string Gloss, string Group, string Spoken)
{
    // A word that ends in a sound has it alone at the end, with ' ' for a vowel (no elven word does)
    public (string Consonant, char Vowel)[] Syllables { get; } = Elven.Split(Spoken);
}

public sealed record ChatScene(string Group, string Context, string[] Line);

public static class Elven
{
    public const string Greetings = "Greetings", People = "People", Actions = "Actions", Things = "Things", Warnings = "Warnings";
    // In the order she teaches them. Each is a page of the notebook and a skill in the tree
    public static readonly string[] Groups = [Greetings, People, Actions, Things, Warnings];
    public const int MostSyllables = 3;

    public static readonly GlyphWord[] Words =
    [
        .. Group(Greetings, ("hello", "sela"), ("farewell", "ovana"), ("thanks", "mirelu"), ("please", "eyani"), ("yes", "vae"), ("friend", "lumeri"), ("peace", "solavi"), ("welcome", "avenu")),
        .. Group(People, ("me", "ivo"), ("you", "asu"), ("we", "ivasu"), ("elf", "ilumi"), ("stranger", "doravu"), ("child", "tuvashi"), ("queen", "reyasha"), ("who", "keva")),
        .. Group(Actions, ("go", "kare"), ("see", "hane"), ("seek", "tovi"), ("help", "yola"), ("talk", "reva"), ("give", "mura"), ("open", "kolie"), ("remember", "oshani")),
        .. Group(Things, ("gold", "dorai"), ("water", "nuve"), ("stone", "kodu"), ("light", "lueni"), ("door", "hamoe"), ("star", "itari"), ("tree", "vashe"), ("temple", "shovali")),
        .. Group(Warnings, ("danger", "karasha"), ("not", "yeku"), ("free", "livae"), ("dark", "noru"), ("death", "morashu"), ("below", "duhe"), ("guard", "shakori"), ("sleep", "umasi")),
    ];

    public static IEnumerable<GlyphWord> Group(string name, params (string Gloss, string Spoken)[] words) => words.Select(w => new GlyphWord(w.Gloss, w.Gloss, name, w.Spoken));
    private static readonly Dictionary<string, GlyphWord> _words = Words.ToDictionary(w => w.Id);
    private static readonly ILookup<string, GlyphWord> _groups = Words.ToLookup(w => w.Group);
    public static GlyphWord Word(string id) => _words.GetValueOrDefault(id);
    public static IEnumerable<GlyphWord> Of(string group) => _groups[group];

    public static (string, char)[] Split(string spoken)
    {
        var all = new List<(string, char)>();
        string held = "";
        foreach (char c in spoken)
            if ("aeiou".Contains(c)) { all.Add((held, c)); held = ""; }
            else held += c;
        if (held != "") all.Add((held, ' '));
        return [.. all];
    }

    // The scenes are the dictionary. Each is for a group, uses only words from that one and those before it, and every word is in two of its group's
    public static readonly ChatScene[] Scenes =
    [
        new(Greetings, "She looks up from her notebook, waves at you and smiles.", ["hello", "friend"]),
        new(Greetings, "A traveler steps in from the cold. She waves them over and pulls out a chair.", ["hello", "welcome"]),
        new(Greetings, "You push the bread closer to her. She touches her heart, then takes a piece.", ["thanks", "friend"]),
        new(Greetings, "Two drinkers raise their fists. She steps between them, palms open, until they sit.", ["please", "peace"]),
        new(Greetings, "The barkeeper lifts a jug and an eyebrow. She nods and holds out her cup.", ["yes", "please"]),
        new(Greetings, "He fills it. She nods again and touches her heart.", ["yes", "thanks"]),
        new(Greetings, "An old woman buttons her coat. She hugs her at the door and waves her off into the quiet night.", ["farewell", "peace"]),
        new(Greetings, "A fiddler packs up to leave. She waves until he is out of sight.", ["farewell", "friend"]),
        new(Greetings, "She pats the seat beside her and pours you some tea.", ["welcome", "friend"]),

        new(People, "She taps her own chest, then tucks her hair behind a pointed ear.", ["me", "elf"]),
        new(People, "She taps her chest, points at you, then hooks her two little fingers together.", ["me", "you", "we"]),
        new(People, "She points at you, then at the dust of far roads on your boots.", ["you", "stranger"]),
        new(People, "She nods at a hooded drinker by the wall, lifts both hands and shrugs.", ["who", "stranger"]),
        new(People, "She holds a palm at knee height, taps her own chest and laughs at the memory.", ["me", "child"]),
        new(People, "The barkeeper's little girl runs past. She waves, and gets a wave back.", ["hello", "child"]),
        new(People, "She draws a crown above a pointed ear, and bows her head to it.", ["queen", "elf"]),
        new(People, "She taps the crowned face she drew and tilts her head at you: do you know this one?", ["who", "queen"]),
        new(People, "She hooks her little fingers together again and nods at the two cups of tea.", ["we", "friend"]),

        new(Actions, "She taps her chest, then walks two fingers across the table toward the door.", ["me", "go"]),
        new(Actions, "She points at you, then at the road outside, and raises her eyebrows.", ["you", "go"]),
        new(Actions, "She shades her eyes, looks around the room, and stops at you.", ["me", "see", "you"]),
        new(Actions, "You both lean on the sill and look out at the lanterns.", ["we", "see"]),
        new(Actions, "Her pencil is gone. She pats her pockets, and the two of you look under the table.", ["we", "seek"]),
        new(Actions, "The little girl is hiding. She looks behind the curtain, loudly, where she isn't.", ["me", "seek", "child"]),
        new(Actions, "You have found the pencil. She holds out her palm for it.", ["you", "give", "me"]),
        new(Actions, "She lays a pressed flower in your hand and closes your fingers over it.", ["me", "give", "you"]),
        new(Actions, "The table wobbles. She waves you over, and you lift it together with her.", ["you", "help", "me"]),
        new(Actions, "Your bootlace has come undone, and your hands are full. She kneels and ties it.", ["me", "help", "you"]),
        new(Actions, "She taps your lips, then cups a hand behind her ear.", ["you", "talk"]),
        new(Actions, "She rests her chin on her hand. The evening goes by, story after story, hers and yours.", ["we", "talk"]),
        new(Actions, "She tugs at the lid of a jar, gives up, and passes it to you.", ["please", "you", "open"]),
        new(Actions, "The shutter is stuck. You push together until it swings wide.", ["we", "open"]),
        new(Actions, "She closes her eyes and hums a song from very long ago.", ["me", "remember"]),
        new(Actions, "She taps your forehead, then her own chest, and looks at you for a moment.", ["you", "remember", "me"]),

        new(Things, "She holds a coin up to the lamp and squints at it.", ["me", "see", "gold"]),
        new(Things, "A purse splits, and bright coins roll over the floor. Half the room dives after them.", ["seek", "gold"]),
        new(Things, "She fills your cup from the jug.", ["me", "give", "water"]),
        new(Things, "She drops a pebble into her cup. It splashes you both.", ["stone", "water"]),
        new(Things, "She turns up the lamp until the whole corner glows.", ["me", "give", "light"]),
        new(Things, "She points through the window at the brightest spark in the night sky.", ["see", "star", "light"]),
        new(Things, "She points across the room, turns a handle in the air and pushes.", ["open", "door"]),
        new(Things, "She draws roots and high branches, with a spark of the night sky caught in the top.", ["tree", "star"]),
        new(Things, "She raps on the table, then points out at the branches it came from.", ["see", "tree"]),
        new(Things, "She draws pillars and a carved roof, high on a mountain, and knocks on the wall beside her.", ["stone", "temple"]),
        new(Things, "Between the pillars she draws a great gate, standing shut.", ["temple", "door"]),

        new(Warnings, "A bottle smashes by the bar. She catches your sleeve before you step in the glass.", ["danger", "not", "go"]),
        new(Warnings, "She cups a hand over the lamp until the corner is black.", ["not", "light", "dark"]),
        new(Warnings, "She points at the floorboards, then lower, and walks her fingers down into the shadow under the table.", ["go", "below", "dark"]),
        new(Warnings, "She opens her hands, and a moth flutters up out of them.", ["you", "free"]),
        new(Warnings, "She spreads her arms to the whole room, the open road, the sky.", ["we", "free"]),
        new(Warnings, "She lays her cheek on her hands and snores a little.", ["me", "sleep"]),
        new(Warnings, "She draws something huge in front of a gate, made of rock, its eyes shut.", ["guard", "sleep"]),
        new(Warnings, "She stands stiff as a spear and glares at the whole room. Then she laughs.", ["me", "guard"]),
        new(Warnings, "She draws a skull at its feet and taps it twice. She isn't smiling now.", ["danger", "death"]),
        new(Warnings, "She draws stairs going down from it, and more skulls.", ["death", "below"]),
    ];

    // The page she is on: the first that isn't known yet, and after the last one all of them again
    public static int[] ScenesOf(string group) => [.. Enumerable.Range(0, Scenes.Length).Where(i => group == null || Scenes[i].Group == group)];

    // Cut into the stone in front of the temple, a line at a time, and what it says in full
    public static readonly (string[] Line, string Means)[] TempleStone =
    [
        (["stranger", "not", "seek", "gold"], "Stranger, do not seek the gold."),
        (["stone", "open", "below"], "The stone opens below."),
        (["guard", "sleep", "dark"], "A guard sleeps in the dark."),
        (["light", "help", "you"], "Light will help you."),
    ];

    // --- Answering her ---
    public static readonly string[] Subjects = ["me", "you", "we", "elf", "child", "queen", "stranger", "friend"];
    public static readonly string[] Verbs = ["go", "see", "seek", "help", "talk", "give", "open", "remember", "sleep"];
    public static readonly string[] Objects = ["me", "you", "we", "elf", "child", "queen", "friend", "gold", "water", "stone", "light", "door", "star", "tree", "temple", "danger"];
    private static readonly HashSet<string> _someone = [.. Subjects];

    // What a doing word can be done to
    public static bool Fits(string verb, string what) => verb switch
    {
        "sleep" => what == null,
        "go" => what is null or "door" or "tree" or "temple" or "water",
        "help" or "talk" => what == null || _someone.Contains(what),
        "give" => what is "gold" or "water" or "stone" or "light",
        "open" => what is null or "door" or "temple",
        _ => true,
    };
}

// A spoken reply: who, (not), does, what, (?), of known words only.
public sealed record Sentence(string Subject, bool Not, string Verb, string Object, bool Question)
{
    public string[] Line => [.. new[] { Subject, Not ? "not" : null, Verb, Object, Question ? "?" : null }.Where(x => x != null)];
    public bool Speakable(Func<string, bool> known) => Line.Where(id => id != "?").All(known);

    // Hearts only, never a penalty: a sentence she can make sense of earns
    // one, anything else gets a puzzled tilt of the head.
    public bool Lands() => Subject != Object && Elven.Fits(Verb, Object);
}

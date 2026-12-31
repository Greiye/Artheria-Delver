using System;
using System.Collections.Generic;
using System.Linq;

// The tavern corner teacher, pure core (Michael, 2026-12-26 scope correction):
// ONE island teacher NPC in the tavern, just for fun, no hooks into haggle,
// dungeon, loot or progression. She speaks both: Chat is a ~12-word glyph
// puzzle (context clues, guess notebook, one all-or-nothing sketch validation
// page, sentence-block replies), Lesson is Japanese (greetings, self-
// introduction, numbers/prices, respect register first, hiragana a-row).
// Affection hearts are the only feedback. Nothing in here touches Godot, so
// tests/language_corner_test.tscn can drive every rule headless.
//
// Knowledge split (locked default): character knowledge (guesses, validated
// glyphs, hearts) lives in the save; player mastery (ever validated, kana,
// lesson sessions, romaji fade) is global. The host persists the two apart.
public enum LanguageMode { Off, InWorld, Study, Both }

public static class LanguageCornerRules
{
    // The Languages system card's mode setting (1/2/3 below), default both.
    public static double ModeSetting = 3;

    // System card on/off is the off switch; its mode setting picks the rest.
    // Setting values: 1 in-world only, 2 study only, 3 both (default).
    public static LanguageMode Mode(bool systemOn, double setting) =>
        !systemOn ? LanguageMode.Off
        : setting < 1.5 ? LanguageMode.InWorld
        : setting < 2.5 ? LanguageMode.Study
        : LanguageMode.Both;

    public static bool ChatOn(LanguageMode mode) => mode is LanguageMode.InWorld or LanguageMode.Both;
    public static bool LessonOn(LanguageMode mode) => mode is LanguageMode.Study or LanguageMode.Both;

    // Romaji is plain in the first lesson session, faded from the second on.
    public static bool RomajiFaded(int lessonSessions) => lessonSessions > 1;
}

// One glyph word. Strokes are polylines in a 0..1 box (procedural, no image
// assets); the category frame is drawn around them by the panel, so words of
// a kind look related: person arch, action chevron, object square, other
// diamond. Syllable is what the synth blip says, pitched by category.
public sealed record GlyphWord(string Id, string Gloss, string Category, string Syllable, float[][][] Strokes);

public sealed record ChatScene(string Context, string[] Line);

public static class LanguageCornerData
{
    private static float[][] P(params (float X, float Y)[] pts) =>
        pts.Select(p => new[] { p.X, p.Y }).ToArray();

    public static readonly GlyphWord[] Words =
    [
        new("hello", "hello", "other", "sa", [P((0.3f, 0.8f), (0.3f, 0.35f)), P((0.5f, 0.8f), (0.5f, 0.25f)), P((0.7f, 0.8f), (0.7f, 0.35f)), P((0.25f, 0.55f), (0.75f, 0.55f))]),
        new("me", "me", "person", "mi", [P((0.5f, 0.2f), (0.5f, 0.55f)), P((0.5f, 0.55f), (0.3f, 0.85f)), P((0.5f, 0.55f), (0.7f, 0.85f)), P((0.35f, 0.35f), (0.5f, 0.45f), (0.65f, 0.35f))]),
        new("you", "you", "person", "tu", [P((0.5f, 0.2f), (0.5f, 0.55f)), P((0.5f, 0.55f), (0.3f, 0.85f)), P((0.5f, 0.55f), (0.7f, 0.85f)), P((0.2f, 0.4f), (0.8f, 0.4f))]),
        new("go", "go", "action", "ra", [P((0.2f, 0.5f), (0.65f, 0.5f)), P((0.5f, 0.3f), (0.7f, 0.5f), (0.5f, 0.7f)), P((0.2f, 0.75f), (0.45f, 0.75f))]),
        new("see", "see", "action", "ke", [P((0.15f, 0.5f), (0.5f, 0.25f), (0.85f, 0.5f), (0.5f, 0.75f), (0.15f, 0.5f)), P((0.5f, 0.42f), (0.5f, 0.58f))]),
        new("seek", "seek", "action", "so", [P((0.35f, 0.2f), (0.6f, 0.2f), (0.6f, 0.5f), (0.35f, 0.5f), (0.35f, 0.2f)), P((0.6f, 0.5f), (0.85f, 0.8f))]),
        new("gold", "gold", "object", "zol", [P((0.5f, 0.15f), (0.8f, 0.4f), (0.65f, 0.8f), (0.35f, 0.8f), (0.2f, 0.4f), (0.5f, 0.15f)), P((0.35f, 0.45f), (0.65f, 0.45f))]),
        new("danger", "danger", "other", "gra", [P((0.5f, 0.15f), (0.85f, 0.8f), (0.15f, 0.8f), (0.5f, 0.15f)), P((0.5f, 0.4f), (0.5f, 0.62f))]),
        new("not", "not", "other", "nu", [P((0.25f, 0.25f), (0.75f, 0.75f)), P((0.75f, 0.25f), (0.25f, 0.75f))]),
        new("free", "free", "other", "li", [P((0.2f, 0.7f), (0.45f, 0.35f), (0.65f, 0.55f), (0.85f, 0.25f)), P((0.45f, 0.35f), (0.4f, 0.65f))]),
        new("help", "help", "action", "ha", [P((0.5f, 0.2f), (0.5f, 0.8f)), P((0.2f, 0.5f), (0.8f, 0.5f)), P((0.3f, 0.3f), (0.7f, 0.7f))]),
        new("talk", "talk", "action", "wa", [P((0.2f, 0.25f), (0.8f, 0.25f), (0.8f, 0.6f), (0.45f, 0.6f), (0.3f, 0.8f), (0.3f, 0.6f), (0.2f, 0.6f), (0.2f, 0.25f)), P((0.35f, 0.42f), (0.65f, 0.42f))]),
    ];

    public static GlyphWord Word(string id) => Words.FirstOrDefault(w => w.Id == id);

    // Context is the dictionary: she acts each line out at her corner table.
    // Every word shows in at least two scenes, which is what opens the
    // validation page. Lines are S-V-O, not before the verb, question last.
    public static readonly ChatScene[] Scenes =
    [
        new("She looks up from her notebook, waves at you, and smiles.", ["hello", "you"]),
        new("She points at her own chest, then at her mouth, then at you.", ["me", "talk", "you"]),
        new("She points at herself, then walks two fingers across the table toward the door.", ["me", "go"]),
        new("She holds a coin up to the lamplight and squints at it.", ["me", "see", "gold"]),
        new("She pats her pockets, peers under the table, and shakes her head at the empty floor.", ["me", "seek", "gold"]),
        new("A bottle smashes by the bar. She winces and holds up a flat palm toward it.", ["danger", "not", "go"]),
        new("She mimes a cage door swinging wide and a bird fluttering up from her hands.", ["you", "free"]),
        new("She beckons you closer and mimes lifting something heavy together.", ["you", "help", "me"]),
        new("She points at you, then at the road outside, and raises her eyebrows.", ["you", "go"]),
        new("She shades her eyes and scans the room, then points at you.", ["me", "see", "you"]),
        new("She taps her notebook, points at you, and tilts her head, listening.", ["you", "talk", "me"]),
        new("She shakes her head hard at a dice game in the corner and pushes imaginary coins away.", ["me", "not", "seek", "gold"]),
        new("She waves both hands, laughing, when a patron offers her a drink she does not want.", ["not", "help"]),
        new("She spreads her arms to the whole room, free as the evening air through the door.", ["me", "free"]),
        new("She points at the broken glass on the floor, then at your boots, worried.", ["you", "see", "danger"]),
        new("She waves at the barkeeper, then at you, introducing you across the room.", ["hello", "me"]),
    ];

    // Sentence-block reply slots. Only validated glyphs may be spoken.
    public static readonly string[] Subjects = ["me", "you"];
    public static readonly string[] Verbs = ["go", "see", "seek", "help", "talk"];
    public static readonly string[] Objects = ["me", "you", "gold", "danger", "free"];

    // Japanese, respect register first. Phrases are UNVALIDATED pending a
    // native-speaker check (validated: false everywhere, shown in the UI).
    public sealed record Phrase(string Group, string Japanese, string Romaji, string Meaning, bool Validated = false);

    public static readonly Phrase[] Phrases =
    [
        new("Greetings", "おはようございます", "ohayou gozaimasu", "good morning (polite)"),
        new("Greetings", "こんにちは", "konnichiwa", "hello / good afternoon"),
        new("Greetings", "こんばんは", "konbanwa", "good evening"),
        new("Greetings", "ありがとうございます", "arigatou gozaimasu", "thank you very much"),
        new("Greetings", "すみません", "sumimasen", "excuse me / sorry to trouble you"),
        new("Greetings", "お願いします", "onegai shimasu", "please (when asking for something)"),
        new("Introducing yourself", "はじめまして", "hajimemashite", "pleased to meet you (first meeting)"),
        new("Introducing yourself", "わたしは ___ です", "watashi wa ___ desu", "I am ___"),
        new("Introducing yourself", "よろしくお願いします", "yoroshiku onegai shimasu", "please treat me well / nice to meet you"),
        new("Introducing yourself", "どこから来ましたか", "doko kara kimashita ka", "where did you come from? (polite)"),
        new("Numbers and prices", "いち、に、さん、よん、ご", "ichi, ni, san, yon, go", "1, 2, 3, 4, 5"),
        new("Numbers and prices", "ろく、なな、はち、きゅう、じゅう", "roku, nana, hachi, kyuu, juu", "6, 7, 8, 9, 10"),
        new("Numbers and prices", "いくらですか", "ikura desu ka", "how much is it?"),
        new("Numbers and prices", "___円です", "___-en desu", "it is ___ yen"),
        new("Numbers and prices", "高いですね", "takai desu ne", "it is expensive, isn't it"),
    ];

    // Hiragana a-row: the one kana-to-sound page in this slice.
    public static readonly (string Kana, string Sound)[] KanaARow =
        [("あ", "a"), ("い", "i"), ("う", "u"), ("え", "e"), ("お", "o")];
}

// What this character knows: guesses, validated glyphs, hearts, and which
// scenes each word was seen in. Saved with the character.
public sealed class LanguageCharacter
{
    public Dictionary<string, string> Guesses = new();          // word id -> guessed gloss
    public HashSet<string> Validated = new();                   // word ids locked in
    public Dictionary<string, HashSet<int>> SeenIn = new();     // word id -> scene indexes
    public int Hearts;
    public int SceneAt;                                         // next chat scene

    public void See(int scene)
    {
        foreach (string id in LanguageCornerData.Scenes[scene].Line)
        {
            if (!SeenIn.TryGetValue(id, out var seen)) SeenIn[id] = seen = new();
            seen.Add(scene);
        }
    }

    public int Contexts(string id) => SeenIn.TryGetValue(id, out var seen) ? seen.Count : 0;

    // The sketch page opens once every word on it has been seen in two
    // distinct contexts; new contexts are the hint, there is no other.
    public bool PageOpen => LanguageCornerData.Words.All(w => Contexts(w.Id) >= 2);

    public void Guess(string id, string gloss)
    {
        if (Validated.Contains(id)) return;
        gloss = (gloss ?? "").Trim().ToLowerInvariant();
        if (gloss == "") Guesses.Remove(id); else Guesses[id] = gloss;
    }

    // All-or-nothing, no wrong-slot hint: true locks every word in, false
    // says only that the page is not right yet.
    public bool ValidatePage()
    {
        if (!PageOpen) return false;
        if (!LanguageCornerData.Words.All(w => Guesses.TryGetValue(w.Id, out var g) && g == w.Gloss)) return false;
        foreach (var w in LanguageCornerData.Words) Validated.Add(w.Id);
        return true;
    }

    public bool PageDone => Validated.Count == LanguageCornerData.Words.Length;
}

// What the player has learned, across characters: global mastery file.
public sealed class LanguageMastery
{
    public HashSet<string> EverValidated = new();
    public bool KanaDone;
    public int LessonSessions;
    public HashSet<string> PhrasesHeard = new();
}

// A spoken reply: S [not] V [O] [?], validated glyphs only.
public sealed record Sentence(string Subject, bool Not, string Verb, string Object, bool Question)
{
    public string[] Line => new[] { Subject, Not ? "not" : null, Verb, Object, Question ? "?" : null }
        .Where(x => x != null).ToArray();

    public bool Speakable(LanguageCharacter who) =>
        Line.Where(id => id != "?").All(who.Validated.Contains);

    // Hearts only, never a penalty: a sentence she can make sense of (or a
    // kind one) earns one; anything else gets a puzzled tilt of the head.
    public bool Lands() =>
        (Subject, Verb, Object) switch
        {
            ("you", "help", "me") => true,
            ("me", "help", "you") => true,
            ("me", "seek", "gold") => true,
            ("me", "see", "you") => true,
            ("you", "free", _) => true,
            ("me", "free", _) => true,
            ("me", "talk", "you") => true,
            ("you", "talk", "me") => true,
            (_, "go", _) when Not => true,          // warning her off, or staying
            (_, _, "danger") when Not => true,
            _ => Question && Verb is "seek" or "see" or "help",
        };
}

// The kana page: match each kana to its sound chip, all-or-nothing like the
// sketch page, no wrong-slot hint.
public sealed class KanaPage
{
    public Dictionary<string, string> Picks = new();            // kana -> sound

    public bool Validate() =>
        LanguageCornerData.KanaARow.All(k => Picks.TryGetValue(k.Kana, out var s) && s == k.Sound);
}

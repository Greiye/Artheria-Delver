using System;
using System.Collections.Generic;
using System.Linq;

// The tavern corner teacher, pure core: ONE island teacher NPC in the tavern.
// She speaks two languages. Chat is elven (Elven.cs): she acts words out, you
// work them out page by page in a notebook, and answer in them. Each page is a
// skill of the tree too (Languages), and there are elven words to read in the
// temple. Lesson is Japanese (greetings, self-introduction, numbers/prices,
// respect register first, hiragana a-row). Nothing in here touches Godot, so
// tests/language_corner_test.tscn can drive every rule headless.
//
// Knowledge split (locked default): character knowledge (guesses, validated
// words, hearts) lives in the save; player mastery (ever validated, kana,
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

// The elven words, scenes and rules are in Elven.cs.
public static class LanguageCornerData
{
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

    // Hiragana a-row: the one kana-to-sound page in this slice. First shown with its sounds, then matched in another order.
    public static readonly (string Kana, string Sound, string As)[] KanaARow =
        [("あ", "a", "father"), ("い", "i", "machine"), ("う", "u", "flute"), ("え", "e", "bed"), ("お", "o", "more")];
    public static readonly int[] KanaMatchOrder = [2, 0, 4, 1, 3];
}

// What this character knows: guesses, validated words, hearts, and which
// scenes each word was seen in. Saved with the character.
public sealed class LanguageCharacter
{
    public Dictionary<string, string> Guesses = new();          // word id -> guessed meaning
    public HashSet<string> Validated = new();                   // word ids locked in
    public Dictionary<string, HashSet<int>> SeenIn = new();     // word id -> scene indexes
    public int Hearts;
    public int SceneAt;                                         // next chat scene, within the page she is on

    public void See(int scene)
    {
        foreach (string id in Elven.Scenes[scene].Line)
        {
            if (!SeenIn.TryGetValue(id, out var seen)) SeenIn[id] = seen = new();
            seen.Add(scene);
        }
    }

    public int Contexts(string id) => SeenIn.TryGetValue(id, out var seen) ? seen.Count : 0;

    // A page opens once every word on it has been seen in two different
    // scenes; new scenes are the hint, there is no other.
    public bool PageOpen(string group) => Elven.Of(group).All(w => Contexts(w.Id) >= 2);

    public void Guess(string id, string gloss)
    {
        if (Validated.Contains(id)) return;
        gloss = (gloss ?? "").Trim().ToLowerInvariant();
        if (gloss == "") Guesses.Remove(id); else Guesses[id] = gloss;
    }

    // All-or-nothing, no wrong-slot hint: true locks the page's words in,
    // false says only that the page is not right yet.
    public bool ValidatePage(string group)
    {
        if (!PageOpen(group)) return false;
        if (!Elven.Of(group).All(w => Guesses.TryGetValue(w.Id, out var g) && g == w.Gloss)) return false;
        foreach (var w in Elven.Of(group)) Validated.Add(w.Id);
        return true;
    }

    public bool PageDone(string group) => Elven.Of(group).All(w => Validated.Contains(w.Id));
}

// What the player has learned, across characters: global mastery file.
public sealed class LanguageMastery
{
    public HashSet<string> EverValidated = new();
    public bool KanaDone;
    public int LessonSessions;
    public HashSet<string> PhrasesHeard = new();
}

// The kana page: match each kana to its sound chip, all-or-nothing like the
// sketch page, no wrong-slot hint.
public sealed class KanaPage
{
    public Dictionary<string, string> Picks = new();            // kana -> sound

    public bool Validate() =>
        LanguageCornerData.KanaARow.All(k => Picks.TryGetValue(k.Kana, out var s) && s == k.Sound);
}

using System.IO;
using System.Linq;
using Godot;

// The tavern corner teacher: glyph data and context coverage, the notebook's
// all-or-nothing validation, sentence replies, Japanese lesson data, the
// kana page, the mode toggle, the character/mastery persistence split, and
// the panel opening and closing cleanly.
// Run: godot --headless --fixed-fps 60 --path . res://tests/language_corner_test.tscn
public partial class LanguageCornerTest : Node
{
    private int _failures, _checks;

    private void Check(string what, bool ok, string saw = "")
    {
        _checks++;
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : $"  ({saw})")}");
    }

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        try
        {
            Data();
            Notebook();
            Sentences();
            Lesson();
            Modes();
            await PanelAndStore();
        }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? $"ALL PASSED ({_checks} checks)" : $"{_failures} of {_checks} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Data()
    {
        var words = LanguageCornerData.Words;
        Check("Twelve glyph words", words.Length == 12, words.Length.ToString());
        Check("The locked twelve", words.Select(w => w.Gloss).Order().SequenceEqual(
            new[] { "danger", "free", "go", "gold", "hello", "help", "me", "not", "see", "seek", "talk", "you" }.Order()));
        Check("Every glyph has strokes, a category and a syllable",
            words.All(w => w.Strokes.Length > 0 && w.Strokes.All(s => s.Length > 1)
                && w.Category is "person" or "action" or "object" or "other" && w.Syllable != ""));
        Check("Every scene line is real words",
            LanguageCornerData.Scenes.All(s => s.Line.All(id => LanguageCornerData.Word(id) != null) && s.Context != ""));
        var who = new LanguageCharacter();
        for (int i = 0; i < LanguageCornerData.Scenes.Length; i++) who.See(i);
        Check("Every word is seen in at least two contexts",
            words.All(w => who.Contexts(w.Id) >= 2),
            string.Join(",", words.Where(w => who.Contexts(w.Id) < 2).Select(w => w.Id)));
        Check("Page opens after the scenes", who.PageOpen);
    }

    private void Notebook()
    {
        var who = new LanguageCharacter();
        Check("Page shut before any context", !who.PageOpen && !who.ValidatePage());
        for (int i = 0; i < LanguageCornerData.Scenes.Length; i++) who.See(i);
        foreach (var w in LanguageCornerData.Words) who.Guess(w.Id, w.Gloss);
        who.Guess("gold", "danger");
        Check("One wrong guess fails the whole page", !who.ValidatePage() && who.Validated.Count == 0);
        who.Guess("gold", " Gold ");
        Check("All right locks the page in", who.ValidatePage() && who.PageDone);
        who.Guess("gold", "danger");
        Check("Validated words cannot be re-guessed", who.Guesses["gold"] == "gold");
    }

    private void Sentences()
    {
        var who = new LanguageCharacter();
        var kind = new Sentence("you", false, "help", "me", false);
        Check("Unvalidated glyphs cannot be spoken", !kind.Speakable(who));
        foreach (var w in LanguageCornerData.Words) who.Validated.Add(w.Id);
        Check("Validated sentence speaks", kind.Speakable(who));
        Check("Kind sentence lands", kind.Lands());
        Check("Not goes before the verb", new Sentence("me", true, "go", null, false).Line.SequenceEqual(new[] { "me", "not", "go" }));
        Check("Question particle last", new Sentence("you", false, "seek", "gold", true).Line.Last() == "?");
        Check("Nonsense does not land", !new Sentence("me", false, "see", "danger", false).Lands());
    }

    private void Lesson()
    {
        var phrases = LanguageCornerData.Phrases;
        Check("Lesson groups are greetings, introductions, numbers/prices",
            phrases.Select(p => p.Group).Distinct().SequenceEqual(
                new[] { "Greetings", "Introducing yourself", "Numbers and prices" }));
        Check("Every phrase has Japanese, romaji and meaning",
            phrases.All(p => p.Japanese != "" && p.Romaji != "" && p.Meaning != ""));
        Check("Phrases marked unvalidated", phrases.All(p => !p.Validated));
        Check("Respect register first", phrases[0].Romaji.Contains("gozaimasu"));
        Check("Hiragana a-row", LanguageCornerData.KanaARow.Select(k => k.Kana + k.Sound)
            .SequenceEqual(new[] { "あa", "いi", "うu", "えe", "おo" }));
        var kana = new KanaPage();
        foreach (var (k, s) in LanguageCornerData.KanaARow) kana.Picks[k] = s;
        kana.Picks["お"] = "a";
        Check("One wrong kana fails the page", !kana.Validate());
        kana.Picks["お"] = "o";
        Check("All five right passes", kana.Validate());
        Check("Romaji plain first session, faded after",
            !LanguageCornerRules.RomajiFaded(1) && LanguageCornerRules.RomajiFaded(2));
    }

    private void Modes()
    {
        Check("Off is off", LanguageCornerRules.Mode(false, 3) == LanguageMode.Off);
        Check("Mode 1 glyphs only", LanguageCornerRules.ChatOn(LanguageCornerRules.Mode(true, 1))
            && !LanguageCornerRules.LessonOn(LanguageCornerRules.Mode(true, 1)));
        Check("Mode 2 Japanese only", !LanguageCornerRules.ChatOn(LanguageCornerRules.Mode(true, 2))
            && LanguageCornerRules.LessonOn(LanguageCornerRules.Mode(true, 2)));
        Check("Mode 3 both, the default", LanguageCornerRules.Mode(true, LanguageCornerRules.ModeSetting) == LanguageMode.Both);
        var card = SystemCards.Of("languages");
        Check("Languages card exists, default on, needs dialogue and chapter",
            card is { DefaultOn: true } && card.Deps.Contains("dialogue") && card.Deps.Contains("chapter1"));
        Check("Chapter 1 preset keeps her", SystemRegistry.Presets.First(p => p.Name == "Chapter 1").On.Contains("languages"));
        Check("Training preset leaves her out (no chapter there)",
            !SystemRegistry.Presets.First(p => p.Name == "Training").On.Contains("languages"));
    }

    private async System.Threading.Tasks.Task PanelAndStore()
    {
        OptionsStore.File = "user://language_corner_test.cfg";
        LanguageCornerStore.MasteryFile = "user://language_corner_mastery_test.json";
        foreach (string file in new[] { OptionsStore.File, LanguageCornerStore.MasteryFile })
        {
            string path = ProjectSettings.GlobalizePath(file);
            if (File.Exists(path)) File.Delete(path);
        }

        var who = new LanguageCharacter { Hearts = 3, SceneAt = 5 };
        who.Guess("me", "me");
        who.Validated.Add("hello");
        who.See(0);
        LanguageCornerStore.SaveCharacter(who);
        var back = LanguageCornerStore.LoadCharacter();
        Check("Character knowledge round-trips the save",
            back.Hearts == 3 && back.SceneAt == 5 && back.Guesses["me"] == "me"
            && back.Validated.Contains("hello") && back.Contexts("hello") == 1);

        var mastery = new LanguageMastery { KanaDone = true, LessonSessions = 2 };
        mastery.EverValidated.Add("gold");
        LanguageCornerStore.SaveMastery(mastery);
        var masteryBack = LanguageCornerStore.LoadMastery();
        Check("Player mastery round-trips its own global file",
            masteryBack.KanaDone && masteryBack.LessonSessions == 2 && masteryBack.EverValidated.Contains("gold"));

        var panel = LanguageCornerPanel.Open(this, LanguageMode.Both);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("Panel opens on the talk menu, world paused", panel.IsOpen && panel.View == "menu" && GetTree().Paused);
        panel.ShowChat();
        Check("Chat page shows", panel.View == "chat");
        panel.ShowNotebook();
        Check("Notebook page shows", panel.View == "notebook");
        panel.ShowLesson();
        Check("Lesson page shows and counts a session", panel.View == "lesson" && panel.Mastery.LessonSessions == 3);
        panel.ShowKana();
        Check("Kana page shows", panel.View == "kana");
        panel.Close();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("Close restores the world", !panel.IsOpen && !GetTree().Paused);

        foreach (string file in new[] { OptionsStore.File, LanguageCornerStore.MasteryFile })
        {
            string path = ProjectSettings.GlobalizePath(file);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

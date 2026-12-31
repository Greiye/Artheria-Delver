using System.IO;
using System.Linq;
using Godot;
using SkillTree;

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
            InTheTree();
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
        var words = Elven.Words;
        Check("Forty words, eight on a page", words.Length == 40 && Elven.Groups.All(g => Elven.Of(g).Count() == 8), words.Length.ToString());
        Check("No two mean or sound the same", words.Select(w => w.Gloss).Distinct().Count() == 40 && words.Select(w => w.Spoken).Distinct().Count() == 40);
        Check("Every word can be written and fits", words.All(w => w.Syllables.Length is > 0 and <= Elven.MostSyllables && string.Concat(w.Syllables.Select(s => s.Consonant + s.Vowel)) == w.Spoken
            && ElvenScript.Of(w).Length > 2 && ElvenScript.Of(w).All(s => s.Points.All(p => p.X is > -0.01f and < 1.01f && p.Y is > -0.03f and < 1.03f))));
        Check("Every scene line is real words", Elven.Scenes.All(s => s.Line.All(id => Elven.Word(id) != null) && s.Context != ""));
        int Page(string group) => System.Array.IndexOf(Elven.Groups, group);
        Check("A scene needs no word of a later page", Elven.Scenes.All(s => s.Line.All(id => Page(Elven.Word(id).Group) <= Page(s.Group))));
        foreach (string g in Elven.Groups)
        {
            var who = new LanguageCharacter();
            foreach (int i in Elven.ScenesOf(g)) who.See(i);
            Check($"The scenes for {g.ToLower()} open its page", who.PageOpen(g), string.Join(",", Elven.Of(g).Where(w => who.Contexts(w.Id) < 2).Select(w => w.Id)));
        }
        Check("The temple stone is real words", Elven.TempleStone.All(l => l.Means != "" && l.Line.All(id => Elven.Word(id) != null)));
        Check("Sentences are made of real words", Elven.Subjects.Concat(Elven.Verbs).Concat(Elven.Objects).All(id => Elven.Word(id) != null));
    }

    private void Notebook()
    {
        const string page = Elven.Greetings;
        var who = new LanguageCharacter();
        Check("Page shut before any scene", !who.PageOpen(page) && !who.ValidatePage(page));
        foreach (int i in Elven.ScenesOf(page)) who.See(i);
        foreach (var w in Elven.Of(page)) who.Guess(w.Id, w.Gloss);
        who.Guess("peace", "yes");
        Check("One wrong guess fails the whole page", !who.ValidatePage(page) && who.Validated.Count == 0);
        who.Guess("peace", " Peace ");
        Check("All right locks the page in, and only that one", who.ValidatePage(page) && who.PageDone(page) && !who.PageDone(Elven.People));
        who.Guess("peace", "yes");
        Check("Validated words cannot be re-guessed", who.Guesses["peace"] == "peace");
    }

    private void Sentences()
    {
        var kind = new Sentence("you", false, "help", "me", false);
        Check("Words not known cannot be spoken", !kind.Speakable(id => id != "help") && kind.Speakable(_ => true));
        Check("Kind sentence lands", kind.Lands());
        Check("Not goes before the verb", new Sentence("me", true, "go", null, false).Line.SequenceEqual(new[] { "me", "not", "go" }));
        Check("Question particle last", new Sentence("you", false, "seek", "gold", true).Line.Last() == "?");
        Check("Nonsense does not land", !new Sentence("me", false, "open", "child", false).Lands() && !new Sentence("me", false, "sleep", "gold", false).Lands() && !new Sentence("me", false, "see", "me", false).Lands());
        Check("Every doing word can be used", Elven.Verbs.All(v => Elven.Objects.Append(null).Any(o => Elven.Fits(v, o))));
    }

    private void InTheTree()
    {
        var tongue = SkillTreeData.Discipline(SkillTreeData.ElvenTongue);
        Check("Elven is in the skill tree, the script and five groups of words", tongue != null && tongue.Type == SkillTreeData.Languages && tongue.Nodes.Length == 6 && Elven.Groups.All(g => SkillTreeData.Node(SkillTreeData.IdOfWords(g)) != null));
        var c = new CampaignSkills();
        c.State.Points = 5;
        Check("Not before the teacher has shown it", !SkillTreeData.Buy(c.State, tongue.Root.Id) && c.State.LastMessage.Contains("island teacher"), c.State.LastMessage);
        Check("She shows the script, once and for nothing", c.ShowElven() && !c.ShowElven() && c.ReadsElven && c.State.Points == 5);
        var first = SkillTreeData.Beside(tongue.Root).First(n => n.Discipline == tongue.Name);
        Check("Words beside it can be learned for a point", SkillTreeData.Buy(c.State, first.Id) && c.State.Points == 4 && c.KnowsWords(first.Id.Split('.')[1]), first.Id);
        while (tongue.Nodes.FirstOrDefault(n => SkillTreeData.CanBuy(c.State, n, out _)) is { } n) SkillTreeData.Buy(c.State, n.Id);
        Check("All five for five points", Elven.Groups.All(g => c.KnowsWords(g)) && c.State.Points == 0, $"{c.State.Points} left");
        c = new();
        c.ShowElven(); c.GiveWords(Elven.Things);
        Check("Worked out with her they cost nothing", c.KnowsWords(Elven.Things) && !c.KnowsWords(Elven.People));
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
        foreach (var (k, s, _) in LanguageCornerData.KanaARow) kana.Picks[k] = s;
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
        Check("Mode 1 elven only", LanguageCornerRules.ChatOn(LanguageCornerRules.Mode(true, 1))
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
        // Two guesses, one after the other: pressing the second word must not touch the first
        Button Cell(int i) => (Button)panel.FindChildren("*", "GridContainer", true, false)[0].GetChild(i);
        Button Named(string text) => panel.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == text);
        Cell(1).EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("After a word the focus is on the meanings", GetViewport().GuiGetFocusOwner() is Button { Text: "farewell" }, (GetViewport().GuiGetFocusOwner() as Button)?.Text);
        Named("farewell").EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("After a meaning it is on the next word", GetViewport().GuiGetFocusOwner() == Cell(2));
        Check("No word is left picked", Named("yes").Disabled);
        Cell(2).EmitSignal(BaseButton.SignalName.Pressed);
        Named("yes").EmitSignal(BaseButton.SignalName.Pressed);
        Check("Each keeps its own guess", panel.Character.Guesses["farewell"] == "farewell" && panel.Character.Guesses["thanks"] == "yes");
        var wide = panel.FindChildren("*", "GridContainer", true, false)[0].GetChildren().Cast<Control>().SelectMany(c => c.FindChildren("*", "Label", true, false).Cast<Label>().Select(l => (l, c))).Where(t => t.l.GetMinimumSize().X > t.c.CustomMinimumSize.X).ToArray();
        Check("What stands under a word fits its box", wide.Length == 0, string.Join(", ", wide.Select(w => w.l.Text)));
        foreach (string g in Elven.Groups) foreach (var w in Elven.Of(g)) panel.Character.Validated.Add(w.Id);
        panel.ShowSentence();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Named("not").GrabFocus();
        Named("not").EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("The focus stays on the button that was pressed", GetViewport().GuiGetFocusOwner() is Button { Text: "not ✓" }, (GetViewport().GuiGetFocusOwner() as Button)?.Text);
        var voice = panel.FindChildren("*", nameof(LanguageVoice), true, false).OfType<LanguageVoice>().FirstOrDefault() ?? panel.GetChildren().OfType<LanguageVoice>().First();
        voice.Say(Elven.Word("me")); float one = voice.LastSeconds;
        voice.Say([Elven.Word("me"), Elven.Word("not"), Elven.Word("go")]);
        Check("A sentence is said whole", voice.LastSeconds > one * 2.5f, $"{one:0.00} s, then {voice.LastSeconds:0.00} s");
        panel.ShowLesson();
        Check("Lesson page shows and counts a session", panel.View == "lesson" && panel.Mastery.LessonSessions == 3);
        GetWindow().Size = new(1152, 648);
        panel.ShowLesson();
        await ToSignal(GetTree().CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
        var scroll = panel.FindChildren("*", "ScrollContainer", true, false).Cast<ScrollContainer>().Last();
        Check("The lesson opens at its top", scroll.ScrollVertical == 0 && scroll.GetVScrollBar().MaxValue > scroll.Size.Y, $"{scroll.ScrollVertical} of {scroll.GetVScrollBar().MaxValue}");
        var hear = scroll.FindChildren("*", "Button", true, false).Cast<Button>().Where(b => b.Text == "Hear it").ToArray();
        hear[5].GrabFocus();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int stood = scroll.ScrollVertical;
        hear[5].EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree().CreateTimer(0.2), SceneTreeTimer.SignalName.Timeout);
        Check("A phrase is heard and the page stays where it is", voice.Speaking && IsInstanceValid(scroll) && scroll.ScrollVertical == stood && hear[5].HasFocus());
        panel.ShowKana();
        Check("Kana page shows", panel.View == "kana");
        panel.Close();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("Close restores the world", !panel.IsOpen && !GetTree().Paused);

        var stone = LanguageCornerPanel.Read(this, null, Elven.TempleStone);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Check("The stone can be read", stone.View == "writing" && stone.FindChildren("*", "Label", true, false).Cast<Label>().Any(l => l.Text.Contains("sound it out") || l.Text.Contains("You can read")));
        stone.Close();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        foreach (string file in new[] { OptionsStore.File, LanguageCornerStore.MasteryFile })
        {
            string path = ProjectSettings.GlobalizePath(file);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}

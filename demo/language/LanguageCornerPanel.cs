using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The corner conversation: one panel over the paused world. Talk menu, Chat
// (she acts an elven line out and the camera is on her), the guess notebook (a
// page for each group of words), the reply in elven, the Japanese Lesson and its
// hiragana a-row page. The same panel reads elven that is written on something.
// A word can be read when its page is locked in, or its skill learned in the
// tree; a page worked out here gives the skill. Closing restores pause and mouse.
public partial class LanguageCornerPanel : CanvasLayer
{
    public LanguageMode Mode { get; init; } = LanguageMode.Both;
    public LanguageCharacter Character { get; private set; }
    public LanguageMastery Mastery { get; private set; }
    public DemoPlayer Player { get; init; }             // null in tests: then nothing is learned but here
    public Townsfolk Teacher { get; init; }             // who Chat shows
    public string View { get; private set; } = "";
    public string Group { get; private set; } = Elven.Greetings;    // the notebook's page
    public Camera3D OnHer { get; private set; }
    public bool IsOpen { get; private set; }

    private static readonly Color Paper = new("efe6cf"), Ink = new("2b2118"),
        Amber = new("d8a24a"), Faded = new(0.17f, 0.13f, 0.09f, 0.45f), Dark = new(0.06f, 0.05f, 0.06f, 0.82f);

    private PanelContainer _sheet;
    private VBoxContainer _page;
    private LanguageVoice _voice;
    private bool _wasPaused, _lessonCounted, _kanaHidden;
    private Input.MouseModeEnum _wasMouse;
    private string _pickedGlyph, _pickedKana, _note = "";
    private readonly KanaPage _kana = new();
    private readonly HashSet<string> _spoken = new();
    private string _subject, _verb, _object;
    private bool _not, _question;

    private ColorRect _shade;
    private TalkMotion _motion;
    private Camera3D _before;
    private ProcessModeEnum _herMode;
    private float _speaks;
    private bool _next;                                 // the notebook: on to what comes next, not where the focus was
    private string _was = "";                           // the page and button that had the focus, to keep it over a rebuild
    private (string[] Line, string Means)[] _written;

    public static LanguageCornerPanel Open(Node host, LanguageMode mode, DemoPlayer player = null, Townsfolk teacher = null)
    {
        var panel = new LanguageCornerPanel { Name = "LanguageCorner", Mode = mode, Player = player, Teacher = teacher };
        host.AddChild(panel);
        return panel;
    }

    // Elven that stands written somewhere
    public static LanguageCornerPanel Read(Node host, DemoPlayer player, (string[] Line, string Means)[] written)
    {
        var panel = new LanguageCornerPanel { Name = "LanguageCorner", Player = player, _written = written };
        host.AddChild(panel);
        return panel;
    }

    private CampaignSkills Learning => Player?.Learning;
    public bool Knows(string id) => Character.Validated.Contains(id) || Elven.Word(id) is { } w && Learning?.KnowsWords(w.Group) == true;
    public bool Done(string group) => Character.PageDone(group) || Learning?.KnowsWords(group) == true;

    public override void _Ready()
    {
        Layer = 41;
        ProcessMode = ProcessModeEnum.Always;
        Character = LanguageCornerStore.LoadCharacter();
        Mastery = LanguageCornerStore.LoadMastery();
        AddChild(_voice = new LanguageVoice());
        _shade = new ColorRect { Color = Dark };
        _shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_shade);
        _sheet = new PanelContainer { AnchorLeft = 0.05f, AnchorRight = 0.95f, AnchorTop = 0.03f, AnchorBottom = 0.97f };
        _sheet.AddThemeStyleboxOverride("panel", Box(Paper, new("7a5c38"), 22));
        AddChild(_sheet);
        _wasPaused = GetTree().Paused;
        _wasMouse = Input.MouseMode;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        IsOpen = true;
        if (_written != null) ShowWriting(); else ShowMenu();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Save();
        LookAway();
        GetTree().Paused = _wasPaused;
        Input.MouseMode = _wasMouse;
        QueueFree();
    }

    private void Save()
    {
        LanguageCornerStore.SaveCharacter(Character);
        LanguageCornerStore.SaveMastery(Mastery);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_cancel")) { GetViewport().SetInputAsHandled(); Close(); }
    }

    // ---------- the teacher herself, behind Chat ----------

    private void LookAtHer()
    {
        if (OnHer != null || !IsInstanceValid(Teacher) || Player == null) return;
        _before = GetViewport().GetCamera3D();
        _herMode = Teacher.ProcessMode;
        Teacher.ProcessMode = ProcessModeEnum.Always;           // the world waits, she doesn't
        var skeleton = (Skeleton3D)Teacher.FindChildren("*", "Skeleton3D", true, false)[0];
        _motion = skeleton.GetNodeOrNull<TalkMotion>("TalkMotion") ?? TalkMotion.On(Teacher, skeleton);
        Vector3 face = Teacher.GlobalPosition + Vector3.Up * 1.62f, ahead = -Teacher.GlobalBasis.Z, side = ahead.Cross(Vector3.Up);
        AddChild(OnHer = new Camera3D { TopLevel = true, Near = 0.05f, Fov = 46f, VOffset = -0.36f, Far = _before?.Far ?? 300f, Environment = _before?.Environment });
        OnHer.LookAtFromPosition(face + ahead * 2.1f + side * 0.5f, face - Vector3.Up * 0.12f);
        OnHer.MakeCurrent();
        Player.Visible = false;                                 // whoever listens stands where the camera does
    }

    private void LookAway()
    {
        if (OnHer == null) return;
        if (IsInstanceValid(_before)) _before.MakeCurrent();
        OnHer.QueueFree();
        OnHer = null;
        _motion.Stop();
        if (IsInstanceValid(Teacher)) Teacher.ProcessMode = _herMode;
        if (IsInstanceValid(Player)) Player.Visible = true;
    }

    // Says it, with her hands and head when she is in view
    private void SayIt(IEnumerable<string> line, bool question = false)
    {
        var words = line.Select(Elven.Word).ToArray();
        _voice.Say(words, question);
        if (OnHer == null) return;
        _speaks = _voice.LastSeconds;
        _motion.Speak(words.Any(w => w.Id is "danger" or "death" or "dark" or "not") ? "worried" : words.Any(w => w.Id is "who" or "seek" or "remember") ? "thinking" : "pleased", OnHer.GlobalPosition);
    }

    public override void _Process(double delta)
    {
        if (OnHer == null || _speaks <= 0f) return;
        float before = _speaks;
        _speaks -= (float)delta;
        if ((int)(before / 0.17f) != (int)(_speaks / 0.17f)) _motion.Beat('a');
        if (_speaks <= -0f) _motion.Rest();
    }

    // ---------- page furniture ----------

    private VBoxContainer Page(string view, string title)
    {
        var had = View == view && GetViewport().GuiGetFocusOwner() is Button on && _sheet.IsAncestorOf(on) ? Buttons().IndexOf(on) : -1;
        _was = had >= 0 ? had.ToString() : "";
        View = view;
        // Chat leaves her in sight above it, the others take the whole sheet
        if (view == "chat") LookAtHer(); else LookAway();
        _shade.Visible = OnHer == null;
        _sheet.AnchorTop = OnHer != null ? 0.52f : 0.03f;
        foreach (Node child in _sheet.GetChildren()) { _sheet.RemoveChild(child); child.QueueFree(); }
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _sheet.AddChild(scroll);
        _page = new VBoxContainer();
        _page.AddThemeConstantOverride("separation", 8);
        _page.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        scroll.AddChild(_page);
        var head = new HBoxContainer();
        var heading = Text(title, 30);
        heading.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(heading);
        var hearts = Text(Character.Hearts > 0 ? new string('♥', Math.Min(Character.Hearts, 10)) : "", 26);
        hearts.AddThemeColorOverride("font_color", new Color("b03a3a"));
        hearts.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        hearts.AutowrapMode = TextServer.AutowrapMode.Off;
        hearts.HorizontalAlignment = HorizontalAlignment.Right;
        head.AddChild(hearts);
        _page.AddChild(head);
        if (_note != "") _page.AddChild(Text(_note, 19, Amber.Darkened(0.35f)));
        return _page;
    }

    private static Label Text(string text, int size, Color? color = null)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? Ink);
        return label;
    }

    private static StyleBoxFlat Box(Color fill, Color edge, int margin) => new()
    {
        BgColor = fill, BorderColor = edge, BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
        CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
        ContentMarginLeft = margin, ContentMarginRight = margin, ContentMarginTop = margin / 2, ContentMarginBottom = margin / 2,
    };

    private Button Btn(string text, Action pressed, bool enabled = true, int size = 21)
    {
        var button = new Button { Text = text, Disabled = !enabled };
        button.AddThemeFontSizeOverride("font_size", size);
        foreach (string state in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color" })
            button.AddThemeColorOverride(state, Ink);
        button.AddThemeColorOverride("font_disabled_color", Faded);
        button.AddThemeStyleboxOverride("normal", Box(new("e2d3ae"), new("7a5c38"), 14));
        button.AddThemeStyleboxOverride("disabled", Box(new("e8dec6"), new("b8a888"), 14));
        foreach (string state in new[] { "hover", "focus", "pressed" })
            button.AddThemeStyleboxOverride(state, Box(new("f7ecd2"), Amber, 14));
        button.Pressed += pressed;
        button.MouseEntered += () => { if (!button.Disabled) button.GrabFocus(); };
        return button;
    }

    private HBoxContainer Row(params Control[] controls)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        foreach (var control in controls)
        {
            if (control is Button or LineEdit && control.SizeFlagsHorizontal == Control.SizeFlags.Fill)
                control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(control);
        }
        return row;
    }

    private List<Button> Buttons() => [.. _page.FindChildren("*", "Button", true, false).Cast<Button>()];

    // A press builds the page anew: the focus stays on the button it was on
    private void FocusFirst(Button start = null)
    {
        var all = Buttons();
        var first = int.TryParse(_was, out int at) && at < all.Count && !all[at].Disabled ? all[at] : start ?? all.Find(b => !b.Disabled);
        if (first != null) Callable.From(() => { if (IsInstanceValid(first) && first.IsInsideTree()) first.GrabFocus(); }).CallDeferred();
        Settle(first);
    }

    // A new page is far too long until its text knows how wide it is, and following the focus then ends at the bottom. From the top again once it has settled
    private async void Settle(Button first)
    {
        var scroll = (ScrollContainer)_page.GetParent();
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(scroll) || !scroll.IsInsideTree()) return;
        scroll.ScrollVertical = 0;
        if (IsInstanceValid(first) && first.HasFocus()) scroll.EnsureControlVisible(first);
    }

    // A word on a button: how it is written, and under it a line or two
    private Button GlyphCell(GlyphWord word, string under, Action pressed, float side = 92f, bool lit = false, bool enabled = true)
    {
        int lines = under == "" ? 0 : under.Count(c => c == '\n') + 1;
        var cell = Btn("", pressed, enabled, size: 16);
        cell.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        cell.CustomMinimumSize = new Vector2(Mathf.Max(side, 84f), side + lines * 20f);
        cell.ClipContents = true;
        if (lit) cell.AddThemeStyleboxOverride("normal", Box(new("f7ecd2"), Amber, 14));
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        col.AddThemeConstantOverride("separation", 0);
        col.AddChild(new GlyphArt { Word = word, Ink = enabled ? Ink : Faded, CustomMinimumSize = new Vector2(side - 8f, side - 4f) });
        if (lines > 0)
        {
            var label = Text(under, 14);
            label.AutowrapMode = TextServer.AutowrapMode.Off;
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.AddThemeConstantOverride("line_spacing", 0);
            col.AddChild(label);
        }
        cell.AddChild(col);
        return cell;
    }

    private string Known(GlyphWord word) =>
        Knows(word.Id) ? word.Gloss
        : Character.Guesses.TryGetValue(word.Id, out var guess) ? $"✎ {guess}?"
        : "?";

    private static HFlowContainer Flow()
    {
        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        return flow;
    }

    // ---------- the pages ----------

    public void ShowMenu()
    {
        _note = "";
        var page = Page("menu", "The island teacher");
        page.AddChild(Text("She keeps a corner table, a notebook, and time for anyone curious. No errands, no prices, just words.", 20));
        if (LanguageCornerRules.ChatOn(Mode))
            page.AddChild(Btn("Chat: elven, acted out", ShowChat));
        if (LanguageCornerRules.LessonOn(Mode))
            page.AddChild(Btn("Lesson: Japanese, politely", ShowLesson));
        page.AddChild(Btn("Leave her to her tea", Close));
        FocusFirst();
    }

    // The page she is on: the first that isn't known yet. Null once all are
    public string Teaches => Elven.Groups.FirstOrDefault(g => !Done(g));

    public void ShowChat()
    {
        // The first talk teaches how elven is read, and pages worked out before count
        if (Learning is { } learning)
        {
            if (learning.ShowElven()) _note = "She shows you how elven is read. Its words are in the skill tree now, under Languages.";
            foreach (string g in Elven.Groups) if (Character.PageDone(g) && !learning.KnowsWords(g)) learning.GiveWords(g);
        }
        var scenes = Elven.ScenesOf(Teaches);
        int at = Mathf.PosMod(Character.SceneAt, scenes.Length);
        var scene = Elven.Scenes[scenes[at]];
        Character.See(scenes[at]);
        Save();
        var page = Page("chat", $"Chat: {scene.Group.ToLower()}, {at + 1} of {scenes.Length}");
        page.AddChild(Text(scene.Context, 22));
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 12);
        foreach (string id in scene.Line)
        {
            var word = Elven.Word(id);
            line.AddChild(GlyphCell(word, $"{word.Spoken}\n{Known(word)}", () => SayIt([id]), OnHer != null ? 74f : 110f));
        }
        page.AddChild(line);
        Button on = Btn("She goes on…", () => { Character.SceneAt = at + 1; _note = ""; ShowChat(); });
        page.AddChild(Row(
            on,
            Btn("Again", () => SayIt(scene.Line)),
            Btn("Notebook", () => { _note = ""; Group = Teaches ?? Group; ShowNotebook(); }),
            Btn("Answer in elven", () => { _note = ""; ShowSentence(); }),
            Btn("Back", ShowMenu)));
        SayIt(scene.Line);
        FocusFirst(on);
    }

    public void ShowNotebook()
    {
        bool done = Done(Group), open = Character.PageOpen(Group);
        var words = Elven.Of(Group).ToArray();
        var page = Page("notebook", $"Guess notebook: {Group.ToLower()}");
        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 6);
        foreach (string g in Elven.Groups)
        {
            var tab = Btn(Done(g) ? $"{g} ✓" : g, () => { Group = g; _pickedGlyph = null; _note = ""; ShowNotebook(); }, size: 18);
            if (g == Group) tab.AddThemeStyleboxOverride("normal", Box(new("f7ecd2"), Amber, 14));
            tabs.AddChild(tab);
        }
        page.AddChild(tabs);
        page.AddChild(Text(done
            ? "This page is locked in. You can read and speak every word on it."
            : open
                ? "Pick a word, then what you think it means. The page locks when all of it is right. It won't say which one is wrong."
                : "Watch her act the words out in Chat. This page can be checked once each word has been seen in two scenes.", 20));

        // What has been seen of each: its two scenes
        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        foreach (var word in words)
        {
            string id = word.Id;
            var cell = GlyphCell(word, $"{word.Spoken}\n{Known(word)}{(done ? "" : $"  {Math.Min(Character.Contexts(id), 2)}/2")}",
                () => { (_pickedGlyph, _next) = (id, true); SayIt([id]); ShowNotebook(); }, 92f, lit: _pickedGlyph == id);
            cell.CustomMinimumSize = cell.CustomMinimumSize with { X = 170f };
            grid.AddChild(cell);
        }
        page.AddChild(grid);

        // What it may mean, and typing if you prefer. A guess written lets go of the word, so the next one can't overwrite it
        void Write(string guess)
        {
            if (_pickedGlyph != null) { Character.Guess(_pickedGlyph, guess); Save(); }
            (_pickedGlyph, _next) = (null, true);
            ShowNotebook();
        }
        Button start = null;
        bool can = _pickedGlyph != null && !done;
        if (!done)
        {
            var chips = Flow();
            foreach (var word in words.OrderBy(w => w.Gloss, StringComparer.Ordinal)) chips.AddChild(Btn(word.Gloss, () => Write(word.Gloss), can, 18));
            // After a word its meaning, after a meaning the next word without one
            int without = Array.FindIndex(words, w => !Knows(w.Id) && !Character.Guesses.ContainsKey(w.Id));
            start = can ? chips.GetChild<Button>(0) : without >= 0 ? grid.GetChild<Button>(without) : null;
            page.AddChild(chips);
            var typed = new LineEdit { PlaceholderText = "…or type a guess", CustomMinimumSize = new Vector2(240f, 0f), Editable = can };
            typed.AddThemeFontSizeOverride("font_size", 19);
            typed.TextSubmitted += Write;
            page.AddChild(Row(typed, Btn("Write it in pencil", () => Write(typed.Text), can, 18)));
        }

        page.AddChild(Row(
            Btn(done ? "Page locked in ✓" : "Check the whole page", () =>
            {
                if (Character.ValidatePage(Group))
                {
                    foreach (var w in words) Mastery.EverValidated.Add(w.Id);
                    Learning?.GiveWords(Group);
                    Character.Hearts++;
                    Character.SceneAt = 0;
                    _note = "Every word is right. She beams and draws a heart in your notebook. ♥";
                }
                else _note = "She shakes her head gently. Something on the page is not right yet. Watch her act the words out again.";
                Save();
                ShowNotebook();
            }, enabled: open && !done),
            Btn("Back to Chat", () => { _note = ""; ShowChat(); }),
            Btn("Back", ShowMenu)));
        if (_next) _was = "";
        _next = false;
        FocusFirst(start);
    }

    public void ShowSentence()
    {
        var page = Page("sentence", "Answer in elven");
        string[] who = [.. Elven.Subjects.Where(Knows)], does = [.. Elven.Verbs.Where(Knows)], what = [.. Elven.Objects.Where(Knows)];
        string[] greetings = [.. Elven.Of(Elven.Greetings).Select(w => w.Id).Where(Knows)];
        var answers = Row(Btn("Back to Chat", () => { _note = ""; ShowChat(); }), Btn("Back", ShowMenu));
        if (greetings.Length == 0 && does.Length == 0)
        {
            page.AddChild(Text("You can only speak words you know. Work a page out in the notebook, or learn it in the skill tree, then come back and talk.", 21));
            page.AddChild(Row(Btn("Notebook", ShowNotebook)));
            page.AddChild(answers);
            FocusFirst();
            return;
        }
        void Answered(string key, bool lands)
        {
            if (lands && _spoken.Add(key))
            {
                Character.Hearts++;
                _note = "She understands, and it lands. A heart, drawn small in the margin. ♥";
            }
            else if (lands) _note = "She nods along, smiling. She has heard that one from you.";
            else _note = "She tilts her head, puzzled, and waits for you to try another way.";
            Save();
            ShowSentence();
        }
        if (does.Length == 0 || who.Length == 0)
        {
            page.AddChild(Text("One word is an answer too. For whole sentences you need the people and the actions.", 20));
            var row = Flow();
            foreach (string id in greetings) row.AddChild(GlyphCell(Elven.Word(id), id, () => { SayIt([id]); Answered(id, true); }, 92f));
            page.AddChild(row);
            page.AddChild(answers);
            FocusFirst();
            return;
        }
        _subject ??= who[0];
        _verb ??= does[0];
        void Choose(string label, string[] options, string now, Action<string> pick)
        {
            var flow = Flow();
            var name = Text(label, 18);
            name.CustomMinimumSize = new Vector2(54f, 0f);
            name.AutowrapMode = TextServer.AutowrapMode.Off;
            flow.AddChild(name);
            foreach (string id in options) flow.AddChild(GlyphCell(Elven.Word(id), id, () => { pick(id); ShowSentence(); }, 58f, lit: now == id));
            page.AddChild(flow);
        }
        Choose("Who", who, _subject, id => _subject = id);
        Choose("Does", does, _verb, id => _verb = id);
        Choose("What", what, _object, id => _object = _object == id ? null : id);
        var sentence = new Sentence(_subject, _not, _verb, _object, _question);
        page.AddChild(Text(string.Join(" ", sentence.Line.Select(id => id == "?" ? "?" : Elven.Word(id).Spoken)) + "    (" + string.Join(" ", sentence.Line) + ")", 20));
        page.AddChild(Row(
            Btn("Say it", () =>
            {
                SayIt(sentence.Line.Where(x => x != "?"), _question);
                Answered(string.Join(" ", sentence.Line), sentence.Lands());
            }),
            Btn(_not ? "not ✓" : "not", () => { _not = !_not; ShowSentence(); }, enabled: Knows("not")),
            Btn(_question ? "? ✓" : "?", () => { _question = !_question; ShowSentence(); }),
            Btn("Back to Chat", () => { _note = ""; ShowChat(); }),
            Btn("Back", ShowMenu)));
        FocusFirst();
    }

    // ---------- elven written on something ----------

    public void ShowWriting()
    {
        bool aloud = Learning == null || Learning.ReadsElven;
        var all = _written.SelectMany(l => l.Line).Distinct().ToArray();
        int known = all.Count(Knows);
        var page = Page("writing", "Written in the stone");
        page.AddChild(Text(known == all.Length ? "You can read all of it."
            : known > 0 ? $"You can read {known} of its {all.Length} words."
            : aloud ? "You can sound it out, but you don't know the words. The skill tree has them, under Languages."
            : "Vines with leaves, rings and dots, too regular to have grown. Somebody in the tavern may know what they say.", 20));
        foreach (var (line, means) in _written)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            foreach (string id in line)
            {
                var word = Elven.Word(id);
                row.AddChild(GlyphCell(word, (aloud ? word.Spoken + "\n" : "") + (Knows(id) ? word.Gloss : "?"), () => { if (aloud) SayIt([id]); }, aloud ? 68f : 84f));
            }
            bool whole = line.All(Knows);
            var says = Text(whole ? means : line.Any(Knows) ? string.Join(" ", line.Select(id => Knows(id) ? id : "…")) : "", 22, whole ? Ink : Faded);
            says.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            says.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(says);
            page.AddChild(row);
        }
        var leave = Btn("Leave it", Close);
        if (aloud) page.AddChild(Row(Btn("Read it aloud", () => SayIt(_written.SelectMany(l => l.Line))), leave)); else page.AddChild(Row(leave));
        FocusFirst(leave);
    }

    public void ShowLesson()
    {
        if (!_lessonCounted)
        {
            _lessonCounted = true;
            Mastery.LessonSessions++;
            Save();
        }
        bool faded = LanguageCornerRules.RomajiFaded(Mastery.LessonSessions);
        var page = Page("lesson", "Lesson: Japanese");
        page.AddChild(Text("Respect register first: the polite forms are the safe ones with strangers and elders."
            + (faded ? " Romaji is faded now, read the kana." : " Romaji is plain for your first lesson, then it fades.")
            + " Phrases unvalidated, pending a native-speaker check.", 19));
        foreach (string group in LanguageCornerData.Phrases.Select(p => p.Group).Distinct())
        {
            page.AddChild(Text(group, 23, Amber.Darkened(0.35f)));
            foreach (var phrase in LanguageCornerData.Phrases.Where(p => p.Group == group))
            {
                var romaji = Text(phrase.Romaji, 18, faded ? Faded : Ink);
                romaji.CustomMinimumSize = new Vector2(300f, 0f);
                var japanese = Text(phrase.Japanese, 24);
                japanese.CustomMinimumSize = new Vector2(330f, 0f);
                var meaning = Text(phrase.Meaning, 18);
                meaning.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                var hear = Btn("Hear it", () =>
                {
                    bool real = _voice.SpeakJapanese(phrase.Japanese);
                    Mastery.PhrasesHeard.Add(phrase.Japanese);
                    Save();
                    if (real && _note == "") return;            // nothing new to show, so the page stays where it is
                    _note = real ? "" : "This phrase has not been recorded yet.";
                    ShowLesson();
                }, size: 18);
                page.AddChild(Row(japanese, romaji, meaning, hear));
            }
        }
        page.AddChild(Row(
            Btn("Hiragana a-row page", () => { _note = ""; ShowKana(); }),
            Btn("Back", ShowMenu)));
        FocusFirst();
    }

    // First the five with their sounds, then without them and in another order
    public void ShowKana()
    {
        var page = Page("kana", "Hiragana: the a-row");
        var rows = LanguageCornerData.KanaARow;
        if (!_kanaHidden)
        {
            page.AddChild(Text(Mastery.KanaDone ? "Locked in. Five sounds, five shapes." : "Five shapes, five sounds. Press one to hear it, and hide the sounds when you are ready.", 20));
            var shown = Flow();
            foreach (var (kana, sound, like) in rows)
            {
                var cell = Btn($"{kana}\n{sound}", () => _voice.SpeakJapanese(kana), size: 40);
                cell.CustomMinimumSize = new Vector2(150f, 130f);
                var col = new VBoxContainer();
                col.AddChild(cell);
                var as_ = Text($"as in {like}", 18);
                as_.HorizontalAlignment = HorizontalAlignment.Center;
                col.AddChild(as_);
                shown.AddChild(col);
            }
            page.AddChild(shown);
            page.AddChild(Row(
                Btn("Hide the sounds", () => { _kanaHidden = true; _kana.Picks.Clear(); _pickedKana = null; _note = ""; ShowKana(); }, !Mastery.KanaDone),
                Btn("Back to Lesson", () => { _note = ""; ShowLesson(); }),
                Btn("Back", ShowMenu)));
            FocusFirst();
            return;
        }
        page.AddChild(Text("Pick a kana, then its sound. The page checks all five at once and won't say which one is wrong.", 20));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        foreach (int i in LanguageCornerData.KanaMatchOrder)
        {
            string kana = rows[i].Kana;
            var cell = Btn(_kana.Picks.TryGetValue(kana, out var sound) ? $"{kana}\n✎ {sound}?" : $"{kana}\n?", () => { _pickedKana = kana; ShowKana(); }, size: 40);
            cell.CustomMinimumSize = new Vector2(150f, 130f);
            if (_pickedKana == kana) cell.AddThemeStyleboxOverride("normal", Box(new("f7ecd2"), Amber, 14));
            row.AddChild(cell);
        }
        page.AddChild(row);
        var chips = new HBoxContainer();
        chips.AddThemeConstantOverride("separation", 8);
        foreach (var (_, sound, _) in rows)
            chips.AddChild(Btn(sound, () => { _kana.Picks[_pickedKana] = sound; _pickedKana = null; ShowKana(); }, enabled: _pickedKana != null, size: 24));
        page.AddChild(chips);
        page.AddChild(Row(
            Btn("Check the whole page", () =>
            {
                if (_kana.Validate())
                {
                    Mastery.KanaDone = true;
                    _kanaHidden = false;
                    Character.Hearts++;
                    _note = "All five sounds in their places. She draws a heart beside the row. ♥";
                }
                else _note = "Not yet. Look at the sounds once more and try again.";
                Save();
                ShowKana();
            }, _kana.Picks.Count == rows.Length),
            Btn("Show the sounds", () => { _kanaHidden = false; _note = ""; ShowKana(); }),
            Btn("Back to Lesson", () => { _note = ""; ShowLesson(); }),
            Btn("Back", ShowMenu)));
        FocusFirst();
    }
}

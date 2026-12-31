using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The corner conversation: one panel, five pages. Talk menu (Chat / Lesson),
// Chat (her glyph line acted out in context), the guess notebook (sketches
// left, glyph grid right, guess chips bottom, controller-navigable), the
// sentence-block reply, the Japanese Lesson and its hiragana a-row page.
// Opening pauses the world like Talk does; closing restores pause and mouse.
// Just for fun: hearts are the only feedback, nothing here gates anything.
public partial class LanguageCornerPanel : CanvasLayer
{
    public LanguageMode Mode { get; init; } = LanguageMode.Both;
    public LanguageCharacter Character { get; private set; }
    public LanguageMastery Mastery { get; private set; }
    public string View { get; private set; } = "";
    public bool IsOpen { get; private set; }

    private static readonly Color Paper = new("efe6cf"), Ink = new("2b2118"),
        Amber = new("d8a24a"), Faded = new(0.17f, 0.13f, 0.09f, 0.45f), Dark = new(0.06f, 0.05f, 0.06f, 0.82f);

    private PanelContainer _sheet;
    private VBoxContainer _page;
    private LanguageVoice _voice;
    private bool _wasPaused, _lessonCounted;
    private Input.MouseModeEnum _wasMouse;
    private string _pickedGlyph, _pickedSketch, _pickedKana, _note = "";
    private readonly KanaPage _kana = new();
    private readonly HashSet<string> _spoken = new();
    private string _subject, _verb, _object;
    private bool _not, _question;

    public static LanguageCornerPanel Open(Node host, LanguageMode mode)
    {
        var panel = new LanguageCornerPanel { Name = "LanguageCorner", Mode = mode };
        host.AddChild(panel);
        return panel;
    }

    public override void _Ready()
    {
        Layer = 41;
        ProcessMode = ProcessModeEnum.Always;
        Character = LanguageCornerStore.LoadCharacter();
        Mastery = LanguageCornerStore.LoadMastery();
        AddChild(_voice = new LanguageVoice());
        var shade = new ColorRect { Color = Dark };
        shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(shade);
        _sheet = new PanelContainer { AnchorLeft = 0.05f, AnchorRight = 0.95f, AnchorTop = 0.03f, AnchorBottom = 0.97f };
        _sheet.AddThemeStyleboxOverride("panel", Box(Paper, new("7a5c38"), 22));
        AddChild(_sheet);
        _wasPaused = GetTree().Paused;
        _wasMouse = Input.MouseMode;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        IsOpen = true;
        ShowMenu();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Save();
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

    // ---------- page furniture ----------

    private VBoxContainer Page(string view, string title)
    {
        View = view;
        foreach (Node child in _sheet.GetChildren()) { _sheet.RemoveChild(child); child.QueueFree(); }
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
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

    private void FocusFirst()
    {
        var first = _page.FindChildren("*", "Button", true, false).Cast<Button>().FirstOrDefault(b => !b.Disabled);
        if (first != null) Callable.From(() => { if (IsInstanceValid(first) && first.IsInsideTree()) first.GrabFocus(); }).CallDeferred();
    }

    // A glyph on a button: the drawing, and under it what you know of it.
    private Button GlyphCell(GlyphWord word, string under, Action pressed, float side = 92f, bool lit = false)
    {
        var cell = Btn("", pressed, size: 16);
        cell.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        cell.CustomMinimumSize = new Vector2(side, side + 26f);
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        col.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var art = new GlyphArt { Word = word, Lit = lit, CustomMinimumSize = new Vector2(side - 8f, side - 8f) };
        col.AddChild(art);
        var label = Text(under, 14);
        label.AutowrapMode = TextServer.AutowrapMode.Off;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        col.AddChild(label);
        cell.AddChild(col);
        return cell;
    }

    private string Known(GlyphWord word) =>
        Character.Validated.Contains(word.Id) ? word.Gloss
        : Character.Guesses.TryGetValue(word.Id, out var guess) ? $"✎ {guess}?"
        : "?";

    // ---------- the pages ----------

    public void ShowMenu()
    {
        _note = "";
        var page = Page("menu", "The island teacher");
        page.AddChild(Text("She keeps a corner table, a notebook, and time for anyone curious. No errands, no prices — just words.", 20));
        if (LanguageCornerRules.ChatOn(Mode))
            page.AddChild(Btn("Chat — her glyphs, acted out", ShowChat));
        if (LanguageCornerRules.LessonOn(Mode))
            page.AddChild(Btn("Lesson — Japanese, politely", ShowLesson));
        page.AddChild(Btn("Leave her to her tea", Close));
        FocusFirst();
    }

    public void ShowChat()
    {
        int at = ((Character.SceneAt % LanguageCornerData.Scenes.Length) + LanguageCornerData.Scenes.Length)
            % LanguageCornerData.Scenes.Length;
        var scene = LanguageCornerData.Scenes[at];
        Character.See(at);
        Save();
        var page = Page("chat", "Chat");
        page.AddChild(Text(scene.Context, 22));
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 12);
        foreach (string id in scene.Line)
        {
            var word = LanguageCornerData.Word(id);
            line.AddChild(GlyphCell(word, Known(word), () => _voice.Blip(word), 110f));
        }
        page.AddChild(line);
        page.AddChild(Text("Tap a glyph to hear it. Guesses you write in the notebook show here in pencil.", 18, Faded));
        page.AddChild(Row(
            Btn("Notebook", () => { _note = ""; ShowNotebook(); }),
            Btn("Reply in glyphs", () => { _note = ""; ShowSentence(); }),
            Btn("She goes on…", () => { Character.SceneAt = at + 1; _note = ""; ShowChat(); }),
            Btn("Back", ShowMenu)));
        FocusFirst();
    }

    public void ShowNotebook()
    {
        var page = Page("notebook", "Guess notebook");
        page.AddChild(Text(Character.PageDone
            ? "The page is locked in. Every glyph reads clean now."
            : Character.PageOpen
                ? "Match every glyph to its sketch, then check the page. It locks only when all of them are right — it will not say which one is wrong."
                : "Watch her act the words out in Chat. The sketch page opens once every glyph has been seen in two different moments.", 20));

        var spread = new HBoxContainer();
        spread.AddThemeConstantOverride("separation", 18);
        page.AddChild(spread);

        // Left: the sketches. Pick one, then its glyph — or pick a glyph first.
        var left = new VBoxContainer();
        left.AddChild(Text("Sketches", 20));
        var sketches = new GridContainer { Columns = 4 };
        sketches.AddThemeConstantOverride("h_separation", 6);
        sketches.AddThemeConstantOverride("v_separation", 6);
        foreach (var word in LanguageCornerData.Words)
        {
            string gloss = word.Gloss;
            var cell = Btn("", () =>
            {
                if (_pickedGlyph != null) { Character.Guess(_pickedGlyph, gloss); Save(); }
                else _pickedSketch = gloss;
                ShowNotebook();
            }, size: 15);
            cell.CustomMinimumSize = new Vector2(76f, 90f);
            var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            col.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            col.AddChild(new GlyphArt { Sketch = gloss, Lit = _pickedSketch == gloss, CustomMinimumSize = new Vector2(68f, 68f) });
            var assigned = LanguageCornerData.Words.FirstOrDefault(w =>
                Character.Validated.Contains(w.Id) ? w.Gloss == gloss
                : Character.Guesses.TryGetValue(w.Id, out var g) && g == gloss);
            var under = Text(assigned == null ? "—" : Character.Validated.Contains(assigned.Id) ? gloss : $"✎ {gloss}?", 14);
            under.AutowrapMode = TextServer.AutowrapMode.Off;
            under.HorizontalAlignment = HorizontalAlignment.Center;
            col.AddChild(under);
            cell.AddChild(col);
            sketches.AddChild(cell);
        }
        left.AddChild(sketches);
        spread.AddChild(left);

        // Right: the glyph grid, with what you have seen of each.
        var right = new VBoxContainer();
        right.AddChild(Text("Glyphs", 20));
        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        foreach (var word in LanguageCornerData.Words)
        {
            string id = word.Id;
            grid.AddChild(GlyphCell(word,
                $"{Known(word)} ·{Math.Min(Character.Contexts(id), 2)}/2",
                () =>
                {
                    if (_pickedSketch != null) { Character.Guess(id, _pickedSketch); _pickedSketch = null; Save(); }
                    _pickedGlyph = id;
                    _voice.Blip(word);
                    ShowNotebook();
                }, 80f, lit: _pickedGlyph == id));
        }
        right.AddChild(grid);
        spread.AddChild(right);

        // Bottom: guess chips for the picked glyph, and typing if you prefer.
        page.AddChild(Text(_pickedGlyph == null
            ? "Pick a glyph, then a word chip below — or a sketch on the left."
            : $"Your guess for this glyph: {Known(LanguageCornerData.Word(_pickedGlyph))}", 19));
        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 6);
        chips.AddThemeConstantOverride("v_separation", 6);
        foreach (var word in LanguageCornerData.Words)
        {
            string gloss = word.Gloss;
            chips.AddChild(Btn(gloss, () =>
            {
                if (_pickedGlyph != null) { Character.Guess(_pickedGlyph, gloss); Save(); }
                ShowNotebook();
            }, enabled: _pickedGlyph != null && !Character.PageDone, size: 18));
        }
        page.AddChild(chips);

        var typed = new LineEdit { PlaceholderText = "…or type a guess", CustomMinimumSize = new Vector2(240f, 0f) };
        typed.AddThemeFontSizeOverride("font_size", 19);
        typed.AddThemeColorOverride("font_color", Ink);
        page.AddChild(Row(typed, Btn("Write it in pencil", () =>
        {
            if (_pickedGlyph != null) { Character.Guess(_pickedGlyph, typed.Text); Save(); }
            ShowNotebook();
        }, enabled: _pickedGlyph != null && !Character.PageDone, size: 18)));

        page.AddChild(Row(
            Btn(Character.PageDone ? "Page locked in ✓" : "Check the whole page", () =>
            {
                if (Character.ValidatePage())
                {
                    foreach (var w in LanguageCornerData.Words) Mastery.EverValidated.Add(w.Id);
                    Character.Hearts++;
                    _note = "Every sketch matches. She beams and draws a heart in your notebook. ♥";
                }
                else _note = "She shakes her head gently. Something on the page is not right yet — watch her act the words out again.";
                Save();
                ShowNotebook();
            }, enabled: Character.PageOpen && !Character.PageDone),
            Btn("Back to Chat", () => { _note = ""; ShowChat(); }),
            Btn("Back", ShowMenu)));
        FocusFirst();
    }

    public void ShowSentence()
    {
        var page = Page("sentence", "Reply in glyphs");
        var known = LanguageCornerData.Words.Where(w => Character.Validated.Contains(w.Id)).Select(w => w.Id).ToHashSet();
        if (known.Count == 0)
        {
            page.AddChild(Text("You cannot speak glyphs you have not locked in yet. Guess in the notebook, check the page, then come back and talk.", 21));
            page.AddChild(Row(Btn("Notebook", ShowNotebook), Btn("Back to Chat", ShowChat)));
            FocusFirst();
            return;
        }
        _subject ??= LanguageCornerData.Subjects.FirstOrDefault(known.Contains);
        _verb ??= LanguageCornerData.Verbs.FirstOrDefault(known.Contains);
        string Cycle(string[] options, string current, bool allowNone)
        {
            var open = options.Where(known.Contains).ToList();
            if (allowNone) open.Insert(0, null);
            int at = open.IndexOf(current);
            return open[(at + 1) % open.Count];
        }
        Button Slot(string label, string id, Action cycle)
        {
            if (id == null) return Btn($"{label}\n—", cycle);
            var word = LanguageCornerData.Word(id);
            return GlyphCell(word, $"{label}: {word.Gloss}", cycle, 96f);
        }
        page.AddChild(Text("Build a sentence: who, then the doing word, then what. Tap a block to change it. Only glyphs you have locked in can be spoken.", 20));
        page.AddChild(Row(
            Slot("Who", _subject, () => { _subject = Cycle(LanguageCornerData.Subjects, _subject, false); ShowSentence(); }),
            Btn(_not ? "not ✓" : "not", () => { _not = !_not; ShowSentence(); }, enabled: known.Contains("not")),
            Slot("Does", _verb, () => { _verb = Cycle(LanguageCornerData.Verbs, _verb, false); ShowSentence(); }),
            Slot("What", _object, () => { _object = Cycle(LanguageCornerData.Objects, _object, true); ShowSentence(); }),
            Btn(_question ? "? ✓" : "?", () => { _question = !_question; ShowSentence(); })));
        page.AddChild(Row(
            Btn("Say it", () =>
            {
                var sentence = new Sentence(_subject, _not, _verb, _object, _question);
                foreach (string id in sentence.Line.Where(x => x != "?"))
                    _voice.Blip(LanguageCornerData.Word(id));
                string key = string.Join(" ", sentence.Line);
                if (sentence.Lands() && _spoken.Add(key))
                {
                    Character.Hearts++;
                    _note = "She understands — and it lands. A heart, drawn small in the margin. ♥";
                }
                else if (sentence.Lands()) _note = "She nods along, smiling. She has heard that one from you.";
                else _note = "She tilts her head, puzzled, and waits for you to try another way.";
                Save();
                ShowSentence();
            }, enabled: _subject != null && _verb != null),
            Btn("Back to Chat", () => { _note = ""; ShowChat(); }),
            Btn("Back", ShowMenu)));
        FocusFirst();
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
        var page = Page("lesson", "Lesson — Japanese");
        page.AddChild(Text("Respect register first: the polite forms are the safe ones with strangers and elders."
            + (faded ? " Romaji is faded now — read the kana." : " Romaji is plain for your first lesson, then it fades.")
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
                    _note = real ? "" : "No Japanese voice on this machine, so that was only a blip — the words above are the lesson.";
                    Save();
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

    public void ShowKana()
    {
        var page = Page("kana", "Hiragana — the a-row");
        page.AddChild(Text(Mastery.KanaDone
            ? "あ い う え お — locked in. Five sounds, five shapes."
            : "Pick a kana, then its sound chip. The page checks all five at once and will not say which one is wrong.", 20));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        foreach (var (kana, _) in LanguageCornerData.KanaARow)
        {
            string picked = kana;
            var cell = Btn(_kana.Picks.TryGetValue(kana, out var sound) ? $"{kana}\n✎ {sound}?" : $"{kana}\n?",
                () => { _pickedKana = picked; _voice.SpeakJapanese(kana); ShowKana(); }, size: 40);
            cell.CustomMinimumSize = new Vector2(120f, 130f);
            if (_pickedKana == kana) cell.AddThemeStyleboxOverride("normal", Box(new("f7ecd2"), Amber, 14));
            row.AddChild(cell);
        }
        page.AddChild(row);
        var chips = new HBoxContainer();
        chips.AddThemeConstantOverride("separation", 8);
        foreach (var (_, sound) in LanguageCornerData.KanaARow)
        {
            string picked = sound;
            chips.AddChild(Btn(sound, () =>
            {
                if (_pickedKana != null) _kana.Picks[_pickedKana] = picked;
                ShowKana();
            }, enabled: _pickedKana != null && !Mastery.KanaDone, size: 24));
        }
        page.AddChild(chips);
        page.AddChild(Row(
            Btn(Mastery.KanaDone ? "Page locked in ✓" : "Check the whole page", () =>
            {
                if (_kana.Validate())
                {
                    Mastery.KanaDone = true;
                    Character.Hearts++;
                    _note = "All five sounds in their places. She draws a heart beside the row. ♥";
                }
                else _note = "Not yet — listen to each kana again and compare the shapes.";
                Save();
                ShowKana();
            }, enabled: !Mastery.KanaDone),
            Btn("Back to Lesson", () => { _note = ""; ShowLesson(); }),
            Btn("Back", ShowMenu)));
        FocusFirst();
    }
}

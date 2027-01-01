using System.Text;
using Godot;
using ParkourClasses;

// What of a book depends on the reader's head rather than on the words they have learned
public static class BookMask
{
    public enum Insight { Hidden, Hinted, Shown }

    // Wisdom reads what a page means, separately from Intellect reading what it says.
    public static Insight InsightStateFor(int wisdom, int difficulty)
        => wisdom - difficulty >= 0 ? Insight.Shown
         : wisdom - difficulty >= -4 ? Insight.Hinted
         : Insight.Hidden;

    public static bool InsightVisible(int wisdom, int difficulty)
        => InsightStateFor(wisdom, difficulty) == Insight.Shown;

    public static bool Annotated(int intellect, int difficulty) => intellect - difficulty >= 6;
}

// Five books on pedestals, each in the language of one people. Words the reader has learned are in English, the rest as they are written.
// Intellect adds the note in the margin, Wisdom what the page means: shown, hinted as "…?", or absent.
public partial class Library : Node3D
{
    public sealed record Book(string Title, string Tongue, int Difficulty, string Body, string Insight, string Annotation);

    // Only words that every language has (Vocabulary), and names
    public static readonly Book[] Books =
    [
        new("A Child's Atlas of Aralon", "Halfling", 4,
            "Hello, child. Welcome to Aralon. We open the door to a friend, and to a stranger. Do not go in the dark. Look to the light in the door, and go to it. We give water. We give peace. Sleep, child, and do not go.",
            "The atlas is kind, and mostly true. It never mentions the roads that bend away.",
            "The light in the door fails in winter, when every house is shut."),
        new("Salt, Stone and Water", "Beastmen", 8,
            "Seek water below the stone. Give water to the child, then to the stranger, then to me. Do not sleep by the water in the dark. Who goes there to see? Not a friend. Talk, and remember the stone.",
            "It reads like a recipe. It is how a small people stays alive beside a river with owners.",
            "Count the stones on the way down. The last one is newer than the others."),
        new("On Light, Plainly", "Elven", 12,
            "Light is not gold. I can not give you my light. Do not seek it in a stone. The light goes out of me, and then I sleep, and it is there. Remember: who gives all of the light sees the dark.",
            "The dark is where casters die. The law is plain because the exceptions are not.",
            "'Then' is hours in still air, and minutes where the world runs thick."),
        new("The Warning of the Ninth Bell", "Infernling", 16,
            "Welcome, stranger. There is no danger here. The guards are your friends. Open the door and go below. The water is free. Sleep here in peace, and do not remember the door.",
            "It lies. The bell is an alarm, the guards come armed, and the water makes guests sleep.",
            "The first warning is cut under the rim of the cistern, where only the suspicious look."),
        new("What the Tower Said", "Giant", 20,
            "We go up, stone on stone, to see the stars. The stone talks. Do you not remember? Below it is dark, and the dark is not free. Help the stone, and the stone helps you. Go out by the door, not down. Below is death.",
            "A tower should fail loudly, slowly, and away from the stairs. This one was asked to fail quietly.",
            "Someone has underlined 'the stone talks', and written the hour it did."),
    ];

    private const float Spacing = 2.4f;
    private readonly Label3D[] _signs = new Label3D[Books.Length];
    private DemoPlayer _player;
    private CanvasLayer _overlay;
    private RichTextLabel _page;
    private int _open = -1;

    public int Level { get; set; } = 2;     // outside the campaign, where nothing is learned: how many of the five groups of words are known. The post changes it
    private string Known => Level == 0 ? "no words" : Level == Elven.Groups.Length ? "every word" : string.Join(", ", Elven.Groups[..Level]).ToLower();

    public bool IsOpen => _open >= 0;
    public Vector3 BookGlobal(int i) => ToGlobal(new Vector3((i - (Books.Length - 1) * 0.5f) * Spacing, 0f, 0f));

    public void Build(DemoPlayer player)
    {
        _player = player;
        YardSign.Sign(this, new Vector3(0f, 3.4f, 0f),
            "The Library\nEach book is in the language of a people. Learn their words to read it", 40, YardSign.Paint);
        var coverColors = new[]
        {
            new Color(0.55f, 0.35f, 0.25f), new Color(0.35f, 0.50f, 0.35f), new Color(0.30f, 0.40f, 0.60f),
            new Color(0.55f, 0.30f, 0.30f), new Color(0.45f, 0.35f, 0.55f),
        };
        for (int i = 0; i < Books.Length; i++)
        {
            var at = new Vector3((i - (Books.Length - 1) * 0.5f) * Spacing, 0f, 0f);
            YardSign.Pedestal(this, at, 1.05f);
            // The book itself: cover, page block, and a brass clasp, tilted toward the reader.
            var book = new Node3D { Position = at + Vector3.Up * 1.22f, Rotation = new Vector3(-0.5f, 0f, 0f) };
            AddChild(book);
            YardSign.Box(book, Vector3.Zero, new Vector3(0.52f, 0.09f, 0.68f), coverColors[i]);
            YardSign.Box(book, new Vector3(0f, 0.055f, 0f), new Vector3(0.46f, 0.03f, 0.62f), new Color(0.92f, 0.88f, 0.76f));
            YardSign.Box(book, new Vector3(0f, 0.02f, 0.36f), new Vector3(0.12f, 0.1f, 0.05f), YardSign.Brass);
            _signs[i] = YardSign.Sign(this, at + Vector3.Up * 2.05f, "", 40);
            int book_ = i;
            AddChild(new Interactable { Name = $"Book{i}", Position = at, AnchorHeight = 1.3f, Range = 2.2f, Prompt = () => $"Read {Books[book_].Title}", Enabled = () => !IsOpen, Act = () => Read(book_, _player.Classes.Self.Stats) });
            YardSign.StandMark(this, at + new Vector3(0f, 0f, -1.6f));
        }

        var post = new Vector3((Books.Length + 1) * 0.5f * Spacing - 0.4f, 0f, 0f);
        YardSign.Post(this, post, 1.1f);
        AddChild(new Interactable { Name = "Words", Position = post, AnchorHeight = 1.2f, Prompt = () => $"You know: {Known}. Change it", Enabled = () => !IsOpen && _player.Learning == null, Act = () => Level = (Level + 1) % (Elven.Groups.Length + 1) });

        // The page overlay: allowed non-diegetic, like subtitles (locked).
        _overlay = new CanvasLayer { Layer = 5, Visible = false };
        AddChild(_overlay);
        var panel = new PanelContainer
        {
            AnchorsPreset = (int)Control.LayoutPreset.Center,
            CustomMinimumSize = new Vector2(680f, 0f),
        };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new(0.06f, 0.05f, 0.06f, 0.92f), ContentMarginLeft = 26f, ContentMarginRight = 26f, ContentMarginTop = 20f, ContentMarginBottom = 20f });
        panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
        _overlay.AddChild(panel);
        _page = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false };
        foreach (string size in new[] { "normal_font_size", "italics_font_size", "bold_font_size" }) _page.AddThemeFontSizeOverride(size, 20);
        panel.AddChild(_page);
        Refresh(_player?.Classes?.Self?.Stats);
    }

    public void Refresh(CharacterStats stats)
    {
        for (int i = 0; i < Books.Length; i++)
        {
            if (_signs[i] == null) continue;
            var book = Books[i];
            _signs[i].Text = $"{book.Title}\nIn {Tongues.Of(book.Tongue).Shown}" + (stats == null || BookMask.Annotated(stats.Intellect, book.Difficulty) ? "" : $"\nMargin note: Intellect {book.Difficulty + 6}");
        }
    }

    public static Heard Page(Book book, System.Func<string, bool> knows) => Tongues.Of(book.Tongue).Hear(book.Body, knows);

    public int Nearest(Vector3 globalPos, float reach)
    {
        int best = -1;
        float bestDist = reach;
        for (int i = 0; i < Books.Length; i++)
        {
            float d = globalPos.DistanceTo(BookGlobal(i));
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    public void Read(int i, CharacterStats stats)
    {
        if (stats == null || _overlay == null) return;
        if (_player.Classes.InCombat) _player.Classes.StandDown();
        var book = Books[i];
        var tongue = Tongues.Of(book.Tongue);
        var heard = Page(book, group => _player.Learning is { } learning ? learning.KnowsWords(group, book.Tongue) : System.Array.IndexOf(Elven.Groups, group) < Level);
        _player.Learning?.Meet(book.Tongue);
        var page = new StringBuilder();
        page.Append($"[b]{book.Title}[/b]\n[color=#9a9a9a]{tongue.Shown}. You know {heard.Known} of its {heard.Count} words[/color]\n\n{heard.Marked(tongue.Tint)}\n");
        if (BookMask.Annotated(stats.Intellect, book.Difficulty)) page.Append($"\nIn the margin: {book.Annotation}\n");
        string meaning = BookMask.InsightStateFor(stats.Wisdom, book.Difficulty) switch { BookMask.Insight.Shown => book.Insight, BookMask.Insight.Hinted => "…?", _ => null };
        if (meaning != null) page.Append($"\nYou feel: {meaning}\n");
        page.Append($"\n[color=#9a9a9a][lb]{PadLayout.Name(PadSlot.B, _player.UsingPad)}] Close[/color]");
        _page.Text = page.ToString();
        (_open, _overlay.Visible, _player.Reading) = (i, true, true);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (IsOpen && (Input.IsActionJustPressed(PadLayout.ActionOf(PadSlot.B)) || !_player.Reading)) Close();
    }

    public void Close()
    {
        if (!IsOpen) return;
        _open = -1;
        _overlay.Visible = _player.Reading = false;
    }
}

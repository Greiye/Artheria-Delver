using System;
using System.Collections.Generic;
using System.Linq;
using FieldBook;
using Godot;

// The options as pictures: one for each part of the game that can be set, and the ways out. A picture opens a page of that part's
// settings, which are the pause menu's own rows, read and set through their controls
public partial class OptionsPage : Gallery
{
    public DemoPlayer Player { get; init; }
    // The wound-care game plugs in here: what to open, called with the book shut, and a picture of it for the page
    public static Action<DemoPlayer> WoundCare { get; set; } = player => WoundCareScreen.Open(player);
    public static string WoundCarePicture { get; set; } = "res://demo/wound_care.png";

    public override string Tab => "Options";
    public override string Title => _open?.Name ?? "Options";
    public override (string, string)[] Keys => _open == null ? [("accept", "Open"), ("tabs", "Tabs"), ("back", "Close")]
        : Picked?.Of is PauseMenu.Setting { Control: HSlider } ? [("adjust", "Less or more"), ("back", "Pictures"), ("tabs", "Tabs")]
        : Picked?.Of is PauseMenu.Setting { Control: OptionButton } ? [("accept", "Next"), ("adjust", "Choose"), ("back", "Pictures"), ("tabs", "Tabs")]
        : [("accept", Picked?.Of is PauseMenu.Setting { Control: CheckButton } ? "Change" : "Do it"), ("back", "Pictures"), ("tabs", "Tabs")];

    private sealed record Section(string Name, string Picture, string Says, Func<IEnumerable<Row>> Rows = null, Action Does = null, bool Sure = false, string Empty = "");

    // The main menu's pictures of the places, each made as small as its frame once: all of them together are under 3 MB
    private static readonly Dictionary<string, Texture2D> Small = [];
    private static readonly string[] Stays = ["Back to", "Reset", "Repair", "Put them", "Graphics back", "Other classes"];     // buttons that leave the page as it is
    private Section[] _sections;
    private Section _open;
    private TextureRect _big;
    private int _sure = -1, _card;
    private readonly Dictionary<string, List<Label>> _notes = [];

    private PauseMenu Menu => Player.GetParent().GetChildren().OfType<PauseMenu>().First();

    private static string File(string picture) => picture.StartsWith("res://") || picture == "" ? picture : $"res://demo/menu/{picture}.jpg";

    private static Texture2D Shrunk(string picture)
    {
        if (!ResourceLoader.Exists(File(picture)) || GD.Load<Texture2D>(File(picture)).GetImage() is not { } image) return null;     // no pictures without a screen
        if (image.IsCompressed()) image.Decompress();
        var size = image.GetSize();
        int wide = Mathf.Min(size.X, size.Y * 5 / 3), high = wide * 3 / 5;
        image = image.GetRegion(new((size.X - wide) / 2, (size.Y - high) / 2, wide, high));
        image.Resize((int)CardWide, (int)CardHigh, Image.Interpolation.Lanczos);
        return ImageTexture.CreateFromImage(image);
    }

    // Two of them a frame, the first time the page is open, so that opening it never waits
    public override void Tick(float dt)
    {
        if (_open != null) return;
        int made = 0;
        foreach (string picture in _sections.Select(Shown).Where(p => p != "" && !Small.ContainsKey(p)).Take(2)) { Small[picture] = Shrunk(picture); made++; }
        if (made > 0) Refill();
    }

    private static string Shown(Section section) => section.Empty == "" ? section.Picture : WoundCare == null ? "" : WoundCarePicture;

    public override void _Ready()
    {
        _big = Sketch(new(Right, 50f, 800f, 270f));
        _big.Visible = false;
        Section Of(string name, string picture, string category, string says, params string[] groups) => new(name, picture, says, () => Settings(category, groups));
        _sections =
        [
            new("Wound care", "", "Bandage and wrap what is hurt.", Does: () => Reader.Close(() => WoundCare(Player)), Empty: "to come"),
            new("Class", "Tutorials-Weapons", "Who you fight as.", Classes),
            new("Closet", "Tutorials-Strikers", "What you wear, and its colours.", Does: () => Reader.Close(() => Closet.Open(Player))),
            new("Moves and buttons", "tutorial-moving", "Every move you can do, and the button for it.", MoveRows),
            Of("Movement", "tutorial-parkour", "Movement", "Stamina, falls, climbing, flips and what is automatic."),
            Of("Combat", "Tutorials-Grapplers", "Combat", "Steering, aiming, wounds and fear."),
            Of("Classes", "Tutorials-Magic", "Classes", "Skills, stats and the rules of your class."),
            Of("World", "open-world", "World", "Enemies, allies, props, buildings and languages."),
            Of("Practice", "training", "Practice", "Stations, trials, slow motion and the campaign."),
            Of("Graphics", "chapter1-part3", "System", "Presets, and what each effect costs.", "Graphics"),
            Of("Sound", "chapter1-part1", "System", "Volumes, music and voices.", "Sound"),
            Of("Camera and screen", "chapter1-part2", "System", "Shake, overlays, text size and the HUD.", "Camera and screen"),
            new("System", "crafting", "Whole systems on or off. Back to defaults.", System),
            Of("Developer", "random", "Developer", "Counters, draw calls and test cheats."),
            new("Start over", "tutorial-weapons", "Back to where this place begins.", Does: () => Reader.Close(() => Player.Respawn()), Sure: true),
            new("Main menu", "tutorial-climbing", "Leave this place.", Does: () => Reader.Close(() => StartMenu.Back(GetTree())), Sure: true),
            new("Quit", "chapter1-part4", "Close the game.", Does: () => Reader.Close(() => GetTree().Quit()), Sure: true),
        ];
    }

    // Back to the pictures, without a page turning: for when the book is put away
    public void Shut() { (_open, AsRows, _sure) = (null, false, -1); }

    protected override IEnumerable<Card> Cards()
    {
        for (int i = 0; i < _sections.Length; i++)
        {
            var section = _sections[i];
            int mine = i;
            bool empty = section.Empty != "" && WoundCare == null;
            yield return new(section.Name, _sure == i ? $"{Reader.ButtonName("accept")} again: {section.Name.ToLower()}." : section.Says, Small.GetValueOrDefault(Shown(section)), empty ? null : () => Open(mine), empty ? section.Empty : "");
        }
    }

    protected override IEnumerable<Row> Fill()
    {
        _notes.Clear();
        return _open == null ? base.Fill() : _open.Rows();
    }

    private void Open(int card)
    {
        var section = _sections[card];
        if (section.Sure && _sure != card) { _sure = card; Refill(); return; }
        if (section.Rows == null) { section.Does(); return; }
        _card = card;
        Reader.Flip(() => { (_open, AsRows) = (section, true); Refill(); }, true);
    }

    private void Leave() => Reader.Flip(() => { Shut(); Refill(); Go(_card); }, false);

    protected override void Changed()
    {
        if (_open == null && At != _sure && _sure >= 0) { _sure = -1; Callable.From(Refill).CallDeferred(); }
        base.Changed();
        if (_big == null) return;
        // The whole picture only for the page that is open
        _big.Texture = _open != null && ResourceLoader.Exists(File(Shown(_open))) ? GD.Load<Texture2D>(File(Shown(_open))) : null;
        _big.Visible = _big.Texture != null;
    }

    // --- what the pages hold

    private IEnumerable<Row> Settings(string category, string[] groups)
    {
        var all = Menu.Settings(category, groups);
        bool headings = all.Where(s => s.Control is not Label).Select(s => s.Group).Distinct().Count() > 1;
        string group = null;
        foreach (var setting in all)
        {
            if (setting.Control is Label note) { if (!_notes.TryGetValue(setting.Group, out var notes)) _notes[setting.Group] = notes = []; notes.Add(note); continue; }
            if (headings && setting.Group != group && (group = setting.Group) != "") yield return new(group, Heading: true);
            yield return new(Text(setting), Value(setting), Done: setting.Control is Button { Disabled: true }, Of: setting);
        }
    }

    private static string Text(PauseMenu.Setting setting) => setting.Label?.Text ?? ((Button)setting.Control).Text.TrimEnd('\u25b8', '\u25be', ' ');
    private static string Value(PauseMenu.Setting setting) => setting.Control is OptionButton { Selected: >= 0 } choice ? choice.GetItemText(choice.Selected) : "";

    private IEnumerable<Row> Classes()
    {
        yield return new("Compare them side by side", Of: (Action)(() => Reader.Close(() => { Menu.Open(); Menu.Press("Compare classes"); })));
        yield return new("Fight as", Heading: true);
        foreach (string name in DemoPlayer.PickNames) yield return new(name == "None" ? "No class" : DemoPlayer.ListName(name), name == Player.HomeClass ? "yours" : "", Of: name);
    }

    private IEnumerable<Row> MoveRows()
    {
        yield return new("Change the buttons", Of: (Action)(() => Reader.Close(() => Menu.OpenAt("Buttons"))));
        string group = null;
        foreach (var (move, how, note, can) in Menu.Moves(Reader.Pad))
        {
            if (move.Group != group) yield return new(group = move.Group, Heading: true);
            yield return new(move.Name, note, Done: !can, Of: (move.Name, how));
        }
    }

    private IEnumerable<Row> System()
    {
        yield return new("Whole systems on or off", Of: (Action)(() => Reader.Close(() => { Menu.Open(); Menu.Press("Systems"); })));
        yield return new("Change the buttons", Of: (Action)(() => Reader.Close(() => Menu.OpenAt("Buttons"))));
        yield return new("Reset options to defaults", Of: (Action)(() => { Menu.Press("Reset options to defaults"); Refill(); }));
    }

    // --- hands on them

    public override bool Hear(InputEvent e)
    {
        if (_open == null) return base.Hear(e);
        if (e.IsActionPressed("ui_cancel")) { Leave(); return true; }
        int by = e.IsActionPressed("ui_right", true) ? 1 : e.IsActionPressed("ui_left", true) ? -1 : 0;
        if (by != 0) { if (Picked?.Of is PauseMenu.Setting setting) Set(setting, by); return true; }
        return base.Hear(e);
    }

    protected override void Pick(Row row)
    {
        if (_open == null) { base.Pick(row); return; }
        if (row.Done) return;
        switch (row.Of)
        {
            case Action does: does(); break;
            case PauseMenu.Setting setting: Set(setting, 0); break;
            case string name:
                int at = Array.IndexOf(DemoPlayer.PickNames, name);
                Menu.ClassPicker.Select(at);
                Menu.ClassPicker.EmitSignal(OptionButton.SignalName.ItemSelected, at);
                Refill();
                break;
        }
    }

    // by: 0 for the accept button, else less or more
    private void Set(PauseMenu.Setting setting, int by)
    {
        switch (setting.Control)
        {
            case CheckButton toggle: if (by == 0 || toggle.ButtonPressed != by > 0) toggle.ButtonPressed = !toggle.ButtonPressed; break;
            case HSlider slider: slider.Value += by * slider.Step; break;
            case OptionButton choice when choice.ItemCount > 0:
                int to = by == 0 ? (choice.Selected + 1) % choice.ItemCount : Mathf.Clamp(choice.Selected + by, 0, choice.ItemCount - 1);
                if (to == choice.Selected) return;
                choice.Select(to);
                choice.EmitSignal(OptionButton.SignalName.ItemSelected, to);
                break;
            case Button press when by == 0 && !press.Disabled:
                // Most of them go somewhere, and for that the book has to be away first
                if (Stays.Any(press.Text.StartsWith)) press.EmitSignal(BaseButton.SignalName.Pressed);
                else { Reader.Close(() => press.EmitSignal(BaseButton.SignalName.Pressed)); return; }
                break;
            default: return;
        }
        Refill();
    }

    // --- the pen

    protected override void DrawRow(Row row, float y)
    {
        if (row.Of is not PauseMenu.Setting setting) { base.DrawRow(row, y); return; }
        const float wide = LineWide - 80f;
        if (setting.Control is CheckButton toggle)
        {
            Write(Ink.Plain, Left, y, row.Text, 40, Ink.Dark, wide - 70f);
            Tick(Left + wide - 40f, y, "", toggle.ButtonPressed);
            return;
        }
        float note = row.Note == "" ? 0f : Mathf.Min(Ink.Note.GetStringSize(row.Note, fontSize: 36).X, 300f) + 24f;
        Write(Ink.Plain, Left, y, row.Text, 40, row.Done ? Ink.Faded : Ink.Dark, wide - note);
        if (row.Note != "") Write(Ink.Note, Left + wide - note + 24f, y, row.Note, 36, Ink.Faded, note - 24f, HorizontalAlignment.Right);
    }

    protected override void DrawRight()
    {
        if (_open == null || Picked is not { } row) return;
        float y = 392f;
        void Say(string words, Font font, int size, Color color) { if (words != "") y += Tell(Right, y, words, font, size, color, 790f) + 18f; }
        switch (row.Of)
        {
            case PauseMenu.Setting setting:
                Say(row.Text, Ink.Title, 52, Ink.Dark);
                y += 18f;
                Control(setting, ref y);
                Say(setting.Says, Ink.Note, 38, Ink.Faded);
                // What the menu notes under the whole group, where there is room left for it
                if (_notes.TryGetValue(setting.Group, out var notes))
                    foreach (var note in notes) if (note.Text != "" && y + Ink.Note.GetMultilineStringSize(note.Text, HorizontalAlignment.Left, 790f, 32).Y < 1010f) Say(note.Text, Ink.Note, 32, Ink.Faded);
                break;
            case ValueTuple<string, string> move:
                Say(move.Item1, Ink.Title, 52, Ink.Dark);
                Say(move.Item2, Ink.Plain, 40, Ink.Dark);
                Say(row.Note, Ink.Note, 38, Ink.Faded);
                break;
            case string name:
                Say(row.Text, Ink.Title, 52, Ink.Dark);
                Say(name == Player.HomeClass ? "This is who you are now." : $"{Reader.ButtonName("accept")}: fight as this.", Ink.Note, 38, Ink.Faded);
                break;
            default:
                Say(row.Text, Ink.Title, 52, Ink.Dark);
                break;
        }
    }

    // The thing itself, large: a box to tick, a line with a mark on it, or the choices one under the other
    private void Control(PauseMenu.Setting setting, ref float y)
    {
        switch (setting.Control)
        {
            case CheckButton toggle:
                Tick(Right, y + 10f, toggle.ButtonPressed ? "On" : "Off", toggle.ButtonPressed);
                y += 70f;
                break;
            case HSlider slider:
                float share = (float)Mathf.InverseLerp(slider.MinValue, slider.MaxValue, slider.Value), at = Right + 20f + 700f * share;
                Stroke(new(Right + 20f, y + 2f), new(Right + 720f, y - 1f), Ink.Dark, 3f);
                foreach (float end in new[] { Right + 20f, Right + 720f }) Stroke(new(end, y - 12f), new(end + 1f, y + 12f), Ink.Dark, 3f);
                Stroke(new(at - 2f, y - 24f), new(at + 2f, y + 24f), Ink.Rust, 7f);
                Write(Ink.Note, Right, y + 56f, $"{slider.MinValue:0.##}", 32, Ink.Faded);
                Write(Ink.Note, Right + 560f, y + 56f, $"{slider.MaxValue:0.##}", 32, Ink.Faded, 180f, HorizontalAlignment.Right);
                y += 100f;
                break;
            case OptionButton choice:
                int from = Mathf.Clamp(choice.Selected - 3, 0, Mathf.Max(0, choice.ItemCount - 7));
                for (int i = from; i < Mathf.Min(choice.ItemCount, from + 7); i++, y += 50f)
                {
                    if (i == choice.Selected) Wash(Right + 20f, y + 6f, 420f);
                    Write(Ink.Plain, Right + 20f, y + 6f, choice.GetItemText(i), 38, i == choice.Selected ? Ink.Dark : Ink.Faded, 420f);
                }
                if (setting.Cost is { Text: not "" } cost && float.TryParse(cost.Text, out float costs)) Tally(Right + 480f, y - 50f * Mathf.Min(choice.ItemCount, 7) + 6f, Mathf.RoundToInt(costs));
                y += 24f;
                break;
            case Button:
                Write(Ink.Note, Right, y + 6f, $"{Reader.ButtonName("accept")}: do it.", 38, Ink.Faded);
                y += 60f;
                break;
        }
    }

    // What it costs, counted in strokes of five: the more of the frame, the redder
    private void Tally(float x, float y, int count)
    {
        Write(Ink.Note, x, y, "costs", 34, Ink.Faded);
        var ink = count >= 15 ? Ink.Rust : count >= 8 ? Ink.Amber.Darkened(0.25f) : Ink.Dark;
        float at = x + 90f;
        for (int i = 0; i < count; i++)
        {
            if (i % 5 == 4) { Stroke(new(at - 46f, y + 2f), new(at + 2f, y - 30f), ink, 3.5f); at += 18f; continue; }
            Stroke(new(at + (i * 7 % 3 - 1), y - 32f), new(at + (i * 5 % 3 - 1), y + 4f), ink, 3.5f);
            at += 11f;
            if (at > Right + 780f) { at = x + 90f; y += 50f; }
        }
    }
}

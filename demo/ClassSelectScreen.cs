using System;
using System.Linq;
using ParkourClasses;
using Godot;

// Starting-stage class selection: four archetypes over existing kits, laid out
// after Michael's reference (list left, details centre, painted portrait right).
// A class here is a starting skill bundle, not a lock on the character.
public partial class ClassSelectScreen : Control
{
    public sealed record Ability(string Name, string Icon, string Text);
    public sealed record Archetype(string Name, string Kit, string Icon, string Portrait, Ability Starting, Ability[] Loadout)
    {
        public Ability[] All => [Starting, .. Loadout];
    }

    private static Ability A(string name, string icon, string text) => new(name, $"res://demo/class_select/icons/{icon}.svg", text);

    public static readonly Archetype[] Archetypes =
    [
        new("Warrior", "Fighter", "res://demo/class_select/icons/warrior.svg", "res://demo/class_select/portraits/warrior.png",
            A("Dodge Roll", "dodge-roll", "Quickly roll in the direction you are moving."),
            [
                A("Guard", "guard", "Hold the blade in the way of a blow."),
                A("Focus", "war-cry", "Three seconds of slow motion, and your next hit staggers."),
                A("Skills", "skills", "Throw a knife. More from the skill tree."),
            ]),
        new("Hunter", "Ranger", "res://demo/class_select/icons/hunter.svg", "res://demo/class_select/portraits/hunter.png",
            A("Dodge Roll", "dodge-roll", "Quickly roll in the direction you are moving."),
            [
                A("Snap Shot", "snap-shot", "Loose a quick arrow without a long draw."),
                A("Read the Ground", "read-ground", "Read tracks and signs around you."),
                A("Piton & Line Arrows", "piton-line", "Arrows become climbing holds and zip lines."),
            ]),
        new("Assassin", "Rogue", "res://demo/class_select/icons/assassin.svg", "res://demo/class_select/portraits/assassin.png",
            A("Sidestep", "sidestep", "Step quickly aside."),
            [
                A("Flow", "flow", "Alternate hands to build damage."),
                A("Takedown", "takedown", "Strike hard from behind an unaware foe."),
                A("Wall Knives", "wall-knives", "Thrown knives stick in walls and can be climbed."),
            ]),
        new("Mage", "Sorcerer", "res://demo/class_select/icons/mage.svg", "res://demo/class_select/portraits/mage.png",
            A("Blink", "blink", "Vanish and reappear a short distance away."),
            [
                A("Spell Ring", "spell-ring", "Gather power; release on the gold."),
                A("Set Alight", "set-alight", "Your next spell burns."),
                A("Quick Bolt", "quick-bolt", "Fire a fast bolt of magic."),
            ]),
    ];

    // Every other combat class of the skill tree, on one more row: left and right change it. What it starts with is read from the class
    public static readonly string[] Others = [.. SkillBook.Types.Take(5).SelectMany(t => t.Classes).Where(c => !Array.Exists(Archetypes, a => a.Kit == c))];
    public int Other { get; private set; }
    public static Archetype Made(string name)
    {
        var first = Archetypes[SkillBook.TypeOf(name) switch { "Magic" => 3, "Ranged and gadgets" => 1, _ => 0 }];
        var kit = DemoPlayer.KitNamed(name);
        string steers = kit.OwnTrigger ? "a drawn weapon" : kit.SteersBody?.Path is KickPath ? "your kicks" : kit.SteersBody != null || kit.SteersWith == null ? "your fists" : $"your {kit.SteersWith}";
        kit.Discard();
        var skills = ClassController.FirstBar(name).Values.Select(m => m.Text ?? Array.Find(DemoPlayer.Skills.Value, k => k.Class == name && k.Home == m.Home)?.Name).Where(t => t != null);
        return new(ClassDefinition.LabelOf(name), name, first.Icon, first.Portrait, A(SkillBook.TypeOf(name), "skills", $"LT steers {steers}, RT strikes from there."),
            [.. skills.Select(t => A(t, "skills", "On the skills wheel: hold LB."))]);
    }
    private Archetype Shown(int index) => index < Archetypes.Length ? Archetypes[index] : Made(Others[Other]);
    private void Turn(int by)
    {
        Other = (Other + by + Others.Length) % Others.Length;
        _rows[^1].Text = $"‹  {ClassDefinition.LabelOf(Others[Other])}  ›";
        Highlight(_rows.Length - 1);
    }

    public Action<string> Chosen;   // the existing kit name: Fighter, Ranger, Rogue, Sorcerer
    public Action WentBack;
    public int Highlighted { get; private set; }

    private Control _stage;
    private Button[] _rows;
    private VBoxContainer _details;
    private HBoxContainer _icons;
    private TextureRect _portrait;

    private static readonly Color Gold = new("e8a33d"), Panel = new(0.05f, 0.13f, 0.24f, 0.78f),
        RowFill = new(0.07f, 0.16f, 0.29f, 0.82f), RowLit = new(0.23f, 0.22f, 0.18f, 0.92f),
        Dim = new(0.78f, 0.84f, 0.92f, 0.78f);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        // Design space is 1152x648 (the reference proportions); scale to fit.
        _stage = new Control { CustomMinimumSize = new Vector2(1152, 648), Size = new Vector2(1152, 648), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_stage);
        Resized += Fit;
        Build();
        Highlight(0);
        Fit();
    }

    private void Fit()
    {
        if (_stage == null || Size.X <= 0) return;
        float s = Math.Min(Size.X / 1152f, Size.Y / 648f);
        _stage.Scale = new Vector2(s, s);
        _stage.Position = (Size - new Vector2(1152, 648) * s) / 2f;
    }

    private static Label Text(string text, int size, Color color, Vector2 at, Vector2 box)
    {
        var label = new Label { Text = text, Position = at, Size = box, MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static Panel Flat(Vector2 at, Vector2 size, Color fill, Color border = default, int width = 0)
    {
        var panel = new Panel { Position = at, Size = size, MouseFilter = MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = fill, BorderColor = border,
            BorderWidthLeft = width, BorderWidthTop = width, BorderWidthRight = width, BorderWidthBottom = width,
        });
        return panel;
    }

    private static TextureRect Picture(string path, Vector2 at, Vector2 size) => new()
    {
        Texture = Pixels(path, (int)size.Y / 2), TextureFilter = TextureFilterEnum.Nearest, Position = at, Size = size,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    // A drawn picture so many pixels high, with hard edges and few shades. Each is drawn `times` as large
    private static Texture2D Pixels(string path, int high, int times = 1)
    {
        if (Drawn.TryGetValue((path, high, times), out var made)) return made;
        var image = GD.Load<Texture2D>(path).GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        int wide = Mathf.Max(1, Mathf.RoundToInt(high * image.GetWidth() / (float)image.GetHeight()));
        image.Resize(wide, high, Image.Interpolation.Lanczos);
        for (int x = 0; x < wide; x++)
            for (int y = 0; y < high; y++)
            {
                var c = image.GetPixel(x, y);
                float top = Mathf.Max(c.R, Mathf.Max(c.G, c.B)), to = Mathf.Round(top * 14f) / 14f / Mathf.Max(top, 0.001f);
                image.SetPixel(x, y, c.A < 0.5f ? Colors.Transparent : new Color(c.R * to, c.G * to, c.B * to));
            }
        if (times > 1) image.Resize(wide * times, high * times, Image.Interpolation.Nearest);
        made = Drawn[(path, high, times)] = ImageTexture.CreateFromImage(image);
        made.ResourceName = path;
        return made;
    }
    private static readonly System.Collections.Generic.Dictionary<(string, int, int), Texture2D> Drawn = new();

    private void Build()
    {
        var bg = new TextureRect
        {
            Size = new Vector2(1152, 648), MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = new GradientTexture2D
            {
                Width = 256, Height = 256, Fill = GradientTexture2D.FillEnum.Linear,
                FillFrom = new Vector2(0, 0), FillTo = new Vector2(1, 1),
                Gradient = new Gradient { Offsets = [0f, 0.55f, 1f], Colors = [new Color("1d4e79"), new Color("173f68"), new Color("0e2c4e")] },
            },
        };
        _stage.AddChild(bg);
        _stage.AddChild(Text("Choose Your Class", 40, Colors.White, new Vector2(58, 26), new Vector2(700, 52)));
        _stage.AddChild(Text("These are starting skill bundles. Mix abilities and moves as you build your character.", 17, Dim, new Vector2(60, 82), new Vector2(900, 26)));
        _stage.AddChild(Flat(new Vector2(0, 116), new Vector2(1152, 2), new Color(Gold, 0.75f)));

        _rows = new Button[Archetypes.Length + 1];
        for (int i = 0; i < _rows.Length; i++)
        {
            int at = i;
            var a = i < Archetypes.Length ? Archetypes[i] : new Archetype("Others", null, null, null, null, null);
            var row = new Button
            {
                Name = a.Name, Text = a.Kit == null ? $"‹  {ClassDefinition.LabelOf(Others[Other])}  ›" : a.Name, Alignment = a.Kit == null ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                Position = new Vector2(58, 146 + i * 86), Size = new Vector2(318, a.Kit == null ? 56 : 72),
            };
            row.AddThemeFontSizeOverride("font_size", a.Kit == null ? 21 : 27);
            row.AddThemeColorOverride("font_color", Colors.White);
            row.AddThemeColorOverride("font_focus_color", Colors.White);
            row.AddThemeColorOverride("font_hover_color", Colors.White);
            row.AddThemeColorOverride("font_pressed_color", Colors.White);
            if (a.Kit != null) row.Icon = Pixels(a.Icon, 24, 2);
            row.AddThemeConstantOverride("h_separation", 14);
            row.FocusEntered += () => Highlight(at);
            row.GuiInput += e => { if (e is InputEventMouseMotion && !row.HasFocus()) row.GrabFocus(); };
            row.Pressed += () => Choose(at);
            _stage.AddChild(row);
            _rows[i] = row;
        }
        for (int i = 0; i < _rows.Length; i++)
        {
            var next = _rows[(i + 1) % _rows.Length];
            _rows[i].FocusNeighborBottom = _rows[i].GetPathTo(next);
            next.FocusNeighborTop = next.GetPathTo(_rows[i]);
        }

        _stage.AddChild(Flat(new Vector2(408, 146), new Vector2(462, 436), Panel));
        _details = new VBoxContainer { Position = new Vector2(436, 158), Size = new Vector2(350, 340), MouseFilter = MouseFilterEnum.Ignore };
        _details.AddThemeConstantOverride("separation", 5);
        _stage.AddChild(_details);
        _icons = new HBoxContainer { Position = new Vector2(436, 508), Size = new Vector2(330, 58), MouseFilter = MouseFilterEnum.Ignore };
        _icons.AddThemeConstantOverride("separation", 14);
        _stage.AddChild(_icons);

        _portrait = new TextureRect
        {
            Name = "Portrait", Position = new Vector2(742, 104), Size = new Vector2(380, 510),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _stage.AddChild(_portrait);

        _stage.AddChild(Text("[A / Enter]  Select        [B / Esc]  Back", 17, Colors.White, new Vector2(800, 612), new Vector2(330, 26)));
    }

    private static StyleBoxFlat RowBox(bool lit) => new()
    {
        BgColor = lit ? RowLit : RowFill, BorderColor = Gold,
        BorderWidthLeft = lit ? 3 : 1, BorderWidthTop = lit ? 3 : 1,
        BorderWidthRight = lit ? 3 : 1, BorderWidthBottom = lit ? 3 : 1,
        ContentMarginLeft = 16, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8,
    };

    public void Highlight(int index)
    {
        Highlighted = Mathf.Clamp(index, 0, _rows.Length - 1);
        var a = Shown(Highlighted);
        for (int i = 0; i < _rows.Length; i++)
            foreach (var state in new[] { "normal", "hover", "pressed", "focus" })
                _rows[i].AddThemeStyleboxOverride(state, RowBox(i == Highlighted));

        foreach (var child in _details.GetChildren()) child.QueueFree();
        foreach (var child in _icons.GetChildren()) child.QueueFree();

        void Heading(string text)
        {
            var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 19);
            label.AddThemeColorOverride("font_color", Dim);
            _details.AddChild(label);
        }
        void Entry(Ability ability)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 12);
            var icon = Picture(ability.Icon, Vector2.Zero, new Vector2(44, 44));
            icon.CustomMinimumSize = new Vector2(44, 44);
            row.AddChild(icon);
            var words = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var name = new Label { Text = ability.Name, MouseFilter = MouseFilterEnum.Ignore };
            name.AddThemeFontSizeOverride("font_size", 18);
            name.AddThemeColorOverride("font_color", Colors.White);
            var text = new Label { Text = ability.Text, MouseFilter = MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            text.AddThemeFontSizeOverride("font_size", 14);
            text.AddThemeColorOverride("font_color", Dim);
            words.AddChild(name); words.AddChild(text);
            row.AddChild(words);
            _details.AddChild(row);
        }

        Heading("Starting Ability");
        Entry(a.Starting);
        Heading("Loadout");
        foreach (var ability in a.Loadout) Entry(ability);

        foreach (var ability in a.All)
        {
            var icon = Picture(ability.Icon, Vector2.Zero, new Vector2(54, 54));
            icon.CustomMinimumSize = new Vector2(54, 54);
            _icons.AddChild(icon);
        }
        _portrait.Texture = Pixels(a.Portrait, 170);
    }

    public void Open(string kit = null)
    {
        int at = Array.FindIndex(Archetypes, a => a.Kit == kit);
        if (at < 0 && Array.IndexOf(Others, kit) is >= 0 and var other) { at = Archetypes.Length; Turn(other - Other); }
        Highlight(at < 0 ? 0 : at);
        Visible = true;
        _rows[Highlighted].GrabFocus();
    }

    public void Choose(int index)
    {
        Highlight(index);
        Visible = false;
        Chosen?.Invoke(Shown(Highlighted).Kit);
    }

    public void Back()
    {
        Visible = false;
        WentBack?.Invoke();
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible) return;
        if (e.IsActionPressed("ui_cancel"))
        {
            Back();
            GetViewport().SetInputAsHandled();
        }
        else if (Highlighted == _rows.Length - 1 && (e.IsActionPressed("ui_left") || e.IsActionPressed("ui_right")))
        {
            Turn(e.IsActionPressed("ui_left") ? -1 : 1);
            GetViewport().SetInputAsHandled();
        }
        else if (e is InputEventKey { Pressed: true, Echo: false } key && key.PhysicalKeycode is Key.W or Key.S)
        {
            int next = (Highlighted + (key.PhysicalKeycode == Key.S ? 1 : _rows.Length - 1)) % _rows.Length;
            _rows[next].GrabFocus();
            GetViewport().SetInputAsHandled();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

// The first screen: the campaign by chapter and part, and the works in progress. Most modules are places on the test map; weapon crafting
// has a scene of its own.
// "-- --module=<id>" and "-- --building=<path>" go straight there.
public partial class StartMenu : Control
{
    public const string Scene = "res://demo/start_menu.tscn", Map = "res://demo/parkour_test.tscn", Bench = "res://demo/workshop.tscn";

    // Arrive runs once the scene is up
    public sealed record Module(string Id, string Title, string Blurb, string Scene, Action<Node> Arrive = null);

    public static readonly Module[] Modules =
    [
        Part(1, "Arrive in Artheria, buy a weapon at the night market, survive The Last Coin and agree on a job."),
        Part(2, "Climb the temple ruins, find the way in and take the artifact."),
        Part(3, "Under the temple: broken causeways, something hunting you, and the guardian."),
        Part(4, "The gold is yours. The way up is coming down."),
        new(Training, "Training Grounds", "Everything to practise in one place. You start as the Default Fighter with empty hands: weapons are on the racks, and enemies come when you call them. The pause menu's map goes to every area.", Map, map =>
        {
            Crafted(map);
            var player = map.GetNode<DemoPlayer>("Player");
            player.UseClass(DemoPlayer.FirstClass);
            GoTo(map, TestStations.All[0].Title);
            player.Task = "Take a weapon from the racks on your left, and press the red buttons to call enemies. The pause menu's map goes everywhere else.";
        }),
        new("random", RandomCourse.Title, "Every obstacle once, in a new order each time, run as the Parkour class.", Map, map => { Crafted(map); map.GetNode<RandomCourse>("RandomCourse").Go(GD.Randi() % 10000); }),
        new("open-world", "Open World Test", "Work in progress: a town under a castle hill, a river and a cliff without a loading screen. A horse, a rowboat, a ferry, tents to camp in and a paper journal to draw in.", Map, map => { Crafted(map); OpenWorld.Open(map.GetNode<DemoPlayer>("Player")); }),
        new("sunken-temple", SunkenTemple.Title, "Work in progress: swim and dive through a flooded temple. A mermaid shows the way, others live in the hall, and one stretch belongs to a shark.", Map, map => { Crafted(map); SunkenTemple.Open(map.GetNode<DemoPlayer>("Player")); }),
        new("crafting", "Weapon crafting", "Whittle, knap and bind your own knife, club or hammer, then fight with it.", Bench),
    ];

    // Straight to one area of the training grounds, for "--module=" and for the other screens that lead there. Not in the menu: the map in the pause menu has them all
    public const string Training = "training";
    public static readonly Module[] Doors =
    [
        new("arena", "Class arena", "Pick one of the classes, then fight as it. The sword yard and the practice posts are beside it.", Map, map => { Crafted(map); GoTo(map, "Class arena"); map.GetNode<DemoPlayer>("Player").UseClass(ArenaClass); }),
        Place("parkour", "Parkour course", "Run, vault, wall-run and flip through the test course. The pause menu has every station.", "Walk, run, sprint"),
        Place("climbing", "Climbing wall", "Move one hand or foot at a time up the wall.", "Limb climbing"),
        Place("climbs", "Landmark climbs", "Nine climbs, from an old tree to Stephansdom, with checkpoints and medal times.", "Landmark climbs"),
        Place("weapons", "Weapons range", "Pistol, knives, hammer, and whatever you made at the crafting bench.", "Knife", TakeUp),
        Place("buildings", "Building yard", "Parkour through buildings from the BuildingModule. Drop a .building.json on the window to load your own.", "Building yard:"),
        Place("rope", "Rope course", "Work in progress: swing between buildings on the Grapple Line, get pulled up to ledges, climb plain walls with the Climbing Gloves.", "Rope course: swing"),
        Place("speakers", "Speakers' ring", "Seven peoples, seven languages. Talk to them, and choose how many of their words you know.", "Speakers' ring"),
    ];

    // One for everybody's moves, parkour, climbing and weapons, and one for each class that fights
    public static readonly Module[] Lessons = [.. Tutorial.All.Select(c => new Module("tutorial-" + c.Id, c.Title, c.Blurb, Map, map =>
    {
        Crafted(map);
        map.AddChild(new Tutorial { Name = "Tutorial", Player = map.GetNode<DemoPlayer>("Player"), Teaches = c.Id });
    }))];

    public static WeaponFamiliarity Practice { get; private set; }     // kept from one module to the next. Null when a scene is run by itself
    public static string ArenaClass = "Fighter";
    public static string InHand;        // the crafted weapon to arrive at the range with

    private static string VersionText => $"v{ProjectSettings.GetSetting("application/config/version", "0.0.0")}{(BuildHistory.LatestPr > 0 ? $"  PR #{BuildHistory.LatestPr}" : "")}";
    private static string Credits => $"Artheria: Project Delver {VersionText}\nAftab Sedehi — game tester\nAnimations, sounds, models and code by others: see the CREDITS.md files and THIRD_PARTY.md.";

    // The campaign's parts. Part 1 starts with empty hands; the others first ask for one of the shop's weapons
    public static string Ware = "longsword";
    private static Module Part(int part, string blurb) => new("chapter1-part" + part, Chapter1.PartTitles[part], blurb, Map, map =>
    {
        var player = map.GetNode<DemoPlayer>("Player");
        if (part > 1) DelveIntro.Equip(player, DelveIntro.WareNamed(Ware));
        Chapter1.Open(player, part);
    });
    public static string PageFor(Module module) => InCampaign(module) ? "Chapter 1" : !module.Id.StartsWith("tutorial-") ? "Works In Progress"
        : Tutorial.ClassCourses.FirstOrDefault(t => t.Classes.Any(c => "tutorial-" + c.Id == module.Id)).Type is { } type ? LessonsPage + ": " + type : LessonsPage;
    public const string LessonsPage = "Tutorials";
    private static bool InCampaign(Module module) => module.Id.StartsWith("chapter1");

    // A module only starts when the systems it stands on are on in this run.
    private static readonly Dictionary<string, string[]> ModuleNeeds = new()
    {
        ["chapter1-part1"] = ["chapter1"], ["chapter1-part2"] = ["chapter1"],
        ["chapter1-part3"] = ["chapter1"], ["chapter1-part4"] = ["chapter1"],
        ["crafting"] = ["crafting"],
    };

    private static bool _started;

    private Label _blurb;
    private TextureRect _view;
    private VBoxContainer _list;
    private PanelContainer _changesPanel;
    private SystemsScreen _systems;
    private Module _pendingModule;
    private Button _systemsButton;
    private readonly Dictionary<string, VBoxContainer> _pages = new();
    private readonly Stack<(string Page, Button From)> _way = new();
    private Label _heading;
    private TextureRect _symbol;        // on the first page only: the long lists need the room
    public string Page { get; private set; } = "";
    private Button _changesButton, _changesClose;
    private bool _leaving;

    private static Module Place(string id, string title, string blurb, string station, Action<DemoPlayer> then = null) => new(id, title, blurb, Map, map =>
    {
        Crafted(map);
        GoTo(map, station);
        then?.Invoke(map.GetNode<DemoPlayer>("Player"));
    });

    private static void GoTo(Node map, string station) => map.GetNode<TestStations>("Stations").Go(Math.Max(0, Array.FindIndex(TestStations.All, s => s.Title.StartsWith(station))));

    private static void Crafted(Node map) => map.AddChild(new CraftedWeapons { Name = "CraftedWeapons", Player = map.GetNode<DemoPlayer>("Player") });

    private static void TakeUp(DemoPlayer player)
    {
        if (player.Weapons.Items.Find(i => i.Made != null && i.Id.EndsWith("#" + InHand)) is { } mine) player.Weapons.Draw(mine);
        InHand = null;
    }

    public static void Go(SceneTree tree, string id) => Go(tree, Found(id));
    private static Module Found(string id) => Array.Find([.. Modules, .. Doors, .. Lessons], m => m.Id == Known(id));

    public static void Go(SceneTree tree, Module module)
    {
        Practice ??= new();
        Enter(tree, module.Scene);
        if (module.Arrive == null) return;
        // Deferred past the pause menu's deferred options Apply, so arriving somewhere
        // (limb climbing on, the arena class picked) wins over the saved options
        void There() { tree.SceneChanged -= There; Callable.From(() => module.Arrive(tree.CurrentScene)).CallDeferred(); }
        tree.SceneChanged += There;
    }

    public static void Back(SceneTree tree) => Enter(tree, Scene);

    private static void Enter(SceneTree tree, string scene)
    {
        tree.Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;      // the map takes it back
        tree.ChangeSceneToFile(scene);
    }

    public override void _Ready()
    {
        OptionsStore.IsolateForTests(SceneFilePath);
        SystemRegistry.EnsureLoaded();
        PauseMenu.UsePad();
        Lay();
        MenuSounds.Hear(this);
        if (_started) return;
        _started = true;
        PadButtons.NintendoStyle = false;    // as the map has it
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            // The map loads the building itself
            if (arg.StartsWith("--building=")) { var tree = GetTree(); Callable.From(() => Enter(tree, Map)).CallDeferred(); return; }
            if (arg == "--systems") { Callable.From(() => _systems.Open()).CallDeferred(); return; }
            if (arg.StartsWith("--module=") && Found(arg["--module=".Length..]) is { } asked) { var tree = GetTree(); Callable.From(() => Go(tree, asked)).CallDeferred(); return; }
        }
    }

    // What the chapter was called before it had parts
    private static string Known(string id) => id is "chapter1" or "chapter1-delve" ? "chapter1-part1" : id == "tutorial" ? "tutorial-moving" : id;

    private void Lay()
    {
        AddChild(new ColorRect { Color = new Color("1b1e22") });
        AddChild(_view = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered });
        // Dark on the left, where the list is
        AddChild(new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = new GradientTexture2D { Width = 256, Height = 4, FillTo = Vector2.Right, Gradient = new Gradient { Offsets = [0f, 0.32f, 0.62f], Colors = [new Color(0.07f, 0.08f, 0.09f, 0.97f), new Color(0.07f, 0.08f, 0.09f, 0.88f), new Color(0.07f, 0.08f, 0.09f, 0f)] } },
        });
        var margin = new MarginContainer();
        AddChild(margin);
        foreach (Control full in GetChildren().Cast<Control>()) { full.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); full.MouseFilter = MouseFilterEnum.Ignore; }
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 40);

        margin.AddChild(_list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(330f, 0f) });
        _list.AddThemeConstantOverride("separation", 4);
        foreach (string file in new[] { "res://demo/menu/symbol.svg", "res://demo/menu/symbol.png" })
            if (ResourceLoader.Exists(file)) { _list.AddChild(_symbol = new TextureRect { Name = "Symbol", Texture = GD.Load<Texture2D>(file), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, StretchMode = TextureRect.StretchModeEnum.KeepAspect, CustomMinimumSize = new Vector2(0f, 84f) }); break; }
        foreach (var (words, size) in new[] { ("Artheria", 40), ("Project Delver", 22) })
        {
            var title = new Label { Text = words };
            title.AddThemeFontSizeOverride("font_size", size);
            _list.AddChild(title);
        }
        _list.AddChild(_heading = new Label { Name = "Heading", Modulate = new Color(1f, 1f, 1f, 0.65f) });
        _list.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 10f) });

        Leads("Main menu", "Campaign", "Campaign", "Project Delver, from the first night on.", "Campaign");
        Leads("Main menu", "Works In Progress", "WorksInProgress", "Everything still being built: the training grounds, lessons, courses, benches and tests.", "Works In Progress");
        Leads("Campaign", "Chapter 1", "Chapter1", "Project Delver: one job, one temple, and something under it that hums.", "Chapter 1");
        foreach (var module in Modules)
        {
            var button = Entry(module.Title, module.Blurb, module.Id);
            button.Pressed += () => Pick(module);
            PageOf(PageFor(module)).AddChild(button);
            if (module.Id == Training) Leads("Works In Progress", LessonsPage, "Tutorials", "Short lessons: moving, parkour, climbing, weapons, and one for each class.", LessonsPage);
        }
        foreach (var lesson in Lessons)
        {
            string page = PageFor(lesson);
            if (!_pages.ContainsKey(page) && page != LessonsPage) Leads(LessonsPage, page[(LessonsPage.Length + 2)..], page.Replace(": ", "-").Replace(" ", ""), "A lesson for each class of these.", page);
            var button = Entry(lesson.Title, lesson.Blurb, lesson.Id);
            button.Pressed += () => Pick(lesson);
            PageOf(page).AddChild(button);
        }
        foreach (var ware in DelveIntro.Wares)
        {
            var button = Entry(char.ToUpper(ware.Name[0]) + ware.Name[1..], $"Fight as the {ParkourClasses.ClassDefinition.LabelOf(ware.Class)}.", "Ware_" + ware.Cue);
            button.Pressed += () => { Ware = ware.Cue; Pick(_pendingModule, chosen: true); };
            PageOf(WeaponPage).AddChild(button);
        }
        _systemsButton = Entry("Systems", "Turn whole systems on or off: classes, enemies, the chapter, sound. Big systems apply on restart.", "");
        _systemsButton.Pressed += () => _systems.Open();
        PageOf("Main menu").AddChild(_systemsButton);
        _changesButton = Entry("Version changes", "Merged pull requests in this build.", "");
        _changesButton.Pressed += ShowChanges;
        PageOf("Main menu").AddChild(_changesButton);
        var credits = Entry("Credits", Credits, "");
        credits.Pressed += () => _blurb.Text = Credits;
        PageOf("Main menu").AddChild(credits);
        var quit = Entry("Quit", "", "");
        quit.Pressed += () => GetTree().Quit();
        PageOf("Main menu").AddChild(quit);
        foreach (var (name, page) in _pages)
        {
            if (name != "Main menu")
            {
                var back = Entry("Back", "", "");
                back.Pressed += Back;
                page.AddChild(back);
            }
            Ring(page);
        }
        _list.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        _list.AddChild(_blurb = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0f, 46f), VerticalAlignment = VerticalAlignment.Bottom });

        var version = new Label
        {
            Name = "VersionLabel",
            Text = VersionText,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Modulate = new Color(1f, 1f, 1f, 0.7f),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        version.AddThemeFontSizeOverride("font_size", 14);
        AddChild(version);
        version.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, LayoutPresetMode.Minsize, 20);
        version.GrowHorizontal = GrowDirection.Begin;
        version.GrowVertical = GrowDirection.Begin;

        BuildChangesPanel();
        _systems = new SystemsScreen();
        _systems.Closed = () => _systemsButton.GrabFocus();
        AddChild(_systems);
        Show("Main menu");
        var diff = SystemRegistry.ProfileDiff();
        if (diff.Count > 0)
            _blurb.Text = "This profile was last played with a different set of systems: "
                + string.Join("; ", diff) + ". Open Systems to go back, or carry on as-is.";
    }

    // ---------- pages: one list at a time, Back or B goes up one ----------
    private const string WeaponPage = "Choose your weapon";

    private VBoxContainer PageOf(string name)
    {
        if (_pages.TryGetValue(name, out var page)) return page;
        page = new VBoxContainer { Name = name.Replace(" ", "").Replace(":", "") + "Page", Visible = false };
        page.AddThemeConstantOverride("separation", 4);
        _list.AddChild(page);
        return _pages[name] = page;
    }

    private void Leads(string on, string text, string name, string blurb, string to)
    {
        var button = Entry(text, blurb, name);
        button.Text = text + "  ›";
        button.Pressed += () => Enter(to, button);
        PageOf(on).AddChild(button);
    }

    // Down goes entry by entry. Left to itself it goes to the class list, which is as wide as its longest name.
    private static void Ring(VBoxContainer page)
    {
        var entries = page.GetChildren().Select(c => c as Button ?? c.GetChild<Button>(0)).ToArray();
        for (int i = 0; i < entries.Length; i++)
        {
            var next = entries[(i + 1) % entries.Length];   // down from the last wraps to the top, up from the top to the last
            entries[i].FocusNeighborBottom = entries[i].GetPathTo(next);
            next.FocusNeighborTop = next.GetPathTo(entries[i]);
        }
    }

    private void Show(string name, Button focus = null)
    {
        Page = name;
        foreach (var (other, page) in _pages) page.Visible = other == name;
        _heading.Text = name;
        if (_symbol != null) _symbol.Visible = name == "Main menu";
        var first = _pages[name].GetChild(0);
        (focus ?? first as Button ?? first.GetChild<Button>(0)).GrabFocus();
    }

    private void Enter(string name, Button from)
    {
        _way.Push((Page, from));
        Show(name);
    }

    private void Back()
    {
        _pendingModule = null;
        if (_way.TryPop(out var before)) Show(before.Page, before.From);
    }

    private void BuildChangesPanel()
    {
        _changesPanel = new PanelContainer { Name = "ChangesPanel", Visible = false };
        _changesPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.11f, 0.96f),
            BorderColor = new Color("f08a3c"),
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 20, ContentMarginRight = 20, ContentMarginTop = 16, ContentMarginBottom = 16,
        });
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        var heading = new Label { Text = $"Version changes  ({VersionText})" };
        heading.AddThemeFontSizeOverride("font_size", 22);
        box.AddChild(heading);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(680f, 400f) };
        var body = new Label
        {
            Text = BuildHistory.Changes,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        body.AddThemeFontSizeOverride("font_size", 15);
        scroll.AddChild(body);
        box.AddChild(scroll);
        _changesClose = new Button { Text = "Close", SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
        _changesClose.AddThemeFontSizeOverride("font_size", 16);
        _changesClose.Pressed += HideChanges;
        box.AddChild(_changesClose);
        _changesPanel.AddChild(box);
        AddChild(_changesPanel);
        _changesPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.Center, LayoutPresetMode.Minsize);
    }

    private void ShowChanges()
    {
        _changesPanel.Visible = true;
        _changesClose.GrabFocus();
    }

    private void HideChanges()
    {
        _changesPanel.Visible = false;
        _changesButton.GrabFocus();
    }

    public override void _Input(InputEvent e)
    {
        if (_changesPanel is { Visible: true } && e.IsActionPressed("ui_cancel"))
        {
            HideChanges();
            GetViewport().SetInputAsHandled();
        }
        else if (_way.Count > 0 && !_leaving && !_systems.Visible && e.IsActionPressed("ui_cancel"))
        {
            Back();
            GetViewport().SetInputAsHandled();
        }
    }

    // Where the pictures are taken: the place, who stands there and the camera. tests/menu_shots.tscn takes them again
    public static Godot.Collections.Dictionary Views => _views ??= Json.ParseString(FileAccess.GetFileAsString("res://demo/menu/views.json")).AsGodotDictionary()["views"].AsGodotDictionary();
    private static Godot.Collections.Dictionary _views;

    // An entry's own, one it shares, or for a class's lesson the one of its kind
    public static string PictureOf(string entry)
    {
        foreach (var (key, view) in Views) if (view.AsGodotDictionary().TryGetValue("also", out var also) && also.AsStringArray().Contains(entry)) entry = key.AsString();
        if (!Views.ContainsKey(entry) && Array.Find(Lessons, l => l.Id == entry) is { } lesson) entry = PageFor(lesson);
        string path = $"res://demo/menu/{entry.Replace(": ", "-").Replace(" ", "")}.jpg";
        return ResourceLoader.Exists(path) ? path : null;
    }

    private Button Entry(string text, string blurb, string picture)
    {
        var button = new Button { Text = text, Alignment = HorizontalAlignment.Left, Name = picture == "" ? text.Replace(" ", "") : picture };
        button.AddThemeFontSizeOverride("font_size", 20);
        static StyleBoxFlat Box(Color fill, int bar) => new() { BgColor = fill, BorderColor = new Color("f08a3c"), BorderWidthLeft = bar, ContentMarginLeft = 14, ContentMarginRight = 12, ContentMarginTop = 5, ContentMarginBottom = 5 };
        var lit = Box(new Color(1f, 1f, 1f, 0.13f), 4);
        button.AddThemeStyleboxOverride("normal", Box(Colors.Transparent, 0));
        foreach (var state in new[] { "hover", "pressed", "focus" }) button.AddThemeStyleboxOverride(state, lit);
        button.FocusEntered += () =>
        {
            if (_blurb != null) _blurb.Text = blurb;
            if (PictureOf(picture) is { } path) _view.Texture = GD.Load<Texture2D>(path);
        };
        button.GuiInput += e => { if (e is InputEventMouseMotion && !button.HasFocus()) button.GrabFocus(); };      // one entry lit at a time, whatever is used
        return button;
    }

    // Says so first: the map takes a moment
    private async void Pick(Module module, bool chosen = false)
    {
        if (_leaving || module == null) return;
        if (ModuleNeeds.TryGetValue(module.Id, out var needs)
            && needs.FirstOrDefault(n => !SystemRegistry.IsOn(n)) is { } missing)
        {
            _blurb.Text = $"{module.Title} needs the {SystemCards.Of(missing).Name} system, which is off. "
                + "Turn it on in Systems, then restart the game.";
            SystemRegistry.Log(missing, $"{module.Id} not started: system is off");
            return;
        }
        if (!chosen && InCampaign(module) && module != Modules[0])
        {
            _pendingModule = module;
            Enter(WeaponPage, (Button)FindChild(module.Id, true, false));
            return;
        }
        _leaving = true;
        SystemRegistry.StampProfile();
        _blurb.Text = "Loading " + module.Title.ToLowerInvariant();
        var tree = GetTree();
        for (int i = 0; i < 2; i++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Go(tree, module);
    }
}

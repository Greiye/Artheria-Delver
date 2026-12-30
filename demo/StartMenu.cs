using System;
using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

// The first screen: pick a module and start in it. Most of them are places on the test map; weapon crafting has a scene of its own.
// "-- --module=<id>" and "-- --building=<path>" go straight there.
public partial class StartMenu : Control
{
    public const string Scene = "res://demo/start_menu.tscn", Map = "res://demo/parkour_test.tscn", Bench = "res://demo/workshop.tscn";

    // Arrive runs once the scene is up
    public sealed record Module(string Id, string Title, string Blurb, string Scene, Action<Node> Arrive = null);

    public static readonly Module[] Modules =
    [
        new("tutorial", "Tutorial", "Eight short lessons: moving, the three modes, climbing, fighting and weapons.", Map, map => { Crafted(map); map.AddChild(new Tutorial { Name = "Tutorial", Player = map.GetNode<DemoPlayer>("Player") }); }),
        new("chapter1", Chapter1.Title, "Full chapter: tavern fight, haggle for loan gear, then the delve: artifact, guardian, gold, collapse.", Map, map => { Crafted(map); var player = map.GetNode<DemoPlayer>("Player"); player.UseClass(ArenaClass); Chapter1.Open(player); }),
        new("chapter1-delve", "Project Delve: from the start", "New intro, rough version: buy a weapon, tavern brawl, the Dealbreaker, the job, the climb to the temple, then the dungeon.", Map, map => { Crafted(map); Chapter1.Open(map.GetNode<DemoPlayer>("Player"), 5); }),
        new("chapter1-part1", Chapter1.PartTitles[1], "Tavern campaign only: waves in the back room, then the boss. Beat him to win.", Map, map => { Crafted(map); var player = map.GetNode<DemoPlayer>("Player"); player.UseClass(ArenaClass); Chapter1.Open(player, 1); }),
        new("chapter1-part2", Chapter1.PartTitles[2], "Skip the tavern: great haggle loan (torch, rope, grapple), Floor 1 ruin, take the artifact.", Map, map => { Crafted(map); var player = map.GetNode<DemoPlayer>("Player"); player.UseClass(ArenaClass); Chapter1.Open(player, 2); }),
        new("chapter1-part3", Chapter1.PartTitles[3], "The belly: artifact in hand, monsters, traps and the temple guardian.", Map, map => { Crafted(map); var player = map.GetNode<DemoPlayer>("Player"); player.UseClass(ArenaClass); Chapter1.Open(player, 3); }),
        new("chapter1-part4", Chapter1.PartTitles[4], "Gold taken, collapse rising: loot rooms seal, escape up.", Map, map => { Crafted(map); var player = map.GetNode<DemoPlayer>("Player"); player.UseClass(ArenaClass); Chapter1.Open(player, 4); }),
        Place("parkour", "Parkour course", "Run, vault, wall-run and flip through the test course. The pause menu has every station.", "Walk, run, sprint"),
        Place("climbing", "Climbing wall", "Move one hand or foot at a time up the wall.", "Limb climbing", player => player.Motor.LimbClimbing = true),
        Place("climbs", "Landmark climbs", "Nine climbs, from an old tree to Stephansdom, with checkpoints and medal times.", "Limb climbing", player => ClimbPicker.Open(player)),
        Place("weapons", "Weapons range", "Pistol, knives, hammer, and whatever you made at the crafting bench.", "Knife", TakeUp),
        Place("arena", "Class arena", "Fight as the class picked beside it.", "Class arena", player => player.UseClass(ArenaClass)),
        Place("swords", "Sword yard", "Steer the blade yourself against a swordsman and a practice post, as the class picked for the arena.", "Sword yard", player => { player.UseClass(ArenaClass); player.Classes.ToggleSword(); }),
        new("random", "Random course", "Every obstacle once, in a new order each time.", Map, map => { Crafted(map); map.GetNode<RandomCourse>("RandomCourse").Go(GD.Randi() % 10000); }),
        Place("buildings", "Building yard", "Parkour through buildings from the BuildingModule. Drop a .building.json on the window to load your own.", "Building yard:"),
        Place("rope", "Rope course", "Work in progress: swing between buildings on the Grapple Line, get pulled up to ledges, climb plain walls with the Climbing Gloves.", "Rope course: swing"),
        new("crafting", "Weapon crafting", "Whittle, knap and bind your own knife, club or hammer, then fight with it.", Bench),
        new("skilltree", "Move selection / skill tree", "One shared clustered tree: trainers teach moves, preview them animated, assign them to inputs. No cards.", "res://demo/skilltree/skill_tree.tscn"),
    ];

    public static WeaponFamiliarity Practice { get; private set; }     // kept from one module to the next. Null when a scene is run by itself
    public static string ArenaClass = "Fighter";
    public static string InHand;        // the crafted weapon to arrive at the range with

    public const int LatestPr = 44;
    private static string VersionText => $"v{ProjectSettings.GetSetting("application/config/version", "0.0.0")}  PR #{LatestPr}";
    private static string Credits => $"Parkour Movement {VersionText}\nAftab Sedehi — game tester\nAnimations, sounds, models and code by others: see the CREDITS.md files and THIRD_PARTY.md.";

    private static readonly string[] Changelog =
    [
        "PR #44 (2026-12-27) — Audit refinements: fix PR #41 regressions and remove stale csproj.old",
        "PR #43 (2026-12-27) — Boxing Full Spectrum layers: clock sectors, lean rig, counter, per-arm stamina",
        "PR #42 (2026-12-27) — Tutorial step 6 fix; timed shoulder push, no sprint auto-push",
        "PR #41 (2026-12-27) — Full-Spectrum Control: combat controls, QTE set, tutorial/menu/signs",
        "PR #40 (2026-12-26) — Boxing: free CMU motion primary, video mocap parked",
        "PR #39 (2026-12-26) — Mocap boxing: full skeleton overlay, punch build-up, physics bag",
        "PR #38 (2026-12-26) — Chapter 1 systems batch: VN portrait, monster AI, noise, torch, traversal, loot, map, golem, hub, accessibility",
        "PR #37 (2026-12-26) — Chapter 1 VN haggle: bandit left, 3 loan cards, stitched dialogue box",
        "PR #36 (2026-12-26) — Fix Chapter 1 defects: gold opening, haggle/win overlap, UI wrap, injury label",
        "PR #35 (2026-12-26) — Chapter 1 dungeon vertical slice",
        "PR #34 (2026-12-26) — Smoke six: isolate tests from saved options, save changed row only",
        "PR #33 (2026-12-26) — Dialogue phase 1: Dialogue Manager vendored, Talk/haggle/balloon",
        "PR #32 (2026-12-26) — Yard stations 2: Parley Pit, The Trial, Measured Course",
        "PR #31 (2026-12-26) — Sim spike slice 1: plain-C# core + 1000 struct vs Node bench",
        "PR #30 (2026-12-26) — Fix menu/building reds: restore condense+audio, pause binding self-heal",
        "PR #29 (2026-12-26) — Allocation hunt: idle 94.7 -> 9.9 KB/frame, combat halved, budgets ratcheted",
        "PR #28 (2026-12-26) — Fix smoke failures: yard entry by slab, not 35 m circle",
        "PR #27 (2026-12-26) — Persist options and button bindings between runs",
        "PR #26 (2026-12-26) — Branch audit 2026-12-25 + capture_tool test suite",
        "PR #25 (2026-12-26) — Build order: Luchador dives, dodge-cancel wind-ups, weapon put-away/magazine anims, audio sliders, menu wrap + condense",
        "PR #24 (2026-12-26) — CI + Windows export + perf budgets (gate alloc+median)",
        "PR #23 (2026-12-26) — Diegetic stamina/grip + stat test yard slice 1",
        "PR #22 (2026-12-26) — Perf profile harness + BuildingProps compile fix",
        "PR #21 (2026-12-26) — Module contracts per addon + boundary check script",
        "PR #20 (2026-12-26) — Add four timed trials to the parkour course",
        "PR #19 (2026-12-26) — Fix notes, second half: weapon wheel, aim assist, worn weapons, map, tutorial",
        "PR #18 (2026-12-26) — Fix notes: bugs, Xbox buttons, three modes, weapons and furniture",
        "PR #17 (2026-12-25) — Context button, finishers and enemy types (combat plan, parts 6 and 7)",
        "PR #16 (2026-12-25) — Combat plan parts 4 and 5: lock-on, dummies, lines, ledges",
        "PR #15 (2026-12-25) — Add the reusable enemy AI base and join it to the class enemies",
        "PR #14 (2026-12-25) — Combat tempo, realistic dodges, debug mode and health kits",
        "PR #13 (2026-12-25) — Slower agility curve, fast top end: Soul Reaver cadence + speed-as-playstyle spec + hot-path perf",
        "PR #12 (2026-12-26) — Building reader: dungeon props render as GLB models",
        "PR #11 (2026-12-25) — Add a Karate class and real boxing punches, from motion capture",
        "PR #10 (2026-12-24) — Use the soldier model for enemies",
        "PR #9 (2026-12-24) — Add fight music and sounds for more moves, classes and menus",
        "PR #8 (2026-12-24) — Play as KORI",
        "PR #7 (2026-12-24) — Add weapon, fight, climbing and ambience sounds",
        "PR #6 (2026-12-24) — Gamepad reference in the pause menu and as a printable sheet",
        "PR #5 (2026-12-24) — Add weapon familiarity",
        "PR #4 (2026-12-24) — Add weapon familiarity",
        "PR #3 (2026-12-24) — Improve parkour, ragdoll and combat feel",
        "PR #2 (2026-12-24) — Load BuildingModule buildings, with a playable yard and a warehouse",
        "PR #1 (2026-12-23) — Play recorded movement sounds",
    ];

    // A module only starts when the systems it stands on are on in this run.
    private static readonly System.Collections.Generic.Dictionary<string, string[]> ModuleNeeds = new()
    {
        ["chapter1"] = ["chapter1"], ["chapter1-part1"] = ["chapter1"], ["chapter1-part2"] = ["chapter1"],
        ["chapter1-part3"] = ["chapter1"], ["chapter1-part4"] = ["chapter1"], ["chapter1-delve"] = ["chapter1"],
        ["arena"] = ["classes"], ["swords"] = ["classes", "weapons"],
        ["weapons"] = ["weapons"], ["crafting"] = ["crafting"], ["buildings"] = ["building"],
    };

    private static bool _started;

    private Label _blurb;
    private TextureRect _view;
    private VBoxContainer _list;
    private PanelContainer _changesPanel;
    private SystemsScreen _systems;
    private ClassSelectScreen _classSelect;
    private Module _pendingModule;
    private Button _pendingButton;
    private Button _systemsButton;
    private Button _changesButton, _changesClose;
    private bool _leaving;

    private static Module Place(string id, string title, string blurb, string station, Action<DemoPlayer> then = null) => new(id, title, blurb, Map, map =>
    {
        Crafted(map);
        map.GetNode<TestStations>("Stations").Go(Math.Max(0, Array.FindIndex(TestStations.All, s => s.Title.StartsWith(station))));
        then?.Invoke(map.GetNode<DemoPlayer>("Player"));
    });

    private static void Crafted(Node map) => map.AddChild(new CraftedWeapons { Name = "CraftedWeapons", Player = map.GetNode<DemoPlayer>("Player") });

    private static void TakeUp(DemoPlayer player)
    {
        if (player.Weapons.Items.Find(i => i.Made != null && i.Id.EndsWith("#" + InHand)) is { } mine) player.Weapons.Draw(mine);
        InHand = null;
    }

    public static void Go(SceneTree tree, string id) => Go(tree, Modules.First(m => m.Id == id));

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
            if (arg == "--class-select") { Callable.From(() => _classSelect.Open(ArenaClass)).CallDeferred(); return; }
            if (arg.StartsWith("--module=") && Array.Find(Modules, m => m.Id == arg["--module=".Length..]) is { } asked) { var tree = GetTree(); Callable.From(() => Go(tree, asked)).CallDeferred(); return; }
        }
    }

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
        var title = new Label { Text = "Parkour Movement" };
        title.AddThemeFontSizeOverride("font_size", 34);
        _list.AddChild(title);
        var pick = new Label { Text = "Pick a module", Modulate = new Color(1f, 1f, 1f, 0.65f) };
        _list.AddChild(pick);
        _list.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 10f) });
        Button first = null;
        foreach (var module in Modules)
        {
            var button = Entry(module.Title, module.Blurb, module.Id);
            button.Pressed += () => Pick(module);
            first ??= button;
            if (module.Id != "arena") { _list.AddChild(button); continue; }
            var row = new HBoxContainer();
            _list.AddChild(row);
            row.AddChild(button);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var picker = new OptionButton { Name = "ArenaClass" };
            foreach (var name in DemoPlayer.ClassNames.Skip(1)) picker.AddItem(DemoPlayer.ListName(name));
            picker.Select(Math.Max(0, Array.IndexOf(DemoPlayer.ClassNames, ArenaClass) - 1));
            picker.ItemSelected += i => ArenaClass = DemoPlayer.ClassNames[i + 1];
            row.AddChild(picker);
        }
        _changesButton = Entry("Version changes", "Merged PR history for this build.", "");
        _changesButton.Pressed += ShowChanges;
        _list.AddChild(_changesButton);
        _systemsButton = Entry("Systems", "Turn whole systems on or off: classes, enemies, the chapter, sound. Big systems apply on restart.", "");
        _systemsButton.Pressed += () => _systems.Open();
        _list.AddChild(_systemsButton);
        var credits = Entry("Credits", Credits, "");
        credits.Pressed += () => _blurb.Text = Credits;
        _list.AddChild(credits);
        var quit = Entry("Quit", "", "");
        quit.Pressed += () => GetTree().Quit();
        _list.AddChild(quit);
        // Down goes entry by entry. Left to itself it goes to the class list, which is as wide as its longest name.
        var entries = Modules.Select(m => (Button)_list.FindChild(m.Id, true, false)).Append(_systemsButton).Append(_changesButton).Append(credits).Append(quit).ToArray();
        for (int i = 0; i < entries.Length; i++)
        {
            var next = entries[(i + 1) % entries.Length];   // down from Quit wraps to the top, up from the top to Quit
            entries[i].FocusNeighborBottom = entries[i].GetPathTo(next);
            next.FocusNeighborTop = next.GetPathTo(entries[i]);
        }
        _list.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        _list.AddChild(_blurb = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0f, 72f), VerticalAlignment = VerticalAlignment.Bottom });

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
        _classSelect = new ClassSelectScreen { Name = "ClassSelect", Visible = false };
        _classSelect.Chosen = kit => { ArenaClass = kit; var module = _pendingModule; _pendingModule = null; Pick(module, classChosen: true); };
        _classSelect.WentBack = () => { _pendingModule = null; _pendingButton?.GrabFocus(); };
        AddChild(_classSelect);
        first.GrabFocus();
        var diff = SystemRegistry.ProfileDiff();
        if (diff.Count > 0)
            _blurb.Text = "This profile was last played with a different set of systems: "
                + string.Join("; ", diff) + ". Open Systems to go back, or carry on as-is.";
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
            Text = string.Join("\n", Changelog),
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
    }

    private Button Entry(string text, string blurb, string picture)
    {
        var button = new Button { Text = text, Alignment = HorizontalAlignment.Left, Name = picture == "" ? text : picture };
        button.AddThemeFontSizeOverride("font_size", 20);
        static StyleBoxFlat Box(Color fill, int bar) => new() { BgColor = fill, BorderColor = new Color("f08a3c"), BorderWidthLeft = bar, ContentMarginLeft = 14, ContentMarginRight = 12, ContentMarginTop = 5, ContentMarginBottom = 5 };
        var lit = Box(new Color(1f, 1f, 1f, 0.13f), 4);
        button.AddThemeStyleboxOverride("normal", Box(Colors.Transparent, 0));
        foreach (var state in new[] { "hover", "pressed", "focus" }) button.AddThemeStyleboxOverride(state, lit);
        button.FocusEntered += () =>
        {
            if (_blurb != null) _blurb.Text = blurb;
            string path = $"res://demo/menu/{picture}.jpg";
            if (ResourceLoader.Exists(path)) _view.Texture = GD.Load<Texture2D>(path);
        };
        button.GuiInput += e => { if (e is InputEventMouseMotion && !button.HasFocus()) button.GrabFocus(); };      // one entry lit at a time, whatever is used
        return button;
    }

    // Says so first: the map takes a moment
    private async void Pick(Module module, bool classChosen = false)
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
        // The starting screen: pick one of four archetypes (a starting skill
        // bundle over an existing kit) before the tavern.
        if (!classChosen && module.Id is "chapter1" or "chapter1-part1")
        {
            _pendingModule = module;
            _pendingButton = (Button)FindChild(module.Id, true, false);
            _classSelect.Open(ArenaClass);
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

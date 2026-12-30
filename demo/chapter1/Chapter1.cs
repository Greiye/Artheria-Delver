using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;
using ParkourClasses;

// Chapter 1 vertical slice (Michael: "Build", 2026-12-26; defaults locked same day).
// Flow: existing class select -> existing TavernCampaign fight -> VN haggle (bandit left, 3 loan cards right, stitched dialogue box) -> Floor 1 ruin/artifact -> trap drop Floor 2
// (monsters, traps, golem) -> gold room -> Floor 3 collapse ascent -> recap/cliffhanger.
// Greybox + BuildingModule GLB props (demo/chapter1/props, see MONSTER-CREDITS.md).
// Honest stubs: VN bandit/cards are GLB viewport renders, monster combat uses existing ClassEnemy foes
// beside the monster models, golem core-drain is proximity+key, audio hum not wired.
public partial class Chapter1 : Node3D
{
    public enum Phase { Tavern, Haggle, Floor1, Floor2, Golem, Gold, Floor3, Done, Intro }
    public static readonly Vector3 Site = new(280f, 0f, 0f);
    public const string Title = "Chapter 1: The Delve";

    public DemoPlayer Player { get; init; }
    public Phase Now { get; private set; } = Phase.Tavern;
    public Chapter1Rules.Tier Tier { get; private set; }
    public string[] Loan { get; private set; } = [];
    public bool HasArtifact { get; private set; }
    public float Core { get; private set; } = 100f;
    public int Gold { get; private set; }
    public int Deaths { get; private set; }
    public float Time { get; private set; }
    public List<string> Verbs { get; } = [];

    private TavernCampaign _tavern;
    private DelveIntro _intro;
    private CanvasLayer _ui;
    private Label _banner;
    private Node3D _goldWall, _artifact, _golem;
    private OmniLight3D _goldGlow;
    private readonly List<Node3D> _sealDoors = [];
    private readonly List<ClassEnemy> _sentinels = [];
    private readonly List<ClassEnemy> _foes = [];   // spawned foes parent to the map; freed with the chapter
    private float _collapse, _slowCharge = 1f, _golemTick;
    private int _floorLoot, _pushes;
    private bool _dead, _goldTaken;

    public int Part { get; private set; }   // 0 full chapter, 1 Tavern, 2 Dungeon, 3 Belly, 4 Escape, 5 the Project Delve intro and then the dungeon
    public static readonly string[] PartTitles =
        ["Chapter 1: The Delve", "Part 1: Tavern", "Part 2: Dungeon", "Part 3: The Dungeon Belly", "Part 4: Dungeon Escape", "Project Delve"];

    public static Chapter1 Open(DemoPlayer player, int part = 0)
    {
        if (!SystemRegistry.IsOn("chapter1"))
        {
            SystemRegistry.Log("chapter1", "not opened: system is off");
            return null;
        }
        var map = player.GetParent();
        if (map.GetNodeOrNull<Chapter1>("Chapter1") is { } old) return old;
        var chapter = new Chapter1 { Name = "Chapter1", Player = player, Position = Site, Part = part };
        map.AddChild(chapter);
        return chapter;
    }

    // Menu part starts: skipping defaults = great haggle loan, artifact from Part 3.
    private void StartPart()
    {
        if (Part <= 1) return; // full flow / Part 1 tavern only (end screen shows)
        Tier = Chapter1Rules.Tier.Great;
        if (Part == 2) { StartDungeon(); return; }
        Loan = Chapter1Rules.Loan(Tier);
        HasArtifact = true;
        _artifact.Visible = false;
        Player.SlowMotion.Allowed = true;
        Verbs.AddRange(["explore", "slow-time", "fight"]);
        if (Part == 3)
        {
            Now = Phase.Floor2;
            Self.StaminaCap = Chapter1Rules.StaminaCap(2);
            Player.GoTo(GlobalPosition + new Vector3(0, -11.5f, 8), Mathf.Pi, Player.Motor.Row.Rating);
            Player.Checkpoint(GlobalPosition + new Vector3(0, -11.5f, 8), Mathf.Pi);
            SpawnFoes();
            Say("Part 3: The Dungeon Belly", "Monsters, traps, guardian ahead. Loan: torch, rope, grapple.");
            EnterBelly();
            Player.Task = PartTitles[3] + ": reach the guardian";
        }
        else
        {
            Now = Phase.Floor3;
            Gold = 500; _goldTaken = true; _collapse = 0f;
            _goldWall.Visible = false;
            Self.StaminaCap = Chapter1Rules.StaminaCap(3);
            Player.GoTo(GlobalPosition + new Vector3(0, -11.5f, 74), Mathf.Pi, Player.Motor.Row.Rating);
            Player.Checkpoint(GlobalPosition + new Vector3(0, -11.5f, 74), Mathf.Pi);
            Say("Part 4: Dungeon Escape", "Gold taken. The way up is collapsing.");
            Player.Task = PartTitles[4] + ": escape";
        }
    }

    private Combatant Self => Player.Classes.Self;
    private Vector3 At => Player.GlobalPosition - GlobalPosition;

    public override void _Ready()
    {
        BuildDungeon();
        WatchFloors();
        BuildUi();
        SystemsReady();
        if (Part == 5)
        {
            Now = Phase.Intro;
            _intro = DelveIntro.Open(Player, this);
            return;
        }
        if (Part >= 2) { StartPart(); return; }
        _tavern = TavernCampaign.Open(Player);
        _tavern.SuppressEndScreen = Part == 0;   // full flow: haggle replaces win overlay; Part 1 only: win screen ends it
        Player.GoTo(TavernCampaign.Start, Mathf.Pi, Player.Motor.Row.Rating);
        Say(PartTitles[Part], "Fight through the tavern. The boss is watching, delver.");
        Player.Task = PartTitles[Part] + ": beat the tavern";
    }

    // ---------- construction: greybox floors/walls + GLB props ----------
    private static Material Paint(Color c) => BuildingModule.DeltaTextures.Paint(c); // Delta atlas slice

    private void Box(Vector3 at, Vector3 size, Color color, string name = "Box")
    {
        var body = new StaticBody3D { Name = name, Position = at };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = Paint(color) } });
        AddChild(body);
    }

    private Node3D Prop(string file, Vector3 at, float yaw = 0f, float scale = 1f)
    {
        var packed = GD.Load<PackedScene>("res://demo/chapter1/props/" + file);
        if (packed == null) { GD.PushWarning("Chapter1 missing prop " + file); return new Node3D(); }
        var node = packed.Instantiate<Node3D>();
        node.Position = at;
        node.Rotation = new Vector3(0f, yaw, 0f);
        node.Scale = Vector3.One * scale;
        AddChild(node);
        return node;
    }

    // Physical sign board, not floating text.
    private void Label(string text, Vector3 at, Color color)
    {
        var root = new Node3D { Name = "Sign", Position = at with { Y = at.Y - 1.2f }, Scale = Vector3.One * 0.62f };
        var wood = Paint(new Color(0.42f, 0.30f, 0.18f));
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 1.6f, 0.12f), Material = wood }, Position = new Vector3(0f, -0.4f, 0f) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.6f, 0.9f, 0.08f), Material = Paint(new Color(0.24f, 0.18f, 0.12f)) }, Position = new Vector3(0f, 0.6f, 0f) });
        root.AddChild(new Label3D
        {
            Text = text, Position = new Vector3(0f, 0.6f, 0.06f),
            PixelSize = 0.005f, FontSize = 48, Width = 500f, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center, Modulate = color,
        });
        AddChild(root);
    }

    private void BuildUi()
    {
        _ui = new CanvasLayer { Layer = 30 };
        AddChild(_ui);
        _banner = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _banner.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _banner.AddThemeFontSizeOverride("font_size", (int)(28 * Chapter1Rules.TextScale));
        _ui.AddChild(_banner);
    }

    private void Say(string big, string small) => _banner.Text = big + "\n" + small;

    public override void _ExitTree()
    {
        foreach (var foe in _foes) if (IsInstanceValid(foe)) foe.QueueFree();
        _foes.Clear();
        if (IsInstanceValid(Company)) Company.QueueFree();
        LeaveCave();
        SightOff();
    }

    // ---------- flow ----------
    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Now != Phase.Done) Time += dt;
        switch (Now)
        {
            case Phase.Tavern when Part == 0 && _tavern is { Now: TavernCampaign.Part.Won }:
                BeginHaggle();
                break;
            case Phase.Floor1 when !HasArtifact && At.DistanceTo(new Vector3(0, 1, -5)) < 2.2f:
                TakeArtifact();
                break;
            case Phase.Floor2 when At.Z > 50f:
                Now = Phase.Golem;
                Say("Temple guardian", "Climb leg -> back -> core. Drain it with E. Slow-time helps.");
                break;
            case Phase.Golem:
                GolemTick(dt);
                break;
            case Phase.Gold when !_goldTaken && At.X > 10f && At.Z is > 56f and < 72f:
                _goldTaken = true;
                Gold += 500; _floorLoot += 500;
                Now = Phase.Floor3;
                _collapse = 0f;
                Player.Checkpoint(GlobalPosition + new Vector3(0, -11.5f, 74), Mathf.Pi);
                Say("Mountains of gold", "The way up is collapsing. Loot rooms seal every 30 s.");
                break;
            case Phase.Floor3:
                _collapse += dt;
                Self.StaminaCap = Chapter1Rules.StaminaCap(3, Mathf.Clamp((At.Z - 74f) / 38f, 0f, 1f));
                int sealedCount = Chapter1Rules.SealedRooms(_collapse);
                for (int i = 0; i < _sealDoors.Count; i++) _sealDoors[i].Visible = i < sealedCount;
                if (At.Z > 110f) Finish();
                break;
        }
        Traps(dt);
        BellyTick(dt);
        SystemsTick(dt);
        SlowTime(dt);
        DeathWatch();
        CaveLook();
    }

    private float _trapCooldown;
    private void Traps(float dt)
    {
        _trapCooldown -= dt;
        if (Now is not (Phase.Floor2 or Phase.Golem) || _trapCooldown > 0f || !Self.IsAlive) return;
        bool hit = (Mathf.Abs(At.Z - 24f) < 1.2f && At.X < 0f)                 // scythe side; the spikes are down in the first pit
                || (Mathf.Abs(At.Z - 32f) < 1.2f && At.X > 2f);                // dart side
        if (!hit) return;
        _trapCooldown = 1.2f;
        var (stam, hp) = Chapter1Rules.TrapHit(Self.Stamina, Chapter1Rules.TrapPower(30f));
        Self.Stamina -= stam;
        if (hp > 0f) Self.Take(new HitInfo { Damage = hp, Unblockable = true });
        Say("Trap!", "Stamina first, blood second. Watch the telegraphs.");
    }

    private void SlowTime(float dt)
    {
        if (!HasArtifact) return;
        if (Player.SlowMotion.IsSlow)
        {
            _slowCharge -= dt / (6f * Chapter1Rules.SlowTimeAssist);                       // 6 s of slow-time per charge
            Self.Stamina = Mathf.Max(0f, Self.Stamina - dt * 8f);
            if (_slowCharge <= 0f) { _slowCharge = 0f; Player.SlowMotion.IsSlow = false; }
        }
        else _slowCharge = Mathf.Min(1f, _slowCharge + dt / 20f);
    }

    private void DeathWatch()
    {
        if (Now is Phase.Tavern or Phase.Haggle or Phase.Done or Phase.Intro) return;
        if (!Self.IsAlive && !_dead)
        {
            _dead = true;
            Deaths++;
            Gold -= _floorLoot; _floorLoot = 0;           // lose floor loot, keep loan items
            Say("You are down", "Back to the last safe spot. Loan items kept, floor loot lost.");
        }
        else if (Self.IsAlive && _dead)
        {
            _dead = false;
            StoneFloor.Mend(this);          // whatever was broken, the way on is there again
            Self.StaminaCap = Chapter1Rules.StaminaCap(Now == Phase.Floor1 ? 1 : Now == Phase.Floor3 ? 3 : 2);
        }
    }

    // VN haggle (Michael refs 2026-12-26): bandit left over tavern stage, THREE loan
    // option cards stacked right, cream stitched dialogue box + green nameplate bottom.
    // Mechanics unchanged: visible Charisma tiers, second push risks a tier.
    public void BeginHaggle()
    {
        Now = Phase.Haggle;
        _banner.Text = "";
        Tier = Chapter1Rules.Haggle(Self.Stats.Charisma);
        ShowHaggle(_intro != null ? "\"Fetch me the thing that hums, delver. Pick what you want on your back when you go in.\"" : "\"Impressive, delver. Fetch my treasure and I'll lend you gear.\"");
    }

    private static readonly Color Cream = new(0.98f, 0.94f, 0.86f);
    private static readonly Color Ink = new(0.23f, 0.16f, 0.10f);
    private static readonly Color VnGreen = new(0.55f, 0.85f, 0.45f);

    // Cream panel with a dashed "stitched" inner border, like the ref dialogue box.
    private sealed partial class DashedPanel : Panel
    {
        public override void _Draw()
        {
            float inset = 7f, r = 12f;
            var rect = new Rect2(inset, inset, Size.X - inset * 2, Size.Y - inset * 2);
            var pts = new System.Collections.Generic.List<Vector2>();
            foreach (var (cx, cy, a0) in new[] { (rect.End.X - r, rect.Position.Y + r, -90f), (rect.End.X - r, rect.End.Y - r, 0f),
                                                 (rect.Position.X + r, rect.End.Y - r, 90f), (rect.Position.X + r, rect.Position.Y + r, 180f) })
                for (int i = 0; i <= 8; i++)
                {
                    float a = Mathf.DegToRad(a0 + i * 90f / 8f);
                    pts.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
                }
            var col = new Color(0.45f, 0.32f, 0.20f, 0.85f);
            float dash = 7f, gap = 5f, carry = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % pts.Count];
                float len = a.DistanceTo(b), t = -carry;
                while (t < len)
                {
                    float t0 = Mathf.Max(t, 0f), t1 = Mathf.Min(t + dash, len);
                    if (t1 > t0) DrawLine(a.Lerp(b, t0 / len), a.Lerp(b, t1 / len), col, 1.6f);
                    t += dash + gap;
                }
                carry = t - len;
            }
        }
    }

    private static void Place(Control c, float l, float t, float r, float b)
    {
        c.AnchorLeft = l; c.AnchorTop = t; c.AnchorRight = r; c.AnchorBottom = b;
        c.OffsetLeft = c.OffsetTop = c.OffsetRight = c.OffsetBottom = 0f;
    }

    private static StyleBoxFlat Flat(Color bg, Color border, int width = 2, int radius = 12) => new()
    {
        BgColor = bg, BorderColor = border, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        BorderWidthLeft = width, BorderWidthTop = width, BorderWidthRight = width, BorderWidthBottom = width,
        ShadowColor = new Color(0f, 0f, 0f, 0.35f), ShadowSize = 6, ShadowOffset = new Vector2(0, 3),
    };

    private static Label VnLabel(string text, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label { Text = text, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static void VnBox(Node3D parent, Vector3 at, Vector3 size, Color color)
    {
        parent.AddChild(new MeshInstance3D { Position = at, Mesh = new BoxMesh { Size = size, Material = Paint(color) } });
    }

    private static void VnProp(Node3D parent, string file, Vector3 at, float yaw = 0f, float scale = 1f)
    {
        var packed = GD.Load<PackedScene>("res://demo/chapter1/props/" + file);
        if (packed == null) return;
        var node = packed.Instantiate<Node3D>();
        node.Position = at; node.Rotation = new Vector3(0f, yaw, 0f); node.Scale = Vector3.One * scale;
        parent.AddChild(node);
    }

    // Tavern stage in its own 3D viewport: painted-warm set + bandit GLB standing left.
    private Control VnRoot(string name)
    {
        var root = new Control { Name = name + "Center" };
        Place(root, 0f, 0f, 1f, 1f);
        var view = new SubViewport
        {
            OwnWorld3D = true, Size = new Vector2I(1280, 720),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        var stage = new Node3D();
        view.AddChild(stage);
        stage.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.16f, 0.10f, 0.07f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(1f, 0.85f, 0.70f), AmbientLightEnergy = 0.85f,
            },
        });
        stage.AddChild(new Camera3D { Position = new Vector3(0, 1.55f, 6.2f), Fov = 48f, Current = true });
        stage.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35f, -25f, 0f), LightEnergy = 0.9f, LightColor = new Color(1f, 0.88f, 0.75f) });
        stage.AddChild(new OmniLight3D { Position = new Vector3(1.4f, 1.2f, -1.2f), LightColor = new Color(1f, 0.55f, 0.25f), OmniRange = 7f, LightEnergy = 1.6f });
        VnBox(stage, new(0, 2.2f, -2.4f), new(16, 7, 0.4f), new(0.36f, 0.23f, 0.16f));       // back wall
        VnBox(stage, new(0, -0.55f, 0.5f), new(16, 0.2f, 7f), new(0.25f, 0.16f, 0.10f));     // floor
        foreach (float x in new[] { -4.6f, -0.4f, 3.8f })
            VnBox(stage, new(x, 2.4f, -2.1f), new(0.45f, 7f, 0.3f), new(0.20f, 0.12f, 0.08f)); // beams
        VnBox(stage, new(1.4f, 0.35f, -2.0f), new(1.7f, 1.9f, 0.5f), new(0.30f, 0.20f, 0.16f)); // fireplace
        VnBox(stage, new(1.4f, 0.05f, -1.72f), new(1.1f, 1.1f, 0.1f), new(0.95f, 0.45f, 0.12f)); // fire glow
        VnBox(stage, new(1.4f, 1.42f, -1.9f), new(2.0f, 0.22f, 0.7f), new(0.22f, 0.13f, 0.09f)); // mantel
        VnBox(stage, new(-3.9f, 2.9f, -2.15f), new(1.1f, 1.7f, 0.08f), new(0.55f, 0.14f, 0.12f)); // red banner
        foreach (var (x, z) in new[] { (-4.1f, -1.2f), (3.1f, -1.4f), (0.1f, -1.7f) })
            stage.AddChild(new MeshInstance3D { Position = new Vector3(x, 0.05f, z), Mesh = new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 1.1f, Material = Paint(new Color(0.38f, 0.25f, 0.14f)) } });
        foreach (float x in new[] { -2.8f, 0.6f, 3.2f })
        {
            VnBox(stage, new(x, 3.85f, -1.4f), new(0.04f, 1.3f, 0.04f), new(0.15f, 0.10f, 0.07f));   // lamp cord
            stage.AddChild(new MeshInstance3D { Position = new Vector3(x, 3.15f, -1.4f), Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, Material = Paint(new Color(1f, 0.75f, 0.40f)) } });
        }
        for (int i = 0; i < 6; i++)   // wall planks
            VnBox(stage, new(0, -0.1f + i * 0.95f, -2.18f), new(16, 0.07f, 0.05f), new(0.27f, 0.17f, 0.11f));
        VnBox(stage, new(-0.1f, 2.75f, -2.15f), new(1.5f, 1.9f, 0.08f), new(0.20f, 0.12f, 0.08f));  // window frame
        VnBox(stage, new(-0.1f, 2.75f, -2.10f), new(1.3f, 1.7f, 0.06f), new(0.85f, 0.62f, 0.35f));  // window glow
        VnBox(stage, new(-0.1f, 2.75f, -2.06f), new(0.08f, 1.7f, 0.05f), new(0.20f, 0.12f, 0.08f));
        VnBox(stage, new(-0.1f, 2.75f, -2.06f), new(1.3f, 0.08f, 0.05f), new(0.20f, 0.12f, 0.08f));
        VnProp(stage, "floor2-bandit.glb", new Vector3(-2.2f, -0.62f, 0f), 0.25f, 1.4f);          // boss, left
        var container = new SubViewportContainer { Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(container, 0f, 0f, 1f, 1f);
        container.AddChild(view);
        root.AddChild(container);
        var dim = new ColorRect { Color = new Color(0.10f, 0.05f, 0.02f, 0.16f), MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(dim, 0f, 0f, 1f, 1f);
        root.AddChild(dim);
        // Animated WebM portrait (VP9 alpha; static PNG fallback if stream fails).
        var portrait = new VideoStreamPlayer { Name = "BanditPortrait", Loop = true, Expand = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(portrait, 0.02f, 0.04f, 0.42f, 0.80f);
        var stream = GD.Load<VideoStream>("res://demo/chapter1/portraits/bandit-smirk.webm");
        if (stream != null) { portrait.Stream = stream; root.AddChild(portrait); portrait.Play(); }
        else
        {
            // This Godot build has no WebM loader (verified 2026-12-26): animated
            // alpha-PNG idle frames (same breathing loop as the .webm) are the fallback.
            var anim = new AnimatedTexture { Frames = 8, SpeedScale = 0.45f };
            for (int i = 0; i < 8; i++) { anim.SetFrameTexture(i, GD.Load<Texture2D>($"res://demo/chapter1/portraits/bandit-idle-{i}.png")); anim.SetFrameDuration(i, 0.4f); }
            var still = new TextureRect { Name = "BanditPortrait", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore, Texture = anim };
            Place(still, 0.02f, 0.04f, 0.42f, 0.80f);
            root.AddChild(still);
        }
        _ui.AddChild(root);
        return root;
    }

    // Cream stitched dialogue box + green nameplate tab, bottom of screen.
    private void VnDialogue(Control root, string text)
    {
        var back = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        back.AddThemeStyleboxOverride("panel", Flat(VnGreen, VnGreen, 0, 16));
        Place(back, 0.058f, 0.818f, 0.942f, 0.992f);
        root.AddChild(back);
        var box = new DashedPanel { Name = "DialogueBox", MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", Flat(Cream, new Color(0.40f, 0.28f, 0.18f), 2, 14));
        Place(box, 0.065f, 0.792f, 0.935f, 0.985f);
        root.AddChild(box);
        var plate = new Panel { Name = "Nameplate", MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", Flat(VnGreen, new Color(0.35f, 0.65f, 0.30f), 2, 12));
        Place(plate, 0.150f, 0.762f, 0.385f, 0.826f);
        root.AddChild(plate);
        var plateLabel = VnLabel(_intro != null ? "The Dealmaker" : "???", 19, new Color(0.16f, 0.35f, 0.14f), HorizontalAlignment.Center);
        Place(plateLabel, 0f, 0f, 1f, 1f);
        plate.AddChild(plateLabel);
        var rich = new RichTextLabel
        {
            BbcodeEnabled = true, Text = text, ScrollActive = false, FitContent = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        rich.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        rich.AddThemeFontSizeOverride("normal_font_size", (int)(18 * Chapter1Rules.TextScale));
        rich.AddThemeFontSizeOverride("bold_font_size", 18);
        rich.AddThemeFontSizeOverride("italics_font_size", 18);
        rich.AddThemeColorOverride("default_color", Ink);
        Place(rich, 0.035f, 0.16f, 0.965f, 0.96f);
        box.AddChild(rich);
    }

    // One loan option card: item GLBs in a small viewport over a warm backdrop,
    // label bottom-right (ref image 1). Rated tier highlighted, above-rating locked.
    private Button VnCard(Chapter1Rules.Tier cardTier, string label, string[] items, float top, bool neutral = false)
    {
        bool locked = !neutral && cardTier > Tier, rated = !neutral && cardTier == Tier;
        var card = new Button { Name = "HaggleCard" + cardTier, Disabled = locked, Text = "" };
        Place(card, 0.535f, top, 0.865f, top + 0.190f);
        var border = rated ? new Color(0.85f, 0.60f, 0.10f) : new Color(0.40f, 0.28f, 0.18f);
        card.AddThemeStyleboxOverride("normal", Flat(Cream, border, rated ? 4 : 2, 10));
        card.AddThemeStyleboxOverride("hover", Flat(new Color(1f, 0.97f, 0.90f), border, 4, 10));
        card.AddThemeStyleboxOverride("pressed", Flat(new Color(0.94f, 0.88f, 0.76f), border, 4, 10));
        card.AddThemeStyleboxOverride("disabled", Flat(new Color(0.82f, 0.80f, 0.76f), new Color(0.45f, 0.42f, 0.38f), 2, 10));
        card.AddThemeStyleboxOverride("focus", Flat(new Color(0, 0, 0, 0), new Color(0.85f, 0.60f, 0.10f), 3, 10));
        var backdrop = new ColorRect { Color = new Color(0.42f, 0.28f, 0.18f), MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(backdrop, 0.015f, 0.05f, 0.985f, 0.68f);
        card.AddChild(backdrop);
        var view = new SubViewport { OwnWorld3D = true, TransparentBg = true, Size = new Vector2I(420, 150), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var stage = new Node3D();
        view.AddChild(stage);
        stage.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(1f, 0.9f, 0.8f), AmbientLightEnergy = 1.1f } });
        stage.AddChild(new Camera3D { Position = new Vector3(0, 0.95f, 2.7f), RotationDegrees = new Vector3(-12f, 0f, 0f), Fov = 40f, Current = true });
        stage.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30f, -30f, 0f), LightEnergy = 1.1f });
        float spread = items.Length == 1 ? 0f : items.Length == 2 ? 0.78f : 1.05f;
        for (int i = 0; i < items.Length; i++)
        {
            float x = items.Length == 1 ? 0f : -spread + i * (2f * spread / (items.Length - 1));
            string file = items[i] == "torch" ? "floor2-torch-lit.glb" : items[i] == "rope" ? "floor2-rope-coil.glb" : "floor2-grapple.glb";
            VnProp(stage, file, new Vector3(x, items[i] == "rope" ? -0.05f : items[i] == "torch" ? -0.58f : -0.38f, 0f), 0.4f, items.Length == 3 ? 1.55f : 1.8f);
        }
        var container = new SubViewportContainer { Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(container, 0.015f, 0.05f, 0.985f, 0.68f);
        container.AddChild(view);
        card.AddChild(container);
        string need = cardTier == Chapter1Rules.Tier.Pass ? "Cha 10+" : "Cha 14+";
        var status = VnLabel(neutral ? "Choose" : locked ? $"Locked {need.Replace("Cha ", "")}" : rated ? "YOUR RATE" : "Take less", 14,
            locked ? new Color(0.45f, 0.42f, 0.38f) : rated ? new Color(0.20f, 0.50f, 0.18f) : new Color(0.45f, 0.35f, 0.25f));
        Place(status, 0.04f, 0.70f, 0.32f, 0.97f);
        card.AddChild(status);
        var name = VnLabel(label, 17, locked ? new Color(0.45f, 0.42f, 0.38f) : Ink, HorizontalAlignment.Right);
        Place(name, 0.37f, 0.68f, 0.96f, 0.98f);
        card.AddChild(name);
        if (locked) card.Modulate = new Color(0.78f, 0.78f, 0.78f);
        return card;
    }

    private static void CloseVn(Control root)
    {
        root.GetParent().RemoveChild(root);   // gone this frame: overlays never stack
        root.QueueFree();
    }

    private void ShowHaggle(string line)
    {
        var root = VnRoot("Haggle");
        VnDialogue(root, line + "\n[i](It hums like a battery. He knows.)[/i]\n" +
            $"[b]Charisma {Self.Stats.Charisma}[/b] — 10+ rope, 14+ grapple. You rate: [b]{Tier}[/b]. Which loan?");
        var cards = new[]
        {
            (Chapter1Rules.Tier.Fail, "Torch", new[] { "torch" }, 0.075f),
            (Chapter1Rules.Tier.Pass, "Torch + Rope", new[] { "torch", "rope" }, 0.280f),
            (Chapter1Rules.Tier.Great, "Torch + Rope + Grapple", new[] { "torch", "rope", "grapple" }, 0.485f),
        };
        Button ratedCard = null;
        foreach (var (cardTier, label, items, top) in cards)
        {
            var card = VnCard(cardTier, label, items, top);
            var choice = cardTier;
            card.Pressed += () => { Tier = choice; CloseVn(root); if (_intro != null) SetOut(); else StartDungeon(); };
            root.AddChild(card);
            if (cardTier == Tier) ratedCard = card;
        }
        if (_pushes < 1)
        {
            var push = new Button { Name = "HagglePush", Text = "Push for more (risks a tier)" };
            Place(push, 0.600f, 0.690f, 0.865f, 0.760f);
            push.AddThemeStyleboxOverride("normal", Flat(Cream, new Color(0.40f, 0.28f, 0.18f), 2, 10));
            push.AddThemeStyleboxOverride("hover", Flat(new Color(1f, 0.97f, 0.90f), new Color(0.85f, 0.60f, 0.10f), 3, 10));
            push.AddThemeStyleboxOverride("focus", Flat(new Color(0, 0, 0, 0), new Color(0.35f, 0.65f, 0.30f), 3, 10));
            push.AddThemeFontSizeOverride("font_size", 16);
            push.AddThemeColorOverride("font_color", Ink);
            push.AddThemeColorOverride("font_hover_color", Ink);
            push.AddThemeColorOverride("font_focus_color", Ink);
            push.Pressed += () =>
            {
                _pushes++;
                Tier = Chapter1Rules.Push(Self.Stats.Charisma, Tier);
                CloseVn(root);
                ShowHaggle("He narrows his eyes. \"Fine. New terms, delver.\"");
            };
            root.AddChild(push);
        }
        Input.MouseMode = Input.MouseModeEnum.Visible;
        ratedCard?.GrabFocus();
    }

    // The intro's way to the temple comes between the haggle and the dungeon
    private void SetOut()
    {
        Loan = Chapter1Rules.Loan(Tier);
        Now = Phase.Intro;
        _intro.ToTemple(Loan);
    }

    public void StartDungeon()
    {
        Loan = Chapter1Rules.Loan(Tier);
        foreach (var item in Loan) Prop($"floor2-{(item == "torch" ? "torch-lit" : item == "rope" ? "rope-coil" : "grapple")}.glb",
            new Vector3(-3f + Array.IndexOf(Loan, item) * 1.5f, 0f, -28f));
        Now = Phase.Floor1;
        Self.StaminaCap = Chapter1Rules.StaminaCap(1);
        Player.SlowMotion.Allowed = false;                // artifact unlocks slow-time
        Player.Checkpoint(GlobalPosition + new Vector3(0, 0.2f, -28), Mathf.Pi);
        Player.GoTo(GlobalPosition + new Vector3(0, 0.2f, -28), Mathf.Pi, Player.Motor.Row.Rating);
        Verbs.Add("explore");
        Gather().Take(null, null, () => _pickups.Select(p => GlobalPosition + p.At));
        Company.Bring();
        Say("Floor 1", $"Loan: {string.Join(", ", Loan)}. No monsters. Take the treasure.");
        Player.Task = Title + ": Floor 1 — take the artifact";
    }

    public void TakeArtifact()
    {
        HasArtifact = true;
        _artifact.Visible = false;
        Player.SlowMotion.Allowed = true;
        Verbs.Add("slow-time");
        Now = Phase.Floor2;
        Self.StaminaCap = Chapter1Rules.StaminaCap(2);
        Say("Trap!", "The floor gives way. Slow-time unlocked (slowmo key), it drains you.");
        Player.GoTo(GlobalPosition + new Vector3(0, -11.5f, 8), Mathf.Pi, Player.Motor.Row.Rating);
        Player.Checkpoint(GlobalPosition + new Vector3(0, -11.5f, 8), Mathf.Pi);
        SpawnFoes();
        EnterBelly();
        Player.Task = Title + ": Floor 2 — reach the guardian";
    }

    private void SpawnFoes()
    {
        // Existing combat foes beside the monster models (stub: models are the read,
        // ClassEnemy is the fight). Sentinel/sporecap/bat positions match props.
        var squad = new EnemySquad(new EnemyTuning { GetUp = false, Sight = 30f }) { Spares = Player.OffLimits };
        foreach (var (kind, at) in new[] { ("Fighter", new Vector3(-4.5f, -11.8f, 28)), ("Fighter", new Vector3(4.5f, -11.8f, 36)), ("Fighter", new Vector3(-3.5f, -11.8f, 53)) })
        {
            var foe = Player.MakeFoe(kind, GlobalPosition + at, squad, Mathf.Pi);
            _foes.Add(foe);
            foe.Brain.Notice(Self);
        }
        Verbs.Add("fight");
    }

    private void GolemTick(float dt)
    {
        _golemTick -= dt;
        // Sentinel trickle in phase 2, cap 2 alive.
        _sentinels.RemoveAll(s => !IsInstanceValid(s) || !s.Combatant.IsAlive);
        if (Chapter1Rules.GolemPhase(Core, 100f) == 2 && Chapter1Rules.CanSpawnSentinel(_sentinels.Count) && _golemTick <= 0f)
        {
            _golemTick = 8f;
            var squad = new EnemySquad(new EnemyTuning { GetUp = false, Sight = 30f }) { Spares = Player.OffLimits };
            var foe = Player.MakeFoe("Fighter", GlobalPosition + new Vector3(-5, -11.8f, 56), squad, Mathf.Pi);
            _foes.Add(foe);
            foe.Brain.Notice(Self);
            _sentinels.Add(foe);
            Say("Sentinels wake", "The guardian calls its little brothers.");
        }
        // Grounded AoE: stamina-first, no one-shot.
        if (_golemTick <= -4f)
        {
            _golemTick = 0f;
            if (At.DistanceTo(new Vector3(0, -12, 64)) < 6f && At.Y < -10.5f)
            {
                var (stam, hp) = Chapter1Rules.TrapHit(Self.Stamina, 40f);
                Self.Stamina -= stam;
                if (hp > 0f) Self.Take(new HitInfo { Damage = hp, Unblockable = true });
                Say("Guardian slam", "Climb it — the ground is not safe.");
            }
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } key && !SystemsInput(key) && key.Keycode == Key.E && Now == Phase.Golem) DrainCore();
    }

    // Core drain: must be up on the core ledge. Refills slow-time charge.
    public bool DrainCore()
    {
        if (Now != Phase.Golem) return false;     // already down: a late press must not bring it down twice
        if (At.DistanceTo(new Vector3(0, -8.6f, 64.6f)) > 3.2f) { Say("Too far", "Climb to the core first."); return false; }
        Core = Mathf.Max(0f, Core - (Chapter1Rules.GolemPhase(Core, 100f) == 2 ? 50f : 25f)); // core rip: phase-2 drain doubles
        _slowCharge = 1f;
        if (!Verbs.Contains("core-drain")) Verbs.Add("core-drain");
        if (Core <= 0f) GolemDown();
        else Say($"Core {Core:0}%", Chapter1Rules.GolemPhase(Core, 100f) == 2 ? "Phase 2 — sentinels!" : "Keep draining.");
        return true;
    }

    private void GolemDown()
    {
        _golem.Rotation = new Vector3(Mathf.Pi / 2, 0, 0);
        GolemCrumble();
        _goldWall.Visible = false;
        _goldWall.QueueFree();
        _goldGlow.LightEnergy = 2.2f;                     // artifact-glow/dust tell (light stub)
        Now = Phase.Gold;
        Verbs.Add("loot");
        Say("Guardian down", "Your artifact glows east. Dust falls from a fake wall.");
        Player.Task = Title + ": find the gold room";
    }

    private void Finish()
    {
        Now = Phase.Done;
        Self.StaminaCap = 1f;
        Verbs.Add("escape");
        _banner.Text = "";
        ShowHub();
    }

    private void ShowRecap()
    {
        var root = VnRoot("Recap");
        VnDialogue(root, "Back at the tavern, he counts the gold twice.\n\"You knew it was a battery.\" He smiles. \"To be continued.\"\n" +
                   Chapter1Rules.Recap(Time, Gold, Deaths, Tier, Verbs));
        var again = new Button { Name = "RecapMainMenu", Text = "Main menu" };
        Place(again, 0.600f, 0.600f, 0.865f, 0.690f);
        again.AddThemeStyleboxOverride("normal", Flat(Cream, new Color(0.40f, 0.28f, 0.18f), 2, 10));
        again.AddThemeStyleboxOverride("hover", Flat(new Color(1f, 0.97f, 0.90f), new Color(0.85f, 0.60f, 0.10f), 3, 10));
        again.AddThemeFontSizeOverride("font_size", 18);
        again.AddThemeColorOverride("font_color", Ink);
        again.AddThemeColorOverride("font_hover_color", Ink);
        again.AddThemeColorOverride("font_focus_color", Ink);
        again.Pressed += () => StartMenu.Back(GetTree());
        root.AddChild(again);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        again.GrabFocus();
        Player.Task = Title + ": complete";
    }
}

using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;

// Chapter 1 vertical slice (Michael: "Build", 2026-12-26; defaults locked same day).
// Flow: existing class select -> existing TavernCampaign fight -> haggle prompt (stub VN,
// dialogue system is a parallel track) -> Floor 1 ruin/artifact -> trap drop Floor 2
// (monsters, traps, golem) -> gold room -> Floor 3 collapse ascent -> recap/cliffhanger.
// Greybox + BuildingModule GLB props (demo/chapter1/props, see MONSTER-CREDITS.md).
// Honest stubs: haggle is a button prompt, monster combat uses existing ClassEnemy foes
// beside the monster models, golem core-drain is proximity+key, audio hum not wired.
public partial class Chapter1 : Node3D
{
    public enum Phase { Tavern, Haggle, Floor1, Floor2, Golem, Gold, Floor3, Done }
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

    public static Chapter1 Open(DemoPlayer player)
    {
        var map = player.GetParent();
        if (map.GetNodeOrNull<Chapter1>("Chapter1") is { } old) return old;
        var chapter = new Chapter1 { Name = "Chapter1", Player = player, Position = Site };
        map.AddChild(chapter);
        return chapter;
    }

    private Combatant Self => Player.Classes.Self;
    private Vector3 At => Player.GlobalPosition - GlobalPosition;

    public override void _Ready()
    {
        BuildDungeon();
        BuildUi();
        _tavern = TavernCampaign.Open(Player);
        _tavern.SuppressEndScreen = true;   // haggle replaces the win overlay
        Player.GoTo(TavernCampaign.Start, Mathf.Pi, Player.Motor.Row.Rating);
        Say("Chapter 1", "Fight through the tavern. The boss is watching, delver.");
        Player.Task = Title + ": beat the tavern";
    }

    // ---------- construction: greybox floors/walls + GLB props ----------
    private static StandardMaterial3D Paint(Color c) => new() { AlbedoColor = c, Roughness = 0.95f };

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

    private void Label(string text, Vector3 at, Color color)
    {
        AddChild(new Label3D
        {
            Text = text, Position = at, PixelSize = 0.008f, FontSize = 64,
            OutlineSize = 8, Modulate = color, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        });
    }

    private void BuildDungeon()
    {
        var stone = new Color(0.42f, 0.44f, 0.40f);
        var dark = new Color(0.16f, 0.17f, 0.18f);
        var moss = new Color(0.25f, 0.38f, 0.22f);

        // Floor 1: sunlit ruin, no monsters. z -32..0, y 0.
        Box(new(0, -0.5f, -16), new(16, 1, 34), moss, "Floor1");
        Box(new(-8, 3, -16), new(1, 7, 34), stone); Box(new(8, 3, -16), new(1, 7, 34), stone);
        Prop("cave-facade.glb", new(0, 0, -31));
        Prop("ruin-arch.glb", new(0, 0, -22));
        Prop("ruin-column.glb", new(-5, 0, -16)); Prop("ruin-column-broken.glb", new(5, 0, -16));
        Prop("ruin-dais.glb", new(0, 0, -8));
        Prop("ruin-teal-pool.glb", new(4.5f, 0.05f, -12));
        Prop("ruin-pedestal.glb", new(0, 0, -5));
        _artifact = Prop("floor2-artifact.glb", new(0, 1.1f, -5));
        AddChild(new OmniLight3D { Position = new(0, 2.5f, -5), LightColor = new(0.2f, 0.9f, 0.85f), OmniRange = 8f, LightEnergy = 1.6f });
        Label("The treasure (it hums like a battery)", new(0, 2.6f, -5), new(0.6f, 1f, 0.95f));

        // Floor 2: darker, y -12, z 4..74. Traps telegraphed by their models + labels.
        Box(new(0, -12.5f, 39), new(16, 1, 72), dark, "Floor2");
        Box(new(-8, -9, 39), new(1, 7, 72), dark);
        // East wall in two segments: gap z 60..68 is the gold-room opening (fake wall covers it).
        Box(new(8, -9, 31.5f), new(1, 7, 57), dark); Box(new(8, -9, 71.5f), new(1, 7, 7), dark);
        Prop("floor2-spike-pit.glb", new(0, -11.9f, 16));
        Prop("floor2-scythe.glb", new(-3, -12, 24));
        Prop("floor2-dart-wall.glb", new(6.5f, -12, 32), -Mathf.Pi / 2);
        Prop("monster-sentinel.glb", new(-4, -12, 20));
        Prop("monster-mushnub.glb", new(4, -12, 28));
        Prop("monster-bat.glb", new(0, -9.5f, 38));
        Prop("floor2-torch-lit.glb", new(-7, -11, 12)); Prop("floor2-torch-lit.glb", new(7, -11, 44));
        AddChild(new OmniLight3D { Position = new(0, -8, 30), LightColor = new(1f, 0.6f, 0.3f), OmniRange = 16f, LightEnergy = 1.2f });

        // Golem arena z 52..74: climbable leg/back/core ledges (greybox colliders).
        _golem = Prop("floor2-golem.glb", new(0, -12, 64), Mathf.Pi);
        Box(new(-1.6f, -11.2f, 62.5f), new(1.2f, 0.4f, 1.2f), stone, "GolemLegLedge");
        Box(new(0, -10.2f, 63.6f), new(1.6f, 0.4f, 1.2f), stone, "GolemBackLedge");
        Box(new(0, -9.2f, 64.6f), new(1.2f, 0.4f, 1.2f), stone, "GolemCoreLedge");
        Label("Temple guardian — climb it, drain the core (E)", new(0, -7.6f, 64), new(1f, 0.85f, 0.5f));

        // Gold room east of arena, fake wall until golem dies.
        Box(new(14, -12.5f, 64), new(12, 1, 16), dark, "GoldFloor");
        Prop("floor2-gold-large.glb", new(15, -12, 64)); Prop("floor2-gold-small.glb", new(12, -12, 60));
        _goldWall = new Node3D { Name = "GoldWall", Position = new(8.5f, -9, 64) };
        AddChild(_goldWall);
        var wallBody = new StaticBody3D();
        wallBody.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(1, 7, 8) } });
        wallBody.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(1, 7, 8), Material = Paint(dark) } });
        _goldWall.AddChild(wallBody);
        _goldGlow = new OmniLight3D { Position = new(9.5f, -9.5f, 64), LightColor = new(1f, 0.8f, 0.25f), OmniRange = 7f, LightEnergy = 0f };
        AddChild(_goldGlow);

        // Floor 3: ascent ramp z 74..112 rising y -12 -> 0, 3 loot alcoves that seal.
        for (int i = 0; i < 8; i++)
            Box(new(0, -12.5f + i * 1.5f, 76 + i * 4.5f), new(12, 1, 5), stone, "Ramp" + i);
        Box(new(0, -0.5f, 114), new(14, 1, 8), moss, "Escape");
        for (int i = 0; i < 3; i++)
        {
            float z = 82 + i * 10, y = -10.5f + i * 3.4f;
            Prop("floor2-gold-small.glb", new(6.5f, y, z));
            var door = new Node3D { Name = "Seal" + i, Position = new(5f, y + 2f, z), Visible = false };
            var b = new StaticBody3D();
            b.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(0.6f, 4, 4) } });
            b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.6f, 4, 4), Material = Paint(new(0.3f, 0.2f, 0.15f)) } });
            door.AddChild(b);
            AddChild(door);
            _sealDoors.Add(door);
        }
        Label("Way out — grab loot, beat the collapse", new(0, 2.5f, 112), new(0.7f, 1f, 0.7f));
    }

    private void BuildUi()
    {
        _ui = new CanvasLayer { Layer = 30 };
        AddChild(_ui);
        _banner = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _banner.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _banner.AddThemeFontSizeOverride("font_size", 28);
        _ui.AddChild(_banner);
    }

    private void Say(string big, string small) => _banner.Text = big + "\n" + small;

    public override void _ExitTree()
    {
        foreach (var foe in _foes) if (IsInstanceValid(foe)) foe.QueueFree();
        _foes.Clear();
    }

    // ---------- flow ----------
    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Now != Phase.Done) Time += dt;
        switch (Now)
        {
            case Phase.Tavern when _tavern is { Now: TavernCampaign.Part.Won }:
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
        SlowTime(dt);
        DeathWatch();
    }

    private float _trapCooldown;
    private void Traps(float dt)
    {
        _trapCooldown -= dt;
        if (Now is not (Phase.Floor2 or Phase.Golem) || _trapCooldown > 0f || !Self.IsAlive) return;
        bool hit = (Mathf.Abs(At.Z - 16f) < 1.4f && Mathf.Abs(At.X) < 2f)      // spike pit
                || (Mathf.Abs(At.Z - 24f) < 1.2f && At.X < 0f)                 // scythe side
                || (Mathf.Abs(At.Z - 32f) < 1.2f && At.X > 2f);                // dart side
        if (!hit) return;
        _trapCooldown = 1.2f;
        var (stam, hp) = Chapter1Rules.TrapHit(Self.Stamina);
        Self.Stamina -= stam;
        if (hp > 0f) Self.Take(new HitInfo { Damage = hp, Unblockable = true });
        Say("Trap!", "Stamina first, blood second. Watch the telegraphs.");
    }

    private void SlowTime(float dt)
    {
        if (!HasArtifact) return;
        if (Player.SlowMotion.IsSlow)
        {
            _slowCharge -= dt / 6f;                       // 6 s of slow-time per charge
            Self.Stamina = Mathf.Max(0f, Self.Stamina - dt * 8f);
            if (_slowCharge <= 0f) { _slowCharge = 0f; Player.SlowMotion.IsSlow = false; }
        }
        else _slowCharge = Mathf.Min(1f, _slowCharge + dt / 20f);
    }

    private void DeathWatch()
    {
        if (Now is Phase.Tavern or Phase.Haggle or Phase.Done) return;
        if (!Self.IsAlive && !_dead)
        {
            _dead = true;
            Deaths++;
            Gold -= _floorLoot; _floorLoot = 0;           // lose floor loot, keep loan items
            Say("You are down", "Restart the floor. Loan items kept, floor loot lost.");
        }
        else if (Self.IsAlive && _dead)
        {
            _dead = false;
            Self.StaminaCap = Chapter1Rules.StaminaCap(Now == Phase.Floor1 ? 1 : Now == Phase.Floor3 ? 3 : 2);
        }
    }

    // Haggle stub VN: visible Charisma check, 3 tiers, second push risks a tier.
    public void BeginHaggle()
    {
        Now = Phase.Haggle;
        _banner.Text = "";
        Tier = Chapter1Rules.Haggle(Self.Stats.Charisma);
        ShowHaggle($"\"Impressive, delver. Fetch my treasure and I'll lend you gear.\"\n" +
                   $"(It hums like a battery. He knows.)\nCharisma {Self.Stats.Charisma}: " +
                   $"10+ = torch+rope, 14+ = +grapple. You rate: {Tier}.");
    }

    private VBoxContainer Panel(string name)
    {
        var root = new Control { Name = name + "Center" };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new(0.03f, 0.03f, 0.04f, 0.78f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(dim);
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(center);
        var box = new VBoxContainer { Name = name, CustomMinimumSize = new(640f, 0f) };
        box.AddThemeConstantOverride("separation", 10);
        center.AddChild(box);
        _ui.AddChild(root);
        return box;
    }

    private static Label Wrapped(string text, int size)
    {
        var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new(640f, 0f) };
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }

    private static void ClosePanel(VBoxContainer box)
    {
        var root = box.GetParent().GetParent();
        root.GetParent().RemoveChild(root);   // gone this frame: overlays never stack
        root.QueueFree();
    }

    private void ShowHaggle(string text)
    {
        var box = Panel("Haggle");
        var label = Wrapped(text, 24);
        box.AddChild(label);
        var accept = new Button { Text = "Accept the loan" };
        accept.Pressed += () => { ClosePanel(box); StartDungeon(); };
        box.AddChild(accept);
        if (_pushes < 1)
        {
            var push = new Button { Text = "Push for more (risks a tier)" };
            push.Pressed += () =>
            {
                _pushes++;
                Tier = Chapter1Rules.Push(Self.Stats.Charisma, Tier);
                ClosePanel(box);
                ShowHaggle($"He narrows his eyes. New terms rate: {Tier}.");
            };
            box.AddChild(push);
        }
        Input.MouseMode = Input.MouseModeEnum.Visible;
        accept.GrabFocus();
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
        Player.Task = Title + ": Floor 2 — reach the guardian";
    }

    private void SpawnFoes()
    {
        // Existing combat foes beside the monster models (stub: models are the read,
        // ClassEnemy is the fight). Sentinel/sporecap/bat positions match props.
        var squad = new EnemySquad(new EnemyTuning { GetUp = false, Sight = 30f }) { Spares = Player.OffLimits };
        foreach (var (kind, at) in new[] { ("Fighter", new Vector3(-4, -11.8f, 21)), ("Fighter", new Vector3(4, -11.8f, 29)), ("Fighter", new Vector3(0, -11.8f, 39)) })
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
        if (e is InputEventKey { Pressed: true, Keycode: Key.E } && Now == Phase.Golem) DrainCore();
    }

    // Core drain: must be up on the core ledge. Refills slow-time charge.
    public bool DrainCore()
    {
        if (At.DistanceTo(new Vector3(0, -8.6f, 64.6f)) > 3.2f) { Say("Too far", "Climb to the core first."); return false; }
        Core = Mathf.Max(0f, Core - 25f);
        _slowCharge = 1f;
        if (!Verbs.Contains("core-drain")) Verbs.Add("core-drain");
        if (Core <= 0f) GolemDown();
        else Say($"Core {Core:0}%", Chapter1Rules.GolemPhase(Core, 100f) == 2 ? "Phase 2 — sentinels!" : "Keep draining.");
        return true;
    }

    private void GolemDown()
    {
        _golem.Rotation = new Vector3(Mathf.Pi / 2, 0, 0);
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
        var box = Panel("Recap");
        box.AddChild(Wrapped("Back at the tavern, he counts the gold twice.\n\"You knew it was a battery.\"\nHe smiles. \"To be continued.\"\n\n" +
                   Chapter1Rules.Recap(Time, Gold, Deaths, Tier, Verbs), 26));
        var again = new Button { Text = "Main menu" };
        again.Pressed += () => StartMenu.Back(GetTree());
        box.AddChild(again);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Player.Task = Title + ": complete";
    }
}

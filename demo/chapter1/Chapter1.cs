using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Chapter 1, Project Delve, in four parts that run on into one another; the menu can start at any of them.
//   1 Tavern              the night market, the weapon, the brawl, the Dealbreaker, the loan (DelveIntro)
//   2 Dungeon             the climb up the temple ruins (DelveIntro), Floor 1, the artifact
//   3 The Dungeon Belly   Floor 2 (Chapter1.Belly) and the guardian
//   4 Dungeon Escape      the gold room, the collapsing way up, the pay, the end
public partial class Chapter1 : Node3D
{
    public enum Phase { Intro, Haggle, Floor1, Floor2, Golem, Gold, Floor3, Done }
    public static readonly Vector3 Site = new(280f, 0f, 0f);
    public const string Title = "Chapter 1: Project Delver";

    public DemoPlayer Player { get; init; }
    public Phase Now { get; private set; } = Phase.Intro;
    public Chapter1Rules.Tier Tier { get; private set; }
    public string[] Loan { get; private set; } = [];
    public bool HasArtifact { get; private set; }
    public float Core => 100f * (1f - (Guardian?.Broken ?? 0) / 3f);
    public Giant Guardian { get; private set; }
    public int Gold { get; private set; }
    public int Deaths { get; private set; }
    public float Time { get; private set; }
    public List<string> Verbs { get; } = [];

    private DelveIntro _intro;
    private CanvasLayer _ui;
    private Label _banner;
    private Node3D _goldWall, _artifact;
    private OmniLight3D _goldGlow;
    private readonly List<Node3D> _sealDoors = [];
    private readonly List<ClassEnemy> _sentinels = [];
    private readonly List<ClassEnemy> _foes = [];   // spawned foes parent to the map; freed with the chapter
    private float _collapse, _slowCharge = 1f, _golemTick;
    private int _floorLoot;
    private bool _dead, _goldTaken, _debug;

    public int Part { get; private set; }               // 1 to 4, and it goes up on the way through
    public static readonly string[] PartTitles =
        [Title, "Part 1: Tavern", "Part 2: Dungeon", "Part 3: The Dungeon Belly", "Part 4: Dungeon Escape"];
    public EndScreen Over { get; private set; }         // game over, or the chapter's end

    public static Chapter1 Open(DemoPlayer player, int part = 1)
    {
        if (!SystemRegistry.IsOn("chapter1"))
        {
            SystemRegistry.Log("chapter1", "not opened: system is off");
            return null;
        }
        player.LeaveYard();
        player.Story = true;
        var map = player.GetParent();
        if (map.GetNodeOrNull<Chapter1>("Chapter1") is { } old) return old;
        var chapter = new Chapter1 { Name = "Chapter1", Player = player, Position = Site, Part = Mathf.Clamp(part, 1, 4) };
        map.AddChild(chapter);
        return chapter;
    }

    private void Reach(int part)
    {
        if (part <= Part) return;
        Part = part;
        Say(PartTitles[part], "");
    }

    // From the menu, straight into a later part: the best loan, and whatever was found on the way there
    private void StartPart()
    {
        Tier = Chapter1Rules.Tier.Great;
        Loan = Chapter1Rules.Loan(Tier);
        Player.Learning.ReachedAlready(Part switch { 2 => "dealbreaker", 3 => "artifact", _ => "guardian" });
        if (SystemRegistry.IsOn("languages")) Player.Learning.ShowElven();
        if (Part == 2)
        {
            _intro = DelveIntro.Open(Player, this, climbOnly: true);
            _intro.ToTemple(Loan);
            return;
        }
        ShowMoves();
        HasArtifact = true;
        _artifact.Visible = false;
        Player.SlowMotion.Allowed = true;
        Verbs.AddRange(["explore", "slow-time", "fight"]);
        Self.StaminaCap = Chapter1Rules.StaminaCap(2);
        if (Part == 3)
        {
            Now = Phase.Floor2;
            Place(new Vector3(0, -11.5f, 8), Mathf.Pi);
            SpawnFoes();
            Say(PartTitles[3], "Monsters, traps, guardian ahead. Loan: torch, rope, grapple.");
            EnterBelly();
            Player.Task = PartTitles[3] + ": reach the guardian";
        }
        else
        {
            Verbs.Add("core-drain");
            Guardian.Lie();
            Place(new Vector3(3f, -11.5f, 60), -Mathf.Pi / 2);
            GolemDown();
            Say(PartTitles[4], "The guardian is down, and there is gold behind that wall.");
        }
    }

    // The companion's lesson, at the foot of the climb
    public void ShowMoves()
    {
        Player.Learning.ShowMoves();
        Player.Relearn();
    }

    private void Place(Vector3 at, float yaw)
    {
        Player.GoTo(GlobalPosition + at, yaw, Player.Motor.Row.Rating);
        Player.Checkpoint(GlobalPosition + at, yaw);
        DelveIntro.TakeUp(Player);
    }

    private Combatant Self => Player.Classes.Self;
    private Vector3 At => Player.GlobalPosition - GlobalPosition;

    public override void _Ready()
    {
        // The campaign is played as it is meant to be: things hurt, and run out
        _debug = GameMode.Debug;
        GameMode.Debug = false;
        Player.Downed = GameOver;
        Player.Learning = new CampaignSkills();
        BuildDungeon();
        AddChild(new AreaSound.SoundArea { Name = "DungeonSound", Position = new(0f, 0f, 50f), Size = new(110f, 50f, 260f), Below = 70f, Sounds = () => SoundPlaces.Dungeon });
        foreach (Vector3 drip in new Vector3[] { new(6f, 0.5f, -4f), new(-5f, -11f, 28f), new(4f, -11f, 64f), new(-4f, -8f, 88f) }) AddChild(SoundPlaces.Dripping(drip));
        WatchFloors();
        BuildUi();
        SystemsReady();
        if (Part >= 2) { StartPart(); return; }
        Now = Phase.Intro;
        _intro = DelveIntro.Open(Player, this);
    }

    private void GameOver()
    {
        Player.Ambience.Sting(SoundPlaces.Defeat);
        Over = EndScreen.GameOver(this, () => { Over = null; Player.Respawn(); });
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
        GameMode.Debug = _debug;
        LeaveGuardian();
        if (IsInstanceValid(Player)) { (Player.Downed, Player.Learning) = (null, null); Player.NoLimpOnPad = false; (Player.Darkness, Player.Torch.Owned, Player.Torch.Burn) = (0f, true, 1f); }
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
            case Phase.Floor1 when !HasArtifact && At.DistanceTo(new Vector3(0, 1, -5)) < 2.2f:
                TakeArtifact();
                break;
            case Phase.Floor2 when At.Z > GateAt + 1.8f && Player.IsOnFloor():       // past the gate, so nothing is behind you while it wakes
                Now = Phase.Golem;
                WakeGuardian();
                break;
            case Phase.Golem:
                GolemTick(dt);
                break;
            case Phase.Gold when !_goldTaken && At.X > 10f && At.Z is > 56f and < 72f:
                _goldTaken = true;
                Gold += 500; _floorLoot += 500;
                Player.Reach("gold");
                Now = Phase.Floor3;
                LeaveGuardian();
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
        Traps();
        BellyTick(dt);
        SystemsTick(dt);
        SlowTime(dt);
        DeathWatch();
        CaveLook();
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
        if (Now is Phase.Haggle or Phase.Done or Phase.Intro) return;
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
            DelveIntro.TakeUp(Player);
            StoneFloor.Mend(this);          // whatever was broken, the way on is there again
            Self.StaminaCap = Chapter1Rules.StaminaCap(Now == Phase.Floor1 ? 1 : Now == Phase.Floor3 ? 3 : 2);
        }
    }

    // What he lends goes by Charisma, and asking for more risks it. Agreed in the yard, face to face
    public void BeginHaggle()
    {
        Now = Phase.Haggle;
        _banner.Text = "";
        int charisma = Self.Stats.Charisma + Player.Presence;      // bloodied or muddy, it counts for less
        Tier = Chapter1Rules.Haggle(charisma);
        _intro.Bargain(charisma, Tier);
    }

    // Shaken on. The intro's way to the temple comes between this and the dungeon
    public void Agree(Chapter1Rules.Tier tier)
    {
        Tier = tier;
        Loan = Chapter1Rules.Loan(Tier);
        Now = Phase.Intro;
        Reach(2);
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
        DelveIntro.TakeUp(Player);
        Verbs.Add("explore");
        Player.Reach("temple");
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
        Player.Reach("artifact");
        Now = Phase.Floor2;
        Self.StaminaCap = Chapter1Rules.StaminaCap(2);
        Say("Trap!", "The floor gives way. Slow-time unlocked (slowmo key), it drains you.");
        Player.GoTo(GlobalPosition + new Vector3(0, -11.5f, 8), Mathf.Pi, Player.Motor.Row.Rating);
        Player.Checkpoint(GlobalPosition + new Vector3(0, -11.5f, 8), Mathf.Pi);
        SpawnFoes();
        EnterBelly();
        Reach(3);
        Player.Task = PartTitles[3] + ": reach the guardian";
    }

    private void SpawnFoes()
    {
        // Existing combat foes beside the monster models (stub: models are the read,
        // ClassEnemy is the fight). Sentinel/sporecap/bat positions match props.
        var squad = new EnemySquad(new EnemyTuning { GetUp = false, Sight = 30f }.Eased()) { Spares = Player.OffLimits };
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
            var squad = new EnemySquad(new EnemyTuning { GetUp = false, Sight = 30f }.Eased()) { Spares = Player.OffLimits };
            var foe = Player.MakeFoe("Fighter", GlobalPosition + new Vector3(-5, -11.8f, 56), squad, Mathf.Pi);
            foe.Human = false;      // stone
            _foes.Add(foe);
            foe.Brain.Notice(Self);
            _sentinels.Add(foe);
            Say("Sentinels wake", "The guardian calls its little brothers.");
        }
    }

    private bool _climbs;
    private void WakeGuardian()
    {
        _climbs = Player.Motor.LimbClimbing;
        Player.Motor.LimbClimbing = true;
        Player.CollisionMask |= Giant.Layer;
        Shot = CameraShot.Play(Player, this, 4.5f, () => Guardian.Wake(), (ToGlobal(new(1.6f, -11.3f, 55.5f)), ToGlobal(new(0f, -9.5f, 64f))), (ToGlobal(new(-1.4f, -10.6f, 54.5f)), ToGlobal(new(0f, -5.6f, 64f))));
        Player.Task = PartTitles[3] + ": climb the guardian and break its three cores";
        Say("Temple guardian", $"Jump ({Button("jump")}) at a leg and climb. The first core is in its right calf.");
    }

    // What the guardian's hall asked for goes back to how it was
    private void LeaveGuardian()
    {
        if (!IsInstanceValid(Player) || (Player.CollisionMask & Giant.Layer) == 0) return;
        Player.Motor.LimbClimbing = _climbs;
        Player.CollisionMask &= ~Giant.Layer;
    }

    private string Button(string action) => MoveList.ButtonFor(action, Player.UsingPad);

    private void GuardianDoes(Giant.Doing what)
    {
        if (Now != Phase.Golem) return;
        if (what == Giant.Doing.Warning) Say("It is about to shake", "Keep still and hold on.");
        else if (what == Giant.Doing.Walking) Say($"Core in the {Guardian.CoreName}", $"Climb to it, then hold {Button(DemoPlayer.InteractAction)}. Keep still to rest your hands.");
    }

    private void GuardianSlam(Vector3 at)
    {
        if (Player.GlobalPosition.DistanceTo(at) > Giant.SlamReach || !Player.IsOnFloor()) return;
        // Stamina first, so that no blow kills outright
        var (stam, hp) = Chapter1Rules.TrapHit(Self.Stamina, Giant.SlamHurts);
        Self.Stamina -= stam;
        if (hp > 0f) Self.Take(new HitInfo { Damage = hp, Unblockable = true });
        Say("Guardian slam", "Climb it. The ground is not safe.");
    }

    private void CoreBroke(int gone)
    {
        _slowCharge = 1f;       // a broken core fills the slow-time charge
        if (!Verbs.Contains("core-drain")) Verbs.Add("core-drain");
        if (Core <= 0f) GolemDown();
        else Say(gone == 1 ? "It goes down on one knee" : "One core left", $"The next is in the {Guardian.CoreName}. Climb while it kneels.");
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed(PitonAction)) Piton();
        else if (e.IsActionPressed(FlareAction)) Flare();
    }

    private void GolemDown()
    {
        _goldWall.Visible = false;
        _goldWall.QueueFree();
        _goldGlow.LightEnergy = 2.2f;                     // artifact-glow/dust tell (light stub)
        Now = Phase.Gold;
        if (Part == 3) Player.Ambience.Sting(SoundPlaces.Victory);           // not when Part 4 is begun from the menu
        Verbs.Add("loot");
        Player.Reach("guardian");
        Say("The guardian bows and is still", "Your artifact glows east. Dust falls from a fake wall.");
        Reach(4);
        Player.Task = PartTitles[4] + ": find the gold room";
    }

    private void Finish()
    {
        Now = Phase.Done;
        Self.StaminaCap = 1f;
        Verbs.Add("escape");
        Player.Reach("escape");
        _banner.Text = "";
        Player.Task = "";
        Pay();
    }

    // What he counts out at the top, and what it goes on
    private void Pay()
    {
        var talk = new DelveTalk { Gold = Gold };
        talk.Bought += what =>
        {
            Gold = talk.Gold;
            Verbs.Add(what == "buyout" ? "own-gear" : "tavern-upgrade");
        };
        Vector3 aside = At + new Vector3(At.X > 0f ? -1.9f : 1.9f, 0f, 1.6f);
        var dealmaker = DelveIntro.MakeDealmaker(aside with { Y = 0f });
        AddChild(dealmaker);
        dealmaker.Face(Player.GlobalPosition);
        Talking = Conversation.Start(this, Player, DelveIntro.Talks, "reward", talk, End, ("dealmaker", dealmaker));
    }

    public Conversation Talking { get; private set; }

    private void End()
    {
        Player.Task = Title + ": complete";
        Over = EndScreen.Show(this, "End of chapter 1", Chapter1Rules.Recap(Time, Gold, Deaths, Tier, Verbs), new(1f, 0.85f, 0.5f),
            ("Main menu", () => StartMenu.Back(GetTree())));
    }
}

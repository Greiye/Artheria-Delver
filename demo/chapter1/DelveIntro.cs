using BuildingModule;
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SceneTuning;
using ParkourClasses;
using ParkourDialogue;
using ParkourWeapons;

// Project Delve's intro and tutorial, rough version in plain blocks: a night market, a stall whose weapon sets the class, a talk in the
// tavern that goes wrong, one to fight and one who runs for help, a door to open on two more when you have seen to your wounds, another on the Dealbreaker, the Dealmaker's job, and the climb by hand to the temple. Chapter1 opens it for part 1,
// or at the climb for part 2, and takes over at the temple door. The town runs along +Z, so a player walking in has -X on the right.
public partial class DelveIntro : Node3D
{
    public enum Beat { Opening, Street, Tavern, WaveOne, Call, Mend, WaveTwo, Rest, BossEntry, Boss, Offer, Haggle, Leaving, Climb, Done }

    // One weapon on the stall and the class it makes
    public sealed record Ware(string Cue, string Name, string Class, string Buttons, string Shared = null)
    {
        // What its class does on the buttons the player has now
        public string Tip(ClassController classes) => classes.Fighting ? Shared ?? Buttons : Buttons;
    }

    public static readonly Ware[] Wares =
    [
        new("longsword", "longsword", "Fighter", "{fighter_light} cuts, {fighter_heavy} hits hard, {fighter_grab} shoves"),
        new("daggers", "twin daggers", "Rogue", "{rogue_offhand} and {rogue_mainhand} stab, {rogue_dash} dashes"),
        new("staff", "carved staff", "Wizard", "{wizard_fire}, {wizard_air} or {wizard_water} picks elements, {wizard_cast} casts", "{class_x}, {class_y} and {class_b} cast spells, {class_lt} wards"),
        new("spear", "spear", "Staff Fighter", "{staff_sweep} sweeps, {staff_smash} smashes, {staff_vault} vaults", "{class_x} sweeps, {class_y} smashes, {class_rt} with {class_y} vaults"),
        new("axe", "axe", "Brawler", "{brawl_swing} swings, {brawl_haymaker} hits hard, {brawl_grab} picks things up"),
        new("gauntlets", "steel gauntlets", "Boxer", "{monk_left} and {monk_right} punch, {monk_parry} blocks", "{class_lt} held puts the steel in the way of any blade, {class_rt} with it punches"),
        new("boots", "armored boots", "Taekwondo", "{monk_kick} kicks, {monk_slip} slips", "{class_lt} held raises a knee, {class_rt} with it kicks"),
    ];

    public const string Title = "Project Delver", Welcome = "Welcome to Artheria", BossName = "The Dealbreaker", Talks = "res://dialogue/act1/delve_intro.dialogue";
    public const int Purse = 60;
    public static readonly Vector3 Site = new(420f, 0f, 0f);
    public static readonly Vector3 Temple = new(0f, 0f, 204f);      // where the climb starts, from the site

    public DemoPlayer Player { get; init; }
    public Chapter1 Chapter { get; init; }
    public Beat Now { get; private set; } = Beat.Opening;
    public Ware Bought { get; private set; }
    public DelveTalk Talk { get; } = new() { Gold = Purse };
    public Conversation Dialogue { get; private set; }
    public Townsfolk Teacher { get; private set; }              // the island teacher at her corner table, if Languages is on
    public LanguageCornerPanel LanguagePanel { get; private set; }
    public HandOver Taking { get; private set; }
    public bool ClimbOnly { get; init; }                // no town, only the way up to the temple
    public IReadOnlyList<ClassEnemy> Foes => _foes;
    public int Left => _foes.Count(f => Fights(f) && (f != Runner || Now != Beat.WaveOne));
    public ClassEnemy Runner { get; private set; }     // stands by in the first fight, and goes for help when it is lost
    public ClassEnemy Boss { get; private set; }
    public PropSpots Things { get; private set; }       // the tavern's furniture and the posts in the yard
    public int PostsBroken { get; private set; }
    public int Falls { get; private set; }
    public int Rest { get; private set; }               // the last ledge of the climb that was reached

    private const float ForGood = 1000f, BossSize = 1.3f, Dark = 0.8f, Doorway = 62f, Hall = 80.08f, YardDoor = 100f, Drop = 2.7f;
    private static readonly Color Lamplight = new(1f, 0.72f, 0.42f), Plank = new(0.36f, 0.22f, 0.12f), Plaster = new(0.5f, 0.45f, 0.37f),
        Stone = new(0.42f, 0.43f, 0.45f), Old = new(0.5f, 0.52f, 0.46f), Cobble = new(0.2f, 0.2f, 0.22f);
    // Only the hammer gets through one, or an ordinary blow would use up the opening
    private static readonly PropKind Post = new("post", null, new(0.45f, 3f, 0.45f), 4000f, 1e9f)
        { Shape = new BoxMesh { Size = new(0.45f, 3f, 0.45f), Material = TavernCampaign.Paint(new(0.5f, 0.32f, 0.18f)) }, Form = PropForm.Box, Fixed = true, Solid = true, Pieces = 16, Inside = new(0.7f, 0.5f, 0.3f) };

    // Where a fall in the climb leads back to: the ledges to rest on
    private static readonly Vector3[] Ledges = [Temple, new(0f, 5.5f, 217.5f), new(-1f, 5.5f, 228.5f), new(0f, 11f, 236.5f), new(0f, 11f, 249f)];
    private static readonly Vector3 Entrance = new(0f, 12.6f, 262f);

    private readonly EnemyTuning _thugs = new EnemyTuning { GetUp = false, Sight = 0f, Attack = false, Chase = false, Mind = false }.Eased(), _breaker = new EnemyTuning { GetUp = false, Sight = 40f, Aggression = 0.45f, BlockChance = 0.15f, Dodge = false, Health = 1.6f }.Eased();
    private readonly List<ClassEnemy> _foes = new();
    private CampaignScreen _screen;
    private Building _house;                            // The Last Coin
    private CampaignDoor _front, _back, _inner;
    private readonly EnemyTuning _bystander = new EnemyTuning { GetUp = false, Sight = 0f, Attack = false, Chase = false, Mind = false, Flees = false }.Eased();
    private ColorRect _black;
    private Camera3D _film;
    public CameraShot Shot { get; private set; }
    public bool Collapsed => _terrace == null;          // the ledge on the second wall
    private ClimbingWall _terrace;
    private Material _rubble;
    private Route _route;
    private float _crack = -1f;
    private readonly List<(Vector3 At, Node3D Bag)> _purses = new();
    private Tween _cut;
    private Townsfolk _dealmaker, _seller, _barkeeper, _talker;
    private readonly List<Townsfolk> _patrons = new();
    private readonly Dictionary<string, (Vector3 At, Node3D[] Models)> _goods = new();
    private int _agreed = -1;
    private Godot.Environment _day;
    private string[] _loan = [];
    private float _sun, _heed, _wait = -1f, _flee;
    private bool _out, _limbs, _night;

    private Combatant Self => Player.Classes.Self;
    private Vector3 At => Player.GlobalPosition - GlobalPosition;
    private static bool Fights(ClassEnemy foe) => foe.Combatant is { IsAlive: true, Routed: false } && foe.Combatant.Yielded < ForGood * 0.5f;

    public static DelveIntro Open(DemoPlayer player, Chapter1 chapter, bool climbOnly = false)
    {
        var intro = new DelveIntro { Name = "DelveIntro", Player = player, Chapter = chapter, Position = Site, ClimbOnly = climbOnly };
        player.GetParent().AddChild(intro);
        return intro;
    }

    public override void _Ready()
    {
        _limbs = Player.Motor.LimbClimbing;
        AddChild(Dialogue = new Conversation { Player = Player, Things = what => _goods.TryGetValue(what, out var goods) ? (goods.At, what is "staff" or "spear" ? 1.25f : 1f) : null });
        Talk.Agreed += tier => _agreed = tier;
        AddChild(_screen = new CampaignScreen());
        var over = new CanvasLayer { Layer = 45, ProcessMode = ProcessModeEnum.Always };
        AddChild(over);
        over.AddChild(_black = new ColorRect { Color = Colors.Black, Modulate = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore });
        _black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(Things = new PropSpots { Name = "Things" });
        if (!ClimbOnly)
        {
            Street();
            Stall();
            Tavern();
            Yard();
        }
        TempleRuins();
        Hear();
        SceneTuner.Occlude(this);
        SceneTuner.HideSmall(this);
        Terrace();              // after the tuning, as it comes down
        if (ClimbOnly) return;
        Night(true);
        Player.Bare = true;
        Player.GoTo(GlobalPosition + new Vector3(0f, 0.1f, 2f), Mathf.Pi, Player.Motor.Row.Rating);
        Player.Checkpoint(GlobalPosition + new Vector3(0f, 0.1f, 2f), Mathf.Pi);
        CallDeferred(MethodName.Open);
    }

    // From over the roofs down through the market to just behind the player, who then has the controls
    private void Open()
    {
        Vector3 Here(float x, float y, float z) => GlobalPosition + new Vector3(x, y, z);
        Shot = CameraShot.Opening(Player, this, 25f, Welcome, Arrived,
            (Here(4f, 15f, 38f), Here(0f, 2f, 66f)),
            (Here(2.5f, 7f, 27f), Here(-3f, 1.5f, 40f)),
            (Here(-1.2f, 3f, 20f), Here(-5.5f, 1.1f, 34f)),
            (Here(-2.6f, 2.2f, 10f), Here(2.5f, 1.4f, 24f)),
            (Here(1.8f, 1.9f, 4.5f), Here(1f, 1.6f, 20f)));
    }

    private void Arrived()
    {
        if (Now != Beat.Opening) return;
        Now = Beat.Street;
        _screen.Say("", "Find the Dealmaker");
        Task("Walk up the market and buy a weapon at the red awning. {interact} talks to people");
    }

    public override void _ExitTree()
    {
        Dismiss();
        LeaveMist();
        Night(false);
        if (!IsInstanceValid(Player)) return;
        Player.Motor.LimbClimbing = _limbs;
        if (Player.Bare) Player.Bare = false;
        Player.ProcessMode = ProcessModeEnum.Inherit;
        if (Player.Task.StartsWith(Title)) Player.Task = "";
    }

    private void Task(string text) => Player.Task = $"{Title}: {text}";

    // ---------- the places, in plain blocks ----------
    private StaticBody3D Box(Vector3 middle, Vector3 size, Color color, string surface = "stone")
    {
        var body = new StaticBody3D { Position = middle };
        body.SetMeta("surface", surface);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        if (_ruin == null) body.AddChild(SceneTuner.Box(size, TavernCampaign.Paint(color)));
        else _ruin.Block(middle, size, surface switch { "wood" => _ruin.Wood, "grass" => _ruin.Rock, _ => _ruin.Masonry }, surface == "grass" ? 1.4f : 1f, 0.02f, shade: surface == "grass" ? 0.7f : 0.8f);
        AddChild(body);
        return body;
    }

    // From one corner to the other
    private void Block(float x0, float x1, float y0, float y1, float z0, float z1, Color color, string surface = "stone")
        => Box(new((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f), new(x1 - x0, y1 - y0, z1 - z0), color, surface);

    private void Lamp(Vector3 at, float range = 11f, float energy = 2.2f)
    {
        AddChild(new OmniLight3D { Position = at, OmniRange = range, LightColor = Lamplight, LightEnergy = energy });
        AddChild(new MeshInstance3D { Position = at, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Mesh = new BoxMesh { Size = new(0.22f, 0.3f, 0.22f), Material = CombatFx.Glow(Lamplight) } });
    }

    private void Hear()
    {
        void Place(string name, float from, float to, float wide, Func<AreaSound.SoundPlace> sounds) => AddChild(new AreaSound.SoundArea { Name = name, Position = new(0f, 0f, (from + to) * 0.5f), Size = new(wide, 40f, to - from), Below = 20f, Sounds = sounds });
        Place("StreetSound", -20f, Doorway, 50f, () => SoundPlaces.NightMarket);
        Place("TavernSound", Doorway, YardDoor, 40f, () => Now <= Beat.Tavern ? SoundPlaces.Tavern : SoundPlaces.TavernHushed);
        Place("YardSound", YardDoor, 150f, 50f, () => SoundPlaces.BackYard);
        Place("RuinsSound", 150f, 300f, 120f, () => SoundPlaces.Ruins);
    }

    private void Street()
    {
        Block(-45f, 45f, -1f, 0f, -20f, 145f, Cobble);
        Block(-15f, 15f, 0f, 6f, -5f, -4f, Stone);
        AddChild(new TownArea { Name = "TownArea", Position = new(0f, 0f, 47f), Size = new(30f, 20f, 106f), Peaceful = () => Now == Beat.Street });       // the tavern is for fighting
        Color[] walls = [Plaster, new(0.42f, 0.33f, 0.27f), new(0.36f, 0.38f, 0.4f)];
        for (int i = 0; i < 6; i++)
            foreach (float side in new[] { -1f, 1f })
            {
                float z = -4f + i * 11f, high = 5f + (i * 7 + (side > 0f ? 3 : 0)) % 4;
                Box(new(side * 11f, high / 2f, z + 5.5f), new(8f, high, side > 0f || i != 3 ? 11f : 10.6f), walls[(i + (side > 0f ? 1 : 0)) % 3]);
                Box(new(side * 11f, high + 0.3f, z + 5.5f), new(8.8f, 0.6f, 11f), Plank, "wood");
                Box(new(side * 6.96f, 1.1f, z + 3f), new(0.12f, 2.2f, 1.2f), Plank, "wood");
            }
        for (int i = 0; i < 5; i++) Lamp(new(i % 2 == 0 ? 6.4f : -6.4f, 3.2f, 3f + i * 13f));
        // Other stalls, and people on their way between them
        Color[] cloth = [new(0.2f, 0.35f, 0.5f), new(0.55f, 0.45f, 0.15f), new(0.25f, 0.42f, 0.25f)];
        foreach (var (x, z, i) in new[] { (5.2f, 9f, 0), (-5.2f, 15f, 1), (5.2f, 24f, 2), (5.2f, 45f, 1) }) Booth(new(x, 0f, z), cloth[i]);
        Color[] shirts = [new(0.35f, 0.4f, 0.3f), new(0.55f, 0.5f, 0.42f), new(0.3f, 0.33f, 0.42f), new(0.45f, 0.25f, 0.2f)];
        AddChild(new BlobShadows { Name = "Blobs" });
        for (int i = 0; i < 12; i++)
        {
            float x = -3.6f + i * 7 % 12 * 0.62f, z = 6f + i * 4f, far = i % 2 == 0 ? 13f : -13f;
            Vector3 from = new(x, 0f, z);
            AddChild(new Townsfolk { Shirt = shirts[i % 4], Position = from, To = new Vector3(x + (i % 3 - 1) * 0.8f, 0f, Mathf.Clamp(z + far, 1f, 58f)), Avoid = () => Player.GlobalPosition });
        }
        _talker = new Townsfolk { Called = "Market gossip", Shirt = shirts[1], Position = new(2.6f, 0f, 11f), Rotation = new(0f, 0.4f, 0f) };
        AddChild(_talker);
        _talker.AddChild(new Interactable { Prompt = () => "Talk", Enabled = () => Now == Beat.Street, Act = () => Say("gossip", null, ("patron", _talker)) });
    }

    private void Booth(Vector3 at, Color cloth)
    {
        float side = Mathf.Sign(at.X);
        Box(at + Vector3.Up * 0.45f, new(1f, 0.9f, 3.6f), Plank, "wood");
        foreach (float z in new[] { -1.8f, 1.8f }) Box(at + new Vector3(-side * 0.6f, 1.25f, z), new(0.1f, 2.5f, 0.1f), Plank, "wood");
        AddChild(new MeshInstance3D { Position = at + new Vector3(side * 0.2f, 2.6f, 0f), Rotation = new(0f, 0f, side * 0.2f), Mesh = new BoxMesh { Size = new(2.2f, 0.08f, 4.2f), Material = TavernCampaign.Paint(cloth) } });
        if (at.X > 0f || Mathf.Abs(at.Z - 34f) > 1f) AddChild(new Townsfolk { Called = "Stallholder", Position = at + new Vector3(side * 1.1f, 0f, 0f), Rotation = new(0f, side * Mathf.Pi / 2f, 0f) });
    }

    // The seven lie on the counter side by side
    public const float Apart = 0.56f;
    public static float Along(int ware) => (ware - (Wares.Length - 1) * 0.5f) * Apart;
    private void Stall()
    {
        Vector3 at = new(-5.2f, 0f, 34f);
        Booth(at, new(0.6f, 0.1f, 0.08f));
        Lamp(at + new Vector3(0.3f, 2.3f, 0f), 7f, 1.8f);
        _seller = new Townsfolk { Name = "Shopkeeper", Called = "Weapon seller", Shirt = new(0.55f, 0.15f, 0.12f), Position = at + new Vector3(-1.1f, 0f, 0f), Rotation = new(0f, -Mathf.Pi / 2f, 0f) };
        AddChild(_seller);
        _seller.AddChild(new Interactable { Name = "Seller", Range = 3f, Prompt = () => "Buy a weapon", Enabled = Shopping, Act = AskTheSeller });
        for (int i = 0; i < Wares.Length; i++)
        {
            var ware = Wares[i];
            Vector3 spot = at + new Vector3(0f, 0.95f, Along(i));
            var models = Models(ware.Cue);
            _goods[ware.Cue] = (GlobalPosition + spot, models);
            foreach (var model in models)
            {
                AddChild(model);
                model.Position += spot;
                if (ware.Cue is "gauntlets" or "boots") continue;
                model.Rotation = new(0f, Mathf.Pi / 2f, Mathf.Pi / 2f);
                model.Scale = Vector3.One * (ware.Cue is "staff" or "spear" ? 0.62f : ware.Cue == "daggers" ? 1.5f : 1f);
            }
            AddChild(new Interactable { Name = "Ware_" + ware.Cue, Position = spot + Vector3.Right * 0.3f, AnchorHeight = 0.5f, Prompt = () => $"{ware.Name} ({ClassDefinition.LabelOf(ware.Class)})", Enabled = Shopping, Act = AskTheSeller });
        }
    }

    private static Node3D[] Models(string ware) => ware switch
    {
        "longsword" => [WeaponModels.Sword()],
        "daggers" => [Off(WeaponModels.Knife(), -0.12f), Off(WeaponModels.Knife(), 0.12f)],
        "staff" => [KitProps.Make(KitProp.Staff)],
        "spear" => [StaffArms.Model(StaffTip.Spear)],
        "gauntlets" => [Gloves(true)],
        "boots" => [Boots(true)],
        _ => [KitProps.Make(KitProp.Hatchet)],
    };
    // A pair side by side. On the counter the fingers and toes are to whoever buys; in the hands they lie along -Z like a blade, knuckles and shins up
    private static Node3D Gloves(bool counter) => Pair(right => PlateArmor.Gauntlet(right), right => right ? new(Vector3.Down, Vector3.Back, Vector3.Left) : new(Vector3.Up, Vector3.Back, Vector3.Right), 0.2f, counter ? -Mathf.Pi / 2f : 0f, 0.07f);
    private static Node3D Boots(bool counter) => counter ? Pair(PlateArmor.Boot, _ => Basis.Identity, 0.505f, Mathf.Pi / 2f, 0.085f) : Pair(PlateArmor.Boot, _ => new(Vector3.Left, Vector3.Back, Vector3.Up), 0.25f, 0f, 0.085f);
    private static Node3D Pair(Func<bool, Node3D> make, Func<bool, Basis> turn, float middle, float yaw, float aside)
    {
        var both = new Node3D { Rotation = new(0f, yaw, 0f) };
        foreach (bool right in new[] { false, true })
        {
            var one = make(right);
            one.Transform = new(turn(right), turn(right) * Vector3.Up * middle + Vector3.Right * (right ? -aside : aside));
            both.AddChild(one);
        }
        return both;
    }
    private static Node3D Off(Node3D model, float z) { model.Position = Vector3.Back * z; return model; }

    // The first two rooms of the tavern the Building module made: the taproom from the street, the back room through the opening
    // behind it, and the yard where its hall would be. Its markers say where the lights, tables and loose things go
    private void Tavern()
    {
        AddChild(_house = new Building { Name = "LastCoin", File = TavernCampaign.File, Rooms = new(0f, 38.1f) });
        const float floor = 0.5f;
        _house.Position = new Vector3(0f, 0.02f - floor, Doorway + 0.08f) - _house.Data.Settled.Origin;
        Vector3 Spot(BuildingMarker mark) => _house.Position + mark.Position;
        IEnumerable<Vector3> Marks(string kind) => _house.Data.Markers.Where(m => m.Kind == kind).Select(Spot);

        foreach (var lamp in _house.Data.Markers.Where(m => m.Kind == "light"))
            AddChild(new OmniLight3D { Position = Spot(lamp) + Vector3.Up * 3.4f, OmniRange = lamp.Number("range", 9f), LightColor = Lamplight, LightEnergy = 2.2f });
        AddChild(_front = new CampaignDoor { Name = "FrontDoor", Position = new(0f, 0f, Doorway + 0.08f) });
        AddChild(_back = new CampaignDoor { Name = "YardDoor", Position = new(0f, 0f, YardDoor + 0.08f) });
        _front.Open = true;
        // The back room's, open until someone runs through it for help. Then it is the player's to open, and so is the yard's after that
        AddChild(_inner = new CampaignDoor { Name = "BackRoomDoor", Position = new(0f, 0f, Hall) });
        _inner.Open = true;
        _inner.AddChild(new Interactable { Name = "OpenBackRoom", Called = "The back room door", Position = new(0f, 0f, -0.6f), Range = 2.6f, Prompt = () => "Open the door", Enabled = () => Now == Beat.Mend && Shot is not { Over: false }, Act = SecondWave });
        _back.AddChild(new Interactable { Name = "OpenYard", Called = "The yard door", Position = new(0f, 0f, -0.6f), Range = 2.6f, Prompt = () => "Open the door", Enabled = () => Now == Beat.Rest, Act = EnterBoss });
        Box(new(0f, 3.4f, Doorway - 0.08f), new(3.6f, 0.8f, 0.1f), new(0.28f, 0.17f, 0.09f), "wood");
        AddChild(new Label3D { Position = new(0f, 3.4f, Doorway - 0.15f), Rotation = new(0f, Mathf.Pi, 0f), Text = "The Last Coin", PixelSize = 0.006f, FontSize = 72, OutlineSize = 10, Modulate = new(1f, 0.85f, 0.5f) });

        // Whoever would rather not get involved is behind the bar and beyond it
        _barkeeper = new Townsfolk { Name = "Barkeeper", Called = "Barkeeper", Shirt = new(0.5f, 0.48f, 0.4f), Position = new(-6.6f, 0f, Bar.Z), Rotation = new(0f, -Mathf.Pi / 2f, 0f) };
        AddChild(_barkeeper);
        AddChild(new Interactable { Name = "Bar", Called = "The bar", Position = Bar, Range = 2.6f, Prompt = () => "Ask for the Dealmaker", Enabled = () => Now == Beat.Tavern && _wait < 0f, Act = AskAtTheBar });
        foreach (var (x, z, yaw) in new[] { (-6.6f, 68f, -1.6f), (-6.6f, 73.4f, -1.4f), (5.4f, 79f, 0.7f) })
        {
            var patron = new Townsfolk { Shirt = new(0.4f, 0.42f, 0.34f), Position = new(x, 0f, z), Rotation = new(0f, yaw, 0f) };
            AddChild(patron);
            _patrons.Add(patron);
        }

        // The island teacher at her corner table (Languages: elven, which is a
        // skill of the tree and written on the stone before the temple, and
        // Japanese lessons, just for fun).
        // She is only made when the system is on, and she keeps out of the brawl.
        var languageMode = LanguageCornerRules.Mode(SystemRegistry.IsOn("languages"), LanguageCornerRules.ModeSetting);
        if (languageMode != LanguageMode.Off)
        {
            var corner = new Vector3(6.6f, 0f, 66.2f);
            Things.Add(PropKind.Table, GlobalPosition + corner);
            Things.Add(PropKind.Chair, GlobalPosition + corner + new Vector3(0.9f, 0f, 0.4f), -Mathf.Pi / 2f);
            Things.Add(PropKind.Bottle, GlobalPosition + corner + new Vector3(-0.25f, PropKind.Table.Mesh.GetAabb().Size.Y + 0.02f, 0.2f));
            AddChild(new MeshInstance3D
            {
                Name = "TeacherNotebook",
                Position = corner + new Vector3(0.1f, PropKind.Table.Mesh.GetAabb().Size.Y + 0.03f, -0.15f),
                Rotation = new(0f, 0.5f, 0f),
                Mesh = new BoxMesh { Size = new(0.42f, 0.03f, 0.3f), Material = TavernCampaign.Paint(new(0.93f, 0.9f, 0.8f)) },
            });
            Teacher = new Townsfolk
            {
                Name = "IslandTeacher", Called = "Island teacher",
                Shirt = new(0.12f, 0.45f, 0.42f), Pants = new(0.55f, 0.42f, 0.2f),
                Position = corner + new Vector3(1.15f, 0f, -0.3f), Rotation = new(0f, 2.2f, 0f),
            };
            AddChild(Teacher);
            Teacher.AddChild(new Interactable
            {
                Name = "TeacherTalk", Range = 2.8f,
                Prompt = () => languageMode switch
                {
                    LanguageMode.InWorld => "Talk in elven",
                    LanguageMode.Study => "Japanese lesson",
                    _ => "Talk — Chat / Lesson",
                },
                Enabled = () => Now is Beat.Street or Beat.Tavern && !Dialogue.IsActive
                    && (LanguagePanel == null || !IsInstanceValid(LanguagePanel) || !LanguagePanel.IsOpen),
                Act = () =>
                {
                    Teacher.Face(Player.GlobalPosition);
                    LanguagePanel = LanguageCornerPanel.Open(this, languageMode, Player, Teacher);
                },
            });
        }

        float top = PropKind.Table.Mesh.GetAabb().Size.Y;
        foreach (var at in Marks("table"))
        {
            Things.Add(PropKind.Table, GlobalPosition + at);
            Things.Add(PropKind.Chair, GlobalPosition + at + new Vector3(-0.4f, 0f, 1f), Mathf.Pi);
            Things.Add(PropKind.Stool, GlobalPosition + at + new Vector3(0.4f, 0f, -1f));
            Things.Add(PropKind.Bottle, GlobalPosition + at + new Vector3(0.3f, top + 0.02f, 0f));
        }
        foreach (var at in Marks("bar")) Things.Add(PropKind.Bottle, GlobalPosition + at + Vector3.Up * 0.02f);
        PropKind[] loose = [PropKind.Stool, PropKind.Crate, PropKind.Bottle, PropKind.Barrel, PropKind.Chair, PropKind.Box];
        foreach (var (at, i) in Marks("prop").Select((at, i) => (at, i))) Things.Add(loose[i % loose.Length], GlobalPosition + at, i * 0.7f);
    }

    private static readonly Vector3 Bar = new(-5.25f, 0f, 70.6f), AtTheBar = new(-2.5f, 0.1f, 70.6f);

    private static readonly Vector3 YardMiddle = new(0f, 0f, 114f);

    private void Yard()
    {
        foreach (float x in new[] { -12.2f, 12.2f }) Box(new(x, 2f, 114f), new(0.4f, 4f, 28f), Stone);
        Block(-12f, -10f, 0f, 4f, 99.9f, 100.2f, Stone);
        Block(10f, 12f, 0f, 4f, 99.9f, 100.2f, Stone);
        Block(-12.4f, 12.4f, 0f, 4f, 128f, 128.4f, Stone);
        foreach (var (x, z) in new[] { (-10.5f, 106f), (10.5f, 106f), (-10.5f, 123f), (10.5f, 123f) }) Lamp(new(x, 3f, z), 13f, 2.4f);
        foreach (var (x, z) in new[] { (-5.5f, 122f), (5.5f, 122f), (-6.5f, 115f), (6.5f, 115f), (-4f, 122f), (4f, 122f) }) Things.Add(Post, GlobalPosition + new Vector3(x, 0f, z));
    }

    // Limb by limb up the first wall, over the gap in the colonnade, up the second or the quick way beside it, over the broken bridge, and the stairs
    private void TempleRuins()
    {
        var place = new Node3D { Name = "Ruins" };
        AddChild(place);
        _ruin = new CaveKit(place, -0.9f, 11).Overgrown();
        Color grass = new(0.27f, 0.33f, 0.2f);
        Block(-10f, 40f, -1f, 0f, 195f, 300f, grass, "grass");
        Block(-40f, -10f, -1f, 0f, 211f, 300f, grass, "grass");             // round the pool
        Block(-40f, -30f, -1f, 0f, 195f, 211f, grass, "grass");
        Block(-30f, -10f, -1f, 0f, 195f, 197f, grass, "grass");
        Block(-30f, -10f, -1.4f, -0.8f, 197f, 211f, grass, "grass");
        Block(-11.2f, -10f, -0.8f, -0.4f, 197f, 211f, Old);                 // a step to wade out by
        AddChild(new ClimbingWall { Name = "FirstWall", Position = new(0f, 0f, 214f), Rotation = new(0f, Mathf.Pi, 0f), Map = FirstWall, Worn = true });
        foreach (float side in new[] { -1f, 1f }) Box(new(side * 7f, 2.9f, 214.8f), new(4f, 5.8f, 1.6f), Old);
        Block(-9f, 9f, 0f, 5.5f, 215.6f, 223f, Old);
        Block(-9f, 9f, 0f, 5.5f, 226.5f, 234.6f, Old);
        Block(5.6f, 6.6f, 5.2f, 5.5f, 223f, 226.5f, Plank, "wood");       // round the gap
        AddChild(new ClimbingWall { Name = "SecondWall", Position = new(-2f, 5.5f, TerraceBack), Rotation = new(0f, Mathf.Pi, 0f), Thickness = 0.5f, Map = SecondWall, Worn = true });
        Block(3f, 9f, 5.5f, 8.9f, 230f, 234.6f, Stone);                    // for whoever can run up it
        Block(-9f, 9f, 5.5f, 11f, 234.6f, 241f, Old);
        Block(-2f, 2f, 10.6f, 11f, 241f, 242.3f, Stone);
        Block(-2f, 2f, 10.6f, 11f, 245.9f, 247f, Stone);
        Block(-8f, -4.5f, 0f, 9.4f, 241f, 247f, Old);                      // down and up again instead
        Block(-8f, -4.5f, 9.4f, 10.2f, 245.6f, 247f, Old);
        Block(-9f, 9f, 0f, 11f, 247f, 270f, Old);
        for (int i = 0; i < 8; i++) Block(-3f, 3f, 11f, 11.2f + i * 0.2f, 252f + i * 0.5f, 256f, Stone);
        Block(-9f, 9f, 11f, 12.6f, 256f, 270f, Old);
        foreach (var (x, y, z, high) in new[] { (-8f, 5.5f, 222f, 5f), (8f, 5.5f, 222f, 2.2f), (-8f, 5.5f, 227.5f, 5f), (8f, 5.5f, 227.5f, 5f), (-8f, 11f, 240f, 4f), (8f, 11f, 240f, 5f), (-7f, 12.6f, 258f, 5.5f), (7f, 12.6f, 258f, 5.5f) })
            Box(new(x, y + high / 2f, z), new(1f, high, 1f), Stone);
        foreach (float side in new[] { -1f, 1f }) Box(new(side * 5f, 15.6f, 265f), new(7f, 6f, 1f), Stone);
        Box(new(0f, 18f, 265f), new(17f, 1.4f, 1.6f), Stone);
        AddChild(new MeshInstance3D { Position = new(0f, 15f, 265.4f), Mesh = new BoxMesh { Size = new(3f, 4.8f, 0.1f), Material = CombatFx.Matt(Colors.Black) } });
        AddChild(new OmniLight3D { Position = new(0f, 14.5f, 262.5f), OmniRange = 9f, LightColor = new(0.45f, 0.85f, 0.8f), LightEnergy = 2.5f });

        // The dog's own way up beside each wall
        foreach (var (foot, top) in Burrows)
        {
            foreach (var hole in new[] { foot + Vector3.Back * 0.75f, top + Vector3.Back * 0.35f })
                AddChild(new MeshInstance3D { Position = hole + Vector3.Up * 0.4f, Mesh = new BoxMesh { Size = new(0.75f, 0.8f, 0.3f), Material = CombatFx.Matt(Colors.Black) } });
            Box(top + new Vector3(0f, 0.45f, 0.75f), new(1.2f, 0.95f, 0.5f), Old);
        }
        foreach (var at in new Vector3[] { new(-8.3f, 5.5f, 216.4f), new(8.2f, 11f, 251f) })
        {
            var bag = GD.Load<PackedScene>("res://demo/chapter1/props/floor2-gold-small.glb").Instantiate<Node3D>();
            (bag.Position, bag.Scale) = (at, Vector3.One * 0.5f);
            AddChild(bag);
            _purses.Add((at, bag));
        }
        _route = ClimbRoute();
        Overgrow(_ruin);
        _ruin.Finish();
        (_rubble, _ruin) = (_ruin.Masonry, null);

        Shortcut("rope", new(-7.8f, 5.5f, 231.6f), "Climb the rope", new(-7.8f, 11.05f, 236f), "Rope climb");
        Shortcut("grapple", new(4f, 11f, 240f), "Swing across on the grapple", new(4f, 11.05f, 248.5f), "Grapple swing");
        AddChild(new MeshInstance3D { Position = new(-7.8f, 8.2f, 234.5f), Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.04f, Height = 5.4f, Material = CombatFx.Matt(new(0.7f, 0.58f, 0.35f)) } });
    }

    // ---------- the climb: holds, the ledge that goes, and the way through for whoever comes along ----------
    // Easy on the left, thin ledges in the middle, poor holds on the right
    private static readonly string[] FirstWall =
    [
        "OOOOOOO-------...oo.oo",
        "OOOOOOO--------.o.oo.o",
        "=======--.------oo.oo.",
        "OOOOOOO-------...oo..o",
        "OOOOOOO-------..======",
        "=======--..----.o.oo.o",
        "OOOOOOO-------...oo.oo",
        "OOOOOOO--------.oo.oo.",
        "=======---.-----.oo..o",
        "OOOOOOO-------..o.oo.o",
        "OOOOOOO-------..oo.oo.",
        "=======--------.oo.ooo",
    ];
    private static readonly string[] SecondWall =
    [
        "OOOOOOO-------..oo.ooo",
        "OOOOOOO--------.oo.oo.",
        "=======--.-----..oo.oo",
        "OOOOOOO-------..======",
        "OOOOOOO-------..oo.oo.",
        "=======--..----.o.oo.o",
        "OOOOOOO-------..oo.oo.",
        "OOOOOOO--------..oo.oo",
        "=======---.-----======",
        "OOOOOOO-------..oo.ooo",
        "OOOOOOO-------..o.oo.o",
        "=======--------.oo.oo.",
    ];
    // The wall in front of it, up to the ledge
    private static readonly string[] LowWall =
    [
        "======================",
        "OOOOOOO-------..oo.ooo",
        "OOOOOOO--------.oo.oo.",
        "=======--------.oo.ooo",
        "OOOOOOO-------..oo.ooo",
    ];
    private const float TerraceFront = 233f, TerraceBack = 234.1f, TerraceTop = 8.2f, Holds = 1.3f;     // seconds the ledge lasts
    private static readonly (Vector3 Foot, Vector3 Top)[] Burrows = [(new(6.6f, 0f, 213.2f), new(6.6f, 5.5f, 216.8f)), (new(-8.4f, 5.5f, 233.7f), new(-8.4f, 11f, 235.8f))];

    private void Terrace() => AddChild(_terrace = new ClimbingWall
        { Name = "Terrace", Position = new(-2f, 5.5f, TerraceFront), Rotation = new(0f, Mathf.Pi, 0f), Size = new(10f, TerraceTop - 5.5f), Thickness = TerraceBack - TerraceFront, Map = LowWall, Worn = true });

    private Route ClimbRoute()
    {
        var route = new Route();
        int At(float x, float y, float z) => route.Stop(GlobalPosition + new Vector3(x, y, z));
        int start = At(0f, 0f, 206f), foot = At(-1.5f, 0f, 213f), top = At(-1.5f, 5.5f, 216f), gap = At(-1f, 5.5f, 222.5f), over = At(-1f, 5.5f, 227.4f),
            wall = At(-2.5f, 5.5f, 231.9f), bare = At(-2.5f, 5.5f, 233.1f), high = At(-2.5f, 11f, 235.6f), bridge = At(0f, 11f, 241.6f), far = At(0f, 11f, 246.6f), steps = At(0f, 11f, 250.5f), door = At(0f, 12.6f, 257.5f), way = At(0f, 12.6f, 261.6f);
        route.Join(start, foot);
        route.Join(foot, top, RouteMove.Climb, false);
        route.Join(top, gap);
        route.Join(gap, over, RouteMove.Jump);
        route.Join(over, wall);
        route.Join(wall, bare, open: () => Collapsed);
        route.Join(bare, high, RouteMove.Climb, false);
        route.Join(high, bridge);
        route.Join(bridge, far, RouteMove.Jump);
        foreach (var (a, b) in new[] { (far, steps), (steps, door), (door, way) }) route.Join(a, b);
        int[] low = [start, wall], up = [top, high];
        for (int i = 0; i < 2; i++)
        {
            int hole = route.Stop(GlobalPosition + Burrows[i].Foot), out_ = route.Stop(GlobalPosition + Burrows[i].Top);
            route.Join(low[i], hole);
            route.Join(hole, out_, RouteMove.Burrow);
            route.Join(out_, up[i]);
        }
        return route;
    }

    // Stand on it or hang from it and it cracks, then falls, and the wall behind it is the way up
    private void Crumble(float dt)
    {
        if (_terrace == null) return;
        bool on = At.Y > TerraceTop - (Player.Motor.IsOnLedge ? 2.2f : 0.3f) && At.Y < TerraceTop + 0.5f && At.Z > TerraceFront - 0.6f && At.Z < TerraceBack && At.X is > -7.2f and < 3.2f && (Player.IsOnFloor() || Player.Motor.IsOnLedge || Player.Motor.IsMantling);
        if (_crack < 0f)
        {
            if (!on) return;
            _crack = 0f;
            Chapter.Company?.Shout("collapse", "It's going! Climb! Climb!");
            Player.HitSounds.Play("slam", GlobalPosition + new Vector3(-2f, TerraceTop, TerraceFront), 4f, 0.6f);
        }
        float was = _crack;
        _crack += dt;
        for (float t = 0f; t < Holds; t += 0.3f) if (was <= t && _crack > t)
        {
            Player.Camera.Knock(0.5f + t * 0.3f);
            CombatFx.Burst(this, GlobalPosition + new Vector3(-2f + (t * 10f % 7f) - 3f, TerraceTop - 0.1f, TerraceFront), CombatFx.Stone, 26, 2.5f, 0.1f);
        }
        if (_crack < Holds) return;
        _terrace.QueueFree();
        _terrace = null;
        Player.Camera.Knock(1.2f);
        Player.HitSounds.Play("body_fall", GlobalPosition + new Vector3(-2f, 5.5f, TerraceFront), 6f, 0.5f);
        for (int i = 0; i < 12; i++)
        {
            float x = -6.4f + i % 6 * 1.75f, y = i < 6 ? 7.6f : 6.3f, side = 0.8f + i % 3 * 0.25f;
            var chunk = new MeshInstance3D { Position = new(x, y, TerraceFront + 0.5f), Mesh = new BoxMesh { Size = new(1.5f, side, 0.9f), Material = _rubble } };
            AddChild(chunk);
            var fall = CreateTween().SetParallel();
            fall.TweenProperty(chunk, "position", new Vector3(x, 5.1f, TerraceFront - 0.6f - i % 4 * 0.5f), 0.55f + i % 3 * 0.1f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            fall.TweenProperty(chunk, "rotation", new Vector3(-1.2f - i % 3 * 0.5f, i * 0.7f, 0.4f), 0.6f);
            fall.Chain().TweenProperty(chunk, "scale", Vector3.One * 0.01f, 0.5f).SetDelay(1.6f);
            fall.Chain().TweenCallback(Callable.From(chunk.QueueFree));
        }
    }

    // From the top of the ruin down to whoever is about to climb it
    private void Arrive() => Shot = CameraShot.Play(Player, this, 6f, Hint,
        (GlobalPosition + new Vector3(9f, 17.5f, 238f), GlobalPosition + new Vector3(0f, 14.5f, 264f)),
        (GlobalPosition + new Vector3(17f, 12f, 216f), GlobalPosition + new Vector3(0f, 9f, 240f)),
        (GlobalPosition + new Vector3(4f, 2.4f, 199f), GlobalPosition + new Vector3(0f, 3f, 214f)));

    // What the haggle got you pays off on the same button as everything else
    private void Shortcut(string item, Vector3 at, string prompt, Vector3 to, string done) => AddChild(new Interactable
    {
        Name = "Use_" + item, Position = at, Prompt = () => prompt, Enabled = () => Now == Beat.Climb && _loan.Contains(item),
        Act = () => { Player.GoTo(GlobalPosition + to, Mathf.Pi, Player.Motor.Row.Rating); _screen.Say(done, ""); },
    });

    // ---------- the beats ----------
    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        MistLook();
        if (Now == Beat.Done) return;
        if (Now != Beat.Leaving && Mathf.Abs(At.X) > 90f) { Leave(); return; }       // gone elsewhere from the pause menu
        Things.On = Player.PropSpots?.On ?? true;
        _screen.Visible = !Dialogue.IsActive && Taking == null;     // a talk has the screen to itself

        if (!Self.IsAlive) { if (!_out) { _out = true; Falls++; _screen.Say("You are down", ""); } }
        else if (_out) { _out = false; Retry(); }

        bool due = _wait >= 0f && (_wait -= dt) < 0f;
        switch (Now)
        {
            case Beat.Tavern:
                if (Threatened) StartBrawl();
                else if (due) StartBrawl();
                break;
            case Beat.WaveOne:
                Hunt(dt);
                Task($"First wave, {Left} left. {{shared_lock}} locks on. {Player.LearnedTip() ?? (Player.Classes.Shares ? Player.SharedTip() : Bought.Tip(Player.Classes))}");
                if (Left == 0) CallForHelp();
                break;
            case Beat.Call:
                Flee(dt);
                break;
            case Beat.Mend:
                Task("He went for help. See to your wounds ({heal}, or Treat wounds in the pause menu), then open the back room door");
                break;
            case Beat.Rest:
                Task("See to your wounds ({heal}). The yard door is yours to open");
                break;
            case Beat.WaveTwo:
                Hunt(dt);
                Task($"Second wave, {Left} left. Use the furniture: {{interact}} picks up what glows");
                if (Left == 0) { Now = Beat.Rest; Player.Checkpoint(Player.GlobalPosition, Player.Rotation.Y); }
                break;
            case Beat.Boss:
                Hunt(dt);
                _screen.Boss(BossName, Boss.Combatant.Health / Boss.Combatant.MaxHealth);
                if (!Fights(Boss)) BossBeaten();
                break;
            case Beat.Offer when _dealmaker.Arrived && _wait < 0f && !Dialogue.IsActive && Self.IsAlive:
                _dealmaker.Face(Player.GlobalPosition);
                Say("offer", () => { Now = Beat.Haggle; Task("Agree what he lends you"); Chapter.BeginHaggle(); }, ("dealmaker", _dealmaker));
                break;
            case Beat.Climb:
                Climb(dt);
                break;
        }
    }

    private void Say(string cue, Action then, params (string Name, Node3D Who)[] people) => Dialogue.Talk(Talks, cue, Talk, then, people);

    // ---------- the shop ----------
    private bool Shopping() => Now == Beat.Street && Bought == null && !Dialogue.IsActive;

    // One talk for the whole stall, whichever of them was reached for
    private void AskTheSeller() => Say("stall", () =>
    {
        if (Talk.HasFlag("bought") && Bought == null) Take(WareNamed(Talk.Picked));
    }, ("shopkeeper", _seller));

    public static Ware WareNamed(string cue) => Wares.FirstOrDefault(w => w.Cue == cue) ?? Wares[0];

    // Off the counter and into the hands, and then it is what they fight with
    private void Take(Ware ware)
    {
        Bought = ware;
        foreach (var model in _goods[ware.Cue].Models) model.Visible = false;
        Vector3 counter = GlobalPosition + new Vector3(-4.82f, 0.95f, Mathf.Clamp(At.Z, 32.6f, 35.4f));
        Player.GoTo(counter with { X = GlobalPosition.X - 4.3f, Y = GlobalPosition.Y + 0.02f }, Mathf.Pi / 2f, Player.Motor.Row.Rating);
        var held = ware.Cue switch { "gauntlets" => [Gloves(false)], "boots" => [Boots(false)], _ => Models(ware.Cue) };
        HandOver.Piece[] pieces = ware.Cue switch
        {
            // The right hand on the grip and the flat of the blade on the left
            "longsword" => [new(held[0], 0.3f, -0.03f, -0.52f)],
            "daggers" => [new(held[0], 0.17f, 0f, null), new(held[1], -0.12f, null, 0f)],
            "axe" => [new(held[0], 0.2f, 0f, -0.3f)],
            "gauntlets" or "boots" => [new(held[0], 0f, 0.13f, -0.13f)],
            _ => [new(held[0], 0f, 0.24f, -0.24f)],
        };
        Taking = HandOver.Play(Player, this, counter, ware.Cue switch { "staff" or "spear" => 0.024f, "gauntlets" => 0.05f, "boots" => 0.07f, _ => 0.016f }, () => { Taking = null; Buy(ware); }, pieces);
    }

    // The weapon is the class
    private void Buy(Ware ware)
    {
        Talk.ClassName = ware.Class;
        Equip(Player, ware);
        _screen.Say(ClassDefinition.LabelOf(ware.Class), char.ToUpper(ware.Name[0]) + ware.Name[1..]);
        Now = Beat.Tavern;
        Player.Reach("weapon");
        Gather();
        Task($"Go into The Last Coin at the end of the street and ask at the bar. {(ware.Cue is "gauntlets" or "boots" ? "You wear it already, so there is nothing to draw" : "{shared_lock} held draws your weapon")}. The seller shows you the first of it, the rest is in the skill tree");
    }

    // What the shop's weapon makes of whoever has it, and nothing else to carry
    public static void Equip(DemoPlayer player, Ware ware)
    {
        player.LeaveYard();
        player.Story = true;
        player.Bare = false;
        player.UseClass(ware.Class);
        // The longsword goes by the same name as the usual blade, so the hand knows it. A sword is all it looks like so far
        player.Carry(ware.Cue == "longsword" ? new WeaponItem { Id = WeaponFamiliarity.Knife, Name = "Longsword", Slot = Weapon.Knife, Made = new MadeWeapon { Mesh = LooseWeapon.OneMesh(WeaponModels.Sword()), Swing = 34f, Stab = 40f, Throw = 30f, Reach = 1.5f } }
            : ware.Cue == "daggers" ? WeaponItem.Own(Weapon.Knife) : null);
        // And the same weapon to steer, on the draw button
        if (ware.Cue is "gauntlets" or "boots") player.CarrySteered();
        else player.CarrySteered(ware.Cue switch { "daggers" => WeaponFamiliarity.Daggers, "staff" => WeaponFamiliarity.Staff, "spear" => WeaponFamiliarity.Spear, "axe" => WeaponFamiliarity.Axe, _ => WeaponFamiliarity.Sword });
        if (ware.Cue == "spear") Tip(player.Classes.Kit, StaffTip.Spear);
        WearGear(player, ware.Cue);
        player.SetMeta("ware", ware.Cue);
        TakeUp(player);
    }

    // What is worn rather than carried. Steel on the forearms stops blades
    private static void WearGear(DemoPlayer player, string cue)
    {
        PlateArmor.TakeOff(player.Weapons.Skeleton, "Gauntlet_");
        PlateArmor.TakeOff(player.Weapons.Skeleton, "Boot_");
        player.Classes.Self.Bracers = cue == "gauntlets";
        if (cue == "gauntlets") PlateArmor.WearGauntlets(player.Weapons.Skeleton);
        if (cue == "boots") PlateArmor.WearBoots(player.Weapons.Skeleton);
    }

    private static void Tip(ClassKit kit, StaffTip tip)
    {
        foreach (var one in kit is MixKit mix ? mix.Kits : [kit]) if (one is IStaffUser { Staff: { } staff }) staff.Tip = tip;
    }

    // Coming to again leaves the axe on the floor
    public static void TakeUp(DemoPlayer player)
    {
        if (!player.HasMeta("ware") || player.GetMeta("ware").AsString() != "axe" || player.PropHands.Held != null) return;
        var axe = player.GetParent().GetNodeOrNull<Prop>("BoughtAxe");
        if (axe == null) player.GetParent().AddChild(axe = new Prop { Name = "BoughtAxe", Kind = LooseWeapon.Hatchet });
        axe.GlobalPosition = player.GlobalPosition + Vector3.Up;
        player.PropHands.TakeContext(axe);
    }

    private void Arm() => TakeUp(Player);

    // Two of the Dealmaker's boys at the tables, waiting for the wrong question. One of them does the fighting, the other watches
    private void Gather()
    {
        (_bystander.Attack, _bystander.Chase, _bystander.Sight) = (false, false, 0f);
        Add("Brawler", new(2.6f, 0.05f, 68.6f), new EnemySquad(_thugs) { Spares = Player.OffLimits }, Mathf.Pi / 2f);
        Runner = Add("Brawler", new(1.6f, 0.05f, 77.6f), new EnemySquad(_bystander) { Spares = Player.OffLimits }, 0f);
        _inner.Open = true;
    }

    private bool Threatened => _foes.Any(f => f.Combatant.Health < f.Combatant.MaxHealth);

    private void AskAtTheBar()
    {
        Player.Checkpoint(GlobalPosition + AtTheBar, -Mathf.Pi / 2f);
        var thug = _foes.Where(Fights).MinBy(f => f.GlobalPosition.DistanceSquaredTo(Player.GlobalPosition));
        Say("bar", () => _wait = 0.4f, ("barkeeper", _barkeeper), ("patron", _patrons.FirstOrDefault()), ("thug", thug));
    }

    private void StartBrawl()
    {
        _wait = -1f;
        Now = Beat.WaveOne;
        _front.Open = false;
        Player.Checkpoint(GlobalPosition + AtTheBar, -Mathf.Pi / 2f);
        Rouse();
        // Three bandages for the evening, to wind on by hand between the fights
        (Player.Kits.Most, Player.Kits.Count) = (Math.Max(Player.Kits.Most, Bandages), Math.Max(Player.Kits.Count, Bandages));
        _screen.Say("\"Here's fine.\"", "");
    }

    private void Rouse() => (_thugs.Attack, _thugs.Chase, _thugs.Mind, _thugs.Sight) = (true, true, true, 40f);

    // The one who only watched runs for the back room and shuts the door behind him, with the camera on him. If he was beaten too, they heard it anyway
    public const float FleeFor = 5f;
    public const int Bandages = 3;
    private void CallForHelp()
    {
        (Now, _flee) = (Beat.Call, 0f);
        Task("");
        if (Runner == null || !Fights(Runner)) { Runner = null; return; }
        Runner.Combatant.Invulnerable = FleeFor + 1f;
        Runner.RunsTo = GlobalPosition + Beyond;
        _screen.Say("\"Boys! Back here!\"", "");
        var runner = Runner;
        Shot = CameraShot.Follow(Player, this, _ => (GlobalPosition + new Vector3(3.4f, 2.3f, Hall - 7.5f), IsInstanceValid(runner) ? runner.GlobalPosition + Vector3.Up * 1.2f : GlobalPosition + Beyond), null);
    }

    private static readonly Vector3 Beyond = new(0f, 0.05f, Hall + 4f);

    private void Flee(float dt)
    {
        _flee += dt;
        bool through = Runner == null || Runner.GlobalPosition.Z - GlobalPosition.Z > Hall + 1.2f;
        if (_flee < FleeFor && !through && Shot is { Over: false }) return;
        if (Runner == null && _flee < 1.2f) return;
        Shot?.End();
        if (Runner != null) (Runner.RunsTo, Runner.GlobalPosition, Runner.Velocity) = (null, GlobalPosition + Beyond, Vector3.Zero);
        _inner.Open = false;
        Now = Beat.Mend;
        Player.Reach("brawl");
        Player.Checkpoint(Player.GlobalPosition, Player.Rotation.Y);
        if (Runner == null) _screen.Say("\"What's going on in there?\"", "Someone in the back room heard it");
    }

    // The door is the player's to open: the one who ran and the friend he fetched, who had time to put on a helmet and gauntlets
    private void SecondWave()
    {
        Now = Beat.WaveTwo;
        _wait = -1f;
        _inner.Open = true;
        if (Runner != null && !Fights(Runner)) Runner = null;
        var squad = new EnemySquad(_thugs) { Spares = Player.OffLimits };
        if (Runner != null) { _foes.Remove(Runner); Runner.QueueFree(); }
        Runner = null;
        Add("Brawler", Beyond + new Vector3(-0.9f, 0f, 0.6f), squad, Mathf.Pi);
        Armored = Add("Boxer", Beyond + new Vector3(0.9f, 0f, 1.4f), squad, Mathf.Pi);
        var skeleton = (Skeleton3D)Armored.FindChildren("*", "Skeleton3D", true, false)[0];
        var helmet = Armor.All.First(a => a.Id == "open_helmet");
        PlateArmor.Wear(skeleton, helmet);
        PlateArmor.WearGauntlets(skeleton);
        (Armored.Combatant.Worn, Armored.Combatant.Bracers) = ([helmet], true);
        Rouse();
    }

    public ClassEnemy Armored { get; private set; }

    private ClassEnemy Add(string kind, Vector3 at, EnemySquad squad, float yaw, float size = 1f, bool leader = false)
    {
        var foe = Player.MakeFoe(kind, GlobalPosition + at, squad, yaw, size, leader);
        _foes.Add(foe);
        return foe;
    }

    // Which room of the tavern someone is in: 0 the street, 1 the taproom, 2 the back room. Its side rooms are 3 and 4
    private int Room(Vector3 at) => at.Z < Doorway + 0.5f ? 0 : at.Z < Hall ? 1 : at.X < -10f ? 3 : at.X > 10f ? 4 : 2;

    // They know who they are after. From one room to another it is by way of the doorway, as they walk straight
    private void Hunt(float dt)
    {
        if ((_heed -= dt) > 0f || !Self.IsAlive) return;
        _heed = 0.5f;
        int there = Room(At);
        foreach (var foe in _foes)
        {
            if (!Fights(foe)) continue;
            int here = Room(foe.GlobalPosition - GlobalPosition);
            foe.RunsTo = Now != Beat.Boss && here != there ? GlobalPosition + Way(here, there) : null;
            if (here != there && Now != Beat.Boss) continue;
            if (!foe.Brain.Fighting) foe.Brain.Notice(Self);
        }
    }

    private static Vector3 Way(int from, int to)
    {
        const float den = 90.1f;
        if (from > 2) return new(from == 3 ? -8f : 8f, 0f, den);
        if (to > 2 && from == 2) return new(to == 3 ? -11f : 11f, 0f, den);
        int on = Math.Min(to, 2) > from ? 1 : -1;
        return new(0f, 0f, (Math.Max(from, from + on) == 1 ? Doorway : Hall) + on * 2f);
    }

    private void Dismiss()
    {
        foreach (var foe in _foes) if (IsInstanceValid(foe)) foe.QueueFree();
        _foes.Clear();
        Boss = null;
    }

    // ---------- the Dealbreaker ----------
    private void EnterBoss()
    {
        _wait = -1f;
        Player.Reach("wave");
        Now = Beat.BossEntry;
        Dismiss();
        (_front.Open, _back.Open) = (false, true);
        MakeBoss();
        (_breaker.Attack, _breaker.Chase) = (false, false);
        Player.Checkpoint(GlobalPosition + new Vector3(0f, 0.1f, YardDoor + 2.5f), Mathf.Pi);
        Player.GoTo(GlobalPosition + new Vector3(0f, 0.1f, YardDoor + 2.5f), Mathf.Pi, Player.Motor.Row.Rating);
        Task("");
        Player.ProcessMode = ProcessModeEnum.Disabled;
        // Up from the hammer to his face, then back over the player's shoulder
        AddChild(_film = new Camera3D { Fov = 50f });
        _film.MakeCurrent();
        Vector3 boss = Boss.GlobalPosition;
        Film(0f, boss);
        _cut = CreateTween();
        _cut.TweenMethod(Callable.From<float>(t => Film(t, boss)), 0f, 1f, 4.2f);
        _cut.TweenCallback(Callable.From(StartBoss));
        _screen.Say("\"You broke my boys.\"", "\"I break deals. And whoever brings them.\"");
        SpokenLines.Say(this, "dealbreaker", "You broke my boys.", "I break deals. And whoever brings them.");
    }

    private void Film(float t, Vector3 boss)
    {
        t = Mathf.SmoothStep(0f, 1f, t);
        _film.LookAtFromPosition(boss + new Vector3(Mathf.Lerp(3.2f, 0.6f, t), Mathf.Lerp(0.5f, 2.4f, t), Mathf.Lerp(-2.8f, -6.5f, t)), boss + Vector3.Up * Mathf.Lerp(1f, 1.7f, t));
    }

    // Any of the usual buttons goes on to the fight
    public override void _Input(InputEvent e)
    {
        if (Now != Beat.BossEntry || !(e.IsActionPressed("ui_accept") || e.IsActionPressed("interact"))) return;
        GetViewport().SetInputAsHandled();
        StartBoss();
    }

    private void MakeBoss()
    {
        Boss = Add("Staff Fighter", YardMiddle + new Vector3(0f, 0.05f, 3f), new EnemySquad(_breaker) { Spares = Player.OffLimits }, 0f, BossSize, true);
        CombatDummy.DressSoldier(Boss, new(0.42f, 0.44f, 0.5f), new(0.2f, 0.2f, 0.23f));
        Tip(Boss.Classes.Kit, StaffTip.Hammer);
        PlateArmor.Wear((Skeleton3D)Boss.FindChildren("*", "Skeleton3D", true, false)[0]);
        Boss.Striker.Thrown += Hammered;
    }

    private void StartBoss()
    {
        if (Now != Beat.BossEntry) return;
        _cut?.Kill();
        _film?.QueueFree();
        _film = null;
        Player.ProcessMode = ProcessModeEnum.Inherit;
        Player.Camera.Camera.MakeCurrent();
        Now = Beat.Boss;
        _back.Open = false;
        (_breaker.Attack, _breaker.Chase) = (true, true);
        Arm();
        _screen.Say(BossName, "");
        Task("Stand by a post when the hammer goes up, then get away. It sticks in the wood, and he is open");
    }

    // A blow of the hammer that comes down on a post breaks it, and leaves him pulling at it: the opening
    private void Hammered(Strike strike)
    {
        if (Boss == null || strike.Clip != "staff_smash") return;
        Vector3 at = Boss.GlobalPosition + Boss.Combatant.Facing * 1.9f;
        var post = Things.Standing.Where(p => p.Kind == Post).OrderBy(Flat).FirstOrDefault();
        if (post == null || Flat(post) > 1.5f) return;
        PostsBroken++;
        post.Shatter(Boss.Combatant.Facing * 5f + Vector3.Up * 2f, at + Vector3.Up);
        Player.HitSounds.Play("hammer_wood", at, 4f, 0.7f);
        Boss.Combatant.Unbalance(1000f, 2f);
        Boss.Combatant.StayStaggered(2.6f);
        _screen.Say("The hammer is stuck!", "");
        float Flat(Prop p) => ((p.GlobalPosition - at) with { Y = 0f }).Length();
    }

    private void BossBeaten()
    {
        Now = Beat.Offer;
        Player.Reach("dealbreaker");
        Player.Ambience.Sting(SoundPlaces.Victory);
        if (Boss.Combatant.IsAlive) Boss.Combatant.Yielded = ForGood;
        _screen.Boss(null, 0f);
        _back.Open = true;
        Task("Someone is clapping");
        _wait = 1f;
        Vector3 aside = At + new Vector3(At.X > 0f ? -1.8f : 1.8f, 0f, 0f);
        AddChild(_dealmaker = MakeDealmaker(new(0f, 0f, YardDoor - 1.5f), aside with { Y = 0f }));
    }

    public static Townsfolk MakeDealmaker(Vector3 at, Vector3? to = null)
        => new() { Name = "Dealmaker", Called = "The Dealmaker", Shirt = new(0.12f, 0.35f, 0.16f), Pants = new(0.08f, 0.08f, 0.1f), Position = at, To = to, Stays = true };

    // What he lends goes by how good the player is with people. They may push it once
    public void Bargain(int charisma, Chapter1Rules.Tier rate)
    {
        (Talk.Charisma, Talk.Rate, _agreed) = (charisma, (int)rate, -1);
        Say("loan", () => Chapter.Agree((Chapter1Rules.Tier)Mathf.Max(_agreed, 0)), ("dealmaker", _dealmaker));
    }

    // ---------- the way to the temple ----------
    public void ToTemple(string[] loan)
    {
        _loan = loan;
        Now = Beat.Leaving;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        Fade(() =>
        {
            Dismiss();
            Night(false);
            Player.PropHands.PutDown();
            Player.GetParent().GetNodeOrNull("BoughtAxe")?.Free();
            Player.Motor.LimbClimbing = true;
            Player.GoTo(GlobalPosition + Temple + Vector3.Up * 0.1f, Mathf.Pi, Player.Motor.Row.Rating);
            Player.Checkpoint(GlobalPosition + Temple + Vector3.Up * 0.1f, Mathf.Pi);
            (Now, Rest) = (Beat.Climb, 0);
            _screen.Say("", "The way in is at the top");
            Chapter.ShowMoves();
            var company = Chapter.Gather();
            company.Take(_route, () => GlobalPosition + Entrance, () => _purses.Select(p => GlobalPosition + p.At));
            company.Bring();
            company.Say("hello", "The Dealmaker sent me along. Says you can climb. Show me.");
            Arrive();
        });
    }

    private void Fade(Action dark)
    {
        var tween = CreateTween();
        tween.TweenProperty(_black, "modulate", Colors.White, Dark);
        tween.TweenCallback(Callable.From(dark));
        tween.TweenInterval(0.4f);
        tween.TweenProperty(_black, "modulate", Colors.Transparent, Dark);
    }

    private void Climb(float dt)
    {
        Crumble(dt);
        for (int i = _purses.Count - 1; i >= 0; i--)
        {
            if (At.DistanceTo(_purses[i].At) > 1.5f) continue;
            _purses[i].Bag.QueueFree();
            _purses.RemoveAt(i);
            Chapter.Find(25);
            _screen.Say("25 gold", "Somebody else's, once");
        }
        if (Player.IsOnFloor())
            for (int i = Ledges.Length - 1; i > Rest; i--)
                if (Mathf.Abs(At.Y - Ledges[i].Y) < 0.4f && At.Z > Ledges[i].Z - 3.4f) { Rest = i; Player.Checkpoint(GlobalPosition + Ledges[i] + Vector3.Up * 0.1f, Mathf.Pi); Hint(); Remark(); break; }
        // Off a ledge it is back to the last one, with everything still in the bag
        if (Rest > 0 && At.Y < Ledges[Rest].Y - Drop) { Falls++; Player.Respawn(); _screen.Say("", "Back on the last ledge"); }
        if (At.Z < Entrance.Z - 0.5f || At.Y < Entrance.Y - 0.5f) return;
        Now = Beat.Done;
        Task("");
        Fade(() => { Chapter.StartDungeon(); Player.Motor.LimbClimbing = _limbs; });
        GetTree().CreateTimer(Dark * 2f + 1f).Timeout += () => { if (IsInstanceValid(this)) QueueFree(); };
    }

    private void Remark()
    {
        if (Rest == 1) Chapter.Company?.Say("ledge1", "Long way down. Take a run at that gap.");
        else if (Rest == 2) Chapter.Company?.Say("ledge2", "I don't like the look of that ledge.");
        else if (Rest == 3) Chapter.Company?.Say("ledge3", "Remind me never to follow you anywhere. Bridge is out, too.");
        else if (Rest == 4) Chapter.Company?.Say("ledge4", "There's the door. After you.");
    }

    private void Hint() => Task(Rest switch
    {
        0 => "Climb. {jump} at the wall, then push where you want to go. Hold {limb_left_hand} or {limb_right_hand} to place a hand yourself. Broad mossy stones hold well, thin cracked edges tire you",
        1 => "Jump the gap at a run, or take the plank on the left",
        2 => "Climb the second wall, and don't rest on the ledge. If you can run up walls, the block on the left is quicker" + (_loan.Contains("rope") ? ". Your rope reaches on the right" : ""),
        3 => "Jump the broken bridge, or climb down on the right and up again" + (_loan.Contains("grapple") ? ". The grapple reaches from the left" : ""),
        _ => "Up the stairs and in",
    });

    // Down and up again: the fight starts over, not the whole evening
    private void Retry()
    {
        if (Now is Beat.WaveOne or Beat.Call) { Shot?.End(); Dismiss(); Things.Mend(); Gather(); Rouse(); Now = Beat.WaveOne; }
        else if (Now == Beat.WaveTwo) { Dismiss(); Things.Mend(); SecondWave(); }
        else if (Now == Beat.Boss) { Dismiss(); Things.Mend(); MakeBoss(); }
        if (Now != Beat.Climb) Arm();
    }

    private void Leave()
    {
        if (IsInstanceValid(Chapter)) Chapter.QueueFree();
        GetParent().RemoveChild(this);
        QueueFree();
    }

    // As in the tavern campaign, but darker
    private void Night(bool on)
    {
        if (on == _night || GetParent()?.GetNodeOrNull<WorldEnvironment>("WorldEnvironment") is not { } world || GetParent().GetNodeOrNull<DirectionalLight3D>("Sun") is not { } sun) return;
        _night = on;
        if (on)
        {
            (_day, _sun) = (world.Environment, sun.LightEnergy);
            var night = (Godot.Environment)_day.Duplicate();
            (night.BackgroundMode, night.BackgroundColor) = (Godot.Environment.BGMode.Color, new Color(0.035f, 0.045f, 0.09f));
            // The map's daylight haze would light up the sky again
            (night.AmbientLightSource, night.AmbientLightColor, night.AmbientLightEnergy) = (Godot.Environment.AmbientSource.Color, new Color(0.3f, 0.36f, 0.55f), 0.55f);
            (night.FogLightColor, night.FogLightEnergy) = (night.BackgroundColor, 1f);
            (world.Environment, sun.LightEnergy) = (night, 0.12f);
        }
        else (world.Environment, sun.LightEnergy) = (_day, _sun);
    }
}

using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;
using SceneTuning;

// Signs around the test map, one per feature. The pause menu sends the player to any of them,
// with the agility rating it is meant for.
public partial class TestStations : Node3D
{
    [Export] public DemoPlayer Player { get; set; }
    [Export] public CanvasLayer Hud { get; set; }

    public readonly record struct Station(string Title, string Hint, int Rating, Vector3 Position, float Yaw);

    public static readonly Station[] All =
    [
        new("Walk, run, sprint", "Tilt the stick or hold Alt / Shift", 8, new(0f, 0.1f, 0f), 0f),
        new("Mantle", "Jump at the 1 to 2 m boxes", 8, new(0f, 0.1f, -4f), 0f),
        new("Vault", "Run at the low walls and jump just before each one", 8, new(-31f, 0.1f, 26f), -Mathf.Pi / 2f),
        new("Ledges", "Grab, shimmy, jump across and up, climb over", 10, new(-2f, 0.1f, -20f), 0f),
        new("Run up a wall", "Run straight at the wall and jump: two steps up, then grab the top", 10, new(-16f, 0.1f, -24f), Mathf.Pi),
        new("Wall stop and crash", "Run at the wall: hands stop you. Sprint into it and you crash", 8, new(-16f, 0.1f, -26f), Mathf.Pi),
        new("Weak grip", "Hang and watch the ring: at agility 5 the hands last about 5 seconds", 5, new(-4.5f, 0.1f, -20f), 0f),
        new("Long ledge jump (magic)", "Turn on magic moves in the pause menu. Hang at the left end, jump left", 16, new(-6.5f, 0.1f, -31f), Mathf.Pi),
        new("Wall kicks", "Jump into one wall, kick to the other. A third kick needs magic moves on", 18, new(11.75f, 0.1f, -3f), 0f),
        new("Wall-run and leap", "Run, jump beside the wall, Space to leap across", 15, new(31.2f, 0.1f, 23f), 0f),
        new("Long wall-run (magic)", "Turn on magic moves in the pause menu: past one second, magic carries you", 20, new(31.2f, 0.1f, 26f), 0f),
        new("Slide", "Run, then slide under the bar and the tunnel. You end up prone: {jump} stands up", 8, new(-28f, 0.1f, 12f), 0f),
        new("Landing roll", "Run off the edge", 10, new(-16f, 4.1f, -14f), -Mathf.Pi / 2f),
        new("Back and side rolls", "Run off the edge and steer back or sideways as you fall: the roll follows the way you are going", 10, new(-16f, 4.1f, -14f), -Mathf.Pi / 2f),
        new("Lunge, roll, prone", "Hold dash to lunge, keep holding to roll. Hold slide during either to end up prone", 14, new(20f, 0.1f, 28f), 0f),
        new("Air dash", "Jump the gap, dash in mid-air. A second dash needs agility 16 and magic moves on", 16, new(0f, 2.1f, 9f), Mathf.Pi),
        new("Backflip and side aerial", "{flip} on its own, or while holding left or right. {slide} as you take off swaps tucked and straight", 14, new(19f, 0.1f, 6f), 0f),
        new("Cartwheels", "{flip} while holding left or right. From agility 10 it goes on one hand; the pause menu picks which", 8, new(20f, 0.1f, 28f), 0f),
        new("Handspring and webster", "{freerun} switches free-running on. Run, then {flip} for a handspring, or sprint and {jump} for a webster", 15, new(20f, 0.1f, 28f), 0f),
        new("Layouts and twists", "Hold {flip} through a backflip to go straight. Push left or right as it rises to twist", 16, new(19f, 0.1f, 6f), 0f),
        new("Handstand walk", "{slide} to crouch, then {flip}. Steer to walk on your hands, {slide} comes down, {jump} goes over", 10, new(20f, 0.1f, 28f), 0f),
        new("Handstand on the beam", "Crouch on the beam, then {flip}, and walk along it on your hands", 14, new(-34.6f, 1.1f, -37.5f), -Mathf.Pi / 2f),
        new("Kip-up", "Hold {slide} to lie down, {dash} to roll onto your back, then {jump}", 10, new(20f, 0.1f, 28f), 0f),
        new("Kong handspring", "Run at the wall, {jump}, then {flip} while the hands are on it. Free-running, {flip} at the wall is a handspring over it", 15, new(-32f, 0.1f, 26f), -Mathf.Pi / 2f),
        new("Round-off and backflip chain", "Run, flip, then flip again as the ring on the ground closes. Too early and you crash", 14, new(20f, 0.1f, 28f), 0f),
        new("Free-running: vault flips", "{freerun} switches it on, run and jump at the walls. In the open, jump for front flips", 14, new(-32f, 0.1f, 26f), -Mathf.Pi / 2f),
        new("Free-running: walls", "{freerun}, then run beside the wall: jump for a wallspin. In a wall-run, jump for an aerial, flip for a wallspin", 15, new(31.1f, 0.1f, 17f), 0f),
        new("Wall backflip", "Flip facing the wall, standing or after jumping at it", 14, new(31.1f, 0.1f, 14f), -Mathf.Pi / 2f),
        new("Wall-run side aerial", "Run, jump beside the wall, then flip. With magic moves on, hold forward to land running on the far wall", 15, new(31.2f, 0.1f, 20f), 0f),
        new("Precision jumps", "Jump at each post, then onto the end of the beam. No run-up needed", 10, new(-36f, 1.1f, -34f), -Mathf.Pi / 2f),
        new("Beam balance", "Walk along and tap left and right against the lean. Stop to steady yourself", 10, new(-34.6f, 1.1f, -37.5f), -Mathf.Pi / 2f),
        new("Beam balance, clumsy", "Tap left and right against the lean to stay on", 3, new(-34.6f, 1.1f, -37.5f), -Mathf.Pi / 2f),
        new("Crouch and crawl", "Press slide while standing or walking, then go through both gaps", 8, new(-35f, 0.1f, -28f), -Mathf.Pi / 2f),
        new("Prone", "Hold {slide}. {slide} rises to a crouch, {jump} stands up", 8, new(-29f, 0.1f, -28f), -Mathf.Pi / 2f),
        new("Swinging bars", "Run and jump at the bar, push with the swing, let go at the front to reach the next", 12, new(-1.5f, 1.1f, -34f), -Mathf.Pi / 2f),
        new("Giant swing, flyaway, release", "Push with every swing until you go over the top. {flip} lets go: to the next bar if one is ahead, or into a flip", 16, new(-1.5f, 1.1f, -34f), -Mathf.Pi / 2f),
        new("Pole", "Jump at it, climb, go round, then leap to the platform", 10, new(18f, 0.1f, -34f), -Mathf.Pi / 2f),
        new("Momentum", "Vault every wall without stopping and watch the bar fill", 12, new(-32f, 0.1f, 26f), -Mathf.Pi / 2f),
        new("Ragdoll", "Run off the edge, or hold {ragdoll} to go limp and let go to recover. Hold {slide} to tuck and spin faster, {jump} to spread out. A hard landing costs health", 10, new(-36f, 12.1f, 16f), -Mathf.Pi / 2f),
        new("Ragdoll: move a limb, grab", "Hold {ragdoll} to go limp, then hold {limb_left_hand}, {limb_right_hand}, {limb_left_leg} or {limb_right_leg}: the limb reaches where you look, and a hand holds on to what it touches", 10, new(60.2f, 0.1f, 0f), -Mathf.Pi / 2f),
        new("Prone, face up", "Hold {slide} to lie down, then {dash} rolls onto the back. Aim, shoot or throw from there", 10, new(12f, 0.1f, 36f), -Mathf.Pi / 2f),
        new("Hand on the wall", "Walk along close to the wall", 8, new(31.4f, 0.1f, 17f), 0f),
        new("Push an enemy", "No class or weapons needed: run into one. It costs stamina, and a hit you take just after hurts half as much again", 9, new(62f, 0.1f, 6f), 0f),
        new("Limb climbing", "Turn it on in the pause menu, then {jump} at the wall. Push to climb; hold {limb_left_hand}, {limb_right_hand}, {limb_left_leg} or {limb_right_leg} and steer to place one limb. Green holds are good, red ones poor, bare wall holds nothing. Easy on the left, hard on the right", 10, new(71f, 0.1f, 26f), 0f),
        new("Automatic vault", "Turn on auto vault in the pause menu, then just run at the walls (agility 12 and up)", 12, new(-32f, 0.1f, 26f), -Mathf.Pi / 2f),
        new("Pistol", "Draw with {pistol}. Shoot the targets, then try it while sliding, jumping and flipping past", 14, new(12f, 0.1f, 36f), -Mathf.Pi / 2f),
        new("Knife", "Draw with {knife}. Slash the target, or aim and attack to throw", 14, new(19f, 0.1f, 36f), -Mathf.Pi / 2f),
        new("Moving targets", "Fold back all five paddles on a wheel to reset it. The pause menu has infinite knives", 14, new(-32f, 0.1f, 36f), -Mathf.Pi / 2f),
        new("Shooting from a ledge", "Hang, draw the pistol and aim: one hand holds on, and tires faster", 14, new(-3f, 0.1f, -21.6f), 0f),
        new("Knife climb", "Throw one just above your reach and one higher, then jump at them. Attack pulls one out", 14, new(29.5f, 0.1f, 36f), -Mathf.Pi / 2f),
        new("Cat leap", "Sprint and jump just before the edge: the far top is out of reach, the hands catch it", 12, new(44f, 2.1f, -34f), -Mathf.Pi / 2f),
        new("Tic-tac", "Run at the slanted wall and jump: one step on it sends you up to the ledge on the left", 11, new(45f, 0.1f, -26f), -Mathf.Pi / 2f),
        new("Zip line", "Run and jump at the cable. Push to climb along it, slide lets it run and then lets go, jump leaps off", 8, new(43f, 4.1f, -18f), -Mathf.Pi / 2f),
        new("Pipe", "Jump at the pipe while moving along it. Jump climbs on top; slide on top swings back under", 10, new(48f, 0.1f, -10f), -Mathf.Pi / 2f),
        new("Corner swing", "Run along the wall. Just before the corner, steer right into it and jump", 12, new(44f, 0.1f, -3f), -Mathf.Pi / 2f),
        new("Squeeze", "Walk into the narrow gap", 8, new(46f, 0.1f, 8f), -Mathf.Pi / 2f),
        new("Window", "Run at the opening and jump: a dive through it", 10, new(44f, 0.1f, 14f), -Mathf.Pi / 2f),
        new("Slide-hop", "Sprint, slide, jump out of it, and slide again as you land. Each one is a little faster", 12, new(42f, 0.1f, 20f), -Mathf.Pi / 2f),
        new("Drop to hang", "Run at the edge and press slide just before it", 10, new(-16f, 4.1f, -14f), -Mathf.Pi / 2f),
        new("Step up and stairs", "Just run at the blocks", 8, new(8.8f, 0.1f, -28f), -Mathf.Pi / 2f),
        new("Log and sloped block", "Vault the round log, then the sloped block", 8, new(15.8f, 0.1f, -28f), -Mathf.Pi / 2f),
        new("Curved ledge", "Grab the round tower and shimmy around it", 12, new(13f, 0.1f, -17.6f), 0f),
        new("Beyond your ability", "Agility 4: try a flip, a dash, a slide. You can attempt anything, and mostly crash", 4, new(8f, 0.1f, 28f), -Mathf.Pi / 2f),
        new("Clumsy running", "Rating 1: run or sprint and try to stay up", 1, new(-10f, 0.1f, 32f), -Mathf.Pi / 2f),
        new("Clumsy landing", "Rating 1: step off the edge", 1, new(-16f, 4.1f, -14f), Mathf.Pi / 2f),
        new("Class arena", "Pick a class in the pause menu, then lock on with {shared_lock}. One of them walks about, one has a knife the Grappler can take", 8, DemoPlayer.Arena, 0f),
        new("Sword yard", "With any class, {shared_sword} draws the sword. Hold {sword_steer} and the right stick or the mouse steers the blade, {sword_strike} swings from there, harder if you keep it down. The post attacks from every side, the lamp shows which", 8, DemoPlayer.SwordYard, 0f),
        new("Enemies that fight", "They chase, attack, block and dodge with classes of their own. Pick a class yourself, then lock on with {shared_lock}. The pause menu has their switches", 8, DemoPlayer.FoeArena, 0f),
        new("Dojo: summon enemy / ally", "Stand at a button and press {interact}: one fighter of your current class, 8 per side, 10 minutes each. Lever sets summoned enemies passive", 8, Dojo.Center + new Vector3(0f, 0f, 13.5f), 0f),
        new("Stick speed test", "Press {interact} at the stand: how fast your thumb plays the Bard's wheel, and how late your TV and pad are", 8, StickStand + new Vector3(0f, 0.1f, 1.7f), 0f),
        new("Music stand", "Press {interact} at the stand: get the Bard's songs ready, four for fights and two rituals. More are on sheet music around the hall", 8, SongStand + new Vector3(-1.2f, 0.1f, 1.7f), 0f),
        new("Allies beside you", "Two allies follow you and fight whoever you lock on to with {shared_lock}. They have a green ring and arrow. The pause menu has their switches", 8, DemoPlayer.AllyArena, 0f),
        new("Props", "With nothing in hand, {interact} picks up what glows. A light one: {attack} swings it, hold {aim} and {attack} to throw it, tap {aim} to put it down. A crate or barrel is only thrown. All of it breaks", 10, DemoPlayer.PropYard + new Vector3(0f, 0.1f, 1.5f), 0f),
        new(TavernCampaign.Title, "Walk through the tavern, beat the waves in the back room, then the boss", 8, TavernCampaign.Start, Mathf.Pi),
        .. BuildingYard.Stations(),
        .. TestYard.Stations(),
        StatusYard.Station,
        .. BasketballCourt.Stations(),
        .. RopeCourse.Stations(),
        .. WipBay.Stations(),       // last: these put a class on, which then has the say over agility
    ];

    private static Vector3 StickStand => Dojo.Center with { Y = 0f } + new Vector3(8f, 0f, 13.5f);
    private static Vector3 SongStand => StickStand + new Vector3(3f, 0f, 0f);

    public int Current { get; private set; }
    public WipBay Wip { get; private set; }

    public override void _Ready()
    {
        AddChild(new StatusYard { Player = Player, Name = "StatusYard" });
        AddChild(new TestYard { Player = Player });   // the stat yard, south of the hall
        YardSign.Pedestal(this, StickStand, 0.95f);
        AddChild(new Interactable { Position = StickStand, AnchorHeight = 1.5f, Prompt = () => "Stick speed test", Act = () => StickTest.Begin(this) });
        MusicStand.Build(this, SongStand);
        Closet.Build(this, Player);
        Armory.Build(this);
        foreach (var (name, at, _) in SheetPage.Hall) AddChild(new SheetPage { Player = Player, Teaches = name, Position = at });
        if (SystemRegistry.IsOn("basketball"))
            AddChild(new BasketballCourt { Player = Player, Name = "BasketballCourt" });
        AddChild(new RopeCourse { Name = "RopeCourse" });
        if (SystemRegistry.IsOn("wip-professions"))
            AddChild(Wip = new WipBay { Player = Player });   // fenced WIP bay, south of the stat yard
        else SystemRegistry.Log("wip-professions", "off: WIP bay not built");
        // Delta texture slice: restyle the flat CSG course + depth fog.
        if (GetParent()?.GetNodeOrNull("Course") is { } course) BuildingModule.DeltaTextures.Restyle(course);
        if (GetParent() is { } scene) BuildingModule.DeltaTextures.Fog(scene, new Color(0.62f, 0.70f, 0.78f));
        if (BuildingModule.DeltaTextures.Enabled && SceneTuner.Enabled) Player.Camera.Camera.Far = 100f;       // past the end of that fog everything is its colour
        SceneTuner.Sun(GetParent()?.GetNodeOrNull<DirectionalLight3D>("Sun"));

        // Physical signs (board + post, no floating billboards). Stations
        // sharing a spot share one sign: overlapping labels were the clutter.
        var seen = new HashSet<Vector3>();
        foreach (var s in All)
        {
            if (seen.Add(s.Position with { Y = 0f }))
            {
                int here = All.Count(o => (o.Position with { Y = 0f }) == (s.Position with { Y = 0f }));
                Sign(s.Position + (RopeCourse.Has(s.Position) ? Vector3.Right.Rotated(Vector3.Up, s.Yaw) * 2f : Vector3.Zero), s.Yaw, s.Title + (here > 1 ? $" (+{here - 1} more here)" : ""), $"Agility {s.Rating}");
            }
            AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.7f, Height = 0.02f, Material = BuildingModule.DeltaTextures.Mat(BuildingModule.DeltaTextures.Tile.RuneStone, Colors.White, emissive: true) },
                Position = s.Position with { Y = s.Position.Y - 0.09f },
            });
        }
        CompactHub();
        // Boxing clock sign: physical board by the hub, Full Spectrum sectors.
        Sign(new Vector3(0f, 0.1f, -3.5f), 0f, "BOXING CLOCK  L | R",
            "RS flick 11/1 jab/cross, roll 9-10-11-12 hook, 9-8-7-6-7-8-9 uppercut (mirror R)\nRB head control 10-2 low=body, 4-8 high, 9/3 slip. LT guard height, low dodges legs\nLS grounded steps, flick LS sidestep. LB tap clinch, hold stance. R3 lock toggle");
    }

    public override void _Process(double delta)
    {
        if (Hud != null) Visible = Hud.Visible;
    }

    // One physical sign: post, board, text on the board face.
    public void Sign(Vector3 at, float yaw, string title, string sub)
    {
        var root = new Node3D { Name = "Sign", Position = at + Vector3.Forward.Rotated(Vector3.Up, yaw) * 1.6f, Rotation = new Vector3(0f, yaw, 0f) };
        var wood = BuildingModule.DeltaTextures.Paint(new Color(0.42f, 0.30f, 0.18f));
        var boardMat = BuildingModule.DeltaTextures.Paint(new Color(0.24f, 0.18f, 0.12f));
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 1.5f, 0.12f), Material = wood }, Position = new Vector3(0f, 0.75f, 0f) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.9f, 0.85f, 0.08f), Material = boardMat }, Position = new Vector3(0f, 1.65f, 0f) });
        root.AddChild(new Label3D
        {
            Text = title + "\n" + sub, Position = new Vector3(0f, 1.65f, 0.06f),
            PixelSize = 0.004f, FontSize = 40, Width = 440f, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(0.98f, 0.94f, 0.86f),
        });
        AddChild(root);
    }

    // Compact training grounds: hub plaza at spawn, category signposts in
    // a tight ring; walk to a post to jump to that station cluster. All
    // stations/functions retained, travel distance collapses.
    private void CompactHub()
    {
        (string Title, string Station)[] hubs =
        [
            ("Movement", "Walk, run, sprint"), ("Vault + slide", "Vault"), ("Climbing", "Ledges"),
            ("Flips", "Backflip and side aerial"), ("Weapons", "Pistol"), ("Class arena", "Class arena"),
            ("Sword yard", "Sword yard"), ("Enemies", "Enemies that fight"), ("Tavern", TavernCampaign.Title),
            ("Chapter 1 parts", "Walk, run, sprint"),
        ];
        for (int i = 0; i < hubs.Length; i++)
        {
            float a = i / (float)hubs.Length * Mathf.Tau;
            var at = new Vector3(Mathf.Sin(a) * 7f, 0.1f, -Mathf.Cos(a) * 7f + 4f);
            Sign(at, a + Mathf.Pi, hubs[i].Title, "walk here");
            var area = new Area3D { Position = at, Name = "Hub" + i };
            area.AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 1.4f } });
            string station = hubs[i].Station;
            area.BodyEntered += body =>
            {
                if (body == Player && station != "Walk, run, sprint" && !Trial.IsOn(Player))
                    Go(System.Array.FindIndex(All, s => s.Title.StartsWith(station)));
            };
            AddChild(area);
        }
    }

    private bool _lent;

    public void Go(int index)
    {
        Current = index;
        Player.Task = $"{All[index].Title}: {All[index].Hint}";
        if (All[index].Position == DemoPlayer.FoeArena) Player.FoesOn = true;
        if (All[index].Position == DemoPlayer.AllyArena) Player.FoesOn = Player.AlliesOn = true;
        if (All[index].Position == TavernCampaign.Start) TavernCampaign.Open(Player);
        // The rope course lends its gear, and takes it back on the way to another station
        if (RopeCourse.Has(All[index].Position)) (_lent, Player.WearsLine, Player.WearsGloves) = (_lent || !Player.WearsLine || !Player.WearsGloves, true, true);
        else if (_lent) _lent = Player.WearsLine = Player.WearsGloves = false;
        // WIP profession stations equip their profession, so the feature is
        // perceptible on first arrival instead of a sign about a menu.
        if (All[index].Position == WipBay.SwordStation) Player.UseClass("Sword-rider");
        if (All[index].Position == WipBay.TricksterStation) Player.UseClass("Literal Trickster");
        Player.GoTo(All[index].Position, All[index].Yaw, All[index].Rating);
    }
}

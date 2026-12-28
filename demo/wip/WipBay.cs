using Godot;
using ParkourClasses;

// The WIP bay: a fenced, visibly unfinished corner of the training range for
// gameplay Michael is not 100% confident applying — the two Professions,
// Sword-rider and Literal Trickster. Segregated by rule: abilities only work
// inside the fence, the gate strips dungeon/loan gear, and nothing here is
// wired into the dungeon/Chapter 1. Greybox only, no imported assets.
public partial class WipBay : Node3D
{
    [Export] public DemoPlayer Player { get; set; }

    // South of the stat yard (its slab ends z=70), clear of the course.
    public static readonly Vector3 Origin = new(-24f, 0f, 84f);
    private const float HalfWidth = 34f, HalfDepth = 12f;

    public static readonly Vector3 SwordStation = Origin + new Vector3(-26f, 0.1f, -4f);
    public static readonly Vector3 TricksterStation = Origin + new Vector3(14f, 0.1f, 4f);

    public SwordRiderController Sword { get; private set; }
    public TricksterController Trickster { get; private set; }
    public bool PlayerInside { get; private set; }

    private Label _readout;
    private float _readoutTimer;

    public static TestStations.Station[] Stations() =>
    [
        new("WIP bay: Sword-rider (Profession)",
            "Profession, WIP only. {class_y} draws the sword from your back slot and rides it. " +
            "Left stick carves, RT mana-pulses, right stick flick up = ollie, up+corner = kickflip. Not in the dungeon",
            12, SwordStation, -Mathf.Pi / 2f),
        new("WIP bay: Literal Trickster (Profession)",
            "Profession, WIP only. Jump + RB: butterfly kick, left stick steers the spin. " +
            "Expression only, hits nothing. Not in the dungeon",
            14, TricksterStation, -Mathf.Pi / 2f),
    ];

    public override void _Ready()
    {
        Position = Origin;
        ProcessPhysicsPriority = -11;   // controllers (-10) run before the player
        BuildBay();
        Sword = new SwordRiderController { Player = Player, StationStart = SwordStation, Readout = Say };
        Trickster = new TricksterController { Player = Player, StationStart = TricksterStation, Readout = Say };
        AddChild(Sword);
        AddChild(Trickster);

        // Essential-indicator readout only: transparent, fades out. No scoring.
        _readout = new Label
        {
            Text = "", Modulate = new Color(1f, 1f, 1f, 0.92f),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _readout.AddThemeFontSizeOverride("font_size", 24);
        _readout.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.7f));
        _readout.AddThemeConstantOverride("shadow_offset_x", 2);
        _readout.AddThemeConstantOverride("shadow_offset_y", 2);
        _readout.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _readout.Position = new Vector2(-500f, 84f);
        _readout.Size = new Vector2(1000f, 36f);
        var layer = new CanvasLayer { Layer = 5 };
        layer.AddChild(_readout);
        AddChild(layer);
    }

    public void Say(string text)
    {
        if (_readout == null) return;
        _readout.Text = text;
        _readoutTimer = 2.2f;
        Player?.Flash(text);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Player == null) return;
        float dt = (float)delta;
        Vector3 at = Player.GlobalPosition - Origin;
        bool inside = Mathf.Abs(at.X) <= HalfWidth && Mathf.Abs(at.Z) <= HalfDepth && at.Y < 6f;
        if (inside && !PlayerInside) EnterGate();
        PlayerInside = inside;
        Sword.Tick(dt, inside);
        Trickster.Tick(dt, inside);
        if (_readoutTimer > 0f && (_readoutTimer -= dt) <= 0f) _readout.Text = "";
    }

    // The gate strips dungeon/loan gear: carried weapons go away, and the
    // readout names the rule so the segregation is perceptible on entry.
    private void EnterGate()
    {
        Player.Weapons?.Draw(ParkourWeapons.Weapon.None);
        Say("WIP bay: professions here only — gear stripped at gate");
    }

    private void BuildBay()
    {
        var chalk = new Color(0.92f, 0.88f, 0.7f);
        var scaffold = new Color(0.55f, 0.42f, 0.28f);
        var mana = new Color(0.35f, 0.8f, 1f);
        var mat = new Color(0.75f, 0.45f, 0.3f);

        // Slab + chalk boundary
        YardSign.Box(this, new Vector3(0f, -0.25f, 0f), new Vector3(HalfWidth * 2f, 0.5f, HalfDepth * 2f), YardSign.Ground, collide: true);
        YardSign.Box(this, new Vector3(0f, 0.02f, -HalfDepth), new Vector3(HalfWidth * 2f, 0.04f, 0.3f), chalk);
        YardSign.Box(this, new Vector3(0f, 0.02f, HalfDepth), new Vector3(HalfWidth * 2f, 0.04f, 0.3f), chalk);

        // Fence: posts + two rails, gate gap in the north side (x -2..2 local)
        for (float x = -HalfWidth; x <= HalfWidth; x += 4f)
        {
            if (Mathf.Abs(x) > 2f) YardSign.Post(this, new Vector3(x, 0f, -HalfDepth), 1.6f, scaffold);
            YardSign.Post(this, new Vector3(x, 0f, HalfDepth), 1.6f, scaffold);
        }
        for (float z = -HalfDepth; z <= HalfDepth; z += 4f)
        {
            YardSign.Post(this, new Vector3(-HalfWidth, 0f, z), 1.6f, scaffold);
            YardSign.Post(this, new Vector3(HalfWidth, 0f, z), 1.6f, scaffold);
        }
        foreach (float y in new[] { 0.7f, 1.35f })
        {
            YardSign.Box(this, new Vector3(-(HalfWidth + 2f) / 2f - 1f, y, -HalfDepth), new Vector3(HalfWidth - 2f, 0.09f, 0.09f), scaffold);
            YardSign.Box(this, new Vector3((HalfWidth + 2f) / 2f + 1f, y, -HalfDepth), new Vector3(HalfWidth - 2f, 0.09f, 0.09f), scaffold);
            YardSign.Box(this, new Vector3(0f, y, HalfDepth), new Vector3(HalfWidth * 2f, 0.09f, 0.09f), scaffold);
            YardSign.Box(this, new Vector3(-HalfWidth, y, 0f), new Vector3(0.09f, 0.09f, HalfDepth * 2f), scaffold);
            YardSign.Box(this, new Vector3(HalfWidth, y, 0f), new Vector3(0.09f, 0.09f, HalfDepth * 2f), scaffold);
        }
        YardSign.Sign(this, new Vector3(0f, 2.6f, -HalfDepth),
            "WIP BAY — NOT IN DUNGEON\nProfessions: Sword-rider · Literal Trickster\nGate strips dungeon gear", 48, chalk);

        // --- Sword-rider stations (west half) ---
        // Flat lane running east, chalk edges, mana centre line
        YardSign.Box(this, new Vector3(-16f, 0.02f, -4f), new Vector3(30f, 0.04f, 3.4f), new Color(0.3f, 0.32f, 0.36f));
        YardSign.Box(this, new Vector3(-16f, 0.045f, -4f), new Vector3(30f, 0.02f, 0.18f), mana);
        YardSign.StandMark(this, new Vector3(-26f, 0f, -4f), mana);
        YardSign.Sign(this, new Vector3(-26f, 2.2f, -7.5f),
            "[EXPERIMENT] Sword-rider: flat lane\nY draw/ride · LS carve · RT pulse", 40, mana);
        // Ollie barrier: waist-high, across the lane
        YardSign.Box(this, new Vector3(-14f, 0.45f, -4f), new Vector3(0.5f, 0.9f, 3.4f), scaffold, collide: true);
        YardSign.Box(this, new Vector3(-14f, 0.93f, -4f), new Vector3(0.56f, 0.07f, 3.46f), chalk);
        YardSign.Sign(this, new Vector3(-14f, 2.2f, -7.5f),
            "[EXPERIMENT] Ollie gap\nRS flick up over the barrier", 40, mana);
        // Kickflip pad
        YardSign.Box(this, new Vector3(-4f, 0.03f, -4f), new Vector3(7f, 0.06f, 7f), new Color(0.26f, 0.3f, 0.38f));
        YardSign.Sign(this, new Vector3(-4f, 2.2f, -8.6f),
            "[EXPERIMENT] Kickflip pad\nRS flick up+corner, catch it flat", 40, mana);
        // Slope-pump ramp at the lane's east end (wedge of stacked steps)
        for (int i = 0; i < 5; i++)
            YardSign.Box(this, new Vector3(1.5f + i * 0.8f, 0.15f + i * 0.15f, -4f),
                new Vector3(0.8f, 0.3f + i * 0.3f, 3.4f), YardSign.Stone, collide: true);

        // --- Literal Trickster station (east half, separate signage) ---
        YardSign.Box(this, new Vector3(18f, 0.03f, 4f), new Vector3(16f, 0.06f, 5f), mat);
        for (int i = 0; i < 4; i++)
            YardSign.Box(this, new Vector3(12f + i * 4f, 0.07f, 4f), new Vector3(1.6f, 0.02f, 0.5f), chalk);
        YardSign.StandMark(this, new Vector3(14f, 0f, 4f), chalk);
        YardSign.Sign(this, new Vector3(18f, 2.2f, 8.6f),
            "[EXPERIMENT] Literal Trickster: butterfly kick\nJump + RB · LS steers spin · expression only", 40, new Color(1f, 0.78f, 0.5f));

        // Parked board: deferred work, named and fenced off from v1
        YardSign.Sign(this, new Vector3(26f, 2.4f, -8.6f),
            "[PARKED] grind · manual · grabs · scoring\nsword sizes · butterfly combat · mocap", 38, new Color(0.75f, 0.75f, 0.75f));
        YardSign.Sign(this, new Vector3(-30f, 2.4f, 8.6f),
            "[PROMISING] graduation: feel rated +\ndungeon use named + smoke tests", 38, YardSign.Pass);
    }
}

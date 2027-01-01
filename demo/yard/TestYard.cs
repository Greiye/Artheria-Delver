using Godot;

// The stat test yard: a training row south of the hall where the seven stats stop being numbers
// in a menu and become things you lift, read, and hang from. Four stations in a row — stat dial,
// Boulder Row, Library, Long Hold, Parley Pit, The Trial, Measured Course — built procedurally on their own slab.
//
// Interact scheme: the interact button, at whatever is nearest. A tap is the first thing it does, holding it the second:
//   tap    dial +1 / lift, then throw / hang or turn the depth dial / taunt / stand your ground or escape / start the course clock
//   hold   dial -1 / put down or push / reset depth / stand hirelings up
//
// Sandbox rule (locked decision 4): entering snapshots the real stats; leaving restores them and
// lifts the stamina cap. Idle cost is one bounds check per frame; stations only tick while the
// player is inside the yard.
public partial class TestYard : Node3D
{
    [Export] public DemoPlayer Player { get; set; }

    // South of the hall, clear of the existing course (which ends around z = 36).
    public static readonly Vector3 Origin = new(-24f, 0f, 54f);

    // The yard slab (local): x -44..44, z -6..16. Entry is by slab, not by distance from the
    // origin: a 35 m circle reached into the course (z = 25), snapshotting stats there and
    // restoring them over whatever the player had since become on the way out.
    private const float SlabHalfWidth = 44f;
    private const float SlabNear = -6f, SlabFar = 16f;
    private const float LeaveMargin = 3f;
    private const float Reach = 2.6f;

    private StatDial _dial;
    private BoulderRow _boulders;
    private Library _library;
    private LongHold _hold;
    private ParleyPit _parley;
    private TheTrial _trial;
    private MeasuredCourse _course;
    private bool _active;

    // The four stations, for tests and any future wiring that wants to re-grade or reset them.
    public StatDial Dial => _dial;
    public BoulderRow Boulders => _boulders;
    public Library Library => _library;
    public LongHold Hold => _hold;
    public ParleyPit Parley => _parley;
    public TheTrial Trial => _trial;
    public MeasuredCourse Course => _course;
    public bool Active => _active;

    // Station centers along the row, local to the yard.
    private static readonly Vector3 DialAt = new(-22f, 0f, 0f);
    private static readonly Vector3 BouldersAt = new(-8f, 0f, 0f);
    private static readonly Vector3 LibraryAt = new(8f, 0f, 0f);
    private static readonly Vector3 HoldAt = new(22f, 0f, 0f);
    private static readonly Vector3 ParleyAt = new(-36f, 0f, 0f);
    private static readonly Vector3 TrialAt = new(36f, 0f, 0f);
    // South row: the course runs east along z = 13, clear of the throw lane's painted lines.
    private static readonly Vector3 CourseAt = new(-14f, 0f, 13f);

    // Registered in TestStations.All the same way BuildingYard registers its markers. The player
    // stands north of each station, facing +Z into the yard.
    public static TestStations.Station[] Stations() =>
    [
        new("Stat dial",
            "Seven dials, one per stat. {interact} steps the nearest up, holding {interact} steps it down. " +
            "Yard only: your real stats return when you leave", 8, StandAt(DialAt), Mathf.Pi),
        new("Boulder Row",
            "Strength, as stones. {interact} lifts (or strains and drops), {interact} again throws down the " +
            "marked lane, holding {interact} puts down or pushes", 8, StandAt(BouldersAt), Mathf.Pi),
        new("The Library",
            "Five books, each in the language of a people. Words you have learned are in English. " +
            "Intellect adds the margin note, Wisdom what the page means. One of these books is lying", 8, StandAt(LibraryAt), Mathf.Pi),
        new("The Parley Pit",
            "Charisma, as a voice. {interact} taunts the nearest hireling — yield or laughter; " +
            "holding {interact} stands them back up. Prices on the board fall as Charisma rises", 8, StandAt(ParleyAt), Mathf.Pi),
        new("The Trial",
            "Willpower, as standing still. {interact} at a fear brazier stands your ground; " +
            "{interact} at the dummy escapes its hold against the clock", 8, StandAt(TrialAt), Mathf.Pi),
        new("The Measured Course",
            "Agility, measured. Five signed gates — vault, precision, cat leap, wall run, dash. " +
            "{interact} at the start post runs the clock", 8, Origin + CourseAt + new Vector3(-1.2f, 0.1f, -2.5f), Mathf.Pi / 2f),
        new("The Long Hold",
            "Endurance, timed. {interact} at the bar hangs; {interact} at the dial turns the depth and caps " +
            "your stamina like the dungeon will; holding {interact} resets depth", 8, StandAt(HoldAt), Mathf.Pi),
    ];

    private static Vector3 StandAt(Vector3 center) => Origin + center + new Vector3(0f, 0.1f, -3.2f);

    public override void _Ready()
    {
        Position = Origin;

        // The yard's own slab: the row, the throw lane to the south, room to approach from the hall.
        YardSign.Box(this, new Vector3(0f, -0.25f, 5f), new Vector3(88f, 0.5f, 22f), YardSign.Ground, collide: true);
        YardSign.Box(this, new Vector3(0f, 0.01f, -3.2f), new Vector3(84f, 0.04f, 0.25f), YardSign.Paint);

        YardSign.Post(this, new Vector3(-3.4f, 0f, -5f), 2.6f);
        YardSign.Post(this, new Vector3(3.4f, 0f, -5f), 2.6f);
        YardSign.Sign(this, new Vector3(0f, 2.7f, -5f),
            "Stat Yard\nMeters off? Your breathing tells you.\nOptions: \"Meters on screen\"", 44, YardSign.Paint);

        _dial = new StatDial { Name = "StatDial", Position = DialAt };
        _boulders = new BoulderRow { Name = "BoulderRow", Position = BouldersAt };
        _library = new Library { Name = "Library", Position = LibraryAt };
        _hold = new LongHold { Name = "LongHold", Position = HoldAt };
        _parley = new ParleyPit { Name = "ParleyPit", Position = ParleyAt };
        _trial = new TheTrial { Name = "TheTrial", Position = TrialAt };
        _course = new MeasuredCourse { Name = "MeasuredCourse", Position = CourseAt };
        AddChild(_dial);
        AddChild(_boulders);
        AddChild(_library);
        AddChild(_hold);
        AddChild(_parley);
        AddChild(_trial);
        AddChild(_course);
        _dial.Build(Player);
        _boulders.Build(Player);
        _library.Build(Player);
        _hold.Build(Player);
        _parley.Build(Player);
        _trial.Build(Player);
        _course.Build(Player);

        AddChild(_spot = new Interactable
        {
            Name = "YardSpot", Range = Reach, AnchorHeight = 1.2f, Enabled = () => _active && _found != null, Held = Press,
            Prompt = () => _found is { } f ? f.Hold == "" ? f.Tap : f.Tap == "" ? $"Hold: {f.Hold}" : $"{f.Tap}. Hold: {f.Hold}" : "",
        });

        // Any dial step re-grades every sign in the yard, live.
        _dial.Changed += RefreshAll;
    }

    public override void _ExitTree()
    {
        if (_active) Leave();
    }

    private void RefreshAll()
    {
        var stats = Player?.Classes?.Self?.Stats;
        _dial.Refresh();
        _boulders.Refresh(stats);
        _library.Refresh(stats);
        _hold.Refresh();
        _parley.Refresh(stats);
        _trial.Refresh(stats);
        _course.Refresh();
    }

    public override void _Process(double delta)
    {
        if (Player == null) return;
        Vector3 at = ToLocal(Player.GlobalPosition);
        float margin = _active ? LeaveMargin : 0f;
        bool inside = Mathf.Abs(at.X) <= SlabHalfWidth + margin && at.Z >= SlabNear - margin && at.Z <= SlabFar + margin;
        if (!_active)
        {
            if (!inside) return;   // idle: this bounds check is the whole cost
            Enter();
        }
        else if (!inside)
        {
            Leave();
            return;
        }

        float dt = (float)delta;
        _boulders.Tick(dt);
        _hold.Tick(dt);
        _parley.Tick(dt);
        _trial.Tick(dt);
        _course.Tick(dt);
        _found = _library.IsOpen ? null : Find();
        if (_found is { } found) _spot.GlobalPosition = found.At;
        if (_held < 0f || Input.IsActionPressed(DemoPlayer.InteractAction)) return;
        if (_held < HoldFor) _found?.Do(false);
        _held = -1f;
    }

    // One prompt, at whatever of the yard is nearest
    private const float HoldFor = 0.35f;
    private Interactable _spot;
    private (Vector3 At, string Tap, string Hold, System.Action<bool> Do)? _found;
    private float _held = -1f;

    private void Press(float dt)
    {
        if (_held < 0f) _held = 0f;
        if (_held < HoldFor && (_held += dt) >= HoldFor && _found is { Hold: not "" } found) found.Do(true);
    }

    private void Enter()
    {
        _active = true;
        _dial.Snapshot();
        RefreshAll();
        Player.Flash("Stat Yard: sandbox stats reset when you leave");
    }

    private void Leave()
    {
        _active = false;
        _library.Close();
        _boulders.Reset();
        _hold.Reset();          // surface depth, stamina ceiling back to 1
        _parley.Reset();
        _trial.Reset();
        _course.Reset();
        _dial.Restore();        // real stats back; fires Changed, repainting the signs
        if (Player?.Motor != null) Player.Motor.StaminaCeiling = 1f;
    }

    // What the button would do here: the nearest thing within reach. A boulder in the arms comes before anything
    private (Vector3 At, string Tap, string Hold, System.Action<bool> Do)? Find()
    {
        Vector3 at = Player.GlobalPosition;
        if (_boulders.Carrying) return (at, "Throw", "put down", held => { if (held) _boulders.PutDown(); else _boulders.Throw(); });
        float best = Reach;
        (Vector3, string, string, System.Action<bool>)? found = null;
        void Offer(Vector3 where, string tap, string hold, System.Action<bool> act, Vector3? stand = null)
        {
            float far = at.DistanceTo(stand ?? where);
            if (far < best) (best, found) = (far, (where, tap, hold, act));
        }
        for (int i = 0; i < StatDial.Names.Length; i++)
        {
            int index = i;
            Offer(_dial.PedestalGlobal(i), $"{StatDial.Names[i]} up", "down", held => Player.Flash($"{StatDial.Names[index]} {_dial.Step(index, held ? -1 : 1)}"));
        }
        if (_boulders.Nearest(at, best) is >= 0 and var boulder) Offer(_boulders.BoulderGlobal(boulder), "Lift", "push", held => { if (held) _boulders.Push(boulder); else _boulders.TryLift(boulder); });
        Offer(_hold.BarGlobal, "Hang, or let go", "", _ => _hold.ToggleHang());
        Offer(_hold.DialGlobal, "Turn the depth", "reset it", held => { if (held) _hold.ResetDepth(); else _hold.CycleDepth(); });
        if (_parley.Nearest(at, best) is >= 0 and var hireling) Offer(_parley.HirelingGlobal(hireling), "Taunt", "stand them all up", held => { if (held) _parley.Reset(); else _parley.Taunt(hireling); });
        if (_trial.Nearest(at, best) is >= 0 and var brazier) Offer(_trial.BrazierGlobal(brazier), "Stand your ground", "", _ => _trial.Face(brazier), _trial.BrazierGlobal(brazier) + new Vector3(0f, 0f, -TrialRules.StandMark));
        Offer(_trial.DummyGlobal, "Escape its hold", "", _ => _trial.StartEscape());
        Offer(_course.StartGlobal, "Start the clock", "", _ => _course.StartRun());
        return found;
    }
}

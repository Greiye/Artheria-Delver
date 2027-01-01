using Godot;
using ParkourMovement;

// Pure measured-course math: each gate is a real maneuver, its required rating is the
// AgilityTable unlock, never a yard-invented number. Sprint speed is the table's own curve
// on the demo's 5.5 m/s base (7.19 m/s at rating 8, 9.50 at 20).
public static class MeasuredRules
{
    public static readonly (string Name, Maneuver Move)[] Gates =
    [
        ("Vault", Maneuver.Vault),
        ("Precision jump", Maneuver.PrecisionJump),
        ("Cat leap", Maneuver.CatLeap),
        ("Wall run", Maneuver.WallRun),
        ("Dash", Maneuver.Dash),
    ];

    public static int Required(int gate) => AgilityTable.UnlockRating(Gates[gate].Move);
    public static bool CanPass(int rating, int gate) => rating >= Required(gate);
    public static float SprintSpeed(int rating)
    {
        var row = AgilityTable.Get(rating);
        return 5.5f * row.MoveSpeed * row.SprintSpeed;
    }
    public static float PredictedSeconds(int rating, float metres) => metres / SprintSpeed(rating);
}

// The Measured Course, the Agility station: five graded gates you actually run — vault bar,
// precision pads, cat-leap gap, wall-run wall, dash straight — each signed with the rating it
// needs and whether yours clears it. Attack at the start post starts the clock; crossing the
// finish post stops it. Painted marks and the clock are the readout.
public partial class MeasuredCourse : Node3D
{
    public const float Length = 30f;   // start post to finish post, metres east

    private DemoPlayer _player;
    private readonly Label3D[] _signs = new Label3D[MeasuredRules.Gates.Length];
    private Label3D _clock;
    private bool _running;
    private float _elapsed, _last = -1f, _best = -1f;

    public bool Running => _running;
    public Vector3 StartGlobal => ToGlobal(Vector3.Zero);
    private int Rating => _player?.Motor?.Agility?.Rating ?? AgilityTable.Normal;

    public void Build(DemoPlayer player)
    {
        _player = player;
        YardSign.Sign(this, new Vector3(Length * 0.5f, 4.2f, 0f),
            "The Measured Course — Agility\nInteract at the start post runs the clock; gates are signed with the rating they need",
            40, YardSign.Paint);

        // Start/finish posts and the painted lane.
        foreach (float x in new[] { 0f, Length })
        {
            YardSign.Post(this, new Vector3(x, 0f, -1.6f), 2.6f);
            YardSign.Post(this, new Vector3(x, 0f, 1.6f), 2.6f);
            YardSign.Box(this, new Vector3(x, 2.55f, 0f), new Vector3(0.12f, 0.12f, 3.4f), YardSign.Brass);
            YardSign.Box(this, new Vector3(x, 0.015f, 0f), new Vector3(0.18f, 0.03f, 3.2f), YardSign.Paint);
        }
        YardSign.StandMark(this, new Vector3(-1.2f, 0f, 0f));
        for (float x = 5f; x < Length; x += 5f)
            YardSign.Sign(this, new Vector3(x, 0.45f, -2.1f), $"{x:0} m", 36, YardSign.Paint);

        // Gate 1: vault bar at x=5, 1.0 m high.
        YardSign.Cylinder(this, new Vector3(5f, 1f, 0f), 0.05f, 3f, YardSign.Wood,
            collide: true, rotation: new Vector3(Mathf.Pi / 2f, 0f, 0f));
        YardSign.Post(this, new Vector3(5f, 0f, -1.5f), 1f);
        YardSign.Post(this, new Vector3(5f, 0f, 1.5f), 1f);

        // Gate 2: precision pads at x=10 and x=12, raised stones.
        foreach (float x in new[] { 10f, 12f })
            YardSign.Box(this, new Vector3(x, 0.3f, 0f), new Vector3(0.7f, 0.6f, 0.7f), YardSign.Stone, collide: true);

        // Gate 3: cat-leap gap — takeoff block x=15, landing block x=18.5, pit paint between.
        YardSign.Box(this, new Vector3(15f, 0.5f, 0f), new Vector3(1.2f, 1f, 2f), YardSign.Stone, collide: true);
        YardSign.Box(this, new Vector3(18.5f, 0.5f, 0f), new Vector3(1.2f, 1f, 2f), YardSign.Stone, collide: true);
        YardSign.Box(this, new Vector3(16.75f, 0.015f, 0f), new Vector3(2.3f, 0.03f, 2f), YardSign.Fail);

        // Gate 4: wall-run wall x=21..26 along the south side.
        YardSign.Box(this, new Vector3(23.5f, 1.5f, 1.8f), new Vector3(5f, 3f, 0.3f), YardSign.StoneDark, collide: true);

        // Gate 5: dash straight x=27..30, chevrons.
        for (int i = 0; i < 3; i++)
            YardSign.Box(this, new Vector3(27.5f + i, 0.015f, 0f), new Vector3(0.5f, 0.03f, 1.6f), YardSign.Brass);

        float[] gateX = [5f, 11f, 16.75f, 23.5f, 28.5f];
        for (int i = 0; i < _signs.Length; i++)
            _signs[i] = YardSign.Sign(this, new Vector3(gateX[i], 2.9f, 0f), "", 42);
        _clock = YardSign.Sign(this, new Vector3(0f, 3.2f, 0f), "", 42);
        Refresh();
    }

    public void StartRun()
    {
        _running = true;
        _elapsed = 0f;
        _player?.Flash($"Clock running: {Length:0} m, predicted {MeasuredRules.PredictedSeconds(Rating, Length):0.0} s at Agility {Rating}");
        Refresh();
    }

    public void Reset()
    {
        _running = false;
        Refresh();
    }

    // Advanced only while the player is in the yard. Finish = crossing the finish post's plane
    // inside the lane.
    public void Tick(float dt)
    {
        if (!_running || _player == null) return;
        _elapsed += dt;
        Vector3 at = ToLocal(_player.GlobalPosition);
        if (at.X >= Length && Mathf.Abs(at.Z) <= 2.5f)
        {
            _running = false;
            _last = _elapsed;
            if (_best < 0f || _elapsed < _best) _best = _elapsed;
            _player.Flash($"Course: {_elapsed:0.00} s at Agility {Rating}");
        }
        Refresh();
    }

    public void Refresh()
    {
        if (_clock == null) return;
        for (int i = 0; i < _signs.Length; i++)
        {
            bool can = MeasuredRules.CanPass(Rating, i);
            _signs[i].Text = $"{MeasuredRules.Gates[i].Name}\nneeds Agility {MeasuredRules.Required(i)} {(can ? "✓" : "✗")}";
            _signs[i].Modulate = can ? YardSign.Pass : YardSign.Fail;
        }
        string last = _last < 0f ? "—" : $"{_last:0.00} s";
        string best = _best < 0f ? "—" : $"{_best:0.00} s";
        _clock.Text = _running
            ? $"Running… {_elapsed:0.00} s"
            : $"Sprint {MeasuredRules.SprintSpeed(Rating):0.00} m/s at Agility {Rating}\n" +
              $"Predicted {MeasuredRules.PredictedSeconds(Rating, Length):0.0} s · last {last} · best {best}";
    }
}

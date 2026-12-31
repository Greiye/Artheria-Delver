using Godot;
using ParkourClasses;

// Fire, water, cold, lightning and fear, one plate each with someone on the far side who has it. Step on a plate to have it yourself.
// The people are only there while the player is.
public partial class StatusYard : Node3D
{
    [Export] public DemoPlayer Player { get; set; }

    public static readonly Vector3 Origin = new(-88f, 0f, 58f);        // west of the stat yard
    private const float HalfWide = 16f, HalfDeep = 7f, Apart = 6f, PlateSize = 1f, Again = 2.5f, Cycle = 6f;

    public static readonly TestStations.Station Station = new("Fire, water, cold, lightning, fear",
        "Step on a plate to feel it. Water puts out fire, cold freezes the wet, lightning jumps between the wet. Rolls smother flames, any button breaks ice", 8, Origin + new Vector3(0f, 0.1f, -5f), Mathf.Pi);

    private static readonly (string Name, string What, Color Paint)[] Plates =
    [
        ("Fire", "2 health every half second\nWater or a roll puts it out", CombatFx.Fire), ("Water", "Soaked for 20 seconds\nHarmless alone", new(0.2f, 0.45f, 0.75f)),
        ("Cold", "Slower and slower, then frozen\nTwice as fast when wet", CombatFx.Frost), ("Lightning", "Muscles lock, a weapon may drop\nJumps to whoever is wet", CombatFx.Gold),
        ("Fear", "The hands shake\nLanding blows steadies them", new(0.45f, 0.25f, 0.5f)),
    ];

    private readonly CombatDummy[] _folk = new CombatDummy[Plates.Length + 1];      // one more by the lightning, to see it jump
    private readonly float[] _wait = new float[Plates.Length];
    private float _cycle;

    public bool Active { get; private set; }
    public CombatDummy Folk(int i) => _folk[i];
    public static Vector3 PlateAt(int i) => Origin + new Vector3((i - (Plates.Length - 1) * 0.5f) * Apart, 0f, 0f);

    public override void _Ready()
    {
        Position = Origin;
        YardSign.Box(this, new Vector3(0f, -0.25f, 0f), new Vector3(HalfWide * 2f, 0.5f, HalfDeep * 2f), YardSign.Ground, collide: true);
        for (int i = 0; i < Plates.Length; i++)
        {
            var (name, what, paint) = Plates[i];
            Vector3 at = PlateAt(i) - Origin;
            YardSign.StandMark(this, at, paint);
            YardSign.Sign(this, at + new Vector3(0f, 3f, 3.5f), $"{name}\n{what}", 40, YardSign.Paint);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Player == null) return;
        Vector3 at = Player.GlobalPosition - Origin;
        float more = Active ? 3f : 0f;
        bool inside = Mathf.Abs(at.X) < HalfWide + more && Mathf.Abs(at.Z) < HalfDeep + more && at.Y > -2f;
        if (inside != Active) { if (Active = inside) Come(); else Go(); }
        if (!Active) return;
        float dt = (float)delta;
        for (int i = 0; i < Plates.Length; i++)
        {
            _wait[i] -= dt;
            if (_wait[i] > 0f || Player.GlobalPosition.DistanceTo(PlateAt(i)) > PlateSize) continue;
            _wait[i] = Again;
            Give(i, Player.Classes.Self);
        }
        if ((_cycle -= dt) > 0f) return;
        _cycle = Cycle;
        for (int i = 0; i < Plates.Length; i++)
        {
            if (_folk[i] is not { } one || !one.Combatant.IsAlive) continue;
            one.Combatant.Heal(100f);
            if (i == 3) { one.Combatant.Soak(); _folk[^1].Combatant.Soak(); }
            Give(i, one.Combatant, true);
        }
    }

    private static void Give(int which, Combatant who, bool much = false)
    {
        switch (which)
        {
            case 0: who.Ignite(3f); break;
            case 1: who.Soak(); break;
            case 2: who.Chill(much ? 1.5f : 0.4f); break;
            case 3: who.Shock(0.7f); break;
            default: who.Frighten(much ? 0.95f : 0.4f); break;
        }
    }

    private void Come()
    {
        _cycle = 1f;
        for (int i = 0; i < _folk.Length; i++)
        {
            Vector3 at = i < Plates.Length ? PlateAt(i) - Origin + Vector3.Back * 3f : PlateAt(3) - Origin + new Vector3(1.6f, 0f, 3f);
            AddChild(_folk[i] = new CombatDummy { Mode = i is 3 or 4 or 5 ? DummyMode.Knife : DummyMode.Idle, Fights = false, Position = at });
        }
    }

    private void Go()
    {
        for (int i = 0; i < _folk.Length; i++) { _folk[i]?.QueueFree(); _folk[i] = null; }
    }
}

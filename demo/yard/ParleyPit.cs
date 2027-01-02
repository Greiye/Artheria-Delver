using Godot;
using ParkourClasses;

// Pure parley math. A taunted foe yields when their remaining health share is at or below
// YieldBelow (2% per Charisma point: 16% at 8, 40% at 20). Hire price falls 3% per point.
public static class ParleyRules
{
    public static bool CanYield(CharacterStats stats, float healthShare) => healthShare <= stats.YieldBelow + 0.0001f;
    public static int RequiredCharisma(float healthShare) => Mathf.CeilToInt(healthShare / 0.02f - 0.0001f);
    public static int HirePrice(int basePrice, int charisma)
        => Mathf.RoundToInt(basePrice * (1.3f - 0.03f * Mathf.Clamp(charisma, 1, 20)));
}

// The Parley Pit, the Charisma station: three stubborn hirelings at graded health, a price
// board, and your voice. Attack taunts the nearest: yield and they kneel, laugh and they don't.
// Aim+attack stands them back up. Body language is the readout; the signs keep the ruler.
public partial class ParleyPit : Node3D
{
    public static readonly float[] HealthShares = [0.5f, 0.3f, 0.15f];
    private static readonly string[] Names = ["Bram", "Sella", "Old Fen"];
    private const int BasePrice = 100;

    private sealed class Hireling
    {
        public Node3D Node;
        public Label3D Sign;
        public float Share;
        public bool Yielded;
        public float Shake;
    }

    private readonly Hireling[] _folk = new Hireling[HealthShares.Length];
    private DemoPlayer _player;
    private Label3D _board;

    public bool Yielded(int i) => _folk[i].Yielded;
    public Vector3 HirelingGlobal(int i) => _folk[i].Node.GlobalPosition;
    private CharacterStats Stats => _player?.Classes?.Self?.Stats;

    public void Build(DemoPlayer player)
    {
        _player = player;
        YardSign.Sign(this, new Vector3(0f, 3.6f, 0f),
            "The Parley Pit — Charisma\nInteract taunts the nearest hireling. Held: stands them back up",
            40, YardSign.Paint);
        for (int i = 0; i < _folk.Length; i++)
        {
            float x = (i - 1) * 3.4f;
            var node = new Node3D { Position = new Vector3(x, 0f, 0f) };
            AddChild(node);
            // A person, yard-style: legs, torso, head, painted sash. No imported assets.
            YardSign.Box(node, new Vector3(-0.14f, 0.4f, 0f), new Vector3(0.18f, 0.8f, 0.2f), YardSign.WoodDark);
            YardSign.Box(node, new Vector3(0.14f, 0.4f, 0f), new Vector3(0.18f, 0.8f, 0.2f), YardSign.WoodDark);
            YardSign.Cylinder(node, new Vector3(0f, 1.15f, 0f), 0.3f, 0.75f,
                new Color(0.35f + 0.12f * i, 0.3f, 0.42f - 0.08f * i));
            YardSign.Sphere(node, new Vector3(0f, 1.75f, 0f), 0.21f, new Color(0.76f, 0.6f, 0.47f));
            YardSign.Box(node, new Vector3(0f, 1.2f, -0.3f), new Vector3(0.5f, 0.12f, 0.05f), YardSign.Brass);
            var sign = YardSign.Sign(node, new Vector3(0f, 2.35f, 0f), "", 40);
            YardSign.StandMark(this, new Vector3(x, 0f, -1.7f));
            _folk[i] = new Hireling { Node = node, Sign = sign, Share = HealthShares[i] };
        }
        // Price board on posts, east end.
        YardSign.Post(this, new Vector3(5.6f, 0f, 0f), 2.2f);
        YardSign.Box(this, new Vector3(5.6f, 1.7f, 0.06f), new Vector3(2.2f, 1.1f, 0.08f), YardSign.Wood, collide: true);
        _board = YardSign.Sign(this, new Vector3(5.6f, 1.75f, -0.1f), "", 42, YardSign.Paint);
        Refresh(Stats);
    }

    public int Nearest(Vector3 at, float within)
    {
        int best = -1;
        float bestDist = within;
        for (int i = 0; i < _folk.Length; i++)
        {
            float d = at.DistanceTo(HirelingGlobal(i));
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    public void Taunt(int i)
    {
        var folk = _folk[i];
        if (Stats == null || folk.Yielded) return;
        if (ParleyRules.CanYield(Stats, folk.Share))
        {
            folk.Yielded = true;
            folk.Node.Rotation = new Vector3(0.5f, 0f, 0f);   // kneel/bow: the body says it first
            folk.Node.Position = folk.Node.Position with { Y = -0.25f };
            _player.Flash($"{Names[i]} yields — hired for {ParleyRules.HirePrice(BasePrice, Stats.Charisma + _player.Presence)}");
        }
        else
        {
            folk.Shake = 0.8f;   // laughter, head shaking
            _player.Flash($"{Names[i]} laughs. Needs Charisma {ParleyRules.RequiredCharisma(folk.Share)}, you have {Stats.Charisma}");
        }
        Refresh(Stats);
    }

    public void Reset()
    {
        foreach (var folk in _folk)
        {
            folk.Yielded = false;
            folk.Shake = 0f;
            folk.Node.Rotation = Vector3.Zero;
            folk.Node.Position = folk.Node.Position with { Y = 0f };
        }
        Refresh(Stats);
    }

    public void Tick(float dt)
    {
        foreach (var folk in _folk)
        {
            if (folk.Shake <= 0f) continue;
            folk.Shake -= dt;
            folk.Node.Rotation = new Vector3(0f, Mathf.Sin(folk.Shake * 18f) * 0.25f, 0f);
            if (folk.Shake <= 0f) folk.Node.Rotation = Vector3.Zero;
        }
    }

    public void Refresh(CharacterStats stats)
    {
        if (_board == null) return;
        int cha = stats?.Charisma ?? CharacterStats.Normal;
        _board.Text = $"Hirelings\n{BasePrice} coin → {ParleyRules.HirePrice(BasePrice, cha)} at Charisma {cha}";
        for (int i = 0; i < _folk.Length; i++)
        {
            var folk = _folk[i];
            bool can = stats != null && ParleyRules.CanYield(stats, folk.Share);
            folk.Sign.Text = $"{Names[i]} · {folk.Share * 100f:0}% health\n" +
                (folk.Yielded ? "✓ yielded" : $"needs Charisma {ParleyRules.RequiredCharisma(folk.Share)} {(can ? "✓" : "✗")}");
            folk.Sign.Modulate = folk.Yielded || can ? YardSign.Pass : YardSign.Fail;
        }
    }
}

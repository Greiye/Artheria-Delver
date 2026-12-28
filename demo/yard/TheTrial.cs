using Godot;
using ParkourClasses;

// Pure trial math. A fear brazier of intensity I pushes you out to 3*I/FearResist metres
// (intensity 1: 5.0 m at Willpower 1, 3.0 at 8, 1.7 at 20). Standing your ground at the
// 3 m mark therefore needs FearResist >= intensity. Escaping a hold takes 4/HoldEscape s.
public static class TrialRules
{
    public const float StandMark = 3f;
    public static float FearRadius(CharacterStats stats, float intensity) => 3f * intensity / stats.FearResist;
    public static bool CanStand(CharacterStats stats, float intensity) => FearRadius(stats, intensity) <= StandMark;
    public static int RequiredWillpower(float intensity)
    {
        for (int w = 1; w <= 20; w++)
            if (CanStand(new CharacterStats { Willpower = w }, intensity)) return w;
        return 21;
    }
    public static float EscapeSeconds(CharacterStats stats) => 4f / stats.HoldEscape;
    public static float BurnSeconds(CharacterStats stats) => 6f * stats.ManaBurnTolerance;
}

// The Trial, the Willpower station: three fear braziers of rising intensity and a hold-escape
// dummy. Attack at a brazier to stand your ground at its mark — pass and the flame shrinks,
// fail and you recoil. Aim+attack at the dummy starts the escape clock. Shaking hands are the
// readout; the signs keep the ruler.
public partial class TheTrial : Node3D
{
    public static readonly float[] Intensities = [0.8f, 1.3f, 1.8f];

    private sealed class Brazier
    {
        public Node3D Flame;
        public Label3D Sign;
        public float Intensity;
        public bool Faced;
        public float Recoil;
        public Vector3 Home;
    }

    private readonly Brazier[] _braziers = new Brazier[Intensities.Length];
    private DemoPlayer _player;
    private Label3D _dummySign;
    private float _escapeLeft = -1f, _escapeTotal;

    public bool Faced(int i) => _braziers[i].Faced;
    public Vector3 BrazierGlobal(int i) => ToGlobal(_braziers[i].Home);
    public Vector3 DummyGlobal => ToGlobal(new Vector3(5.6f, 0f, 0f));
    private CharacterStats Stats => _player?.Classes?.Self?.Stats;

    public void Build(DemoPlayer player)
    {
        _player = player;
        YardSign.Sign(this, new Vector3(0f, 3.6f, 0f),
            "The Trial — Willpower\nAttack at a brazier stands your ground; aim+attack at the dummy escapes its hold",
            40, YardSign.Paint);
        for (int i = 0; i < _braziers.Length; i++)
        {
            float x = (i - 1) * 3.4f;
            YardSign.Pedestal(this, new Vector3(x, 0f, 0f), 0.8f);
            YardSign.Cylinder(this, new Vector3(x, 0.95f, 0f), 0.42f, 0.22f, YardSign.StoneDark);
            var flame = new Node3D { Position = new Vector3(x, 1.35f, 0f) };
            AddChild(flame);
            float s = 0.35f + 0.18f * i;
            YardSign.Sphere(flame, Vector3.Zero, s, new Color(0.95f, 0.5f - 0.1f * i, 0.15f));
            YardSign.Sphere(flame, Vector3.Up * s * 0.9f, s * 0.6f, new Color(0.98f, 0.75f, 0.25f));
            // Fear ring on the ground: where the aura pushes a normal will (radius at Willpower 8).
            YardSign.Cylinder(this, new Vector3(x, 0.015f, 0f),
                TrialRules.FearRadius(new CharacterStats(), Intensities[i]), 0.03f, YardSign.Fail);
            YardSign.StandMark(this, new Vector3(x, 0f, -TrialRules.StandMark));
            var sign = YardSign.Sign(this, new Vector3(x, 2.5f, 0f), "", 40);
            _braziers[i] = new Brazier { Flame = flame, Sign = sign, Intensity = Intensities[i], Home = new Vector3(x, 0f, 0f) };
        }
        // Hold-escape dummy: post, crossbar arms, rope ring.
        YardSign.Post(this, new Vector3(5.6f, 0f, 0f), 2f);
        YardSign.Cylinder(this, new Vector3(5.6f, 1.5f, 0f), 0.05f, 1.4f, YardSign.Wood,
            rotation: new Vector3(0f, 0f, Mathf.Pi / 2f));
        YardSign.Sphere(this, new Vector3(5.6f, 1.95f, 0f), 0.2f, YardSign.Stone);
        YardSign.Cylinder(this, new Vector3(5.6f, 1.15f, -0.35f), 0.3f, 0.08f, YardSign.Brass,
            rotation: new Vector3(Mathf.Pi / 2f, 0f, 0f));
        YardSign.StandMark(this, new Vector3(5.6f, 0f, -1.2f));
        _dummySign = YardSign.Sign(this, new Vector3(5.6f, 2.6f, 0f), "", 40);
        Refresh(Stats);
    }

    public int Nearest(Vector3 at, float within)
    {
        int best = -1;
        float bestDist = within;
        for (int i = 0; i < _braziers.Length; i++)
        {
            // Reach is measured to the stand mark, 3 m north of the flame.
            float d = at.DistanceTo(BrazierGlobal(i) + new Vector3(0f, 0f, -TrialRules.StandMark));
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    public void Face(int i)
    {
        var b = _braziers[i];
        if (Stats == null || b.Faced) return;
        if (TrialRules.CanStand(Stats, b.Intensity))
        {
            b.Faced = true;
            b.Flame.Scale = Vector3.One * 0.45f;   // the flame shrinks from a steady will
            _player.Flash($"Stood your ground. Fear radius {TrialRules.FearRadius(Stats, b.Intensity):0.0} m, mark at {TrialRules.StandMark:0} m");
        }
        else
        {
            b.Recoil = 0.8f;
            _player.Flash($"Recoiled. Needs Willpower {TrialRules.RequiredWillpower(b.Intensity)}, you have {Stats.Willpower}");
        }
        Refresh(Stats);
    }

    public void StartEscape()
    {
        if (Stats == null || _escapeLeft >= 0f) return;
        _escapeTotal = _escapeLeft = TrialRules.EscapeSeconds(Stats);
        _player.Flash($"Held! Escape in {_escapeTotal:0.0} s at Willpower {Stats.Willpower}");
        Refresh(Stats);
    }

    public void Reset()
    {
        foreach (var b in _braziers)
        {
            b.Faced = false;
            b.Recoil = 0f;
            b.Flame.Scale = Vector3.One;
            b.Flame.Position = b.Flame.Position with { X = b.Home.X };
        }
        _escapeLeft = -1f;
        Refresh(Stats);
    }

    public void Tick(float dt)
    {
        foreach (var b in _braziers)
        {
            if (b.Recoil <= 0f) continue;
            b.Recoil -= dt;
            b.Flame.Position = b.Flame.Position with { X = b.Home.X + Mathf.Sin(b.Recoil * 22f) * 0.06f };
            if (b.Recoil <= 0f) b.Flame.Position = b.Flame.Position with { X = b.Home.X };
        }
        if (_escapeLeft >= 0f)
        {
            _escapeLeft -= dt;
            if (_escapeLeft < 0f)
            {
                _player?.Flash($"Escaped in {_escapeTotal:0.0} s");
                Refresh(Stats);
            }
            else Refresh(Stats);
        }
    }

    public void Refresh(CharacterStats stats)
    {
        if (_dummySign == null) return;
        for (int i = 0; i < _braziers.Length; i++)
        {
            var b = _braziers[i];
            bool can = stats != null && TrialRules.CanStand(stats, b.Intensity);
            string radius = stats == null ? "?" : $"{TrialRules.FearRadius(stats, b.Intensity):0.0} m";
            b.Sign.Text = $"Fear {b.Intensity:0.0} · pushes you to {radius}\n" +
                (b.Faced ? "✓ faced" : $"needs Willpower {TrialRules.RequiredWillpower(b.Intensity)} {(can ? "✓" : "✗")}");
            b.Sign.Modulate = b.Faced || can ? YardSign.Pass : YardSign.Fail;
        }
        string escape = stats == null ? "?" : $"{TrialRules.EscapeSeconds(stats):0.0} s";
        string burn = stats == null ? "?" : $"{TrialRules.BurnSeconds(stats):0.0} s";
        _dummySign.Text = _escapeLeft >= 0f
            ? $"Escaping… {_escapeLeft:0.0} s"
            : $"Hold-escape {escape} · mana-burn borne {burn}";
    }
}

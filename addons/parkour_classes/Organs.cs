using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// What the pause menu changes about organs
public sealed class OrganRules
{
    public bool Enemies = true, Player = true;      // who has any. Allies go with the enemies
    public bool Lethal;                             // for the player: off, what would kill at once leaves them gravely wounded
    public bool KillMoment;                         // a moment of slow motion as one ends a fight
    public float Rupture = 1f;                      // under 1 some ruptures are only damage, over 1 some damage is a rupture
    public float EnemyBleed = 1f, PlayerBleed = 1f; // how fast the inner bleeding goes
    public float Penalty = 1f;                      // of stamina, pace and stuns
    public float Depth = 1f;                        // how deep every weapon goes
    public bool Blunt = true;                       // fists, kicks and blunt weapons take breath before health, and bruise what is under them
    public float Scatter = 1f;                      // how far a locked aim wanders
}

// What an organ in that state does to its owner. The numbers are for a full-size person with 100 health, seconds and shares
public sealed record OrganEffect
{
    public float Stun { get; init; }
    public float Floor { get; init; }           // down on the floor
    public float Sleep { get; init; }           // knocked out
    public float Winds { get; init; }           // no breath comes back
    public int Cut { get; init; }               // a bleed one can see, as in Wounds: 1 light, 2 heavy
    public float StaminaCap { get; init; } = 1f;
    public float Regrowth { get; init; } = 1f;
    public float Pace { get; init; } = 1f;
    public float Bleed { get; init; }           // of full health a second, inside, until it is dressed
    public float Ends { get; init; } = -1f;     // seconds until they collapse for good. 0 is at once, under 0 never
    public bool NoLegs { get; init; }
}

// One zone: an ellipsoid in a body that stands 1.8 m tall, feet at the origin, facing -Z, so its right is +X
public sealed record OrganZone(string Name, Vector3 Middle, Vector3 Half, OrganEffect Damaged, OrganEffect Ruptured)
{
    public OrganEffect Both { get; init; }          // when its twin is ruptured too
    public int Twin { get; init; } = -1;
    public float EndsAbove { get; init; } = 99f;    // hit higher than this, a rupture ends it at once
    public bool Bruises { get; init; }              // a blunt blow over it gets to it
    public bool Folds { get; init; }                // bends over it
}

// The skin a shot has to get through before any depth counts: an ellipse from one height to another
public readonly record struct SkinPart(float Low, float High, Vector2 Half, float Z = 0f);

// A sort of body. People have the only one so far: an animal or a machine is another table like it
public sealed record BodyPlan(string Name, SkinPart[] Skin, OrganZone[] Zones)
{
    private static readonly OrganEffect
        Lung = new() { StaminaCap = 0.7f, Winds = 1.5f }, LungGone = new() { StaminaCap = 0.5f, Winds = 3f, Cut = 1 }, NoBreath = new() { StaminaCap = 0.2f, Winds = 3f, Ends = 30f },
        Kidney = new() { Stun = 1.4f }, KidneyGone = new() { Stun = 1.6f, Bleed = 1f / 90f };

    public static readonly BodyPlan Person = new("Person",
        [new(0.85f, 1.47f, new(0.175f, 0.115f)), new(1.45f, 1.58f, new(0.06f, 0.06f)), new(1.55f, 1.8f, new(0.08f, 0.1f))],
        [
            new("brain", new(0f, 1.69f, 0.01f), new(0.065f, 0.06f, 0.08f), new() { Sleep = 5f }, new() { Ends = 0f }),
            new("neck", new(0f, 1.51f, -0.01f), new(0.045f, 0.045f, 0.045f), new() { Cut = 2, Winds = 3f, StaminaCap = 0.8f }, new() { Cut = 2, Winds = 6f, StaminaCap = 0.5f, Bleed = 1f / 12f }),
            new("heart", new(-0.025f, 1.29f, -0.035f), new(0.045f, 0.055f, 0.035f), new() { Stun = 0.9f, Cut = 2, StaminaCap = 0.7f }, new() { Stun = 0.6f, Cut = 2, StaminaCap = 0.4f, Ends = 5f }) { Folds = true },
            new("left lung", new(-0.085f, 1.31f, 0f), new(0.05f, 0.11f, 0.075f), Lung, LungGone) { Both = NoBreath, Twin = 4 },
            new("right lung", new(0.085f, 1.31f, 0f), new(0.05f, 0.11f, 0.075f), Lung, LungGone) { Both = NoBreath, Twin = 3 },
            new("liver", new(0.06f, 1.13f, -0.02f), new(0.085f, 0.045f, 0.07f), new() { Stun = 0.8f, Bleed = 1f / 180f }, new() { Stun = 1.2f, Bleed = 1f / 45f }) { Bruises = true, Folds = true },
            new("stomach", new(-0.06f, 1.11f, -0.03f), new(0.05f, 0.045f, 0.045f), new() { Winds = 4f, Stun = 0.3f }, new() { Winds = 4f, Stun = 0.5f, Regrowth = 0.5f, Bleed = 1f / 120f }) { Bruises = true, Folds = true },
            new("left kidney", new(-0.06f, 1.06f, 0.055f), new(0.028f, 0.05f, 0.025f), Kidney, KidneyGone) { Bruises = true },
            new("right kidney", new(0.06f, 1.06f, 0.055f), new(0.028f, 0.05f, 0.025f), Kidney, KidneyGone) { Bruises = true },
            new("guts", new(0f, 0.97f, -0.03f), new(0.1f, 0.075f, 0.06f), new() { Pace = 0.85f }, new() { Pace = 0.7f, Bleed = 1f / 120f }) { Bruises = true, Folds = true },
            new("spine", new(0f, 1.2f, 0.085f), new(0.02f, 0.3f, 0.02f), new() { Floor = 0.9f, Stun = 0.9f }, new() { NoLegs = true, Pace = 0.4f, Floor = 1.2f, Stun = 1.2f }) { Bruises = true, EndsAbove = 1.42f },
        ]);

    // How far along this line it is through the skin, or null when it passes by. way is a unit vector
    public float? Enters(Vector3 from, Vector3 way)
    {
        float? first = null;
        foreach (var (low, high, half, z) in Skin)
        {
            // Between the two heights
            float a = float.MinValue, b = float.MaxValue;
            if (Mathf.Abs(way.Y) > 0.0001f) { a = (low - from.Y) / way.Y; b = (high - from.Y) / way.Y; if (a > b) (a, b) = (b, a); }
            else if (from.Y < low || from.Y > high) continue;
            // Within the ellipse
            Vector2 p = new(from.X / half.X, (from.Z - z) / half.Y), d = new(way.X / half.X, way.Z / half.Y);
            float dd = d.LengthSquared(), pd = p.Dot(d), c = p.LengthSquared() - 1f;
            if (dd < 0.0001f) { if (c > 0f) continue; }
            else
            {
                float root = pd * pd - dd * c;
                if (root < 0f) continue;
                root = Mathf.Sqrt(root);
                (a, b) = (Mathf.Max(a, (-pd - root) / dd), Mathf.Min(b, (-pd + root) / dd));
            }
            if (a <= b && (first == null || a < first)) first = a;
        }
        return first;
    }

    // Metres of the line from a to b that are inside this zone
    public static float Through(OrganZone zone, Vector3 a, Vector3 b)
    {
        Vector3 p = (a - zone.Middle) / zone.Half, d = (b - a) / zone.Half;
        float dd = d.LengthSquared(), pd = p.Dot(d), root = pd * pd - dd * (p.LengthSquared() - 1f);
        if (dd < 1e-8f || root <= 0f) return 0f;
        root = Mathf.Sqrt(root);
        return Mathf.Max(0f, Mathf.Min(1f, (-pd + root) / dd) - Mathf.Max(0f, (-pd - root) / dd)) * a.DistanceTo(b);
    }
}

// The organs of one body, each fine, damaged or ruptured. No nodes involved. What it means for the owner, Combatant sees to
public sealed class Organs
{
    public static OrganRules Rules { get; set; } = new();
    public static Func<float> Roll { get; set; } = new RandomNumberGenerator().Randf;       // its own dice, so that nothing else's change
    public static event Action<Combatant, int> Killed;      // whom, and which of theirs
    internal static void TellKilled(Combatant who, int organ) => Killed?.Invoke(who, organ);

    public const float Deep = 0.03f;            // this much of a zone cut through ruptures it
    public const float MendTime = 40f;          // seconds for one that is only damaged. A ruptured one doesn't mend by itself

    public BodyPlan Plan { get; init; } = BodyPlan.Person;
    public event Action<string> Worsened;       // "Liver ruptured"

    private readonly int[] _state;
    private readonly bool[] _dressed, _bruised;
    private readonly float[] _ends, _hitAgo, _mend;

    public Organs()
    {
        int n = Plan.Zones.Length;
        (_state, _dressed, _bruised, _ends, _hitAgo, _mend) = (new int[n], new bool[n], new bool[n], new float[n], new float[n], new float[n]);
        Reset();
    }

    public int Count => Plan.Zones.Length;
    public int State(int organ) => _state[organ];               // 0 fine, 1 damaged, 2 ruptured
    public int State(string name) => _state[Index(name)];
    public int Index(string name) => Array.FindIndex(Plan.Zones, z => z.Name == name);
    public bool JustHit(int organ) => _hitAgo[organ] < 0.4f;
    public bool Dressed(int organ) => _dressed[organ];
    public bool Hurt { get; private set; }                      // any of them

    private bool Paired(int i) => Plan.Zones[i] is { Both: not null, Twin: >= 0 and var twin } && _state[i] == 2 && _state[twin] == 2;
    public OrganEffect Effect(int i) => _state[i] == 0 ? null : Paired(i) ? Plan.Zones[i].Both : _state[i] == 1 ? Plan.Zones[i].Damaged : Plan.Zones[i].Ruptured;
    public bool BleedsInside(int i) => !_dressed[i] && Effect(i) is { Bleed: > 0f };

    // What they add up to. The worst counts, not the sum
    private float Worst(Func<OrganEffect, float> of)
    {
        if (!Hurt) return 1f;
        float worst = 1f;
        for (int i = 0; i < Count; i++) if (Effect(i) is { } e) worst = Mathf.Min(worst, of(e));
        return Mathf.Clamp(1f - (1f - worst) * Rules.Penalty, 0.05f, 1f);
    }
    public float StaminaCap => Mathf.Min(Worst(e => e.StaminaCap), CrackedRib ? 1f - (1f - RibCap) * Mathf.Min(Rules.Penalty, 1f) : 1f);
    public float Regrowth => Worst(e => e.Regrowth);
    public float Pace => Worst(e => e.Pace);
    public bool NoLegs { get { if (Hurt) for (int i = 0; i < Count; i++) if (Effect(i) is { NoLegs: true }) return true; return false; } }
    public bool Bleeding { get { if (Hurt) for (int i = 0; i < Count; i++) if (BleedsInside(i)) return true; return false; } }

    // How far they bend over it, and a cough now and then with a hole in a lung: 0 to 1 each
    public float Fold { get { if (Hurt) for (int i = 0; i < Count; i++) if (_state[i] > 0 && Plan.Zones[i].Folds) return _state[i] == 2 ? 1f : 0.5f; return 0f; } }
    private float _breath;
    public float Cough { get { if (Hurt) for (int i = 0; i < Count; i++) if (_state[i] == 2 && Plan.Zones[i].Both != null) return Mathf.Max(0f, Mathf.Sin(_breath * 14f)) * (_breath % 3.2f < 0.7f ? 1f : 0f); return 0f; } }

    // Every zone that something going this way through this point gets to, and how far through it, in the body's own space
    public static List<(int Organ, float Through)> Along(BodyPlan plan, Vector3 at, Vector3 way, float depth)
    {
        var found = new List<(int, float)>();
        way = way.Normalized();
        Vector3 from = at - way;        // from well outside
        if (depth <= 0f || way == Vector3.Zero || plan.Enters(from, way) is not { } skin) return found;
        Vector3 a = from + way * skin, b = a + way * depth;
        for (int i = 0; i < plan.Zones.Length; i++) if (BodyPlan.Through(plan.Zones[i], a, b) is > 0.001f and var through) found.Add((i, through));
        return found;
    }

    // Whether a cut this long through it ruptures it. Hit again, a damaged one does
    private static bool Ruptures(float through, bool again)
    {
        float odds = through >= Deep || again ? Rules.Rupture : Rules.Rupture - 1f;
        return odds >= 1f || (odds > 0f && Roll() < odds);
    }

    // The ones that are worse for it. Ends is whether any of those is the end at once
    public List<int> Hit(Vector3 at, Vector3 way, float depth, out int ends)
    {
        var worse = new List<int>();
        ends = -1;
        foreach (var (i, through) in Along(Plan, at, way, depth * Rules.Depth))
        {
            _hitAgo[i] = 0f;
            if (_state[i] == 2) continue;
            int to = Ruptures(through, _state[i] == 1) ? 2 : 1;
            if (to <= _state[i]) continue;
            // Where the line meets it, for the neck end of the spine
            float high = at.Y + (way.Z != 0f || way.X != 0f ? way.Y / new Vector2(way.X, way.Z).Length() * 0.05f : 0f);
            Set(i, to);
            worse.Add(i);
            if (to == 2 && (Effect(i).Ends == 0f || high > Plan.Zones[i].EndsAbove)) ends = i;
        }
        return worse;
    }

    public const float UnderBlow = 0.12f, RibCap = 0.8f;    // metres under the skin that a blunt blow still gets to
    public bool CrackedRib { get; private set; }            // until it is treated
    public bool Bruised(int i) => _state[i] == 1 && _bruised[i];

    // A blunt blow here: the organ most under it is bruised, and doesn't bleed, or if it was hurt already a hard one ruptures it. -1 for none
    public int Batter(Vector3 at, Vector3 way, bool hard)
    {
        int under = -1;
        float most = 0f;
        foreach (var (i, through) in Along(Plan, at, way, UnderBlow)) if (Plan.Zones[i].Bruises && through > most) (under, most) = (i, through);
        if (under < 0) return -1;
        _hitAgo[under] = 0f;
        if (_state[under] == 2 || (_state[under] == 1 && !hard)) return -1;
        Set(under, _state[under] + 1, true);
        return under;
    }

    // One more, and the chance is that it goes into the lung on that side
    public void CrackRib(bool left, float intoLung, out int lung)
    {
        lung = -1;
        if (!CrackedRib) { CrackedRib = true; Worsened?.Invoke("Rib cracked"); return; }
        if (Array.FindIndex(Plan.Zones, z => z.Both != null && z.Middle.X < 0f == left) is not (>= 0 and var i) || _state[i] == 2 || Roll() >= intoLung) return;
        Set(lung = i, 2);
    }

    // Puts one in this state, as a hit would
    public void Set(int i, int to, bool bruise = false)
    {
        _bruised[i] = bruise && to == 1;
        (_state[i], _dressed[i], _mend[i], _hitAgo[i], Hurt) = (to, bruise && to == 1, 0f, 0f, true);
        _ends[i] = Effect(i)?.Ends ?? -1f;
        if (Paired(i)) _ends[Plan.Zones[i].Twin] = -1f;     // one clock for the two
        if (to == 0) { Hurt = Array.Exists(_state, s => s > 0); return; }
        string name = Plan.Zones[i].Name;
        Worsened?.Invoke($"{char.ToUpper(name[0])}{name[1..]} {(to == 2 ? "ruptured" : bruise ? "bruised" : "damaged")}");
    }

    // The share of full health lost inside in this time, and which organ gives out now, -1 for none
    public float Tick(float dt, float bleeds, out int gives)
    {
        gives = -1;
        if (!Hurt) return 0f;
        _breath += dt;
        float lost = 0f;
        for (int i = 0; i < Count; i++)
        {
            _hitAgo[i] += dt;
            if (BleedsInside(i)) lost += Effect(i).Bleed * bleeds * dt;
            if (_ends[i] > 0f && (_ends[i] -= dt) <= 0f) { _ends[i] = -1f; gives = i; }
        }
        return lost;
    }

    // Which one is bleeding the most, for whom to blame
    public int Worst()
    {
        int worst = -1;
        for (int i = 0; i < Count; i++) if (BleedsInside(i) && (worst < 0 || Effect(i).Bleed > Effect(worst).Bleed)) worst = i;
        return worst;
    }

    public void Mend(float dt)
    {
        if (!Hurt) return;
        for (int i = 0; i < Count; i++) if (_state[i] == 1 && !BleedsInside(i) && (_mend[i] += dt * Wounds.Rules.Healing) >= MendTime) Set(i, 0);
    }

    // With a kit. In a dungeon the bleeding stops and the organ stays as it is
    public void Dress(bool only)
    {
        if (!only) CrackedRib = false;
        for (int i = 0; i < Count; i++) { _dressed[i] = _state[i] > 0; if (!only && _state[i] > 0) Set(i, 0); }
    }

    public void Reset()
    {
        for (int i = 0; i < Count; i++) (_state[i], _dressed[i], _ends[i], _hitAgo[i], _mend[i]) = (0, false, -1f, 9f, 0f);
        Hurt = CrackedRib = false;
    }
}

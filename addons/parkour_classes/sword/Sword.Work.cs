using Godot;

namespace ParkourClasses;

// How a cut differs from a plain one
public sealed record SwordWork
{
    public float Damage { get; init; } = 1f;        // these three multiply the sword's own
    public float Pace { get; init; } = 1f;          // under 1 is quicker
    public float Knockback { get; init; } = 1f;
    public float Stamina { get; init; } = 6f;
    public float Poise { get; init; } = 14f;
    public bool Grows { get; init; }                // kept down, its button makes a strong one of it, as of a plain cut
    public bool Strong { get; init; }               // and has
    public bool Beats { get; init; }                // knocks a guard aside, or the weapon from the hand of someone already open

    // In place of the sword's own, when set. Seconds are as they pass, before how quick its holder is
    public float? Deals { get; init; }
    public float? WindUp { get; init; }
    public float? Swing { get; init; }
    public float? Recover { get; init; }
    public float? Pushes { get; init; }             // knockback, m/s
    public SteerPath Path { get; init; }            // of this strike alone
    public float StartsAt { get; init; }            // how far along its path the hand already is when it goes, 0..1
    public System.Func<Combatant, float> Against { get; init; }     // times the damage, asked once as it lands on them
    public (StrikeHeight Height, bool Round)? Coming { get; init; }
    public System.Func<HitInfo, HitInfo> Shape { get; init; }       // last word on the blow
}

// What a class that knows the sword does with it, beyond Swing and Break
public partial class Sword
{
    private static readonly SwordWork Plain = new();
    // A cut whose button is still down this long after it began is a strong one. A thrust has only one strength
    public static readonly SwordWork Power = new() { Strong = true, Damage = 1.6f, Pace = 1.5f, Knockback = 1.5f, Stamina = 12f, Poise = 26f };
    public const float PowerAfter = 0.18f;          // seconds
    public bool Pressing { get; set; }              // the host: that button is down
    private bool _mayGrow;
    public float Waiting => State == SwordState.WindUp && _mayGrow ? Mathf.Clamp(_time / PowerAfter, 0f, 0.95f) : 0f;      // for a button kept down to count, 0 to 1

    // Draws further back, from where it has got to. A quick blow waits at the top of its wind-up until it is clear whether the button stays down
    private void Grow(float dt)
    {
        if (!_mayGrow) return;
        if (!Pressing) { _mayGrow = false; return; }
        if (_time < PowerAfter) { _length = Mathf.Max(_length, _time + dt * 1.01f); return; }
        _mayGrow = false;
        if (!Fighter.Spend(Power.Stamina - Plain.Stamina, true)) return;
        float left = Mathf.Max(WindUpNow * _pace, PowerAfter) * Power.Pace - _time;
        _work = _work == Plain ? Power : _work with { Damage = Power.Damage, Knockback = Power.Knockback, Poise = _work.Poise * Power.Poise / Plain.Poise, Strong = true };
        (_pace, _start) = (_pace * Power.Pace, Pose);
        Enter(SwordState.WindUp, left);
    }

    private SwordWork _work = Plain;
    private bool _feint;

    public SwordWork Work => _work;                 // the latest cut
    public bool Disarms { get; set; } = true;       // whether a beat may take the weapon of someone open
    public Vector2 Side => Spot.Length() > 0.35f ? Spot : new Vector2(0.8f, 0.6f);     // where a cut would start

    // Free for a new cut, or nearly through with the last
    public bool CanCut => Usable && _bind == null && (State == SwordState.Ready || (State == SwordState.Recover && _time >= _length * 0.45f));
    public bool CanFeint => CanCut || (Usable && State == SwordState.WindUp && !_feint);

    // A cut from this side, or a thrust from the middle, in place of Swing's own
    public bool Do(Vector2 from, SwordWork work) => CanCut && Begin(from, work);

    // Shows a cut and calls it off, and the blade is then on the other side. During a wind-up it calls that one off
    public bool Feint()
    {
        if (!CanFeint) return false;
        if (State == SwordState.WindUp) { CallOff(); return true; }
        if (!Begin(Side, Plain with { Stamina = 4f })) return false;
        Spot = _from;
        return _feint = true;
    }

    private void CallOff()
    {
        Fighter.Spend(CombatRules.FeintCost);
        foreach (var foe in Combatant.All) if (foe != Fighter && foe.Team != Fighter.Team && foe.FallsForFeints && CombatRules.InReach(Fighter.Body.GlobalPosition, Fighter.Facing, 3f, 1.8f, foe.Body.GlobalPosition, foe.Radius)) foe.Fool(0.7f);
        _feint = _queued = false;
        (Spot, _rest) = (_from == Vector2.Zero ? new Vector2(-0.8f, 0.6f) : new Vector2(-_from.X, _from.Y).LimitLength(0.9f), 0.7f);
        _flipped = Spot.X < 0f;
        Fighter.BlowIn = 0f;
        Enter(SwordState.Recover, 0.06f);
    }

    public static bool IsOpen(Combatant foe) => foe.Exposed > 0f || foe.Stunned > 0f;

    private void Beat(Combatant foe, bool open)
    {
        if (open && Disarms && KnockAway(foe)) return;
        foe.Unbalance(15f, 0.35f);
        foe.Exposed = Mathf.Max(foe.Exposed, 0.9f);
    }

    // Whatever weapon is in their hand, out of it. False when there is none
    private bool KnockAway(Combatant foe)
    {
        if (!Strip(foe)) return false;
        Disarmed?.Invoke(true);
        return true;
    }

    // The same, whoever or whatever did it
    internal static bool Strip(Combatant foe)
    {
        var theirs = foe.Sword is { Drawn: true } sword ? sword : null;
        if (theirs == null && !foe.Armed) return false;
        if (theirs != null) theirs.Lose(); else Disarm(foe);
        theirs?.Disarmed?.Invoke(false);
        return true;
    }

    private static void Disarm(Combatant foe)
    {
        bool tied = foe.Sword is { Kind.Tied: true } line && (!foe.Armed || foe.Holding == line.Item);      // on its line: nothing to lie about
        if (LooseWeapon.Drops.Real && !tied)
        {
            LooseWeapon.Drop(foe, ClassController.Lost(foe, foe.Holding ?? (foe.Sword is { } was && !foe.Armed ? was.Item : ParkourWeapons.WeaponItem.New(ParkourWeapons.Weapon.Knife))));
            if (foe.Sword != null) foe.Sword.Item = foe.Sword.Item.Another(true);
        }
        (foe.Armed, foe.Holding) = (false, null);
        foe.Unbalance(10f, 0.5f);
        foe.Exposed = Mathf.Max(foe.Exposed, 1f);
    }
}

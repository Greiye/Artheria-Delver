using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Fire, water, cold and lightning, and what each does to the others: water puts out fire and carries a shock on, cold bites deeper
// into the wet, and heat thaws. Everything that burns, soaks, chills or shocks someone goes through here.
public partial class Combatant
{
    public Statuses Statuses { get; } = new();
    public event Action<Condition> Afflicted;          // set alight, soaked, frozen or shocked just now. For sounds, sparks and grips

    // Seconds left of each
    public float Marked { get => Statuses[Condition.Marked]; set => Statuses[Condition.Marked] = value; }                 // takes more damage
    public float Buffed { get => Statuses[Condition.Buffed]; set => Statuses[Condition.Buffed] = value; }                 // deals more damage
    public float Slowed { get => Statuses[Condition.Slowed]; set => Statuses[Condition.Slowed] = value; }
    public float Rooted { get => Statuses[Condition.Rooted]; set => Statuses[Condition.Rooted] = value; }
    public float Hasted { get => Statuses[Condition.Hasted]; set => Statuses[Condition.Hasted] = value; }
    public float Rallied { get => Statuses[Condition.Rallied]; set => Statuses[Condition.Rallied] = value; }              // gets its stamina back faster
    public float LightFooted { get => Statuses[Condition.LightFooted]; set => Statuses[Condition.LightFooted] = value; }  // dodges and parkour cost it less
    public float Firm { get => Statuses[Condition.Firm]; set => Statuses[Condition.Firm] = value; }                       // can't be thrown off balance
    public float Asleep { get => Statuses[Condition.Asleep]; set => Statuses[Condition.Asleep] = value; }                 // on the floor until this runs out or something hits it
    public float Burning { get => Statuses[Condition.Burning]; set => Statuses[Condition.Burning] = value; }
    public float Frozen { get => Statuses[Condition.Frozen]; set => Statuses[Condition.Frozen] = value; }                 // solid: no moving at all, and the next blow hurts more
    public float Shocked { get => Statuses[Condition.Shocked]; set => Statuses[Condition.Shocked] = value; }              // muscles locked

    // 0 to 1
    public float Wet { get => Statuses[Condition.Wet]; set => Statuses[Condition.Wet] = Mathf.Min(1f, value); }
    public float Chilled { get => Statuses[Condition.Chilled]; set => Statuses[Condition.Chilled] = Mathf.Min(1f, value); }

    public float WetTo { get; private set; } = 9f;  // how far up, in metres on someone who stands
    public bool ShowsWet { get; set; }              // its own look does, so that StatusLook need not
    public bool Insulated { get; set; }             // a shock does nothing to it

    public const float FreezeTime = 3f, Unfreezable = 4f, ThawedTo = 0.4f, Struggled = 0.15f, ShatterPoise = 10f;   // seconds, seconds after, chill left, seconds each push is worth
    public const float WetBurn = 2.5f, DryPerBurn = 0.4f, ThawPerBurn = 0.35f, RollOut = 1.5f, WetChill = 2f;       // seconds of fire all the water puts out; wet and chill gone for each second of it
    public const float Conducts = 2.5f, ShockPassed = 0.6f, ShockWet = 1.5f, LongestShock = 1.2f, ShockAgain = 2f, ShockDrops = 0.35f;     // metres to the next wet one, the share they get
    private float _iceproof, _shockproof;

    // Set alight for this many seconds, or dried and thawed first
    public void Ignite(float seconds)
    {
        if (seconds <= 0f || !IsAlive) return;
        float dries = Mathf.Min(seconds, Wet * WetBurn);
        Wet -= dries * DryPerBurn;
        if (Frozen > 0f) Thaw();
        Chilled -= seconds * ThawPerBurn;
        if ((seconds -= dries) <= 0f) return;
        bool new_ = Burning <= 0f;
        Burning = Mathf.Max(Burning, seconds);
        if (!new_) return;
        Frighten(FearRules.OnFire);
        Afflicted?.Invoke(Condition.Burning);
    }

    // 1 is through and through, as in a pool. Up to this height, which is all of them unless they stood in it
    public void Soak(float much = 1f, float upTo = 9f)
    {
        if (much <= 0f || !IsAlive) return;
        Burning -= much * WetBurn;
        if (much >= 1f) Burning = 0f;
        bool new_ = Wet < 0.1f;
        WetTo = new_ ? upTo : Mathf.Max(WetTo, upTo);
        Wet = Mathf.Max(Wet, much);
        if (new_) Afflicted?.Invoke(Condition.Wet);
    }

    // At 1 they freeze solid. The wet get there twice as fast, the enduring slower
    public void Chill(float much)
    {
        if (much <= 0f || !IsAlive || Frozen > 0f) return;
        if (Burning > 0f) { Burning -= much / ThawPerBurn; return; }
        Chilled += much * (1f + (WetChill - 1f) * Wet) * CharacterStats.Scale(Stats.Endurance, 1.4f, 0.5f) / Weight;
        if (Chilled < 1f || _iceproof > 0f || Endless) return;
        Frozen = FreezeTime;
        Guarding = false;
        Afflicted?.Invoke(Condition.Frozen);
    }

    public void Thaw()
    {
        if (Frozen <= 0f) return;
        (Frozen, Chilled, _iceproof) = (0f, Mathf.Min(Chilled, ThawedTo), Unfreezable);
        Stunned = Mathf.Min(Stunned, 0.1f);
    }

    // One push against the ice
    public void Struggle()
    {
        if (Frozen <= 0f) return;
        float left = Frozen - Struggled * CharacterStats.Scale(Stats.Strength, 0.6f, 2f);
        if (left > 0f) Frozen = left; else Thaw();
    }

    // Locks every muscle for as long as it lasts, may open the hand, and goes on to whoever else is wet close by. Both sides alike
    public void Shock(float seconds) => Shock(seconds, null);
    private void Shock(float seconds, HashSet<Combatant> been)
    {
        if (seconds <= 0f || !IsAlive || Insulated || _shockproof > 0f || Invulnerable > 0f || been?.Contains(this) == true) return;
        bool wet = Wet > 0.1f;
        float locked = Mathf.Min(LongestShock, seconds * (wet ? ShockWet : 1f)) / Weight;
        (Shocked, Stunned, Guarding, _shockproof) = (Mathf.Max(Shocked, locked), Mathf.Max(Stunned, locked), false, locked + ShockAgain);
        Afflicted?.Invoke(Condition.Shocked);
        if (HeldBy == null && ClassController.HasWeapon(this) && GD.Randf() < ShockDrops * LooseWeapon.Drops.Grip * Mathf.Min(1f, locked / 0.5f)) ClassController.KnockLoose(this);
        if (!wet) return;
        (been ??= new()).Add(this);
        for (int i = 0; i < _all.Count; i++)
        {
            var other = _all[i];
            if (other == this || !other.IsAlive || other.Wet <= 0.1f || other.Body == null || other.Body.GlobalPosition.DistanceTo(Body.GlobalPosition) > Conducts) continue;
            if (been.Contains(other) || other._shockproof > 0f) continue;
            CombatFx.Beam(Body.GetParent(), Area.Middle(this), Area.Middle(other), CombatFx.Steel, 0.2f, 0.02f);
            other.Shock(seconds * ShockPassed, been);
        }
    }

    // A roll on the ground smothers the flames
    public void Smother() => Burning -= RollOut;

    // What a blow that got through leaves
    private void Afflict(HitInfo hit)
    {
        Slowed = Mathf.Max(Slowed, hit.Slow);
        Rooted = Mathf.Max(Rooted, hit.Root);
        // Cold air bites by how wet they are
        Chill(hit.Chill + hit.Wind * Wet);
        Soak(hit.Wet);
        Ignite(hit.Burn);
        Shock(hit.Shock);
        Frighten(hit.Fright);
    }

    private void TickStatuses(float dt)
    {
        if (Asleep > 0f) (Stunned, Floored, Guarding) = (Mathf.Max(Stunned, 0.15f), Mathf.Max(Floored, 0.15f), false);
        if (Frozen > 0f)
        {
            (Stunned, Guarding) = (Mathf.Max(Stunned, 0.1f), false);
            if (Frozen <= dt || !IsAlive) Thaw();
        }
        (_iceproof, _shockproof) = (Mathf.Max(0f, _iceproof - dt), Mathf.Max(0f, _shockproof - dt));
        bool burns = Burning > 0f;
        Statuses.Tick(dt);
        if (Slowed <= 0f && Hasted <= 0f && Buffed <= 0f && Rallied <= 0f && LightFooted <= 0f && Firm <= 0f) SongLevel = 1;
        if (burns && (_burn += dt) >= CombatRules.BurnEvery) { _burn = 0f; Suffer(CombatRules.BurnDamage); }
    }
}

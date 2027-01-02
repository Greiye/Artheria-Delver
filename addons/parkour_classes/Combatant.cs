using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Someone who can fight and be hit. A child of the body, at its feet. The host calls Tick every physics frame.
[GlobalClass]
public partial class Combatant : Node3D
{
    public const string Group = "combatants";

    // Everyone in the tree, kept by hand so hot paths need no GetNodesInGroup scan or array.
    // Same membership as the group: in on _EnterTree, out on _ExitTree.
    private static readonly List<Combatant> _all = new();
    public static IReadOnlyList<Combatant> All => _all;
    public const uint FighterLayer = 4;     // physics layer 3. Not layer 1: the motor climbs and vaults whatever is on that

    [Export] public CharacterBody3D Body { get; set; }      // defaults to the parent
    [Export] public int Team { get; set; }
    // An ally's leader: its looks and shots go past them
    public Combatant Leader { get; set; }
    // One query for all the rays of this fighter, past their own body and whoever leads them
    internal PhysicsRayQueryParameters3D RayPast(Vector3 from, Vector3 to, uint mask)
    {
        if (_ray == null || _rayLeader != Leader || _rayBody != Body) (_ray, _rayLeader, _rayBody) = (new PhysicsRayQueryParameters3D { Exclude = Own }, Leader, Body);
        (_ray.From, _ray.To, _ray.CollisionMask) = (from, to, mask);
        return _ray;
    }
    private PhysicsRayQueryParameters3D _ray;
    private Combatant _rayLeader;
    private CharacterBody3D _rayBody;
    internal Godot.Collections.Array<Rid> Own => Leader == null ? new() { Body.GetRid() } : new() { Body.GetRid(), Leader.Body.GetRid() };
    [Export] public float MaxHealth { get; set; } = 100f;
    [Export] public float Radius { get; set; } = 0.35f;
    [Export] public float Size { get; set; } = 1f;                 // next to a grown person of 1.8 m
    [Export] public float Weight { get; set; } = 1f;               // heavy ones are hard to push and stagger, and push harder
    [Export] public float Might { get; set; } = 1f;                // multiplies the damage it deals
    [Export] public float StaminaRegrowth { get; set; } = 24f;      // per second
    public float Fed { get; set; } = 1f;                            // times that: under 1 when hungry
    [Export] public float GuardRegrowth { get; set; } = 8f;
    [Export] public float GuardBreakStun { get; set; } = 0.9f;
    [Export] public CharacterStats Stats { get; set; } = new();     // strength, endurance, wisdom, charisma, intellect, willpower

    public float Health { get; set; } = 100f;
    public float Stamina { get; set; } = StaminaPool;
    public float MostStamina { get; set; } = StaminaPool;       // the character's own: see DodgeRules for how it grows
    public const float StaminaPool = 60f, StaminaCeiling = 90f;
    public float StaminaCap { get; set; } = 1f;                 // the share of it that can be had just now
    public float FullStamina => MostStamina * StaminaCap * (HasOrgans ? Organs.StaminaCap : 1f);
    public bool Endless { get; set; }                           // health and stamina stay full, and nothing is ever broken
    public bool Guarding { get; set; }
    public Func<HitInfo, bool> Covers { get; set; }             // which blows from the front a guard stops. Null is all of them
    public float Leak { get; set; } = CombatRules.BlockedDamage;    // the share of a blocked blow's damage that still hurts
    public float BlockCost { get; set; } = 1f;      // times the stamina a block takes
    public Sword Limb { get; set; }                 // a fist or foot of its own that is steered, the right one of the pair
    public Sword Sword { get; set; }                // with one drawn, only its blade stops a blow
    public bool Resting { get; set; } = true;       // false stops stamina growing back

    // Seconds left of each
    public float Stunned { get; set; }
    public float Invulnerable { get; set; }
    public bool Ducking { get; set; }               // blows pass overhead, but not one at the legs, a shot or a blade that reaches down

    public float Opened { get; set; } = 1f;         // times the damage taken, for as long as something leaves them open
    public float Exposed { get; set; }              // off balance after a shove: blows hurt far more
    public float Floored { get; set; }              // on their back after a throw. For the body's owner to show and to get up from
    public bool FaceDown { get; set; }              // on their front instead
    public float Rising { get; set; }               // still getting up: the host says for how long, and steered fists or feet wait for it
    public float Yielded { get; set; }              // has given up for now
    public const float Surrender = 60f;             // seconds of it, once spared
    public bool Tough { get; set; }                 // ordinary blows wear it down but don't end it. Off balance, it can be finished
    public const float ToughLeft = 0.1f;            // the share of health they leave it
    private float Least => Endless ? 1f : Tough ? Mathf.Min(Health, MaxHealth * ToughLeft) : 0f;
    public bool Armed { get; set; }                 // has a blade that can be taken away
    public ParkourWeapons.WeaponItem Holding { get; set; }     // which one. Null is a knife of no note
    public ParkourWeapons.Weapon Arms { get; set; }            // without a class: the sort it fights with, and would pick up
    public LooseWeapon Dropped { get; set; }        // the last one knocked out of its hand
    public bool MissesWeapon => IsInstanceValid(Dropped) && Dropped.Waits(this);     // and it lies where it can go and get it
    public float BlowIn { get; set; }               // seconds until the attack it is winding up lands. 0 when it isn't
    public (StrikeHeight Height, bool Round) Coming { get; set; }   // what that attack looks like
    public int Agility { get; set; } = CharacterStats.Normal;
    public bool Tired { get; private set; }         // spent more than there was, and hasn't got its breath back
    public Avoid Avoiding { get; set; }             // out of the way of one kind of blow just now
    private bool Avoids(HitInfo hit) => hit is { Height: { } height, Ranged: false, OnBlade: false } && Avoiding switch
    {
        Avoid.Duck => height == StrikeHeight.High,
        Avoid.LegLift => height == StrikeHeight.Low,
        Avoid.Lean => height != StrikeHeight.Low && !hit.Round,
        _ => false,
    };

    // Little enough left that this one could talk them out of fighting
    public bool Cows(Combatant other) => other.Health < other.MaxHealth * Stats.YieldBelow;

    // Balance. Heavy blows wear it down, and at nothing they stagger: open to a finisher until it is back
    public float Poise { get; set; } = CombatRules.PoisePool;
    public float MostPoise => CombatRules.PoisePool * Mathf.Sqrt(Weight);
    public float Breathless { get; set; }           // seconds until stamina grows back again
    public bool FallsForFeints { get; set; }        // its guard goes to where the feint was, so the blow after one gets past
    public float Rebuffs { get; set; }              // balance it costs whoever hits its guard hand to hand
    public bool KickOpens { get; set; }             // a kick at its guard throws it open
    public Func<HitInfo, BodyZone[], (float Damage, float Poise)> Build { get; set; }      // what the body it has makes of a blow, by where that lands
    public float Bulk { get; set; }                 // Armour that is part of the body
    public float Fooled { get; private set; }       // seconds left of guarding against a blow that isn't coming
    private float _wary;
    public const float WindedStun = 0.9f, Wary = 2.5f;

    // Falls for a feint, but not twice running
    public bool Fool(float seconds)
    {
        if (!IsAlive || Stunned > 0f || HeldBy != null || _wary > 0f) return false;
        (Fooled, _wary) = (seconds, seconds + Wary);
        return true;
    }

    // Loses this much breath. The last of it leaves them bent over
    public void Wind(float stamina)
    {
        Breathless = Mathf.Max(Breathless, 1.5f);
        if (Stamina <= 0f || (Stamina = Mathf.Max(0f, Stamina - stamina)) > 0f) return;
        Stunned = Mathf.Max(Stunned, WindedStun);
        Guarding = false;
    }

    public float Armour { get; set; }               // blows with less poise than this don't interrupt or unbalance
    public float Staggered { get; private set; }

    // Seconds left of each, as above
    public float Parrying { get; set; }             // turns aside one attack from the front
    public float Wading { get; set; } = 1f;         // the share of its speed left in water and the like. The host sets it
    public bool Swims { get; set; }                 // in too deep to stand. For the body's owner, who keeps it up
    public bool Submerged { get; set; }             // and with the head under. Blows from there or to there: see CombatRules.UnderWater
    public int SongLevel { get; set; } = 1;         // 1 to 3: how strong the song is that hastes, emboldens or slows it
    public float MoveCost => LightFooted <= 0f ? 1f : SongLevel switch { 1 => 0.5f, 2 => 0.25f, _ => 0f };
    public bool Staggers { get; set; }          // the next blow of theirs that gets through has whoever it hits reeling
    public void EndSong() => Hasted = Buffed = Slowed = Rallied = LightFooted = Firm = 0f;
    public float BlowPace { get; set; } = 1f;      // its own, set by whoever tunes it: under 1, every blow takes longer
    public float Quicken => (Hasted > 0f ? CombatRules.HasteBlows + CombatRules.PerLevel * (SongLevel - 1) : 1f) * Statuses.Tempo * BlowPace;     // how much sooner its own attacks are done
    public float Lured { get; set; }                // drawn to a noise. Players needn't mind it
    public Vector3 LuredTo { get; set; }

    public float Shield { get; set; }               // taken before health
    public float Height { get; set; } = 1.8f;       // how tall it stands just now, for what passes over the low
    public float Pace => Rooted > 0f ? 0f : (Slowed > 0f ? CombatRules.SlowPace - CombatRules.PerLevel * (SongLevel - 1) : 1f) * (Hasted > 0f ? CombatRules.HastePace + CombatRules.PerLevel * (SongLevel - 1) : 1f) * (Crawling ? 1f : HurtPace);
    private float _burn;

    public Vector3 HeadShift { get; set; }          // how far a slip has the head from where it would be, metres
    public bool HeadOffLine => HeadShift.Length() > 0.2f;

    public Wounds Wounds { get; } = new();          // the state of each part of the body

    // What breaks do to it: a limb that hangs loose, and no standing on a broken leg
    public bool IsPlayer { get; set; }
    public bool Bystander { get; init; }            // no one to fight: only a body that shows what has hit it. See Bystanders
    private bool Maimed => !IsPlayer || Wounds.Rules.PlayerToo;
    public bool Limp(BodyZone zone) => Wounds.Rules.LimpLimbs && Maimed && Wounds.Broken(zone) && (zone < BodyZone.LeftLeg || OffLegs);
    public bool Limping => IsAlive && Maimed && !OffLegs && Wounds.BrokenOf(Wounds.Legs) == 1;      // still up, on the other one
    private bool OffLegs => Crawling || !IsAlive || Floored > 0f || HeldBy != null || Carried;
    public bool Crawling => IsAlive && Wounds.Rules.Crawl && Maimed && (LegsGone >= Wounds.Rules.CrawlLegs || (HasOrgans && Organs.NoLegs));
    public int LimpArms => (Limp(BodyZone.LeftArm) ? 1 : 0) + (Limp(BodyZone.RightArm) ? 1 : 0);

    public float Shows { get; set; } = 1f;          // how far off it is seen, against an enemy's usual sight: a torch in the dark shows it further off, the dark alone hides it
    public bool Hidden { get; set; }                // opponents shouldn't notice it from a distance

    public Combatant HeldBy { get; set; }
    public bool Carried { get; set; }               // held or thrown: something else moves the body, so the host shouldn't

    // While someone else moves this body about: where its model should be (feet at the origin, facing +Z), and how far it is there
    public Transform3D HeldPose { get; set; }
    public float HeldPoseWeight { get; set; }
    public Combatant Cover { get; set; }            // someone held in front, who takes what comes from ahead
    public Func<HitInfo, bool> Screen { get; set; } // something held up in front that stops this one, if it answers true
    public Vector3 Lean { get; set; }               // the way someone being dragged is tipped, in radians

    // A model standing here, tipped about its chest with the feet still on the floor
    public Transform3D Leaning(Transform3D model)
    {
        float tip = Lean.Length();
        if (tip < 0.01f) return model;
        var turn = new Basis(Vector3.Up.Cross(Lean / tip), tip);
        Vector3 chest = model.Origin + Vector3.Up;
        return new(turn * model.Basis, chest - turn * Vector3.Up - Vector3.Up * (1f - Mathf.Cos(tip)));
    }
    public float HeldPace { get; set; }             // how fast that plays. 0 is up to the host
    public string HeldClip { get; set; } = "";      // what its limbs do in the meantime. Empty is up to the host

    public bool IsAlive => Health > 0f;
    public Vector3 Facing => new Vector3(-Body.GlobalBasis.Z.X, 0f, -Body.GlobalBasis.Z.Z).Normalized();
    public Vector3 Push => _knocked + Lunge;        // for the host to add to its own velocity
    public Vector3 Lunge { get; set; }              // m/s, going into a blow of its own
    private Vector3 _knocked;
    private float _sinceHit = 9f;

    public event Action<HitInfo, HitResult, float> Struck;      // the last is the damage taken
    public event Action<HitInfo> Parried;
    public event Action Died;

    public override void _EnterTree()
    {
        Body ??= GetParent() as CharacterBody3D;
        if (Bystander) return;
        AddToGroup(Group);
        if (!_all.Contains(this)) _all.Add(this);
    }

    public override void _ExitTree() => _all.Remove(this);

    public override void _Ready()
    {
        (Health, Poise) = (MaxHealth, MostPoise);
        Organs.Worsened += Ail;
        Parts.Worsened += Ail;
        Wounds.Useless = limb => HasSmall && Parts.Useless(limb);
    }

    // Where nobody can hurt anybody, a town: no blow from or to there does a thing. Falls, fire and water still do. Null is nowhere
    public static Func<Vector3, bool> Peace { get; set; }
    private static bool Safe(Combatant who) => Peace != null && IsInstanceValid(who?.Body) && Peace(who.Body.GlobalPosition);

    public HitResult Take(HitInfo hit)
    {
        if (hit.Source != null && (Safe(this) || Safe(hit.Source))) return HitResult.None;
        if (!IsAlive || (hit.Source != null && (Downed || (hit.Source != this && hit.Source.Team == Team)))) return HitResult.None;
        if (Submerged || hit.Source is { Submerged: true })
        {
            if (hit.Burn > 0f) return HitResult.None;       // fire goes out
            hit = hit with { Damage = hit.Damage * CombatRules.UnderWater(hit) };
        }
        bool atHead = hit.On is [BodyZone.Head] || (hit.On == null && hit.At is { } aimed && ZoneAt(aimed) == BodyZone.Head);
        if (Invulnerable > 0f || (SlipsFor > 0f && hit.Swept && hit.Source != null && hit.Source == Slips) || (HeadOffLine && atHead && !hit.Touched) || Avoids(hit) || (Ducking && hit is { Ranged: false, Swept: false, OnBlade: false } && hit.On is not [BodyZone.LeftLeg or BodyZone.RightLeg, ..])) { Struck?.Invoke(hit, HitResult.Evaded, 0f); return HitResult.Evaded; }

        Vector3 here = Body.GlobalPosition, from = hit.Source?.Body.GlobalPosition ?? here - hit.Direction;
        if (Cover is { IsAlive: true } cover && CombatRules.GuardCovers(from, here, Facing)) { cover.Take(hit with { Source = this, Unblockable = true, Knockback = 0f }); return HitResult.Blocked; }
        if (Screen != null && !hit.Unblockable && CombatRules.GuardCovers(from, here, Facing) && Screen(hit)) { Struck?.Invoke(hit, HitResult.Blocked, 0f); return HitResult.Blocked; }
        var (blade, turned) = hit.Swept || hit.Unblockable ? default : Sword is { Drawn: true } ? Sword.Answer(hit) : Limb is { Drawn: true } arm && !hit.Ranged && (arm.InSteel || (arm.Kind.Body.AnswersBlows && !hit.Cuts)) ? Limb.Answer(hit) : default;
        bool opens = KickOpens && hit.Kick;
        if ((Parrying > 0f && !hit.Unblockable && !opens && CombatRules.GuardCovers(from, here, Facing)) || turned)
        {
            Parrying = 0f;
            if (Sword is { Drawn: true } && !hit.Ranged) Sword.Parried();
            if (!hit.Ranged) hit.Source?.Unbalance(CombatRules.ParryPoise, hit.Recover + CombatRules.ParryStun);
            Hearten(FearRules.Parrying);
            Parried?.Invoke(hit);
            Struck?.Invoke(hit, HitResult.Evaded, 0f);
            return HitResult.Evaded;
        }
        bool blocked = hit.OnBlade || blade || (Guarding && !hit.Unblockable && !hit.Riposte && !((hit.Drain > 0f || FallsForFeints) && Fooled > 0f) && CombatRules.GuardCovers(from, here, Facing) && (Covers?.Invoke(hit) ?? true));
        float damage = hit.OnBlade ? 0f : CombatRules.Damage(hit, CombatRules.IsBehind(from, here, Facing), blocked, hit.Source is { Buffed: > 0f }, Marked > 0f, blade ? CombatRules.BlockedDamage : Leak);
        if (hit.Source is { Buffed: > 0f, SongLevel: > 1 } sung) damage = Mathf.Round(damage * (1f + CombatRules.PerLevel * (sung.SongLevel - 1) / CombatRules.BuffedMult));
        if (hit.Source is { Might: not 1f }) damage = Mathf.Round(damage * hit.Source.Might);
        bool iced = Frozen > 0f;
        if (Exposed > 0f || iced) damage = Mathf.Round(damage * CombatRules.ExposedMult);
        if (Opened != 1f) damage = Mathf.Round(damage * Opened);
        if (iced && hit.Poise >= ShatterPoise) Thaw();
        // A guard is held up with the arms, so they take what gets through
        var on = hit.Boxing ? [hit.BodyShot ? BodyZone.Torso : BodyZone.Head] : blocked ? Wounds.Arms : hit.On ?? [BodyZone.Torso];
        float costs = 1f;
        if (Wounds.Enabled && !blocked && !hit.Boxing && hit.At is { } point && ZoneAt(point, hit.Along != null ? default : Floored > 0f ? hit.Path ?? hit.Direction : hit.Direction) is { } zone) (on, costs) = ([zone], Wounds.Costs(zone));
        var small = blocked || !Wounds.Enabled || hit.Boxing || hit.On != null ? default : Finds(hit);
        if (small.Weapon || small.Part != null)
        {
            var end = small.Part is { } part ? SmallTargets.ZoneOf(part) : BodyZone.RightArm;
            (on, costs) = ([end], Wounds.Costs(end) * (small.Weapon ? 0.2f : 1f));
        }
        var (hurts, shakes) = blocked ? (1f, 1f) : Build?.Invoke(hit, on) ?? (1f, 1f);
        if (!blocked) hit = PastArmor(hit, on);
        if (!blocked && Wear != null) foreach (var piece in Worn) if (System.Array.Exists(on, piece.Covers)) Wear.Use(piece.Id, Wear.PerBlow);
        bool blunt = !blocked && hit.Crush > 0f && Organs.Rules.Blunt;
        float force = blunt ? Force(hit, damage, on) : 0f;
        bool winds = force > 0f && !hit.Boxing && on is [BodyZone.Torso] && Stamina > 0f && !Endless;
        damage = Mathf.Round(damage * costs * hurts * (blocked ? 1f : ThroughArmor(on, blunt)) * (winds ? WindedShare : 1f));
        float poise = hit.Poise * shakes, armour = Mathf.Max(Armour, Bulk);
        float soaked = Mathf.Min(Shield, damage);
        (Shield, damage) = (Shield - soaked, damage - soaked);
        float least = Mathf.Max(hit.NeverKills ? 1f : 0f, Least);
        bool spent = Tough && !blocked && Health - damage < least;
        bool down = Kneels && !Downed && !Endless && hit is { Source: not null, NeverKills: false } && (Tough ? spent : Health - damage <= 0f);
        Health = Mathf.Max(down ? 1f : least, Health - damage);
        LastHit = on.Length == 1 ? on[0] : null;
        Blow = blocked ? hit with { At = null, Along = null } : hit;
        float grip = Grips.Of(this);        // as it was when the blow came
        if (Wounds.Enabled && !Endless) Wounds.Take(damage / costs, on, hit.Cuts && !blocked, false);
        bool stood = Floored <= 0f;
        if (hit.Boxing)
        {
            Vector3 toAttacker = from - here;
            float sideSign = BoxerZones.SideSign(Facing, toAttacker, hit.LeftHand);
            bool anatomicalLeft = Mathf.Abs(sideSign) < BoxerZones.AmbiguousSide
                ? LeadLeft == StanceRules.LeadInjured(Wounds.Roll())   // lead side weighted 65/35
                : sideSign < 0f;
            LastBoxZone = BoxerZones.ZoneFor(hit.BodyShot, anatomicalLeft);
            BoxFlash = 0.35f;
            // A clean punch always reads: flinch, and a crippled head goes down.
            if (!blocked && damage > 0f)
            {
                Stunned = Mathf.Max(Stunned, hit.BodyShot ? 0.10f : 0.16f);
                if (!hit.BodyShot && Wounds.Enabled && Wounds.Crippled(BodyZone.Head) && IsAlive)
                    (Floored, Stunned) = (Mathf.Max(Floored, 1.6f), Mathf.Max(Stunned, 1.6f));
            }
        }
        _knocked = new Vector3(hit.Direction.X, 0f, hit.Direction.Z).Normalized() * hit.Knockback * (blocked ? 0.4f : 1f) * (hit.Source?.Weight ?? 1f) / Weight;
        (_passed, _sinceHit, Asleep) = (false, 0f, 0f);
        if (blocked)
        {
            if (Rebuffs > 0f && !opens && !hit.Ranged) hit.Source?.Unbalance(Rebuffs, 0.3f);
            Stamina = Mathf.Max(0f, Stamina - hit.Damage * CombatRules.BlockStamina * (blade ? 1f : BlockCost));
            if (Stamina <= 0f) { Guarding = false; Stunned = Mathf.Max(Stunned, GuardBreakStun); }
            else if (opens) { Unbalance(0f, 0.9f); Exposed = Mathf.Max(Exposed, 1.4f); }
            // It shakes them too, and with none of their balance left the guard gives way
            else if (!blade && !hit.OnBlade && Staggered <= 0f && (Poise -= hit.Poise * CombatRules.BlockedPoise) <= 0f) Stagger(CombatRules.StaggerTime);
        }
        else
        {
            float stun = hit.Poise > 0f && poise < armour ? 0f : CombatRules.StunOn(Weight, hit.Stun, damage);
            Stunned = Mathf.Max(Stunned, stun);
            // With nothing left to take, the next one has them reeling
            if (spent) Unbalance(Poise, 0f); else if (poise >= armour) Unbalance(poise, 0f);
            if (hit.Source is { Staggers: true } && hit.Source != this) { hit.Source.Staggers = false; if (Staggered <= 0f) Unbalance(Poise, 0f); }
            Afflict(hit);
            if (hit.Floor > 0f) (Floored, Stunned) = (Mathf.Max(Floored, hit.Floor), Mathf.Max(Stunned, hit.Floor));
            if (stun > 0f) Guarding = false;
        }
        if (!blocked && damage > 0f && !small.Weapon && on is [BodyZone.Head or BodyZone.Torso]) Pierce(hit);
        if (force > 0f && damage > 0f && IsAlive && !small.Weapon) Batter(hit, force, on);
        // A punch that puts someone on their back carries them clear of the puncher's feet
        if (hit.Boxing && stood && Floored > 0f && _knocked.Length() < CombatRules.KnockdownCarry) _knocked = new Vector3(hit.Direction.X, 0f, hit.Direction.Z).Normalized() * CombatRules.KnockdownCarry;
        if (hit.Drain > 0f) Wind(hit.Drain * (blocked ? 0.5f : 1f)); else if (winds && damage > 0f) Wind(force * WindPerForce);
        var result = blocked ? HitResult.Blocked : HitResult.Hit;
        Struck?.Invoke(hit, result, damage);
        if (hit.Source is { } by) (_sinceBlow, by._sinceBlow) = (0f, 0f);
        if (!blocked) { Frighten(damage / MaxHealth * FearRules.Hurt); hit.Source?.Hearten(FearRules.Hitting); }
        if (IsAlive) Grips.Test(this, hit, result, grip);
        if (small.Weapon || small.Part != null) HitSmall(small, hit);
        if (!IsAlive) { Guarding = false; Falls(); Died?.Invoke(); }
        else if (down) GoDown();
        return result;
    }

    // Pushed back this fast, m/s, and nothing else
    public void Shove(Vector3 way, float speed) => (_knocked, _passed) = ((way with { Y = 0f }).Normalized() * speed / Weight, false);

    // Takes this much balance away and stuns this long, damage or not
    public void Unbalance(float poise, float stun)
    {
        Stunned = Mathf.Max(Stunned, stun);
        if (stun > 0f) Guarding = false;
        if (Staggered > 0f || poise <= 0f || (Poise -= poise) > 0f) return;
        Stagger(IsPlayer || Leader != null ? CombatRules.StaggerTime : CombatRules.EnemyStaggerTime);
    }

    private void Stagger(float seconds)
    {
        if (Firm > 0f) { Poise = MostPoise; return; }
        (Poise, Staggered, Guarding) = (0f, seconds, false);
        Stunned = Mathf.Max(Stunned, seconds);
    }

    // Already off balance, and for at least this much longer
    public void StayStaggered(float seconds) { if (Staggered > 0f) (Staggered, Stunned) = (Mathf.Max(Staggered, seconds), Mathf.Max(Stunned, seconds)); }

    // Knocked back into somebody else, they pass half of it on, and both lose their footing. Once for each push
    private bool _passed;
    public void PassedOn() => _passed = true;       // whoever pushed sees to it

    // Bodies never interpenetrate: inside the clinch minimum each is
    // eased out, unless one is held/carried (a grapple owns the space).
    private void Separate(float dt)
    {
        if (!IsAlive || HeldBy != null || Carried || Body == null || _sinceHit > 4f) return;   // only in a live exchange, not crowds at rest
        foreach (var other in _all)
        {
            if (other == this || !other.IsAlive || other.HeldBy != null || other.Carried || other.Body == null) continue;
            Vector3 gap = Body.GlobalPosition - other.Body.GlobalPosition;
            if (Mathf.Abs(gap.Y) > 1.2f) continue;
            float dist = (gap with { Y = 0f }).Length();
            float speed = ClinchRules.SeparationSpeed(dist);
            if (speed <= 0f) continue;
            Vector3 away = dist > 0.01f ? (gap with { Y = 0f }) / dist : Facing;
            _knocked += away * speed * 4f * dt / Weight;   // against the knockback decay, settles near speed/2
        }
    }

    private void Collide()
    {
        float speed = _knocked.Length();
        if (_passed || speed < CombatRules.PushPasses || HeldBy != null || Carried) return;
        Vector3 way = _knocked / speed, here = Body.GlobalPosition;
        foreach (var other in _all)
        {
            if (other == this || other == Blow?.Source || !other.IsAlive || other.HeldBy != null || other.Carried || other.Invulnerable > 0f || other.Floored > 0f) continue;
            Vector3 to = other.Body.GlobalPosition - here;
            if (Mathf.Abs(to.Y) > 1f || (to with { Y = 0f }).Length() > Radius + other.Radius + 0.15f || (to with { Y = 0f }).Normalized().Dot(way) < 0.5f) continue;
            (_passed, other._passed) = (true, true);
            other._knocked = way * speed * 0.5f * Weight / other.Weight;
            _knocked *= 0.5f;
            foreach (var one in new[] { this, other })
            {
                if (!one.IsAlive) continue;
                one.Unbalance(CombatRules.PushPoise, CombatRules.PushStun);
                if (speed > CombatRules.PushFells) (one.Floored, one.Stunned) = (Mathf.Max(one.Floored, 1.2f), Mathf.Max(one.Stunned, 1.2f));
            }
            Bumped?.Invoke(this, other);
            return;
        }
    }
    public static event Action<Combatant, Combatant> Bumped;       // for sounds

    public void Heal(float amount) { if (IsAlive) Health = Mathf.Min(MaxHealth, Health + amount); }

    public BodyZone? LastHit { get; private set; }  // null when it was more than one part
    public bool LeadLeft { get; set; } = true;          // boxing stance lead side (orthodox left)
    public BoxZone? LastBoxZone { get; private set; }   // the anatomical boxing zone last struck
    public float BoxFlash { get; private set; }         // seconds the struck side still flashes
    public Vector3 Shiver { get; set; }            // HitImpact's: how far to draw the body from where it is
    public HitInfo Blow { get; private set; }           // the one that hurt last, none after a fall

    private const float LyingAt = 0.13f;            // metres off the floor, the middle of a body on it

    // What a shot has to come near: up through the middle of them, or along the floor
    internal (Vector3 From, Vector3 To) Spine
    {
        get
        {
            Vector3 feet = Body.GlobalPosition;
            if (Floored > 0f && HeldPoseWeight <= 0.5f) { var lying = Frame(); return (lying * new Vector3(0f, 0.2f, 0f), lying * new Vector3(0f, 1.6f, 0f)); }
            return (feet + Vector3.Up * 0.15f, feet + Vector3.Up * Mathf.Max(0.2f, (Floored > 0f ? 0.5f : Height) - 0.1f));
        }
    }

    // Where to send a shot at no part in particular
    public Vector3 Aimed => Floored > 0f ? PointOn(BodyZone.Torso) : Body.GlobalPosition + Vector3.Up * Mathf.Min(1.2f, Height * 0.65f);

    // The body as if it stood upright, 1.8 m tall, feet at the origin and facing -Z: from there to where it really is
    private Transform3D Frame()
    {
        if (HeldPoseWeight > 0.5f) return HeldPose.Orthonormalized() * new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero);
        Vector3 feet = Body.GlobalPosition, ahead = Facing;
        Transform3D Lying(Vector3 head, Vector3 chest, Vector3 from) => new(new Basis(chest.Cross(head), head, -chest), from);
        if (Floored > 0f) return FaceDown ? Lying(ahead, Vector3.Down, feet + Vector3.Up * LyingAt) : Lying(-ahead, Vector3.Up, feet + Vector3.Up * LyingAt);
        if (Height < 0.7f) return Lying(ahead, Vector3.Down, feet - ahead * 0.9f);
        return new(new Basis(ahead.Cross(Vector3.Up), Vector3.Up * Height / 1.8f, -ahead), feet);
    }

    // The part a point is on, or null when it is nowhere near the body. A shot lands on the skin of the capsule, so say which way
    // it was going: at an angle, one at the middle of the chest comes in over an arm. From the side, the arm is in the way. On the floor, one
    // from their head or their feet slants in over those, down to what it was meant for.
    public BodyZone? ZoneAt(Vector3 point, Vector3 way = default)
    {
        var body = Frame().AffineInverse();
        Vector3 p = body * point, on = (body.Basis * way).Normalized();
        var (least, most) = Floored > 0f ? (0.1f, 2.5f) : (0.5f, 1f);
        if (Mathf.Abs(on.Z) > least && -p.Z / on.Z is > 0f and var far && far < most) p += on * far;
        return new Vector2(p.X, p.Z).Length() > 0.9f || p.Y is < -0.4f or > 2.3f ? null : Wounds.At(p);
    }

    public Vector3 PointOn(BodyZone zone) => Frame() * Wounds.Middle(zone);

    // Harm that is no one's attack, such as a fall. Nothing blocks it. Over the whole body, unless it says where.
    public void Suffer(float damage, BodyZone[] on = null, bool fall = false)
    {
        if (!IsAlive || damage <= 0f || (Downed && !fall)) return;
        Blow = null;
        if (Wounds.Enabled && !Endless) Wounds.Take(damage, on ?? Wounds.All, false, fall);
        Lose(damage, fall);
    }

    // Choked out, or worse. Nothing stops it
    public void PassOut(HitInfo by)
    {
        if (!IsAlive) return;
        (Blow, LastHit) = (by, BodyZone.Head);
        float left = Health;
        Struck?.Invoke(by, HitResult.Hit, left);
        Lose(left, true);
    }

    // Sure: a fall, or a finish, that nobody is too tough for
    private void Lose(float damage, bool sure = false)
    {
        if (Kneels && !Downed && !sure && !Endless && !Tough && Health - damage <= 0f) { Health = 1f; GoDown(); return; }
        Health = Mathf.Max(sure && !Endless ? 0f : Least, Health - damage);
        if (!IsAlive) { Guarding = false; Falls(); Died?.Invoke(); }
    }

    public Action TooTired { get; set; }

    // There is always enough to move, if only badly: what it can't afford leaves it worn out, with shorter dodges and slower blows
    public bool CanAfford(float stamina) => Endless || Stamina >= stamina * Stats.StaminaCost * 0.5f;
    public bool Spend(float stamina, bool steered = false)
    {
        if (Endless) return true;
        stamina *= 1f - (steered ? SteeredGain(Gain.Stamina) : Gained(Gain.Stamina));
        if (!CanAfford(stamina))
        {
            if (!Tired) TooTired?.Invoke();
            Tired = true;
        }
        Stamina = Mathf.Max(0f, Stamina - stamina * Stats.StaminaCost);
        return true;
    }

    public void Tick(float dt)
    {
        if (Endless && IsAlive) (Health, Stamina) = (MaxHealth, FullStamina);
        Collide();
        Separate(dt);
        BoxFlash = Mathf.Max(0f, BoxFlash - dt);
        _knocked *= Mathf.Exp(-8f * dt);
        _sinceHit += dt;
        if (_knocked.LengthSquared() < 0.01f) _knocked = Vector3.Zero;
        TickStatuses(dt);
        TickFear(dt);
        Stunned = Mathf.Max(0f, Stunned - dt);
        Invulnerable = Mathf.Max(0f, Invulnerable - dt);
        SlipsFor = Mathf.Max(0f, SlipsFor - dt);
        Exposed = Mathf.Max(0f, Exposed - dt);
        Floored = Mathf.Max(0f, Floored - dt);
        Parrying = Mathf.Max(0f, Parrying - dt);
        Lured = Mathf.Max(0f, Lured - dt);
        Breathless = Mathf.Max(0f, Breathless - dt);
        Dazed = Mathf.Max(0f, Dazed - dt);
        Fooled = Mathf.Max(0f, Fooled - dt);
        _wary = Mathf.Max(0f, _wary - dt);
        if (Stamina >= FullStamina * DodgeRules.TiredBelow) Tired = false;
        if (Staggered > 0f) { if ((Staggered = Mathf.Max(0f, Staggered - dt)) <= 0f) Poise = MostPoise; }
        else if (!Guarding) Poise = Mathf.Min(MostPoise, Poise + (_sinceHit > CombatRules.RestAfter ? CombatRules.RestedRegrowth : CombatRules.PoiseRegrowth) * dt);
        if (Wounds.Enabled && IsAlive && !Downed && Wounds.Tick(dt) is > 0f and var lost) Lose(lost);
        if (!Downed) TickOrgans(dt);
        Rising = Mathf.Max(0f, Rising - dt);
        Yielded = Mathf.Max(0f, Yielded - dt);
        if (HeldBy == null) (HeldPoseWeight, Lean) = (Mathf.MoveToward(HeldPoseWeight, 0f, dt * 3.5f), Lean * Mathf.Exp(-8f * dt));
        if (Resting && Breathless <= 0f && IsAlive) Stamina = Mathf.Min(Mathf.Max(FullStamina, Stamina), Stamina + (Guarding ? GuardRegrowth : StaminaRegrowth) * Fed * Statuses.Breath * (Rallied > 0f ? CombatRules.Rally * (1f + CombatRules.RallyPerLevel * (SongLevel - 1)) : 1f) * Stats.Regrowth * (HasOrgans ? Organs.Regrowth : 1f) * dt);
    }

    // Back up after being beaten, by itself or by somebody's help
    public event Action Raised;
    public void Raise(float health = 1f)
    {
        Restore();
        Health = MaxHealth * health;
        Raised?.Invoke();
    }

    public void Restore()
    {
        Health = MaxHealth;
        Wounds.Reset();
        HealInside();
        Stamina = FullStamina;
        Guarding = false;
        Resting = true;
        Stunned = Invulnerable = Exposed = Floored = Rising = Yielded = BlowIn = 0f;
        FaceDown = Tired = Downed = KnockedOut = false;
        (Avoiding, Lunge) = (Avoid.None, Vector3.Zero);
        Dazed = Parrying = Lured = Staggered = Shield = _iceproof = _shockproof = Fear = 0f;
        Statuses.Clear();
        (Routed, Left, _sinceBlow) = (false, false, 100f);
        Poise = MostPoise;
        HeldPoseWeight = 0f;
        _knocked = Vector3.Zero;
    }
}

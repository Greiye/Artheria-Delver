using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

public enum SwordState { Ready, WindUp, Swing, Recover, Bounce, Bound }

// What a swing ran into
public enum BladeMeeting { Block, Parry, Lock, Catch, Wall, Beat }

// A sword its holder steers. The blade is really where it looks to be: a swing starts from there and sweeps through whatever is in its
// way, and only a blade in the way stops it. Players and enemies use the same one. The host sets Steering and Steer, calls Swing, Break and
// Tick (every physics frame, after the body has turned), and draws it from Pose.
[GlobalClass]
public partial class Sword : Node
{
    [Export] public float Damage { get; set; } = 18f;
    [Export] public float ThrustDamage { get; set; } = 14f;
    [Export] public float Knockback { get; set; } = 2.5f;
    [Export] public float WindUpTime { get; set; } = 0.14f;
    [Export] public float SwingTime { get; set; } = 0.2f;
    [Export] public float RecoverTime { get; set; } = 0.24f;
    [Export] public float Quickness { get; set; } = 1f;             // how fast the blade follows the stick
    [Export] public float Thickness { get; set; } = 0.1f;           // metres between two blades that still count as touching, more when both are cutting, or at a thrust
    [Export] public float ParrySpeed { get; set; } = 1.2f;          // m/s: a blade moving into a swing this fast knocks it away
    [Export] public float ParryTime { get; set; }                   // seconds after such a move that it still does, coming from anywhere
    [Export] public float HiltReach { get; set; } = 0.24f;          // share of the blade next to the crossguard that catches
    [Export] public float LockTime { get; set; } = 2.5f;
    [Export] public float CatchTime { get; set; } = 1.4f;
    [Export] public float ShoveCost { get; set; } = 20f;            // stamina, to break a lock
    public const float Thumb = 0.035f;                              // the Steadiness for a player's
    [Export] public float Steadiness { get; set; }                  // of the stick's travel: movements this small don't reach the blade. 0 passes them all on, for whoever has no thumb
    [Export] public float Settle { get; set; }                      // seconds the blade takes to drift back in front once the stick is let go of. 0 brings it straight back
    [Export] public float Tremor { get; set; }                      // 0..1: an old or failing hand. The blade shakes about where it is steered, a player's and anyone else's
    [Export] public bool Parries { get; set; } = true;              // false: its holder only ever blocks
    [Export] public bool Catches { get; set; } = true;
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask { get; set; } = 1;

    public Combatant Fighter { get; set; }
    public WeaponFamiliarity Familiarity { get; set; }              // optional
    public Vector3? Readied { get; set; }       // where the left hand is with something to throw, in the body's space, instead of on the weapon
    public WeaponItem Item { get => _item; set { _item = value; Kind = SteeredWeapon.Of(value); } }
    public SteeredWeapon Kind { get; set; } = SteeredWeapon.Sword;      // what is steered: its model and where along it the striking part is
    private WeaponItem _item = WeaponItem.Own(Weapon.Sword);

    public bool Left { get; init; }             // the one in the left hand of a pair: everything about it is the mirror image, Steer and Spot too
    public Sword Pair { get; set; }             // the one in the other hand, when there are two

    public bool Steering { get; set; }          // the blade goes where Steer says
    public Vector2 Steer { get; set; }          // (1, 0) is the holder's right, (0, 1) overhead
    public (Vector2 From, BodyZone Part, AimSpot Spot)? Called { get; set; }  // the part a swing goes for with Steering off, and the side to cut from
    public bool Able { get; set; } = true;      // false while its holder's hands or feet are busy with something else
    public float Pushing { get; set; } = 0.5f;  // how hard it leans into a blade lock, on top of the holder's strength

    // Drawn back along the path of a strike to come, instead of where Steer says
    public (SteerPath Path, Vector2 From, float T)? Cocked { get; set; }

    public SwordState State { get; private set; }
    public float Through => State switch { SwordState.Swing => Mathf.Clamp(_time / Mathf.Max(_length, 0.001f), 0f, 1f), SwordState.Bounce or SwordState.Recover => 1f, _ => 0f };      // the swing
    public Vector2 From => _from;                           // where the latest strike began
    public Vector2 Spot { get; private set; }               // where the blade is, as Steer
    public float? Landed => State == SwordState.Bounce && _struck.Count > 0 ? _bounced : null;     // how far through the swing it met someone
    public Transform3D Pose { get; private set; } = BladePose.Slack;    // in the body's space, see BladePose
    public Transform3D WasPose { get; private set; } = BladePose.Slack;    // a physics frame ago
    public Sword Other => _bind?.Against(this);             // whose blade it is locked with, or holds, or is held by
    public bool IsLocked => _bind is { Catch: false };
    public bool HasCaught => _bind is { Catch: true } bind && bind.A == this;
    public bool IsCaught => _bind is { Catch: true } bind && bind.B == this;
    public float Lean => _bind == null ? 0f : _bind.A == this ? _bind.Lean : -_bind.Lean;    // 1 has won the lock
    public bool IsBusy => State != SwordState.Ready;
    public bool Drawn { get => _drawn; set { if (_drawn == value) return; _drawn = value; Cancel(); Spot = Vector2.Zero; if (value) Familiarity?.Drawn(Item.Id); DrawnChanged?.Invoke(value); } }

    public event Action<bool> DrawnChanged;                             // in the hand, or away or lost
    public event Action<bool> Swung;                                    // a thrust?
    public event Action<BladeMeeting, bool, Vector3> Met;               // was it this one's swing, and where
    public event Action<Combatant, HitResult, float> Cut;               // the damage
    public event Action<SwordWork> Missed;                              // a fist or foot that met nothing
    public event Action<bool> LockEnded;                                // did this one win?
    public event Action<bool> Disarmed;                                 // did this one do it?

    private const int Steps = 5;        // the sweep is looked at this many times a frame
    private static readonly List<Sword> All = new();

    // Two blades held together
    private sealed class Bind
    {
        public Sword A, B;              // for a catch, A has hold of B's
        public bool Catch;
        public float Lean, Left;
        public Sword Against(Sword one) => one == A ? B : A;
    }

    private Bind _bind;
    private bool _drawn, _flipped, _queued, _hurt;
    private Vector2 _from;
    private BodyZone? _for;
    private AimSpot _spot;
    private float _time, _length, _pace = 1f, _rest, _bounced;
    private Transform3D _start;
    private readonly HashSet<Combatant> _struck = new();
    private readonly HashSet<IBystander> _brushed = new();
    private PhysicsRayQueryParameters3D _ray;

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() { Release(); All.Remove(this); }

    private static readonly Basis Mirror = Basis.FromScale(new(-1f, 1f, 1f));
    private Transform3D Body => new(Left ? Fighter.Body.GlobalBasis.Orthonormalized() * Mirror : Fighter.Body.GlobalBasis.Orthonormalized(), Fighter.Body.GlobalPosition);
    private bool _slipped;
    public bool Slipped => _slipped && State == SwordState.Recover;       // a fist or foot that someone got their head out of the way of: until it is back it stops nothing
    public bool Blocks { get; set; } = true;        // off, it stops no blow by being there
    private bool InTheWay => Usable && !Slipped && (Steering || IsBusy) && (Kind.Body == null || State is SwordState.Ready or SwordState.Recover);        // held loosely it stops nothing, and nor does a fist on its way
    public bool InSteel => Fighter.Bracers && Kind.Body is { Leg: false };      // a forearm in a steel gauntlet, which goes on to the elbow and stands off the skin
    private const float ToElbow = -0.35f, SteelStandsOff = 0.07f;                // the first a share of the line, as On has them
    private float Stops => InSteel ? ToElbow : 0f;
    private float Girth => InSteel ? SteelStandsOff : 0f;
    private SteerPath Path => _work.Path ?? Kind.Path;
    public Vector3 On(float along) => Body * Along(Pose, along);
    // A chain let fly in a thrust or a power swing reaches further than what it hangs on (SteeredWeapon.Far)
    public bool Flung => Kind.Far > 0f && State is (SwordState.WindUp or SwordState.Swing) && (_from == Vector2.Zero || _work.Strong);
    private Vector3 Along(Transform3D pose, float along) => pose.Origin - pose.Basis.Z * Mathf.Lerp(Kind.Guard, Flung ? Kind.Far : Kind.Tip, along);
    private bool Usable => Drawn && Able && Fighter.IsAlive && Fighter.Stunned <= 0f && Fighter.HeldBy == null && Fighter.Floored <= 0f;

    // Somebody near is swinging something steered
    public bool Threatened
    {
        get
        {
            foreach (var other in All)
                if (other.State is SwordState.WindUp or SwordState.Swing && other.Fighter.Team != Fighter.Team && other.Fighter.Body.GlobalPosition.DistanceTo(Fighter.Body.GlobalPosition) < 3.5f) return true;
            return false;
        }
    }

    // From wherever the blade is. Pressed early, it follows the swing before.
    public bool Swing()
    {
        if (!Usable) return false;
        if (IsLocked) { Heave(); return true; }
        if (IsCaught) { _bind.Left -= 0.12f * Fighter.Stats.Grip; return true; }
        if (HasCaught) Release();
        if (State is SwordState.WindUp or SwordState.Swing or SwordState.Bounce || (State == SwordState.Recover && _time < _length * 0.45f)) { _queued = true; return true; }
        // The stick in the middle thrusts. Let go of, the blade cuts down from the right, then back again
        return Begin(!Steering && Called is { } called ? called.From : Steering && (Spot.Length() <= 0.35f || (Settle > 0f && Steer.Length() <= 0.35f)) ? Vector2.Zero : Side, null);
    }

    private bool Begin(Vector2 from, SwordWork work)
    {
        work ??= Kind.Strikes?.Invoke(from) ?? Plain;
        if (!Fighter.Spend(work.Stamina, true)) return false;
        (_from, _for, _work, _feint) = (from, Steering ? null : Called?.Part, work, false);
        Earn(from);
        _spot = Called?.Spot ?? AimSpot.Middle;
        _pace = work.Pace * (Familiarity?.Time(Item.Id) ?? 1f) / CharacterStats.Scale(Fighter.Stats.Strength, 0.9f, 1.1f) * (Fighter.Tired ? CombatTempo.Tired : 1f) / Fighter.Quicken / (1f + Fighter.SteeredGain(Gain.Speed, from == Vector2.Zero ? ClassController.Blow.Thrust : ClassController.Blow.Swing));
        Fighter.Coming = from == Vector2.Zero || Mathf.Abs(from.Y) > Mathf.Abs(from.X) ? (Low ? StrikeHeight.Low : StrikeHeight.Middle, false) : (Low ? StrikeHeight.Low : StrikeHeight.High, true);
        if (work.Coming is { } coming) Fighter.Coming = coming;
        _queued = _hurt = _committed = false;
        _hung = null;
        _mayGrow = Pressing && (work == Plain || work.Grows) && from != Vector2.Zero;
        _struck.Clear(); _brushed.Clear(); _slipped = false;
        _start = Pose;
        Enter(SwordState.WindUp, WindUpNow * _pace);
        return true;
    }

    // Seconds, with the weight of combat on them
    private float WindUpNow => _work.WindUp is { } set ? set * CombatTempo.Quickness(Fighter.Agility) : CombatTempo.Sword(WindUpTime, 0.147f, Fighter);
    private float SwingNow => _work.Swing is { } set ? set * CombatTempo.Quickness(Fighter.Agility) : CombatTempo.Sword(SwingTime, 0.053f, Fighter);
    private float RecoverNow => _work.Recover is { } set ? set * CombatTempo.Quickness(Fighter.Agility) : CombatTempo.Sword(RecoverTime, 0.207f, Fighter);
    public float CutsIn => State == SwordState.WindUp ? _length - _time + SwingNow * _pace * 0.5f : 0f;
    private bool Low => _for is BodyZone.LeftLeg or BodyZone.RightLeg;

    private void Heave() => _bind.Lean += (_bind.A == this ? 0.14f : -0.14f) * Fighter.Stats.Grip;

    // Out of a blade lock with a shove, or with a caught blade, wrenching it from their hand. False when there is nothing to break
    public bool Break()
    {
        if (!Usable || _bind == null || IsCaught) return false;
        var other = Other;
        if (HasCaught) { KnockAway(other.Fighter); return true; }
        if (!Fighter.Spend(ShoveCost)) return false;
        Release();
        other.Fighter.Shove(other.Fighter.Body.GlobalPosition - Fighter.Body.GlobalPosition, 6f);
        other.Fighter.Unbalance(0f, 0.25f);
        return true;
    }

    // Knocked out of the hand
    public event Action Yanked;                 // a tied sword left the hand some other way than a clash
    internal void Yank() => Yanked?.Invoke();

    private void Lose()
    {
        Drawn = false;
        Disarm(Fighter);
    }

    public void Cancel()
    {
        Release();
        _queued = false;
        State = SwordState.Ready;
        Fighter.BlowIn = 0f;
    }

    private void Release()
    {
        if (_bind is not { } bind) return;
        bind.A._bind = bind.B._bind = null;
        bind.A.Enter(SwordState.Recover, 0.12f);
        bind.B.Enter(SwordState.Recover, bind.Catch ? 0.3f : 0.12f);
    }

    private void Enter(SwordState state, float seconds) => (State, _time, _length) = (state, 0f, seconds);

    public void Tick(float dt)
    {
        WasPose = Pose;
        Cool(dt);
        if (!Drawn) return;
        if (!Usable) { if (State != SwordState.Ready) Cancel(); Follow(Kind.Path.Slack, dt, 0.8f); return; }
        if (_bind != null) { Hold(dt); return; }

        _time += dt;
        if (State == SwordState.WindUp) Grow(dt);
        float t = Mathf.Clamp(_time / Mathf.Max(_length, 0.001f), 0f, 1f);
        float blowIn = State == SwordState.WindUp ? _length - _time + SwingNow * _pace * 0.4f : 0f;
        if (blowIn > 0f || Pair is not { State: SwordState.WindUp }) Fighter.BlowIn = blowIn;
        switch (State)
        {
            case SwordState.WindUp:
                Pose = _start.InterpolateWith(Path.Strike(_from, _work.StartsAt), Mathf.SmoothStep(0f, 1f, t));
                if (t < 1f) break;
                if (_feint) { CallOff(); break; }
                Enter(SwordState.Swing, SwingNow * _pace);
                Clear();
                Swung?.Invoke(_from == Vector2.Zero);
                break;
            case SwordState.Swing:
                float was = Mathf.Clamp((_time - dt) / _length, 0f, 1f);
                Sweep(Mathf.Lerp(_work.StartsAt, 1f, was), Mathf.Lerp(_work.StartsAt, 1f, t), dt);
                if (State != SwordState.Swing || t < 1f) break;
                if (Kind.Body != null && _struck.Count == 0) PassBy();
                Finish(Kind.Body != null ? Vector2.Zero : -_from.LimitLength(0.9f), RecoverNow * _pace * (Kind.Body != null && _struck.Count == 0 ? CombatTempo.Miss : 1f) * (_slipped ? CombatRules.SlippedRecover : 1f));
                break;
            case SwordState.Bounce:
                Pose = Path.Strike(_from, Mathf.Max(0f, _bounced - 0.45f * Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 2.5f))));
                if (t >= 1f) Finish(_from, 0.08f);
                break;
            default:
                if (State == SwordState.Recover && t >= 1f) State = SwordState.Ready;
                if (_queued && (State == SwordState.Ready || t >= 0.45f) && Swing()) break;
                Rest(dt);
                break;
        }
    }

    private void Finish(Vector2 spot, float recover)
    {
        (Spot, _rest) = (spot, 0.7f);
        _flipped = spot.X < 0f;
        Familiarity?.Earn(Item.Id, 12f, _hurt);
        Enter(SwordState.Recover, recover);
    }

    // What the hand means by the stick. A thumb is never quite still on one, and the way the blade lies turns with the smallest
    // movement near the middle, the more to see the longer the weapon: so the stick has to move further than Steadiness from where
    // it was last followed to be followed again, and is eased after. A shaking hand (Tremor) has none of that, and shakes besides.
    private Vector2? _held;
    private float _shake;
    private Vector2 Steadied(Vector2 stick, float dt)
    {
        float tremor = Mathf.Clamp(Mathf.Max(Tremor, Fighter.Shaking), 0f, 1f), slack = Steadiness * (1f - tremor);
        Vector2 held = _held ?? stick, away = stick - held;
        if (away.Length() > 0.15f) held = stick;        // meant, and followed at once: a feint is over in a few frames
        else if (away.Length() > slack) held = held.Lerp(stick - away.Normalized() * slack, slack <= 0f ? 1f : 1f - Mathf.Exp(-dt / 0.04f));
        _held = held;
        if (tremor <= 0f) return held;
        _shake += dt;
        return (held + new Vector2(Mathf.Sin(_shake * 39f) + 0.5f * Mathf.Sin(_shake * 61f), Mathf.Sin(_shake * 45f + 1f) + 0.5f * Mathf.Sin(_shake * 70f)) * 0.05f * tremor).LimitLength(1f);
    }

    // To where it is steered, or for a moment where the last swing left it, then in front
    private void Rest(float dt)
    {
        Vector2 goal = Steering ? Steadied(Steer.LimitLength(1f), dt) : (_rest -= dt) > 0f ? Spot : Vector2.Zero;
        if (!Steering) _held = null;
        float quick = Quickness / Mathf.Max(Familiarity?.Time(Item.Id) ?? 1f, 0.1f);
        // Quick at first and slower and slower, until it is as good as there (BladePose.At)
        if (Settle > 0f && goal.Length() < 0.1f && Spot.Length() > 0.1f) Spot *= Mathf.Exp(-Mathf.Log(10f) / Settle * dt);
        else Spot = Spot.MoveToward(goal, 7f * quick * dt);
        bool lay = _flipped;
        var at = Cocked is { } back ? back.Path.Strike(back.From, back.T) : Kind.Path.Rest(Spot, ref _flipped, Kind.Middle);
        // Steered slowly round the top or the bottom, the blade has to lie the other way: eased over, not snapped
        if (Settle > 0f && Steering && lay != _flipped && Cocked == null && Spot.DistanceTo(goal) < 0.12f) (_over, _turning) = (TurnOver, 0f);
        if (Kind.Path.WithHead > 0f && Cocked == null) at.Origin += Body.Basis.Transposed() * Fighter.HeadShift * Kind.Path.WithHead;
        if ((_over -= dt) > 0f && Steering) TurnOverTo(at, dt);
        else Follow(at, dt, quick);
        _swept = Steering && SpeedAt(1f, dt).Length() > ParrySpeed ? ParryTime : _swept - dt;
    }

    private const float TurnOver = 1.2f;        // seconds, at the most
    private float _over, _turning;              // rad/s
    private void TurnOverTo(Transform3D goal, float dt)
    {
        Quaternion now = Pose.Basis.GetRotationQuaternion(), then = goal.Basis.GetRotationQuaternion();
        float off = now.AngleTo(then);
        float close = Mathf.Lerp(60f, 9f, Mathf.Clamp(_over / TurnOver, 0f, 1f));      // the stick goes on round, so it has to catch up with it too
        _turning = Mathf.Min(Mathf.MoveToward(_turning, 9f, 40f * dt), off * close);
        Pose = new Transform3D(new Basis(now.Slerp(then, off < 0.001f ? 1f : Mathf.Min(1f, _turning * dt / off)).Normalized()), Pose.Origin.MoveToward(goal.Origin, 2.5f * dt));
        if (off < 0.03f) _over = 0f;
    }

    // From now on a fist instead of a foot, or the other way round: it starts from where that one hangs
    internal void Become(SteeredWeapon kind)
    {
        Cancel();
        (Kind, Spot, _held, _flipped) = (kind, Vector2.Zero, null, false);
        Pose = WasPose = kind.Path.Slack;
    }

    // The hands only move so fast
    private void Follow(Transform3D goal, float dt, float quick)
    {
        Quaternion now = Pose.Basis.GetRotationQuaternion(), then = goal.Basis.GetRotationQuaternion();
        float off = now.AngleTo(then), turn = off < 0.001f ? 1f : Mathf.Min(1f, 13f * quick * dt / off);
        Pose = new Transform3D(new Basis(now.Slerp(then, turn).Normalized()), Pose.Origin.MoveToward(goal.Origin, 4.5f * quick * dt));
    }

    // --- what the blade runs into

    private void Sweep(float from, float to, float dt)
    {
        var body = Body;
        for (int i = 1; i <= Steps; i++)
        {
            float t = Mathf.Lerp(from, to, i / (float)Steps);
            Pose = Path.Strike(_from, t);
            Vector3 hilt = body * Along(Pose, 0f), tip = body * Along(Pose, 1f);
            if (Kind.Bends || Flung)
            {
                // It stops at a wall, and whoever is on the other side is safe; what breaks, breaks
                if (Wall(hilt, tip, out Vector3 end, out Vector3 off))
                {
                    if (_met is Prop hung && _hung != hung) { _hung = hung; hung.TakeBlow(_work.Deals ?? (_from == Vector2.Zero ? ThrustDamage : Damage), end, -off); }
                    tip = end;
                }
            }
            foreach (var other in All)
            {
                if (other == this || !other.InTheWay || !(other.Kind.Stops(Kind) || other.InSteel) || other.Fighter.Team == Fighter.Team || other.Fighter.Body.GlobalPosition.DistanceTo(body.Origin) > 3.5f) continue;
                if (BladePose.Gap(hilt, tip, other.On(other.Stops), other.On(1f), out float mine, out float theirs) - other.Girth > (Kind.Body is { } skin && other.Kind.Body is { } theirSkin ? skin.At(mine) + theirSkin.At(theirs) : Thickness * (other.State is SwordState.WindUp or SwordState.Swing || _from == Vector2.Zero ? 2.5f : 1f))) continue;
                theirs = Mathf.Lerp(other.Stops, 1f, theirs);
                if (GoesThrough && How(other, mine, theirs, dt, t) == BladeMeeting.Block) continue;
                _bounced = t;
                Meet(other, mine, theirs, dt);
                return;
            }
            foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
            {
                if (node is not Combatant foe || foe == Fighter || foe.Team == Fighter.Team || !foe.IsAlive || _struck.Contains(foe)) continue;
                Vector3 feet = foe.Body.GlobalPosition;
                if (Kind.Body is { } limb)
                {
                    if (feet.DistanceTo(body.Origin) > 3.5f || !foe.Touched(body * Along(Pose, limb.StrikesFrom), tip, limb.Thick, out var touch)) continue;
                    _bounced = t;
                    Land(foe, touch, body.Basis * (Along(Pose, 1f) - Along(Path.Strike(_from, Mathf.Max(0f, t - 0.02f)), 1f)) / 0.02f);
                    Rebound(0.12f);
                    return;
                }
                if (feet.DistanceTo(body.Origin) > 3.5f || BladePose.Gap(hilt, tip, feet + Vector3.Up * 0.25f, feet + Vector3.Up * Mathf.Max(0.3f, foe.Height - 0.2f), out float along, out _) > foe.Radius * 0.85f) continue;
                Strike(foe, body * Along(Pose, along), _from == Vector2.Zero ? null : body.Basis * (Along(Pose, along) - Along(Path.Strike(_from, t - 0.05f), along)));
            }
            if (Bystanders.OnLine(Fighter, Kind.Body is { } mine_ ? body * Along(Pose, mine_.StrikesFrom) : hilt, tip, Kind.Body?.Thick ?? Thickness, _brushed, out Vector3 there) is { } who)
            {
                _brushed.Add(who);
                bool edge = Kind.Cuts;
                Vector3 swing = body.Basis * (Along(Pose, 1f) - Along(Path.Strike(_from, Mathf.Max(0f, t - 0.05f)), 1f));
                who.Mark(new HitInfo { Damage = (_work.Deals ?? (_from == Vector2.Zero ? ThrustDamage : Damage)) * _work.Damage, At = there, Direction = Fighter.Facing, Path = (there - hilt).Normalized(), Kick = Kind.Body is { Leg: true }, Cuts = edge, Crush = edge ? 0f : 1f, Along = edge && _from != Vector2.Zero ? swing : null });
                if (who.Hard || Kind.Body != null) { _bounced = t; Met?.Invoke(BladeMeeting.Wall, true, there); Rebound(who.Hard ? 0.4f : 0.12f); return; }
            }
            if (Kind.Bends || Flung) continue;
            if (!Wall(Kind.Body is { } fist ? body * Along(Pose, fist.StrikesFrom) : body * Pose.Origin, tip, out Vector3 at, out Vector3 normal)) continue;
            if (_met is Prop prop) { prop.TakeBlow(_work.Deals ?? (_from == Vector2.Zero ? ThrustDamage : Damage), at, -normal); if (prop.IsBroken || !prop.Kind.Solid) continue; }
            _bounced = t;
            CombatFx.Burst(Fighter.Body.GetParent(), at, CombatFx.Gold, 14, 3f, 0.08f, normal);
            Met?.Invoke(BladeMeeting.Wall, true, at);
            Dulls(Wear.PerWall);
            Rebound(0.4f);
            return;
        }
    }

    // People aren't walls
    private void Clear()
    {
        var bodies = new Godot.Collections.Array<Rid>();
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
            if (node is Combatant { Body: CollisionObject3D body }) bodies.Add(body.GetRid());
        _ray = new PhysicsRayQueryParameters3D { Exclude = bodies };
    }

    private GodotObject _met, _hung;

    private bool Wall(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal)
    {
        (_ray.From, _ray.To, _ray.CollisionMask) = (from, to, WorldMask | 2);     // small props are only on the second
        using var hit = Fighter.Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        (at, normal) = hit.Count > 0 ? (hit[RayHit.Position].AsVector3(), hit[RayHit.Normal].AsVector3()) : (default, default);
        _met = hit.Count > 0 ? hit[RayHit.Collider].AsGodotObject() : null;
        if (!Flung && (_met as Node)?.GetParent() is IBystander { Hard: false }) return false;     // nor are people walls
        return hit.Count > 0 && (_met is Prop || _met is CollisionObject3D body && (body.CollisionLayer & WorldMask) != 0 || _met is not CollisionObject3D);
    }

    private const float Pull = 1.2f;            // times what it would have pushed
    private ClassController.Blow Sort => _from == Vector2.Zero ? ClassController.Blow.Thrust : _work.Strong ? ClassController.Blow.Power : ClassController.Blow.Swing;
    private HitInfo Blow(Combatant foe) => new()
    {
        Source = Fighter, Direction = ((foe.Body.GlobalPosition - Fighter.Body.GlobalPosition) with { Y = 0f }).Normalized(), Swept = true, Riposte = GoesThrough, Poise = _work.Poise * (1f + Fighter.SteeredGain(Gain.Force, Sort)), Recover = RecoverNow * _pace, Height = Fighter.Coming.Height, Round = Fighter.Coming.Round,
        Damage = (_work.Deals ?? (_from == Vector2.Zero ? ThrustDamage : Damage)) * _work.Damage * Fighter.Wounds.Force * (Familiarity?.Damage(Item.Id) ?? 1f) * (1f + Fighter.SteeredGain(Gain.Damage, Sort)) * (1f + Earned) * Keen, Knockback = (_work.Pushes ?? Knockback) * _work.Knockback * (Kind.Pulls && Sort == ClassController.Blow.Power ? -Pull : 1f) * (1f + Fighter.SteeredGain(Gain.Force, Sort)), Stun = 0.15f, BackstabMult = _from == Vector2.Zero ? 2f : 1f,
    };

    // How well the latest strike of a fist or a foot landed, 0..1: full speed, and square on. It is the share of its damage that gets through, from Glancing up
    public float Clean { get; private set; }
    public BodyZone Reached { get; private set; }
    public const float Glancing = 0.35f;

    private void Land(Combatant foe, Touch touch, Vector3 speed)
    {
        _struck.Add(foe);
        float fastest = 0.01f;
        for (int i = 1; i <= 20; i++) fastest = Mathf.Max(fastest, (Along(Path.Strike(_from, i / 20f), 1f) - Along(Path.Strike(_from, (i - 1) / 20f), 1f)).Length() * 20f);
        Clean = Mathf.Clamp(speed.Length() / fastest * 1.15f, 0f, 1f) * Mathf.Clamp(-speed.Normalized().Dot(touch.Normal) * 1.25f, 0f, 1f) / Mathf.Max(1f, _work.Pace);
        Reached = touch.Zone;
        float share = Mathf.Lerp(Glancing, 1f, Clean), health = foe.Health;
        var blow = Blow(foe);
        blow = blow with { At = touch.At, On = [touch.Zone], Touched = true, Cuts = Kind.Cuts, Crush = Kind.Cuts ? 0f : 1f, Damage = blow.Damage * share, Knockback = blow.Knockback * share, Poise = blow.Poise * share, BackstabMult = 1f, Unblockable = foe.Limb is { Drawn: true } };     // whoever steers a guard has only that one
        if (_work.Against is { } against) blow = blow with { Damage = blow.Damage * against(foe) };
        var result = foe.Take(_work.Shape?.Invoke(blow) ?? blow);
        Tally(result);
        _hurt |= foe.Health < health;
        CombatFx.Burst(Fighter.Body.GetParent(), touch.At, result == HitResult.Hit ? CombatFx.Blood : CombatFx.Steel, 6 + (int)(8f * Clean), 3f, 0.08f);
        Cut?.Invoke(foe, result, health - foe.Health);
    }

    // Whoever it would have met but for a slip is told, as they are of any blow they get out of the way of
    private void PassBy()
    {
        foreach (var foe in Combatant.All)
            if (foe != Fighter && foe.Team != Fighter.Team && foe.IsAlive && foe.HeadOffLine && CombatRules.InReach(Fighter.Body.GlobalPosition, Fighter.Facing, 1.1f, 1.3f, foe.Body.GlobalPosition, foe.Radius)) { foe.Escape(Blow(foe)); _slipped = true; break; }
        Missed?.Invoke(_work);
    }

    private void Strike(Combatant foe, Vector3 at, Vector3? way)
    {
        _struck.Add(foe);
        float health = foe.Health;
        if (_for is { } part && foe.MarkOn(part, _spot, at) is var mark && mark.DistanceTo(at) < 0.45f) at = mark;
        else if (way == null && foe.HasOrgans) at = On(0.5f);      // a thrust with nothing picked goes where the blade points
        bool open = IsOpen(foe);
        float deep = way == null ? Kind.Point : Kind.Edge;
        var result = foe.Take(Blow(foe) with { At = at, Cuts = deep > 0f, Crush = deep > 0f ? 0f : Kind.Crush, Along = way, Spot = _for != null ? _spot : null, Path = (at - On(0f)).Normalized(), Depth = deep });
        Tally(result);
        if (_work.Beats && result != HitResult.Evaded) Beat(foe, open);
        _hurt |= foe.Health < health;
        CombatFx.Burst(Fighter.Body.GetParent(), at, result == HitResult.Hit && !(deep > 0f && foe.Blow is { Cuts: false }) ? CombatFx.Blood : CombatFx.Steel, 12, 3f, 0.09f);
        Cut?.Invoke(foe, result, health - foe.Health);
    }

    private float _swept;
    // m/s through the world of a point on the blade, from the hands alone
    private Vector3 SpeedAt(float along, float dt) => Body.Basis * (Along(Pose, along) - Along(WasPose, along)) / dt;

    // What comes of this blade meeting that one, a share t into its strike
    private BladeMeeting How(Sword other, float mine, float theirs, float dt, float t)
    {
        Vector3 my = Body.Basis * (Along(Path.Strike(_from, t), mine) - Along(Path.Strike(_from, t - 0.05f), mine));
        bool ready = other.State is SwordState.Ready or SwordState.Recover;
        bool binds = Kind.Locks && other.Kind.Locks;
        return _work.Beats && other.State != SwordState.Swing ? BladeMeeting.Beat : binds && other.State is SwordState.Swing or SwordState.WindUp ? BladeMeeting.Lock
            : ready && other.Parries && other.Steering && (other._swept > 0f || other.SpeedAt(theirs, dt).Dot(-my.Normalized()) > other.ParrySpeed) ? BladeMeeting.Parry
            : binds && ready && other.Catches && other.Steering && theirs < other.HiltReach && other._bind == null ? BladeMeeting.Catch : BladeMeeting.Block;
    }

    private void Meet(Sword other, float mine, float theirs, float dt)
    {
        var foe = other.Fighter;
        Vector3 at = (On(mine) + other.On(theirs)) * 0.5f;
        BladeMeeting kind = How(other, mine, theirs, dt, _bounced);
        CombatFx.Burst(Fighter.Body.GetParent(), at, kind == BladeMeeting.Parry ? CombatFx.Steel : CombatFx.Gold, kind == BladeMeeting.Block ? 18 : 32, 4.5f, 0.1f);
        _struck.Add(foe);
        if (Kind.Body is { Leg: true } && other.Kind is { Cuts: true, Body: null })
            Fighter.Take(new HitInfo { Source = foe, Damage = other.Damage * OntoEdge, Direction = -Fighter.Facing, Knockback = 0f, Cuts = true, Swept = true, Unblockable = true, On = [Left ? BodyZone.LeftLeg : BodyZone.RightLeg] });
        switch (kind)
        {
            case BladeMeeting.Lock:
                Join(other, false, LockTime);
                break;
            case BladeMeeting.Catch:
                other.Join(this, true, CatchTime * foe.Stats.Grip / Fighter.Stats.Grip);
                break;
            case BladeMeeting.Parry:
                Rebound(0.75f);
                other.Parried();
                Fighter.Unbalance(CombatRules.ParryPoise, 0.55f);
                Fighter.Exposed = Mathf.Max(Fighter.Exposed, 1.2f);
                other.Familiarity?.Earn(other.Item.Id, 15f, true);
                break;
            case BladeMeeting.Beat:
                Beat(foe, IsOpen(foe));
                Rebound(0.15f);
                break;
            default:
                foe.Take(Blow(foe) with { OnBlade = true });
                Dulls(Wear.PerBlock);
                Rebound(0.3f);
                break;
        }
        Met?.Invoke(kind, true, at);
        other.Met?.Invoke(kind, false, at);
    }

    private const float OntoEdge = 0.5f;        // share of a blade's damage to a leg that is kicked into it

    private void Rebound(float seconds)
    {
        _queued = false;
        Enter(SwordState.Bounce, seconds * _pace);
    }

    // --- locked and caught blades

    private void Join(Sword other, bool caught, float seconds)
    {
        other._bind?.Against(other).Release();
        _bind = other._bind = new Bind { A = this, B = other, Catch = caught, Left = seconds };
        _queued = other._queued = false;
        Enter(SwordState.Bound, seconds);
        other.Enter(SwordState.Bound, seconds);
    }

    // Each moves its own blade, and the first of the two decides
    private void Hold(float dt)
    {
        var bind = _bind;
        var other = Other;
        _time += dt;
        Fighter.BlowIn = 0f;
        if (!IsInstanceValid(other) || !other.Usable || other.Fighter.Body.GlobalPosition.DistanceTo(Fighter.Body.GlobalPosition) > 2.6f) { Release(); return; }
        if (!bind.Catch)
        {
            var pose = BladePose.Crossed;
            pose.Origin += new Vector3(0f, 0.008f * Mathf.Sin(_time * 30f), -0.12f * Mathf.Clamp(Lean, -1f, 1f));
            Follow(pose, dt, 1f);
        }
        if (bind.A != this) return;
        bind.Left -= dt;
        if (bind.Catch) { if (bind.Left <= 0f) Release(); return; }
        bind.Lean += (Pushing * Fighter.Stats.Grip - other.Pushing * other.Fighter.Stats.Grip) * dt;
        if (Mathf.Abs(bind.Lean) < 1f && bind.Left > 0f) return;
        var (won, lost) = bind.Lean >= 0f ? (this, other) : (other, this);
        Release();
        lost.Fighter.Unbalance(45f, 0.7f);
        lost.Fighter.Exposed = Mathf.Max(lost.Fighter.Exposed, 1.2f);
        lost.Fighter.Shove(lost.Fighter.Body.GlobalPosition - won.Fighter.Body.GlobalPosition, 4f);
        won.LockEnded?.Invoke(true);
        lost.LockEnded?.Invoke(false);
    }

    // --- a blow that isn't a sword's

    // Whether the blade is between the two chests just now, and moving to meet it
    public (bool Blocks, bool Parries) Answer(HitInfo hit) => Own(hit) is { Blocks: true } mine ? mine : Pair is { Drawn: true } ? Pair.Own(hit) : default;

    private (bool Blocks, bool Parries) Own(HitInfo hit)
    {
        if (!Blocks || !InTheWay || State is SwordState.Swing or SwordState.Bounce or SwordState.Bound) return default;
        if (Kind.Body is { Leg: true })
        {
            // A shin at the height the kick comes in at
            float high = (hit.Height switch { StrikeHeight.Low => 0.5f, StrikeHeight.High => 1.5f, _ => 1.05f }) + Fighter.Body.GlobalPosition.Y, a = On(0f).Y, b = On(1f).Y;
            bool ahead = hit.Source == null || (hit.Source.Body.GlobalPosition - Fighter.Body.GlobalPosition).Dot(Fighter.Facing) > 0f;
            return (hit.Kick && ahead && Spot.Length() > 0.3f && high > Mathf.Min(a, b) - 0.25f && high < Mathf.Max(a, b) + 0.25f, Parries && _swept > 0f);
        }
        Vector3 chest = Fighter.Body.GlobalPosition + Vector3.Up * 1.25f, from = hit.Source != null ? hit.Source.Body.GlobalPosition + Vector3.Up * 1.25f : chest - hit.Direction * 1.5f;
        if ((from - chest).Dot(Fighter.Facing) <= 0f || BladePose.Gap(from, chest, On(Stops), On(1f), out _, out float along) > 0.28f + Girth) return default;
        along = Mathf.Lerp(Stops, 1f, along);
        return (true, Parries && Steering && (_swept > 0f || SpeedAt(along, 1f / Engine.PhysicsTicksPerSecond).Length() > ParrySpeed * 1.5f));
    }
}

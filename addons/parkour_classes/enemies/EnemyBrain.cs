using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// Decides what an enemy or an ally with a class does, and does it with that class's own buttons. Its body calls Tick every physics frame, before
// ClassController.Tick, and then goes the way of Wish and turns to Face.
public sealed partial class EnemyBrain
{
    public static System.Func<Vector3, bool> Shuns { get; set; }       // ground it won't step on of itself, as under lava. The host knows; null is none
    public Vector3 Wish { get; private set; }           // which way to walk, along the ground. Its length is the share of full speed
    public bool Run { get; private set; }
    public Vector3 Face { get; private set; }
    public bool Hop { get; private set; }               // over what is in the way, this frame
    public string Doing { get; private set; } = "";     // in a word or two, for the screen
    public Combatant Foe { get; private set; }
    public bool Fighting => Foe != null && (_unseen <= 0.5f || Hiding);
    public bool HasTurn { get; internal set; }          // one of those who may attack now. The squad hands these out
    public Combatant Self => _host.Self;
    public string Kind => _host.Kit.Definition.Name;
    public EnemyType Type { get; init; }                // null for one who is only its class
    private readonly Repeats _repeats = new();
    private bool _again, _fleeing;
    public string Said => Mind?.Said(this) ?? "";       // out loud, for the screen

    private readonly ClassController _host;
    private readonly EnemySquad _squad;
    private readonly EnemyPlaybook _book;
    private readonly PadScript _hands;
    private readonly Behavior _tree;
    private readonly Dictionary<EnemyMove, float> _used = new();
    private readonly float _side;                       // which way round it prefers to circle

    private Vector3? _doubt;                            // where it thinks someone is
    private float _doubting;
    private Vector3 _home, _facing, _lastSeen, _way;
    private EnemyMove _next;
    private float _clock, _look, _unseen, _rest, _tryFor, _circle, _stuck, _search, _steer, _react = -1f, _guard, _calm, _known = 1f, _round;
    private int _turn = 1, _blows, _bend;            // _bend: which side it is going round something by, for so long
    private float _bent;
    private int _boxHead, _boxBody;                  // where the foe's punches have been going
    private float _boxClinch, _boxCounter;           // clinch time, counter window after a guard/parry
    private bool IsBoxer => Kind == "Boxer";
    private readonly bool _southpaw = GD.Randf() < 0.25f;   // boxer stance: lead side weighted for injuries
    private bool _blowSeen, _stepping, _moving;
    private Vector3 _was;
    private Vector3? _planted;                         // how far it pushes the stick to dodge on the spot

    private const float StepAhead = 0.12f;      // seconds
    private const float Fetch = 5f;             // metres it goes for a prop

    private EnemyTuning Tuning => _squad.Tuning;
    private EnemyMind Mind => _squad.Mind;                                                  // null for allies, and switched off
    private Vector3 Here => Self.Body.GlobalPosition;
    private AllyTuning Orders => _squad.Orders;                                             // null without a leader
    private bool Follows => Orders is { Follow: true };
    private Vector3 Home => Follows ? _squad.Leader.Body.GlobalPosition : _home;           // where it goes back to
    private float Leash => Orders?.Range ?? EnemyTuning.Leash;
    private float Slack => Follows ? Orders.Distance : 0f;                                  // how far from there still counts as there

    public EnemyBrain(ClassController host, EnemySquad squad, Vector3 home, Vector3 facing)
    {
        (_host, _squad, _home, _facing) = (host, squad, home, facing);
        _book = EnemyPlaybook.For(host.Kit.Definition.Name);
        _hands = new PadScript(host.Pad, () => host.CanAct, () => host.Kit?.As<BardKit>() is not { } bard || bard.ToBeat < 0.05f, () => host.Kit?.As<BardKit>()?.NoteDue ?? -1);
        _look = GD.Randf() * 0.1f;      // so they don't all look round on the same frame
        _side = GD.Randf() < 0.5f ? -1f : 1f;
        Face = facing;
        Self.Struck += (hit, result, _) =>
        {
            if (hit.Boxing) { if (hit.BodyShot) _boxBody++; else _boxHead++; if (result == HitResult.Blocked) _boxCounter = BoxingFullSpectrum.CounterWindowSeconds; }
            if (hit.Source is { } source && source.Team != Self.Team && Self.IsAlive) { _squad.Met.Add(source); Mind?.HurtBy(this, source); if (_squad.Minds(source)) Notice(source); if (Door != null && source.Body.GlobalPosition.DistanceTo(Here) > 4f) (Door, DoorOff) = (null, 12f); }
        };
        Self.Parried += _ => _boxCounter = BoxingFullSpectrum.CounterWindowSeconds;
        if (IsBoxer) Self.LeadLeft = StanceRules.LeadLeft(_southpaw);
        _tree = Behavior.Select(
            Behavior.When(() => !Able, Behavior.Do(_ => { Doing = Self.IsAlive ? "reeling" : ""; _hands.Stop(); })),
            Behavior.When(() => Panics, Behavior.Do(Flail)),
            Behavior.When(() => Routs, Behavior.Do(Flee)),
            Behavior.When(() => Fighting && Lame, Behavior.Do(FightLow)),
            Behavior.When(() => _guard > 0f && !_host.LimbsBusy, Behavior.Do(Defend)),
            Behavior.When(() => GetsWeapon, Behavior.Do(FetchWeapon)),
            Behavior.When(() => _hands.Playing || _host.LimbsBusy, Behavior.Do(Attack)),
            Behavior.When(() => Heals, Behavior.Do(PatchUp)),
            Behavior.When(() => Lagging, Behavior.Do(GoHome)),
            Behavior.When(() => Fighting && HasTurn && Tuning.Attack && _rest <= 0f && !GoingRound, Behavior.Do(Approach)),
            Behavior.When(() => Fighting, Behavior.Do(Circle)),
            Behavior.When(() => Foe != null, Behavior.Do(Search)),
            Behavior.When(() => _doubt != null, Behavior.Do(LookInto)),
            Behavior.Do(GoHome));
    }

    // Badly hurt, one in so many has a kit and means to use it: it gets away from everyone first. The dice are rolled once
    public HealthKits Kits { get; init; }
    public bool WantsKit { get; private set; }
    private bool _rolled;
    private const float BadlyHurt = 0.35f, KitRoom = 4f, KitPatience = 12f;
    private float _healing;

    private bool Heals
    {
        get
        {
            if (Kits == null || _squad.Leader != null) return false;
            if (Self.Health > Self.MaxHealth * BadlyHurt && !Kits.IsUsing) { if (Self.Health >= Self.MaxHealth) _rolled = false; return WantsKit = false; }
            if (!_rolled) (_rolled, WantsKit, _healing) = (true, Self.IsAlive && GD.Randf() < Tuning.HealChance, 0f);
            if (Withdraws) HasTurn = false;
            return Withdraws && Foe != null && !_squad.Brains.Exists(b => b != this && b.Kits is { IsUsing: true });
        }
    }

    // Out of the fight for as long as that takes, so it neither has nor keeps a turn
    public bool Withdraws => WantsKit && Kits.Count > 0;

    private void PatchUp(float dt)
    {
        _hands.Stop();
        (Doing, _next) = (Kits.IsUsing ? "patching up" : "getting away to patch up", null);
        if ((_healing += dt) > KitPatience && !Kits.IsUsing) { WantsKit = false; return; }      // nowhere to go
        Vector3 away = Vector3.Zero;
        foreach (var foe in _host.Foes(KitRoom)) away -= Flat(foe.Body.GlobalPosition - Here).Normalized();
        Face = ToFoe;
        if (away != Vector3.Zero && !Kits.IsUsing) { (Wish, Run, Face) = (away.Normalized(), true, away); return; }
        if (away != Vector3.Zero) Wish = away.Normalized() * 0.8f;
        if (!Kits.IsUsing && Kits.WhyNot() == "") Kits.TryUse();
    }

    // Down on the floor or with no arm to hit with, unless it can still shoot
    private bool Lame => Self.LimpArms == 2 || (Self.Crawling && !_book.KeepsAway);

    private bool Able => Self.IsAlive && Self.Stunned <= 0f && Self.HeldBy == null && !Self.Carried && Self.Yielded <= 0f && Self.Floored <= 0f;

    // Its leader has gone on without it
    private bool Lagging => Follows && Far(_squad.Leader) > (Tuning.Chase ? Leash + 2f : Slack + 3f);

    // Stays here from now on, or as soon as it isn't following anyone
    public void Hold(Vector3 place, Vector3 facing) => (_home, _facing) = (place, facing);

    public void Tick(float dt)
    {
        (Wish, Run, Hop, Crossing) = (Vector3.Zero, false, false, false);
        (_insist, DoorOff) = (_insist - dt, DoorOff - dt);
        if (Foe != null && !GodotObject.IsInstanceValid(Foe.Body)) (Foe, _look) = (null, 0f);      // taken out of the level
        _clock += dt;
        _rest -= dt;
        if ((_look -= dt) <= 0f) { _look = 0.1f; Perceive(0.1f); }
        if (Foe != null) Watch(dt);
        _boxCounter = Mathf.Max(0f, _boxCounter - dt);
        _boxClinch = Fighting && ToFoe.Length() <= ClinchRules.ClinchRange ? _boxClinch + dt : 0f;
        _tree.Tick(dt);
        // A boxer clinch breaks itself even without the turn to attack.
        if (IsBoxer && Fighting && Able && ClinchRules.ShouldBreak(_boxClinch, ToFoe.Length()))
        {
            _host.Kit.Hold?.Release();
            Foe.Shove(-ToFoe.Normalized(), ClinchRules.BreakSpeed);
            (Wish, Face, Doing, _boxClinch) = (-ToFoe.Normalized() * 0.9f, ToFoe, "breaking the clinch", 0f);
        }
        if (_host.Sword.Drawn) Fence(dt);
        else if (_host.LimbsOut) Glove(dt);
        _hands.Tick(dt);
        if (Wish == Vector3.Zero && Able && !_hands.Playing && OutOfTheWay() is var aside && aside != Vector3.Zero) { Wish = aside; if (Foe == null) Doing = "making way"; }
        if (Wish != Vector3.Zero) Go(dt); else if (!_led) _stuck = 0f;
        _led = false;
        _was = Here;
    }

    // Whoever it hears of from now on, wherever they are
    public void Notice(Combatant foe)
    {
        if (Self.Routed) return;
        if (Foe == foe) { (_unseen, _lastSeen) = (0f, foe.Body.GlobalPosition); return; }
        bool first = Foe == null;
        (Foe, _unseen, _lastSeen, _next) = (foe, 0f, foe.Body.GlobalPosition, null);
        _host.Engage(foe);
        if (!first) return;
        _rest = Tuning.Reaction + Tuning.Rest * 0.5f;
        Mind?.Noticed(this, foe);
        _squad.Alert(this, foe);
    }

    // Sent somewhere from outside, after its own Tick: it gets past what is in the way all the same
    private bool _led;
    private void Lead() { (_led, _steer) = (true, 0f); Go(0.5f / Engine.PhysicsTicksPerSecond); }      // its own wish has steered another way this frame

    // Somewhere to look into, such as a noise
    public void HeadFor(Vector3 place)
    {
        Vector3 to = Flat(place - Here);
        if (!Able || to.Length() < 0.8f) return;
        (Doing, Face, Wish) = ("looking into a noise", to, to.Normalized() * 0.8f);
        Lead();
    }

    // As fast as it can, whoever is after it
    public void RunFor(Vector3 place)
    {
        Vector3 to = Flat(place - Here);
        if (!Able || to.Length() < 0.5f) return;
        (Doing, Face, Wish, Run) = ("running for help", to, to.Normalized(), true);
        Lead();
    }

    private void Forget(bool escaped = false)
    {
        if (Foe != null) Mind?.Lost(this, Foe, escaped);
        (Foe, _next, HasTurn, _guard, _cover, _hidden, Door, _boot) = (null, null, false, 0f, null, 0f, null, null);
        _hands.Stop();
        _host.StandDown();
    }

    private void Perceive(float dt)
    {
        if (!Self.IsAlive || Self.Routed) { if (Foe != null) Forget(); return; }
        if (Foe != null && (!GodotObject.IsInstanceValid(Foe) || Foe.IsQueuedForDeletion() || !Foe.IsAlive)) Forget();
        if (Foe != null && !_squad.Minds(Foe)) { Forget(); return; }
        bool alone = _squad.Leader == null;
        if (Foe != null && Home.DistanceTo(Foe.Body.GlobalPosition) > Leash * (alone ? 1f : 1.25f) && (!alone || Far(Foe) > _book.Stand + EnemyTuning.Nearby)) { Forget(); return; }     // an enemy never in the middle of trading blows
        if (!alone) { Choose(dt); return; }
        if (Self.Stunned > 0f) Mind?.Daze(this, Self.Stunned + 0.5f);
        if (Foe != null)
        {
            bool seen = Sees(Foe, true);
            Mind?.Sense(this, Foe, seen, Far(Foe));
            if (seen) { (_unseen, _lastSeen, _search) = (0f, Foe.Body.GlobalPosition, 0f); _host.Engage(Foe); }
            else _unseen += dt;
            CountHidden(seen, dt);
            // Someone else, much nearer
            foreach (var other in _host.Foes(EnemyTuning.Nearby)) if (other != Foe && _squad.Minds(other) && Far(other) - Pull(other) < Far(Foe) - Pull(Foe) - 3f && Sees(other, true)) { Notice(other); break; }
            return;
        }
        _doubt = null;
        if (Mind is { } mind)
        {
            foreach (var foe in _host.Foes(Tuning.Sight)) if (_squad.Minds(foe) && Home.DistanceTo(foe.Body.GlobalPosition) < Leash) mind.Sense(this, foe, Sees(foe, false), Far(foe));
            if (mind.Sure(this) is { } sure && GodotObject.IsInstanceValid(sure) && sure.IsAlive && _squad.Minds(sure)) Notice(sure);
            else _doubt = mind.Suspects(this);
            if (_doubt == null) _doubting = 0f;
            return;
        }
        Combatant best = null;
        foreach (var foe in _host.Foes(Tuning.Sight))
            if (_squad.Minds(foe) && Home.DistanceTo(foe.Body.GlobalPosition) < Leash && (best == null || Far(foe) < Far(best)) && Sees(foe, false)) best = foe;
        // The further off, the longer before it is sure
        _calm = best == null ? 0f : _calm + dt;
        if (best != null && _calm > Tuning.Reaction * (0.5f + Far(best) / 8f)) { _calm = 0f; Notice(best); }
    }

    // An ally looks every way, and weighs up everyone within reach of its leader each time. It keeps to the one it has unless another
    // is a good deal better, and rather takes one that no other ally is on.
    private void Choose(float dt)
    {
        Combatant best = null, lead = _squad.Focus?.Invoke();
        float least = float.MaxValue;
        foreach (var foe in _host.Foes(Tuning.Sight * 1.3f))
        {
            if (!_squad.Minds(foe) || Home.DistanceTo(foe.Body.GlobalPosition) > Leash || !Sees(foe, true)) continue;
            float near = Far(foe), score = Orders.Target == AllyTarget.NearThem ? near : near * 0.3f + _squad.Leader.GlobalPosition.DistanceTo(foe.GlobalPosition);
            if (Orders.Target == AllyTarget.Yours && foe == lead) score -= 12f;
            foreach (var mate in _squad.Brains) if (mate != this && mate.Foe == foe) score += 2f;
            if (foe == Foe) score -= 2.5f;
            if (score < least) (best, least) = (foe, score);
        }
        if (best != null) { _calm = 0f; Notice(best); _search = 0f; _host.Engage(best); }
        else if (Foe != null && (_unseen += dt) > EnemyTuning.Forget) Forget();
    }

    private bool Sees(Combatant foe, bool alert)
    {
        float far = Far(foe);
        if (far > (foe.Hidden ? EnemyTuning.HiddenSight : Tuning.Sight * (alert ? 1.3f : 1f) * foe.Shows)) return false;
        // Half blind it sees half as far. With neither eye it only hears whoever is close by
        if (Self.Sight < 1f && far > (Self.Sight <= 0f ? EnemyTuning.Blind : Tuning.Sight * Self.Sight)) return false;
        bool ahead = Self.Facing.AngleTo(Flat(foe.Body.GlobalPosition - Here)) < Mathf.DegToRad(EnemyTuning.Cone);
        return (alert || ahead || far < EnemyTuning.Nearby) && _host.Striker.CanSee(foe);
    }

    private float Pull(Combatant foe) => Mind?.Pull(this, foe) ?? 0f;
    private float Far(Combatant foe) => Here.DistanceTo(foe.Body.GlobalPosition);
    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };
    private Vector3 ToFoe => Flat(Foe.Body.GlobalPosition - Here);

    // One roll of the dice for each blow it sees coming, some time after it starts. Several in a row and it covers up.
    private void Watch(float dt)
    {
        bool coming = Foe.BlowIn > 0f && ToFoe.Length() < 3.4f && Foe.Facing.Dot(-ToFoe.Normalized()) > 0.5f;
        if (coming && !_blowSeen) { _blows++; _known = Mind?.Reads(this, Foe) ?? 1f; _again = _repeats.See(Foe, EnemyMind.BlowOf(Foe), _clock); if (_react < 0f) _react = Tuning.Reaction; }
        _blowSeen = coming;
        if ((_calm += dt) > 2f) (_calm, _blows) = (0f, 0);
        if (_react < 0f || (_react -= dt) > 0f) return;
        _react = -1f;
        if (_stepping) { _stepping = false; if (Able && coming && _host.CanDodge && !NearDrop) Step(); return; }
        if (!Able || Lame || _guard > 0f || Self.Fooled > 0f || GD.Randf() > ChanceToStop) return;
        bool dodge = Tuning.Dodge && _book.Dodge != null && _host.CanDodge && !NearDrop && (!Tuning.Block || _book.Guard == null || GD.Randf() < 0.35f);
        // Only just before it lands: any sooner and the step is over by then
        if (dodge && Foe.BlowIn > StepAhead) (_stepping, _react) = (true, Foe.BlowIn - StepAhead);
        else if (dodge) Step();
        else if (Tuning.Block && _book.Guard != null && _host.CanAct) { _hands.Play(_book.Guard); _guard = _book.Guard.Contains('*') ? 0.7f : 0.2f; }
    }

    private float ChanceToStop
    {
        get
        {
            if (Tuning.BlockChance <= 0f) return 0f;
            if (Type is { Close: > 0f } archer && Far(Foe) < archer.Close) return 0f;
            float chance = (Type == null ? null : _again ? Type.Stops : Type.StopsNew ?? Type.Stops) ?? Tuning.BlockChance * Mathf.Max(_known, _blows >= 3 ? 1.6f : 1f);
            float more = Tuning.LearnRepeats ? _repeats.Extra(Foe, _clock) : 0f;
            return more > 0f ? Mathf.Max(chance, Mathf.Min(chance + more, Repeats.Most)) : chance;
        }
    }

    private void Step()
    {
        _hands.Play(_book.Dodge);
        _guard = 0.15f;
        _planted = null;
        // Half the time without giving ground, and then mostly out of the way of what is coming
        if (_host.Kit.Plants && !_book.KeepsAway && GD.Randf() < 0.5f)
        {
            var (height, round) = Foe.Coming;
            Vector3 ahead = ToFoe.Normalized();
            _planted = GD.Randf() < 0.25f ? ahead * 0.4f : height == StrikeHeight.Low ? ahead * 0.4f : round || height == StrikeHeight.High ? Vector3.Zero : ahead.Rotated(Vector3.Up, Mathf.Pi * 0.5f * _turn) * 0.4f;
            _steer = 0f;
        }
        _turn = -_turn;
    }

    private void Defend(float dt)
    {
        _guard -= dt;
        Doing = _hands.Playing && _host.Pad.IsHeld(PadSlot.LT) || Self.Guarding ? "blocking" : "dodging";
        Face = ToFoe;
        if (Doing == "dodging") Wish = _planted ?? (_book.KeepsAway ? -ToFoe.Normalized() : ToFoe.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(100f) * _turn)) * 0.9f;
        if (_host.Kit.Counter is { } answer) { _hands.Play(answer.ToString()); _guard = 0f; }
        else if (_guard <= 0f) { _hands.Stop(); _rest = Mathf.Min(_rest, 0.1f); }     // and hits back
    }

    // No class moves are left, but there are still ankles to grab. Everyone who crawls may try, whoever's turn it is
    private void FightLow(float dt)
    {
        _hands.Stop();
        (_next, _guard) = (null, 0f);
        Doing = Self.Crawling ? "crawling" : "closing in";
        Face = ToFoe;
        if (_host.Striker.IsBusy) return;
        if (ToFoe.Length() > LowBlow.Close) { if (Tuning.Chase || Here.DistanceTo(_home) < 3f) Wish = ToFoe.Normalized(); return; }
        if (!Tuning.Attack || _rest > 0f || Self.Facing.AngleTo(ToFoe) > 0.5f) return;
        _host.Striker.Begin(LowBlow.For(Self));
        _rest = Tuning.Rest;
    }

    private void Attack(float dt)
    {
        Doing = "attacking";
        if (Foe == null) { _hands.Stop(); return; }
        Face = ToFoe;
        // Keeps up with someone backing off, and closes the last of the gap
        if (_next != null && !_book.KeepsAway && ToFoe.Length() > Mathf.Max(1f, _next.To * 0.75f)) Wish = ToFoe.Normalized();
        else if (_host.LimbsBusy && ToFoe.Length() > 1f) Wish = ToFoe.Normalized();     // a glove has to get there
        if (_hands.Playing) return;
    }

    private void Approach(float dt)
    {
        if (IsBoxer) { BoxingApproach(dt); return; }
        float far = ToFoe.Length();
        if (_host.IsUnarmed) { Brawl(far); return; }
        if (_next == null || (_tryFor -= dt) <= 0f) (_next, _tryFor) = (Pick(far), 3f);
        if (_next == null) { Circle(dt); return; }
        if (KickSomething(far)) return;
        if (_next.Prop && FetchProp(far)) return;
        Face = ToFoe;
        if (far > _next.To * 0.92f)
        {
            if (!Tuning.Chase && Here.DistanceTo(Home) > 3f + Slack) { Circle(dt); return; }
            Doing = "closing in";
            Wish = ToFoe.Normalized();
            Run = far > _next.To + 2f;
            return;
        }
        // An archer turns and runs for it. Only someone faster keeps up
        if (Type is { Close: > 0f } && _next.From > Type.Close && far < _next.From + (_fleeing ? 2f : 0f) && Tuning.Chase)
        {
            (Doing, _fleeing, Run, Wish, Face) = ("running for it", true, true, -ToFoe.Normalized(), -ToFoe);
            return;
        }
        _fleeing = false;
        if (far < _next.From) { Doing = "backing off"; Wish = -ToFoe.Normalized() * 0.8f; return; }
        Doing = "lining up";
        if (!_host.CanAct || (Self.Facing.AngleTo(ToFoe) > 0.3f && !_next.Prop)) return;
        if (_book.KeepsAway && _next.To > 3f && !_host.Striker.CanSee(Foe)) { Wish = StepOut(); return; }
        // Nothing that leaps goes over a gap or down to someone
        if (_next.From > 3f && !_book.KeepsAway && !Edges.Between(Self, Foe)) { _used[_next] = _clock; _next = null; Circle(dt); return; }
        _used[_next] = _clock;
        _hands.Play(_next.Buttons);
        _squad.Began(this);
        _tryFor = 0f;               // something else next time
        _rest = Tuning.Rest;       // runs while it attacks, so a long string is followed by a short rest
    }

    // EnemyBoxing wired in: step in, guard the level being attacked,
    // slip, clinch when winded, break a held clinch, counter off a
    // guard/parry, cover a crippled head. Played on the kit's buttons.
    private void BoxingApproach(float dt)
    {
        float far = ToFoe.Length();
        Face = ToFoe;
        var move = EnemyBoxing.Decide2(far, Self.Stamina, Self.Health / Mathf.Max(1f, Self.MaxHealth),
            _boxHead, _boxBody, GD.Randf(), _boxClinch, _boxCounter > 0f, Self.Wounds.Crippled(BodyZone.Head));
        // It thinks again every frame until it is there, so on the way in it would nearly always end up slipping or covering up instead
        if (_host.LimbsOut && far > GloveRange && move is EnemyBoxing.Move.LeanSlip or EnemyBoxing.Move.GuardHigh or EnemyBoxing.Move.GuardBody) move = EnemyBoxing.Move.Jab;
        Doing = "boxing: " + move;
        switch (move)
        {
            case EnemyBoxing.Move.BreakClinch:
                _host.Kit.Hold?.Release();
                Foe.Shove(-ToFoe.Normalized(), ClinchRules.BreakSpeed);
                (Wish, _boxClinch, _rest) = (-ToFoe.Normalized() * 0.9f, 0f, 0.4f);
                return;
            case EnemyBoxing.Move.Retreat:
                (Wish, Run, _rest) = (-ToFoe.Normalized(), true, 0.5f);
                return;
            case EnemyBoxing.Move.GuardHigh or EnemyBoxing.Move.GuardBody:
                _hands.Play(EnemyBoxing.ButtonsFor(move));
                (_guard, _rest) = (0.5f, 0.2f);
                return;
            case EnemyBoxing.Move.LeanSlip:
                _hands.Play(EnemyBoxing.ButtonsFor(move));
                (_guard, _rest) = (0.3f, 0.15f);
                return;
            case EnemyBoxing.Move.Clinch:
                Wish = ToFoe.Normalized() * 0.8f;
                _hands.Play(EnemyBoxing.ButtonsFor(move));
                _rest = Tuning.Rest;
                return;
        }
        if (far > (_host.LimbsOut ? GloveRange : 1.55f)) { Doing = "stepping in"; Wish = ToFoe.Normalized(); Run = far > 3.5f; return; }
        if (!_host.CanAct || Self.Facing.AngleTo(ToFoe) > 0.3f) return;
        if (move == EnemyBoxing.Move.BodyShot) Wish = -ToFoe.Normalized() * 0.8f;   // stick back: body punch
        _boxCounter = 0f;
        _hands.Play(EnemyBoxing.ButtonsFor(move));
        _squad.Began(this);
        _rest = Tuning.Rest;
    }

    // Its weapon was knocked away: to the nearest it can use, its own or not. One it can't get to is given up
    private const float FetchPatience = 8f, ArmsReach = 1.1f;
    private LooseWeapon _wanted;
    private float _fetching;

    private bool GetsWeapon
    {
        get
        {
            if (!_host.IsUnarmed) { _fetching = 0f; return false; }
            return _fetching < FetchPatience && (_wanted = LooseWeapon.Nearest(Self, Tuning.Chase ? 12f : 4f)) != null;
        }
    }

    private void FetchWeapon(float dt)
    {
        _hands.Stop();
        (_next, HasTurn, Doing) = (null, false, "going for a weapon");
        Vector3 to = Flat(_wanted.GlobalPosition - Here);
        if (to.Length() < ArmsReach && Mathf.Abs(_wanted.GlobalPosition.Y - Here.Y) < 1.9f && !_host.Striker.IsBusy && _wanted.ArmWith(Self)) { _rest = Mathf.Max(_rest, Tuning.Reaction); return; }
        if ((_fetching += dt) >= FetchPatience) { Self.Dropped = null; return; }
        if (to.Length() > 0.1f) (Face, Wish, Run) = (to, to.Normalized(), to.Length() > 2f);
    }

    // Nothing to go and get: with the fists, until there is another
    private void Brawl(float far)
    {
        Face = ToFoe;
        if (far > 1.2f) { if (Tuning.Chase || Here.DistanceTo(Home) < 3f + Slack) (Doing, Wish, Run) = ("closing in", ToFoe.Normalized(), far > 3.5f); return; }
        Doing = "bare hands";
        if (!_host.CanPunch || Self.Facing.AngleTo(ToFoe) > 0.3f) return;
        _host.Punch();
        _squad.Began(this);
        _rest = Tuning.Rest;
    }

    // True while on the way there. With the foe within arm's reach there is no time for it
    private bool FetchProp(float far)
    {
        if (far < 1.5f || _host.Props.Nearest(Fetch) is not { } prop) { (_next, _tryFor) = (null, 0f); Face = ToFoe; return true; }
        if (_host.Props.Near != null) return false;
        (Doing, Face, Run) = ("fetching something", Flat(prop.GlobalPosition - Here), true);
        Wish = Face.Normalized();
        return true;
    }

    // Any it can do from about here is likelier than one it would have to walk for
    private readonly List<EnemyMove> _able = new();   // reused by Pick, so picking allocates nothing

    private EnemyMove Pick(float far)
    {
        var able = _able;
        able.Clear();
        foreach (var m in _book.Moves)
            if ((!_used.TryGetValue(m, out float when) || _clock - when > m.Every)
                && (!m.Prop || _host.Props is { Held: null } hands && hands.Nearest(Fetch) != null)) able.Add(m);
        float Weigh(EnemyMove m) => m.Weight * (far >= m.From && far <= m.To ? 3f : _book.KeepsAway && m.To < 3.6f ? 0f : 1f);
        float roll = GD.Randf() * able.Sum(Weigh);
        foreach (var move in able) if ((roll -= Weigh(move)) <= 0f && Weigh(move) > 0f) return move;
        return null;
    }

    // Between attacks, and while others have their turn: round the foe, at arm's length and a bit
    private void Circle(float dt)
    {
        if (HoldDoor() || TakeCover(dt) || (HasTurn && KickSomething(ToFoe.Length()))) return;
        if (Post != null && Tuning.Chase) { TakePost(dt); return; }
        Doing = _book.KeepsAway ? "keeping away" : "circling";
        Face = ToFoe;
        float far = ToFoe.Length(), stand = _book.Stand + (HasTurn || _book.KeepsAway ? 0f : 1.6f);
        if ((_circle -= dt) <= 0f) { _circle = (float)GD.RandRange(1.2, 3.0); if (GD.Randf() < 0.4f) _turn = -_turn; }
        if (far > stand + 0.8f)
        {
            if (!Tuning.Chase && Here.DistanceTo(Home) > 1f + Slack) return;
            if (!Tuning.Chase) { Doing = "waiting"; return; }
            Wish = ToFoe.Normalized();
            Run = far > stand + 3f;
        }
        else if (far < stand - 0.6f) Wish = (-ToFoe.Normalized() + Sideways() * 0.5f).Normalized() * (_book.KeepsAway && far < 3f ? 1f : 0.75f);
        else Wish = Sideways() * 0.55f;
        BoxGuard(dt, far);
    }

    // A circling boxer keeps its guard up in range instead of standing passive while a squadmate has the turn.
    private void BoxGuard(float dt, float far)
    {
        _boxGuardCd -= dt;
        if (IsBoxer && far < 3.5f && !_hands.Playing && _boxGuardCd <= 0f)
        {
            _hands.Play("LT*0.8");
            _boxGuardCd = 1.6f;
        }
    }
    private float _boxGuardCd;

    // Someone else has begun on the same foe. When to join in is its own business: now and then almost at once, mostly not
    internal void SeeBegin() { if (!_hands.Playing) _rest = Mathf.Max(_rest, (float)GD.RandRange(0.3, 2.5)); }

    private Vector3 Sideways() => ToFoe.Normalized().Rotated(Vector3.Up, Mathf.Pi * 0.5f) * _side * _turn;

    // To where they were last seen, then a look round
    private void Search(float dt)
    {
        Doing = "searching";
        _hands.Stop();
        HasTurn = false;
        Vector3 to = Flat(_lastSeen - Here);
        if (Tuning.Chase && to.Length() > 0.8f && _search == 0f && _unseen < EnemyTuning.Forget * 2f) { Wish = to.Normalized(); Run = to.Length() > 3f; Face = to; return; }
        _search += dt;
        Face = Self.Facing.Rotated(Vector3.Up, Mathf.Sin(_search * 2.2f) * 1.2f);
        if (_search > EnemyTuning.Forget) { _search = 0f; Forget(true); }
    }

    // Turns to it, then goes and has a look
    private void LookInto(float dt)
    {
        Doing = "looking into it";
        Vector3 to = Flat(_doubt.Value - Here);
        if ((_doubting += dt) > 8f || to.Length() < 1f) { Mind?.Dismiss(this); (_doubt, _doubting) = (null, 0f); return; }
        Face = to;
        if (Tuning.Chase && _doubting > 0.8f) Wish = to.Normalized() * 0.7f;
    }

    private void GoHome(float dt)
    {
        if (Follows) { Follow(); return; }
        Vector3 to = Flat(_home - Here);
        if (to.Length() < 0.6f) { Doing = "waiting"; Face = _facing; return; }
        Doing = "going back";
        Wish = to.Normalized() * 0.7f;
        Face = to;
    }

    // Near its leader, on whatever side it happens to be, so that turning round doesn't send it running
    private void Follow()
    {
        Vector3 to = Flat(Home - Here);
        float far = to.Length();
        if (far < Slack || (!_moving && far < Slack + 1.2f)) { (_moving, Doing, Face) = (false, "beside you", _squad.Leader.Facing); return; }
        (_moving, Doing, Face) = (true, "following", to);
        Run = far > Slack + 1.5f;
        Wish = to.Normalized() * (Run ? Mathf.Clamp(far / 4f, 1f, 1.6f) : 1f);      // faster than anyone's sprint once well behind
    }

    // Away from being right on top of its leader, and from between them and the one they fight or the way they walk
    private Vector3 OutOfTheWay()
    {
        if (Orders is not { MakeWay: true }) return Vector3.Zero;
        var leader = _squad.Leader;
        Vector3 gap = Flat(Here - leader.Body.GlobalPosition), pace = Flat(leader.Body.Velocity);
        float far = gap.Length();
        if (far is > 0.01f and < 1f) return gap / far;
        Vector3 lane = _squad.Focus?.Invoke() is { } foe && foe != Foe ? Flat(foe.Body.GlobalPosition - leader.Body.GlobalPosition) : pace.Length() > 1f ? pace.Normalized() * 3f : Vector3.Zero;
        float along = lane == Vector3.Zero ? -1f : gap.Dot(lane.Normalized());
        Vector3 off = gap - lane.Normalized() * along;
        if (along < 0f || along > lane.Length() || off.Length() > 0.9f) return Vector3.Zero;
        return off.Length() > 0.05f ? off.Normalized() : lane.Normalized().Rotated(Vector3.Up, Mathf.Pi * 0.5f) * _side;
    }

    // Round walls and one another, never off an edge, and over what is low enough
    private void Go(float dt)
    {
        float share = Wish.Length();
        if ((_steer -= dt) <= 0f || _way == Vector3.Zero) { _steer = 0.1f; _way = Steer(Wish / share); }
        // Fresh wishes count between looks, unless something was in the way
        Wish = _way * share;
        Crossing = _over;
        if (Here.DistanceTo(_was) < 0.4f * dt && Self.Body.IsOnFloor() && !_host.Striker.IsBusy) _stuck += dt; else _stuck = Mathf.Max(0f, _stuck - dt * 2f);
        // Close up against it and the body hasn't vaulted it: too deep or too high for that, so onto it
        _against = Crossing && _low < 0.75f && Self.Body.IsOnFloor() ? _against + dt : 0f;
        if (_against > 0.25f) { (_against, _stuck, Hop) = (-0.3f, 0f, true); return; }
        if (_stuck <= 0.35f) return;
        // Up onto it with the hands if there is something low. Otherwise round the other way, and if need be over
        (_stuck, Hop, _turn, _bend) = (-0.4f, Crossing && !Self.Crawling, _bend != 0 ? -_bend : -_turn, 0);
        if (!Hop) _insist = Insist;
    }

    private Vector3 Steer(Vector3 wish)
    {
        float ahead = Ahead;
        _over = false;
        Vector3 apart = Vector3.Zero;
        foreach (var mate in _squad.Brains)
            if (mate != this && mate.Self.IsAlive && Flat(Here - mate.Here) is var gap && gap.Length() is > 0.01f and < 1.5f) apart += gap.Normalized() * (1.5f - gap.Length());
        Vector3 aside = _hands.Playing ? Vector3.Zero : OutOfTheWay();
        // Round its leader, not up against them
        if (aside.Dot(wish) < 0f && (aside -= wish * aside.Dot(wish)).Length() is var left) aside = left > 0.3f ? aside / left : wish.Rotated(Vector3.Up, Mathf.Pi * 0.5f) * _side;
        apart += aside;
        wish = Flat(wish + apart * 1.2f).Normalized();
        // Lava and the like it goes round by one side. By turns, as round a wall, it would walk to and fro before a wide pool
        bool wet = Shunned(wish);
        _round = wet ? 2f : _round - 0.1f;
        if (_round > 0f)
            foreach (float turn in new[] { 0f, 35f, 75f, 115f, 150f })
                if (wish.Rotated(Vector3.Up, Mathf.DegToRad(turn * _side)) is var round && Clear(round, ahead)) return round;
        // Once round one side it keeps to it, or before a wide wall it goes to and fro
        if ((_bent -= 0.1f) <= 0f) _bend = 0;
        int side = _bend != 0 ? _bend : _turn;
        float[] turns = _bend != 0 ? [0f, 35f * side, 75f * side, 115f * side, -35f * side, -75f * side, -115f * side] : [0f, 35f * side, -35f * side, 75f * side, -75f * side, 115f * side, -115f * side];
        foreach (float turn in turns)
        {
            Vector3 way = wish.Rotated(Vector3.Up, Mathf.DegToRad(turn));
            if (!Clear(way, ahead)) continue;
            if (turn != 0f) (_bend, _bent) = (Mathf.Sign(turn), 1f);
            return way;
        }
        return Vector3.Zero;
    }

    // How far ahead there must be floor: what it covers until it next looks, and what it takes to stop or to finish a step aside
    private float Ahead => _hands.Playing && Doing == "dodging" ? 2.8f : 0.9f + 0.25f * Flat(Self.Body.Velocity).Length();

    private bool Clear(Vector3 way, float ahead)
    {
        Vector3 feet = Here;
        float chest = Self.Crawling ? 0.4f : Edges.Climb;
        // At the chest: what is lower can be got over
        if (Area.Ray(Self, feet + Vector3.Up * chest, feet + Vector3.Up * chest + way * 1.3f, out _, out _, out _)) return false;
        if (Shunned(way)) return false;
        // In the middle of a blow it leans on what is there, and what it means to kick it walks up to
        bool low = false;
        if (!Self.Crawling && !_hands.Playing && Doing != Kicking && Low(way, out float far) && !(low = Bound && Lands(way, far))) return false;
        for (float s = 0.9f; ; s = Mathf.Min(s + 0.7f, ahead))
        {
            if (!Edges.Floor(Self, feet + way * s)) return false;
            if (s >= ahead) { _over = low; return true; }
        }
    }

    // Twice, for the gaps between stepping stones. Once in it, any way is a way out
    private bool Shunned(Vector3 way)
        => Shuns != null && !Shuns(Here) && ((Ground(way * 0.45f, out var near) && Shuns(near)) || (Ground(way * 0.9f, out var far) && Shuns(far)));

    // Its own going, kept out of what it shuns: the way it wants to go is clear, but a turn beside a pool would carry it over
    // the rim. Being knocked in is another matter, so that is not for here
    public Vector3 Heed(Vector3 going)
    {
        Vector3 flat = Flat(going);
        if (flat.Length() < 0.1f || !Shunned(flat.Normalized())) return going;
        Vector3 way = Flat(Wish).Normalized();
        return way * Mathf.Max(0f, flat.Dot(way)) * (Shunned(way) ? 0f : 1f) + Vector3.Up * going.Y;
    }

    // Whether a step or charge that way would take it over what it shuns
    public bool Crosses(Vector3 way, float distance)
    {
        if (Shuns == null || Shuns(Here)) return false;
        for (float off = 0.4f; off < distance + 0.4f; off += 0.4f)
            if (Ground(way * Mathf.Min(off, distance), out var at) && Shuns(at)) return true;
        return false;
    }

    // What there is to step on over there
    private bool Ground(Vector3 off, out Vector3 at) => Area.Ray(Self, Here + off + Vector3.Up * Edges.Climb, Here + off + Vector3.Down * 6f, out at, out _, out _);
}

// Those who fight together: they tell each other who is there, and take turns.
public sealed class EnemySquad(EnemyTuning tuning)
{
    public EnemyTuning Tuning { get; } = tuning;
    public List<EnemyBrain> Brains { get; } = new();

    // Allies have someone to follow
    public Combatant Leader { get; init; }
    public AllyTuning Orders => Leader == null ? null : Tuning as AllyTuning;
    public System.Func<Combatant> Focus { get; init; }              // whom the leader is fighting, if anyone
    public System.Func<Combatant, bool> Spares { get; init; }       // those it leaves alone
    internal HashSet<Combatant> Met { get; } = new();               // who has hit one of them

    // What they notice and learn. Allies do without: they watch over their leader
    public EnemyMind Mind => Leader == null && Tuning.Mind ? _mind ??= new(this) : null;
    private EnemyMind _mind;

    // Someone who has hit their leader
    public void Heed(Combatant foe) => Met.Add(foe);

    // Whether this one is any of its business. Allies leave alone who has given up, and who is in their leader's hands
    public bool Minds(Combatant foe)
    {
        if (Spares?.Invoke(foe) == true) return false;
        if (foe.Routed) return false;
        if (Leader == null) return true;
        return foe.Yielded <= 0f && (foe.HeldBy == null || foe.HeldBy != Leader) && (Orders.StartFights || foe.Health < foe.MaxHealth || foe.BlowIn > 0f || Met.Contains(foe));
    }

    public void Began(EnemyBrain one)
    {
        if (Tuning.TakeTurns) foreach (var mate in Brains) if (mate != one && mate.HasTurn && mate.Foe == one.Foe) mate.SeeBegin();
    }

    private const float Call = 9f, Holding = 1.5f, Longest = 5f;    // metres heard, metres nearer that someone else must be, seconds one keeps the turn
    private float _wait;
    private readonly Dictionary<EnemyBrain, float> _since = new();

    public void Alert(EnemyBrain from, Combatant foe)
    {
        foreach (var mate in Brains) if (mate != from && mate.Foe == null && mate.Self.IsAlive && mate.Self.GlobalPosition.DistanceTo(from.Self.GlobalPosition) < Call) mate.Notice(foe);
    }

    // The nearest few may attack, whoever has a turn keeps it a while, the rest wait round about
    public void Tick(float dt)
    {
        Mind?.Tick(dt);
        foreach (var brain in Brains) _since[brain] = brain.HasTurn ? _since.GetValueOrDefault(brain) + dt : 0f;
        if ((_wait -= dt) > 0f) return;
        _wait = 0.25f;
        // Whoever has lost sight of it has no turn either, or theirs is given out twice
        foreach (var brain in Brains) if (!brain.Self.IsAlive || !brain.Fighting) brain.HasTurn = false;
        foreach (var group in Brains.Where(b => b.Self.IsAlive && b.Fighting && !b.Withdraws && !b.Self.Routed).GroupBy(b => b.Foe))
        {
            // Who is in front or has got behind goes first, who is still on the way round last
            float Score(EnemyBrain b) => (b.Post == null ? 0f : b.GoingRound ? 3f : b.Post.Role == "side" ? 0f : -0.8f) + b.Self.GlobalPosition.DistanceTo(group.Key.GlobalPosition) + (b.HasTurn ? _since[b] > Longest ? 4f : -Holding : 0f) + (b.Self.Stunned > 0f ? 3f : 0f);
            int at = 0;
            HoldDoor(group.Key, group.ToList());
            // Who holds the door leaves it only for someone within reach
            foreach (var brain in group.OrderBy(Score).ToList()) brain.HasTurn = (brain.Door == null || brain.Self.GlobalPosition.DistanceTo(group.Key.GlobalPosition) < DoorReach) && (!Tuning.TakeTurns || at++ < Tuning.AttackAtOnce);
            if (Leader == null && Tuning.TakeTurns && Tuning.Surround) Surround(group.Key, group.ToList());
        }
    }

    // The last of those who fight hand to hand to come through a doorway stays in it. Not alone, and not under fire
    private const float DoorReach = 2.6f, DoorWorth = 7.5f;     // metres: who it goes for, and how near the door the foe must be
    private (Vector3 At, Vector3 Through, float Left) _doorway;     // the last one any of them saw the foe through

    private void HoldDoor(Combatant foe, List<EnemyBrain> all)
    {
        var hands = Brains.Where(b => b.Foe == foe && b.Self.IsAlive && !b.Self.Routed && !b.KeepsOff).ToList();       // also who can't see them for the wall
        EnemyBrain holder = null;
        _doorway.Left -= 0.25f;
        if (Leader == null && Tuning is { Cover: true, Chase: true } && all.Count > 1)
            foreach (var one in hands)
            {
                if (!one.MayHoldDoor) continue;
                // Once there, until they are gone from the other side
                if (one.Door is { } held && one.Self.GlobalPosition.DistanceTo(held) < 1f && foe.GlobalPosition.DistanceTo(held) < DoorWorth + 1f) { holder = one; break; }
                if (one.FindDoor(out var at, out var through)) _doorway = (at, through, 4f);
                if (holder != null || _doorway.Left <= 0f) continue;
                float Past(EnemyBrain b) => (b.Self.GlobalPosition - _doorway.At).Dot(_doorway.Through);
                if (Past(one) > 0.8f || one.Self.GlobalPosition.DistanceTo(_doorway.At) > 4f || foe.GlobalPosition.DistanceTo(_doorway.At) > DoorWorth || hands.Exists(b => b != one && Past(b) < 0.3f)) continue;
                (holder, one.Door) = (one, _doorway.At);
            }
        foreach (var one in hands) if (one != holder) one.Door = null;
    }

    // One in front, one behind, the others round about: AgentAi.Ring says who goes where. Those who fight from far off see to themselves
    private readonly AgentAi.Ring _ring = new();
    private readonly Dictionary<Combatant, Vector3> _heading = new();

    private void Surround(Combatant foe, List<EnemyBrain> all)
    {
        foreach (var gone in _heading.Keys.Where(k => !GodotObject.IsInstanceValid(k) || !k.IsAlive).ToList()) _heading.Remove(gone);
        var ahead = _heading.TryGetValue(foe, out var before) && before.Lerp(foe.Facing, 0.4f) is var turned && turned.LengthSquared() > 0.01f ? turned.Normalized() : foe.Facing;     // doesn't jump with every glance
        _heading[foe] = ahead;
        var near = all.Where(b => !b.KeepsOff && b.Door == null && b.Self.HeldBy == null && b.Self.Floored <= 0f && b.Self.Yielded <= 0f).ToList();
        foreach (var brain in all) if (!near.Contains(brain)) brain.Post = null;
        if (near.Count < 2) { foreach (var brain in near) brain.Post = null; return; }
        Vector3 at = foe.Body.GlobalPosition;
        var ids = near.ToDictionary(b => b.Self.GetInstanceId().ToString());
        var places = _ring.Place(foe.GetInstanceId().ToString(), ids.Select(p => new AgentAi.Stand(p.Key, Mathf.RadToDeg(ahead.SignedAngleTo((p.Value.Self.Body.GlobalPosition - at) with { Y = 0f }, Vector3.Up)))));
        foreach (var (id, place) in places)
        {
            var brain = ids[id];
            brain.Post = Standing(foe, ahead, place, brain);
        }
    }

    // The place itself, or the nearest to it where there is room to stand and no drop behind
    private static EnemyPost Standing(Combatant foe, Vector3 ahead, AgentAi.RingPlace place, EnemyBrain who)
    {
        Vector3 at = foe.Body.GlobalPosition;
        foreach (float off in new[] { 0f, 25f, -25f, 50f, -50f })
        {
            Vector3 way = ahead.Rotated(Vector3.Up, Mathf.DegToRad((float)place.Angle + off));
            float far = EnemyPost.Usual + (place.Row > 0 ? 1.3f : 0f);
            if (Area.Ray(who.Self, at + Vector3.Up * 1.25f, at + Vector3.Up * 1.25f + way * (far + 0.4f), out _, out _, out _)) continue;
            if (Edges.Floor(who.Self, at + way * far) && Edges.Floor(who.Self, at + way * (far + 1.2f))) return new(place.Role, way, far);
        }
        return null;
    }
}

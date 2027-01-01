using Godot;

namespace ParkourClasses;

// A class whose fists or feet are steered. They are Swords like any other (Sword.cs), of a kind with a Body, and only out while the kit names
// one (ClassKit.Limb). Whoever reads the stick, the kit or the host, sets Steering, Steer and Swing on them before this class ticks.
public partial class ClassController
{
    public Sword Limb { get; } = new();
    public Sword OffLimb { get; } = new() { Left = true };
    public bool LimbsOut => Limb.Drawn;
    public bool LimbsBusy => Limb.Drawn && (Limb.IsBusy || OffLimb.IsBusy);
    public Sword LimbOn(bool left) => left ? OffLimb : Limb;

    private void ReadyLimbs()
    {
        (Limb.Fighter, OffLimb.Fighter, Limb.Pair, OffLimb.Pair) = (Self, Self, OffLimb, Limb);
        Self.Limb = Limb;
        Self.SteerSkill = SteerSkill;
        foreach (var limb in new[] { Limb, OffLimb })
        {
            AddChild(limb);
            limb.Swung += _ => _quiet = 0f;
            limb.Met += (_, _, _) => _quiet = 0f;
            limb.Cut += (foe, result, _) => { if (_thrown[limb.Left ? 0 : 1] is { } own) Striker.Report(own, foe, result); };
        }
    }

    private void TickLimbs(float dt)
    {
        var kind = InCombat && Self.IsAlive && !Sword.Drawn ? Shares ? SharedLimb : Kit.Limb : null;
        if (kind == null) { DropLimbs(); return; }
        (Limb.Kind, OffLimb.Kind) = (kind, kind);
        Limb.Drawn = OffLimb.Drawn = true;
        Limb.Able = OffLimb.Able = KitHasButtons && Self is { Downed: false, Rising: <= 0f } && Motor.FreeToAct && !Striker.IsBusy && _recover <= 0f && !Kit.HandsFull && Shover is not { IsShoving: true };
        if (Shares) SteerLimbs(dt);
        Limb.Tick(dt);
        OffLimb.Tick(dt);
        var near = _limbLean;
        BodyLean goal = Limb.Kind.Body != null && Limb.State is SwordState.WindUp or SwordState.Swing ? Into(Limb, -1f) : OffLimb.State is SwordState.WindUp or SwordState.Swing ? Into(OffLimb, 1f) : default;
        _limbLean = near.Toward(goal, 1f - Mathf.Exp(-22f * dt));
        // A short step goes in with a punch, unless they are at arm's length already. Kicks bring their own
        bool goes = (kind.Path is GlovePath || Shares) && LimbsBusy && (Limb.State is SwordState.WindUp or SwordState.Swing || OffLimb.State is SwordState.WindUp or SwordState.Swing);
        if (goes) Self.Lunge = _stepsIn && Near(_limbReach + LimbStep) is { } foe && Distance(foe) > _limbReach ? Self.Facing * LimbStep * 5f : Vector3.Zero;
        else if (_limbWent) Self.Lunge = Vector3.Zero;
        _limbWent = goes;
    }

    private const float Shown = 1.6f, ShownMore = 0.08f;       // an enemy's wind-up, so that it can be read. As EnemyBoxing.TelegraphWindUp has it
    private readonly Strike[] _thrown = new Strike[2];

    // With the gloves, when they are out: along this punch's own path, from as far along it as the stick has already taken the hand
    internal void ThrowGlove(Strike strike, PunchKind kind, float drawn = 0f, float pace = 1f)
    {
        string fists = strike.Weapon ?? "Fists";
        float wind = Pad != null ? strike.WindUp * Shown + ShownMore : strike.WindUp, all = CombatTempo.Heavier(wind) * (Striker.Familiarity?.Time(fists) ?? 1f), swing = Mathf.Min(all * 0.6f, 0.24f);
        var hand = LimbOn(strike.Left);
        hand.Cocked = null;
        bool went = hand.Do(GlovePath.From(kind), new SwordWork
        {
            Path = GlovePath.Of(kind, strike.BodyShot), StartsAt = drawn, Pace = pace, Stamina = 0f, Poise = strike.Poise, Grows = true,
            Deals = strike.Damage * (Striker.Familiarity?.Damage(fists) ?? 1f), WindUp = (all - swing) * (_quick ? QuickWindUp : 1f), Swing = swing, Recover = CombatTempo.HeavierAfter(strike.Recover), Pushes = strike.Knockback,
            Coming = (strike.BodyShot ? StrikeHeight.Middle : StrikeHeight.High, kind == PunchKind.Hook), Against = Striker.Bonus,
            Shape = hit => hit with { Boxing = true, BodyShot = hit.On is not [BodyZone.Head], LeftHand = strike.Left, Drain = hit.On is [BodyZone.Head] ? 0f : strike.Drain, Floor = strike.Floor, Stun = strike.Stun },
        });
        if (!went) return;
        _thrown[strike.Left ? 0 : 1] = strike;
        Perform(kind == PunchKind.Hook && strike.BodyShot ? "body_hook" : strike.Clip ?? "box_hook", (all + CombatTempo.HeavierAfter(strike.Recover)) * 1.15f);
    }

    public const float LimbReach = 0.88f, LimbStep = 0.55f;      // metres between two bodies from which no step is needed, and how far one goes
    private float _limbReach = LimbReach;
    private bool _limbWent;
    private BodyLean _limbLean;
    // The hips and shoulders behind a punch: wound up away from it, then round and in with it
    public BodyLean LimbLean => LimbsOut ? _limbLean : default;
    private static BodyLean Into(Sword limb, float turn) => limb.Kind.Path is not GlovePath ? default : limb.State == SwordState.WindUp ? new(0f, 0.02f, -0.22f * turn, 0.02f) : new(0f, 0.2f, 0.42f * turn, 0.02f);

    private void DropLimbs()
    {
        _limbLean = default;
        (Self.Opened, _quick) = (1f, false);
        if (!Limb.Drawn && !OffLimb.Drawn) return;
        Limb.Drawn = Limb.Steering = OffLimb.Drawn = OffLimb.Steering = false;
    }
}

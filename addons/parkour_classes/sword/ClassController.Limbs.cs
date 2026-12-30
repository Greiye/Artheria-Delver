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
        foreach (var limb in new[] { Limb, OffLimb })
        {
            AddChild(limb);
            limb.Swung += _ => _quiet = 0f;
            limb.Met += (_, _, _) => _quiet = 0f;
        }
    }

    private void TickLimbs(float dt)
    {
        var kind = InCombat && Self.IsAlive && !Sword.Drawn ? Kit.Limb : null;
        if (kind == null) { DropLimbs(); return; }
        (Limb.Kind, OffLimb.Kind) = (kind, kind);
        Limb.Drawn = OffLimb.Drawn = true;
        Limb.Able = OffLimb.Able = KitHasButtons && Self is { Downed: false, Rising: <= 0f } && Motor.FreeToAct && !Striker.IsBusy && _recover <= 0f && !Kit.HandsFull && Shover is not { IsShoving: true };
        Limb.Tick(dt);
        OffLimb.Tick(dt);
        var near = _limbLean;
        BodyLean goal = Limb.Kind.Body != null && Limb.State is SwordState.WindUp or SwordState.Swing ? Into(Limb, -1f) : OffLimb.State is SwordState.WindUp or SwordState.Swing ? Into(OffLimb, 1f) : default;
        _limbLean = near.Toward(goal, 1f - Mathf.Exp(-22f * dt));
        // A short step goes in with a punch, unless they are at arm's length already. Kicks bring their own
        bool goes = kind.Path is GlovePath && LimbsBusy && (Limb.State is SwordState.WindUp or SwordState.Swing || OffLimb.State is SwordState.WindUp or SwordState.Swing);
        if (goes) Self.Lunge = _stepsIn && Near(LimbReach + LimbStep) is { } foe && Distance(foe) > LimbReach ? Self.Facing * LimbStep * 5f : Vector3.Zero;
        else if (_limbWent) Self.Lunge = Vector3.Zero;
        _limbWent = goes;
    }

    public const float LimbReach = 0.88f, LimbStep = 0.55f;      // metres between two bodies from which no step is needed, and how far one goes
    private bool _limbWent;
    private BodyLean _limbLean;
    // The hips and shoulders behind a punch: wound up away from it, then round and in with it
    public BodyLean LimbLean => LimbsOut ? _limbLean : default;
    private static BodyLean Into(Sword limb, float turn) => limb.Kind.Path is not GlovePath ? default : limb.State == SwordState.WindUp ? new(0f, 0.02f, -0.22f * turn, 0.02f) : new(0f, 0.2f, 0.42f * turn, 0.02f);

    private void DropLimbs()
    {
        _limbLean = default;
        if (!Limb.Drawn && !OffLimb.Drawn) return;
        Limb.Drawn = Limb.Steering = OffLimb.Drawn = OffLimb.Steering = false;
    }
}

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
        Limb.Able = OffLimb.Able = KitHasButtons && Motor.FreeToAct && !Striker.IsBusy && _recover <= 0f && !Kit.HandsFull && Shover is not { IsShoving: true };
        Limb.Tick(dt);
        OffLimb.Tick(dt);
    }

    private void DropLimbs()
    {
        if (!Limb.Drawn && !OffLimb.Drawn) return;
        Limb.Drawn = Limb.Steering = OffLimb.Drawn = OffLimb.Steering = false;
    }
}

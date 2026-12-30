using Godot;

namespace ParkourClasses;

// Outside the fighting layout and locked on, the right stick is a leg: its left half the left one, its right half the right one. It raises the knee and
// says where the kick starts from, RT kicks, and with LB held it is the turning kick of that spot. A raised shin stops kicks. Balance won't last on one leg.
public partial class TaekwondoKit
{
    public static bool SteeredKicks { get; set; } = true;               // off: the buttons play the fixed kicks here too
    public static float FreeOnOneLeg { get; set; } = 1f;                // seconds
    public static float OneLegCosts { get; set; } = 50f;                // balance a second, after that
    private const float Raise = 0.2f, MostStep = 0.8f, PlainStep = 0.25f, MouseRests = 0.5f;

    private static readonly SteeredWeapon Legs = new("leg", "Leg", 0f, KickPath.Foot, false, () => new Node3D())
    {
        Path = KickPath.Leg, Locks = false, Body = new SteeredLimb { Thick = 0.07f, StrikesFrom = 0.45f, AnswersBlows = true, Leg = true },
    };

    public override bool SteersLimbs => SteeredKicks;
    public bool Steers => SteeredKicks && Host.SteersByStick && Host.Pad == null && Host.FacesTarget && Host.Motor.FreeToAct;
    public override SteeredWeapon Limb => Steers ? Legs : null;
    public override bool TakesLook => Steers;

    public bool LeftLeg { get; private set; }                           // the one last raised or kicked with
    public bool KneeUp => Host.LimbsOut && (Host.Limb.Spot.Length() > 0.3f || Host.OffLimb.Spot.Length() > 0.3f || Host.LimbsBusy);
    public float OnOneLeg { get; private set; }                         // seconds
    private Vector2 _mouse;
    private float _mouseStill;
    private bool _stepping;

    public override void Swept(Vector2 by)
    {
        _mouse = (_mouse + new Vector2(by.X, -by.Y) * ClassController.MouseSteer).LimitLength(1f);
        _mouseStill = 0f;
    }

    // Up is +Y
    private Vector2 Spot
    {
        get
        {
            Vector2 stick = Host.LookStick * new Vector2(1f, -1f);
            return stick.Length() > Raise ? stick.LimitLength(1f) : _mouse.Length() > Raise ? _mouse : Vector2.Zero;
        }
    }

    private static Vector2 Mirrored(Vector2 spot) => spot with { X = Mathf.Abs(spot.X) };

    private void TickLegs(float dt)
    {
        if (_stepping && !Host.LimbsBusy) (_stepping, Self.Lunge) = (false, Vector3.Zero);
        if ((_mouseStill += dt) > MouseRests && !Host.LimbsBusy) _mouse = Vector2.Zero;
        if (!Steers || !Host.LimbsOut) { OnOneLeg = 0f; return; }
        Vector2 spot = Spot;
        if (Mathf.Abs(spot.X) > 0.15f && !Host.LimbsBusy) LeftLeg = spot.X < 0f;
        foreach (bool left in new[] { false, true })
        {
            var leg = Host.LimbOn(left);
            bool this_ = left == LeftLeg && spot != Vector2.Zero;
            leg.Steer = this_ ? Mirrored(spot) : Vector2.Zero;
            leg.Steering = this_ || leg.Spot.Length() > 0.1f;           // still on its way down
            leg.Parries = true;
        }
        if (KneeUp) Host.StayInCombat();
        OnOneLeg = KneeUp ? OnOneLeg + dt : 0f;
        if (OnOneLeg > FreeOnOneLeg && !Host.LimbsBusy) Self.Unbalance(OneLegCosts * dt, 0f);
        StepIn();
    }

    // The other foot slides in while the leg comes up and out, as far as this kick wants
    private void StepIn()
    {
        var leg = Host.LimbOn(LeftLeg);
        if (leg.State is not (SwordState.WindUp or SwordState.Swing)) return;
        Vector3 to = (Host.Target.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f };
        float left = Mathf.Max(0.02f, _until), gap = to.Length() - _best;
        _until -= 1f / Engine.PhysicsTicksPerSecond;
        bool in_ = Self.Body.IsOnFloor() && _budget > 0f && gap > 0.02f && Toward > -0.3f;
        float speed = in_ ? Mathf.Min(Mathf.Min(gap, _budget) / left, 5f) : 0f;
        _budget -= speed / Engine.PhysicsTicksPerSecond;
        Self.Lunge = to.Normalized() * speed;
        _stepping = true;
    }
    private float _best, _budget, _until;       // metres it wants between the two, metres still to slide, and seconds to do it in

    // Which kick RT is now
    private Vector2 From { get { var spot = Mirrored(Spot); return spot.Length() <= 0.35f ? Vector2.Zero : spot; } }

    private void Kick()
    {
        if (Held("monk_stance")) { if (Pressed("monk_power")) Turn(); return; }
        var leg = Host.LimbOn(LeftLeg);
        if (Host.LimbOn(!LeftLeg).IsBusy || !leg.CanCut || !Pressed("monk_power")) return;
        Vector2 from = From;
        Vector3 to = (Host.Target.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f };
        (_best, _budget) = (KickPath.Best(from), to.Length() < 4f ? MostStep : PlainStep);
        if (!leg.Do(from, Work(from, leg.Spot.Length() > 0.3f))) return;
        _until = leg.CutsIn;
        Host.Sound("swing", Host.Chest, -12f, 1.1f);
    }

    // The numbers of the fixed kicks. Their wind-up is the wind-up and most of the swing here
    private SwordWork Work(Vector2 from, bool chambered)
    {
        var kind = KickPath.KindFrom(from);
        float height = KickPath.Height(from);
        bool high = height > 1.35f, low = height < 0.7f;
        var (damage, poise, pushes, windUp, recover, stamina) = kind switch
        {
            LegKick.Axe => (20f, 22f, 2f, 0.38f, 0.6f, 9f),
            LegKick.Round => (13f, 12f, 3f, 0.22f, 0.38f, 9f),
            _ => (8f, 6f, 1.5f, 0.14f, 0.25f, 5f),
        };
        if (kind != LegKick.Axe) (damage, poise) = (damage * (high ? 1.25f : low ? 0.85f : 1f), poise * (high || low ? 1f : 1.5f));
        return new()
        {
            Deals = damage * (Opening ? 1.3f : 1f), Poise = poise, Pushes = pushes, WindUp = windUp * (chambered ? 0.5f : 1f) * (Opening ? 0.6f : 1f), Swing = 0.2f, Recover = recover, Stamina = stamina,
            Coming = (high ? StrikeHeight.High : low ? StrikeHeight.Low : StrikeHeight.Middle, kind == LegKick.Round),
            Shape = blow => blow with { Kick = true, Slow = low ? 1.5f : 0f, LeftHand = LeftLeg },
        };
    }

    // With the whole body, from clips: back from the middle, a hook from a side, the tornado from above, a sweep from below
    private void Turn()
    {
        Vector2 from = From;
        if (from.Y > 0.5f) { Leap(Host.Running ? Turning540 : Tornado, Host.Running ? RunRange : TornadoRange, Host.Running ? 15f : 12f); return; }
        Throw(from.Y < -0.5f ? Back with { Slow = 1.5f, Damage = Back.Damage * 0.85f, Clip = "leg_sweep", On = Wounds.Legs, Whole = false } : from == Vector2.Zero ? Back : HookKick, 9f, KneeUp);
    }

    private string KickName(bool turning)
    {
        Vector2 from = From;
        if (turning) return from.Y > 0.5f ? Host.Running ? "540 kick" : "Tornado kick" : from.Y < -0.5f ? "Spinning sweep" : from == Vector2.Zero ? "Spinning back kick" : "Spinning hook kick";
        float height = KickPath.Height(from);
        string how = height > 1.35f ? "High " : height < 0.7f ? "Low " : "";
        return KickPath.KindFrom(from) switch { LegKick.Axe => "Axe kick", LegKick.Round => how == "" ? "Roundhouse" : how + "roundhouse", _ => how == "" ? "Front kick" : how + "front kick" };
    }

    private string SteeredLabel(PadSlot slot) => slot switch
    {
        PadSlot.RT => KickName(Held("monk_stance")),
        PadSlot.LB => "Turning kicks (hold)",
        PadSlot.Y => Staggered() != null ? "Finisher" : "",
        PadSlot.X or PadSlot.B => "",
        _ => null,
    };
}

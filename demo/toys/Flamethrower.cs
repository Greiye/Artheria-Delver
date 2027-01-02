using System.Collections.Generic;
using Godot;
using ParkourClasses;

// Sets alight whoever is in the way, grease too. Those it has lit pass it on to whoever they run into.
public class Flamethrower : Toy
{
    public const float Range = 7.5f, Half = 15f, Every = 0.12f, Burns = 4f, Hurts = 1f;     // metres, degrees to a side, seconds between two licks, seconds of fire, health a lick

    public override ToyKind Kind => ToyKind.Flamethrower;
    public override string Name => "Flamethrower";
    public override string Use => "burn (hold)";
    public override string Alt => "fireball";
    private readonly CpuParticles3D _fire = CombatFx.Sparks(CombatFx.Fire, 110, 0.6f, 0.5f);
    private readonly OmniLight3D _light = new() { LightColor = CombatFx.Fire, LightEnergy = 3f, OmniRange = 8f, Visible = false, Position = new(0f, 0f, -2.5f) };
    private float _wait, _roar, _ball;

    public Flamethrower()
    {
        Model = Made(Tube(new(0f, 0.04f, -0.22f), 0.03f, 0.5f, Iron, 0.4f), Tube(new(0f, 0.04f, -0.48f), 0.045f, 0.08f, Brass, 0.4f), Box(new(0f, -0.05f, 0f), new(0.04f, 0.15f, 0.05f), Wood),
            Tube(new(0f, -0.06f, -0.2f), 0.06f, 0.26f, new(0.5f, 0.12f, 0.08f), 0.2f), _fire, _light);
        Muzzle = new(0f, 0.04f, -0.55f);
        _fire.Position = Muzzle;
        (_fire.Direction, _fire.Spread, _fire.InitialVelocityMin, _fire.InitialVelocityMax) = (Vector3.Forward, Half * 0.7f, 11f, 16f);
        (_fire.DampingMin, _fire.DampingMax, _fire.Gravity, _fire.ScaleAmountMin, _fire.ScaleAmountMax) = (6f, 10f, Vector3.Up * 3f, 0.6f, 1.8f);
        _fire.ScaleAmountCurve = new Curve { MaxValue = 1f };
        _fire.ScaleAmountCurve.AddPoint(new(0f, 0.15f));
        _fire.ScaleAmountCurve.AddPoint(new(0.5f, 1f));
        _fire.ScaleAmountCurve.AddPoint(new(1f, 0.3f));
    }

    public override void Tick(float dt, bool use, bool useNow, bool alt, bool altNow)
    {
        _wait -= dt;
        _roar -= dt;
        _ball -= dt;
        _fire.Emitting = _light.Visible = use;
        if (altNow && _ball <= 0f) Ball();
        if (!use) return;
        if (_roar <= 0f) { _roar = 0.45f; Sound("trap_flame", Tip, 0f, 0.9f); }
        if (_wait > 0f) return;
        _wait = Every;
        Vector3 from = Tip, way = (Look(Range).At - from).Normalized();
        foreach (var foe in Area.Within(Self, from + way * Range * 0.5f, Range * 0.5f + 0.5f))
        {
            Vector3 to = Area.Middle(foe) - from;
            if (to.Length() > 1f && way.AngleTo(to) > Mathf.DegToRad(Half) + Mathf.Atan(foe.Radius / to.Length())) continue;
            if (Area.Ray(Self, from, from + to, out _, out _, out var what) && what is not CharacterBody3D) continue;
            Light(foe, Burns);
            foe.Suffer(Hurts);
        }
        foreach (var prop in Prop.All.ToArray())
            if (prop is { Carrier: null, IsBroken: false } && (prop.GlobalPosition - from) is var to && to.Length() < Range && way.AngleTo(to) < Mathf.DegToRad(Half)) prop.TakeHit(2f, prop.GlobalPosition, way);
        for (float far = 1f; far <= Range; far += 1.5f) GreasePuddle.Kindle(from + way * far, 0.5f);
        if (Area.Ray(Self, from, from + way * Range, out Vector3 at, out _, out _)) GreasePuddle.Kindle(at, 1f);
    }

    private void Ball()
    {
        _ball = 0.8f;
        Vector3 from = Tip, to = Look(30f).At;
        Sound("spell_fire", from, 2f);
        void Burst(Projectile shot, Vector3 at)
        {
            CombatFx.Burst(World, at, CombatFx.Fire, 40, 9f, 0.5f);
            CombatFx.Ring(World, at, 2.6f, CombatFx.Fire);
            Sound("spell_burst", at, 3f);
            GreasePuddle.Kindle(at, 2.6f);
            foreach (var foe in Area.Within(Self, at, 2.6f))
            {
                Light(foe, Burns);
                foe.Suffer(8f);
                if (foe.Body is CombatDummy dummy) dummy.GoLimp(((Area.Middle(foe) - at) with { Y = 0f }).Normalized() * 5f + Vector3.Up * 4.5f, Player.GlobalBasis.X * 4f);
            }
        }
        Projectile.Fire(new Projectile { Source = Self, Velocity = (to - from).Normalized() * 20f, Gravity = 2f, Thickness = 0.25f, Trail = CombatFx.Fire, Hit = new HitInfo { Unblockable = true, Knockback = 0f }, Struck = (shot, _, _) => Burst(shot, shot.GlobalPosition), Landed = (shot, at, normal, _) => Burst(shot, at + normal * 0.2f) }, from, CombatFx.Ball(CombatFx.Fire, 0.16f));
    }

    // Alight, and catching
    public static void Light(Combatant who, float seconds)
    {
        who.Ignite(seconds);
        if (who.Body is CombatDummy body && body.GetNodeOrNull("Catching") == null) body.AddChild(new Catching { Name = "Catching", Who = who });
    }

    public override void PutAway() => _fire.Emitting = false;
}

// On somebody in flames: whoever they touch burns too, and so does grease
public partial class Catching : Node
{
    public const float Touch = 1.1f, Passes = 3f;      // metres between two people, seconds of fire
    public Combatant Who { get; init; }
    private float _wait = 0.5f;

    public override void _PhysicsProcess(double delta)
    {
        if (Who.Burning <= 0f || !Who.IsAlive) { QueueFree(); return; }
        if ((_wait -= (float)delta) > 0f) return;
        _wait = 0.25f;
        GreasePuddle.Kindle(Who.Body.GlobalPosition, 0.3f);
        for (int i = 0; i < Combatant.All.Count; i++)
            if (Combatant.All[i] is var other && other != Who && other.Team == Who.Team && other.IsAlive && other.Burning <= 0f && Area.Middle(other).DistanceTo(Area.Middle(Who)) < Touch) Flamethrower.Light(other, Passes);
    }
}

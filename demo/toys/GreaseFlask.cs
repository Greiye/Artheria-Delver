using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// Breaks into a puddle that nobody stays upright in, the one who threw it included if they run. Lit, all of it burns.
public class GreaseFlask : Toy
{
    public const float Range = 18f;

    public override ToyKind Kind => ToyKind.Grease;
    public override string Name => "Grease flask";
    public override string Use => "throw";
    public override string Alt => "flick a match";
    private float _wait;

    public GreaseFlask()
    {
        Model = Flask();
        Muzzle = new(0f, 0.1f, -0.1f);
    }

    private static Node3D Flask() => Made(CombatFx.Shape(new SphereMesh { Radius = 0.075f, Height = 0.15f, RadialSegments = 8, Rings = 4 }, CombatFx.Matt(new(0.34f, 0.26f, 0.08f), 0.2f)),
        Tube(new(0f, 0.09f, 0f), 0.022f, 0.08f, new(0.34f, 0.26f, 0.08f), 0.2f, Vector3.Zero), Tube(new(0f, 0.14f, 0f), 0.026f, 0.03f, Wood, 0f, Vector3.Zero));

    public override void Tick(float dt, bool use, bool useNow, bool alt, bool altNow)
    {
        _wait -= dt;
        Model.Visible = _wait < 0.15f;
        if ((!useNow && !altNow) || _wait > 0f) return;
        _wait = 0.45f;
        Vector3 from = Tip, to = Look(Range).At;
        bool match = altNow;
        Sound("whoosh", from);
        Sound("swing", from);
        void Land(Vector3 at)
        {
            if (match) { if (GreasePuddle.Kindle(at, 1f)) Sound("trap_flame", at, 2f); return; }
            Sound("glass_break", at, 2f);
            Vector3 floor = Area.Floor(Self, at);
            CombatFx.Burst(World, floor, new(0.5f, 0.38f, 0.1f), 24, 4f, 0.14f);
            World.AddChild(new GreasePuddle { Player = Player, Position = floor });
        }
        Projectile.Fire(new Projectile
        {
            Source = Self, Velocity = Throwables.SpeedTo(from, to), Gravity = Throwables.Fall, Thickness = 0.1f, Trail = match ? CombatFx.Fire : null, Hit = new HitInfo { Unblockable = true, Knockback = 0f, Burn = match ? 2f : 0f },
            Struck = (_, foe, _) => Land(foe.Body.GlobalPosition + Vector3.Up * 0.2f), Landed = (_, at, normal, _) => Land(at + normal * 0.15f),
        }, from, match ? CombatFx.Ball(CombatFx.Fire, 0.03f) : Flask());
    }
}

public partial class GreasePuddle : Node3D
{
    public const float Radius = 2.3f, Lasts = 45f, Burns = 8f, Again = 1.1f, Runs = 3.2f;       // metres, seconds, seconds alight, seconds on the feet before they slip again, m/s at which the player slips
    private const int Most = 8;
    public static readonly List<GreasePuddle> All = new();

    public DemoPlayer Player { get; init; }
    public bool Burning => _burn > 0f;
    private float _age, _burn, _lick, _slipped;
    private MeshInstance3D _pool;
    private Node3D _flames;
    private readonly HashSet<CombatDummy> _slick = new();

    public override void _EnterTree() { All.Add(this); if (All.Count > Most) All[0].QueueFree(); }
    public override void _ExitTree() { All.Remove(this); foreach (var one in _slick) if (IsInstanceValid(one) && one.Doll is { } doll) doll.Friction = 0.7f; }

    public override void _Ready()
    {
        var oil = new StandardMaterial3D { AlbedoColor = new(0.2f, 0.145f, 0.04f, 0.88f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.08f, Metallic = 0.35f };
        AddChild(_pool = CombatFx.Shape(Blot(), oil, Vector3.Up * 0.025f));
        _pool.CreateTween().TweenProperty(_pool, "scale", Vector3.One, 0.35f).From(new Vector3(0.1f, 1f, 0.1f)).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
    }

    // A flat blot with an uneven edge
    private static ArrayMesh Blot()
    {
        var shape = new SurfaceTool();
        shape.Begin(Mesh.PrimitiveType.Triangles);
        const int round = 20;
        float turn = GD.Randf() * 6f;
        Vector3 Rim(int i) { float a = i % round * Mathf.Tau / round; return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Radius * (0.92f + 0.07f * Mathf.Sin(a * 3f + turn) + 0.05f * Mathf.Sin(a * 5f - turn)); }
        for (int i = 0; i < round; i++) foreach (var v in new[] { Vector3.Zero, Rim(i), Rim(i + 1) }) { shape.SetNormal(Vector3.Up); shape.AddVertex(v); }
        return shape.Commit();
    }

    private bool Within(Vector3 at, float more = 0f) => Mathf.Abs(at.Y - GlobalPosition.Y) < 1f && ((at - GlobalPosition) with { Y = 0f }).Length() < Radius + more;

    // Lights every puddle this close to a point
    public static bool Kindle(Vector3 at, float near)
    {
        bool lit = false;
        foreach (var puddle in All) if (!puddle.Burning && puddle.Within(at, near)) { puddle.Catch(); lit = true; }
        return lit;
    }

    private void Catch()
    {
        _burn = Burns;
        AddChild(_flames = new Node3D());
        for (int i = 0; i < 14; i++)
        {
            float a = i * 2.4f, r = Radius * 0.9f * Mathf.Sqrt((i + 0.5f) / 14f);
            _flames.AddChild(new MeshInstance3D { Mesh = YardProps.Flame, Position = new(Mathf.Cos(a) * r, 0.5f, Mathf.Sin(a) * r), Rotation = new(0f, a, 0f), Scale = Vector3.One * (1.2f + 0.5f * (i % 3)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        _flames.AddChild(new OmniLight3D { Position = Vector3.Up, LightColor = CombatFx.Fire, LightEnergy = 2.5f, OmniRange = 7f });
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if ((_age += dt) > Lasts) { QueueFree(); return; }
        for (int i = 0; i < Combatant.All.Count; i++) if (Combatant.All[i].Body is CombatDummy dummy && Combatant.All[i].IsAlive) Under(dummy);
        Trip(dt);
        if (!Burning) return;
        if ((_burn -= dt) <= 0f) { QueueFree(); return; }
        if (_burn < 1.5f) _flames.Scale = new(1f, _burn / 1.5f, 1f);
        if ((_lick -= dt) > 0f) return;
        _lick = 0.3f;
        foreach (var other in All) if (other != this && !other.Burning && other.Within(GlobalPosition, Radius * 0.8f)) { other.Catch(); break; }
        for (int i = 0; i < Combatant.All.Count; i++)
            if (Combatant.All[i] is var c && c.IsAlive && c.Body != null && Within(c.Body.GlobalPosition)) { if (c.Team == 0) c.Ignite(2f); else Flamethrower.Light(c, 3f); }
    }

    private void Under(CombatDummy dummy)
    {
        bool inside = Within(dummy.GlobalPosition);
        if (dummy.Doll is { } doll)
        {
            if (inside ? _slick.Add(dummy) : _slick.Remove(dummy)) doll.Friction = inside ? 0.03f : 0.7f;
            return;
        }
        _slick.Remove(dummy);
        if (!inside || dummy.SinceLimp < Again || !dummy.IsOnFloor() || dummy.Combatant.Floored > 0f) return;
        // The feet go out ahead of them
        Vector3 way = dummy.Velocity with { Y = 0f };
        way = way.Length() > 0.5f ? way.Normalized() : Vector3.Forward.Rotated(Vector3.Up, GD.Randf() * Mathf.Tau);
        if (!dummy.GoLimp(way * 2.6f + Vector3.Up * 1.2f, Vector3.Up.Cross(way) * -4f)) return;
        Player.Weapons.Sounds?.Play("body_fall", dummy.GlobalPosition, 2f);
    }

    private void Trip(float dt)
    {
        _slipped -= dt;
        if (_slipped > 0f || Player.Motor.IsRagdolling || !Player.IsOnFloor() || !Within(Player.GlobalPosition) || Player.Velocity.Length() < Runs || !Player.Classes.Self.IsAlive) return;
        _slipped = 2.5f;
        Player.Motor.Tumble(Vector3.Up.Cross(Player.Velocity.Normalized()) * -3f);
    }
}

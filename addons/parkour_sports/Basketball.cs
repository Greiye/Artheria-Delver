using System;
using Godot;
using ParkourWeapons;

namespace ParkourSports;

public enum BallState { Loose, Held, Pass, Shot }

public readonly record struct ShotInfo(Node3D By, float Distance, int Points, ShotCall Call, string Kind);

// The ball. Whoever has it says where it is; let go of, it is an ordinary rigid body that bounces off the floor, the board and the ring.
public partial class Basketball : RigidBody3D
{
    public const uint BallLayer = 1u << 8, RimLayer = 1u << 9;
    private const uint World = 1, Fighters = 4;
    private const float LetGo = 0.35f;              // seconds before whoever threw it can touch it again

    [Export] public float HurtsFrom { get; set; } = 11f;        // m/s: thrown harder than this it hurts whoever it hits
    [Export] public float Hurt { get; set; } = 6f;

    public BallState State { get; private set; }
    public Node3D Holder { get; private set; }                  // who has it
    public Node3D MeantFor { get; private set; }                // who it was passed to
    public Node3D LastBy { get; private set; }
    public ShotInfo? Shot { get; private set; }                 // until it goes in, or lands
    public float Since { get; private set; }                    // seconds since it was let go of
    public float LooseFor { get; private set; }

    public event Action<Vector3, float, string> Bounced;        // where, how hard, and off what: floor, rim, board or body
    public event Action<ShotInfo> Missed;

    private Vector3 _was;
    private static ShaderMaterial _leather;

    public override void _Ready()
    {
        (Mass, CollisionLayer, CollisionMask, ContactMonitor, MaxContactsReported) = (0.62f, BallLayer, World | Fighters | RimLayer, true, 6);
        (LinearDampMode, LinearDamp, AngularDampMode, AngularDamp) = (DampMode.Replace, 0f, DampMode.Replace, 0.4f);
        PhysicsMaterialOverride = new PhysicsMaterial { Bounce = 0.78f, Friction = 0.6f };
        CanSleep = false;
        AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = ShotMath.Radius } });
        AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = ShotMath.Radius, Height = ShotMath.Radius * 2f, RadialSegments = 32, Rings = 16 }, MaterialOverride = _leather ??= Leather() });
        BodyEntered += Hit;
    }

    private static ShaderMaterial Leather() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                varying vec3 at;
                void vertex() { at = normalize(VERTEX); }
                void fragment() {
                    float seam = min(min(abs(at.x), abs(at.y)), abs(length(at.xz - vec2(sign(at.x) * 1.15, 0.0)) - 0.75));
                    float line = smoothstep(0.018, 0.034, seam);
                    float grain = fract(sin(dot(floor(at * 90.0), vec3(12.9, 78.2, 37.7))) * 43758.5);
                    ALBEDO = mix(vec3(0.02), vec3(0.80, 0.27, 0.07) * (0.88 + grain * 0.16), line);
                    ROUGHNESS = 0.75;
                }
                """,
        },
    };

    // In someone's hands from now on
    public void Take(Node3D by)
    {
        Settle();
        (State, Holder, LastBy, MeantFor, LooseFor) = (BallState.Held, by, by, null, 0f);
        OffBody = false;
        (Freeze, FreezeMode) = (true, FreezeModeEnum.Kinematic);
        CollisionMask = CollisionLayer = 0;
        LinearVelocity = AngularVelocity = Vector3.Zero;
    }

    public void Carry(Vector3 at) { if (State == BallState.Held) GlobalPosition = at; }

    public void PassTo(Vector3 velocity, Node3D to) { Release(velocity, BallState.Pass); MeantFor = to; }
    public void Shoot(Vector3 velocity, ShotInfo info) { Release(velocity, BallState.Shot); Shot = info; }
    public void Drop(Vector3 velocity) => Release(velocity, BallState.Loose);

    private void Release(Vector3 velocity, BallState state)
    {
        var by = Holder;
        (State, Holder, Since, LooseFor, Shot, _touches) = (state, null, 0f, 0f, null, 0);
        (CollisionLayer, CollisionMask, Freeze) = (BallLayer, World | Fighters | RimLayer, false);
        if (by is PhysicsBody3D body) AddCollisionExceptionWith(body);
        LinearVelocity = _was = velocity;
        // Off the fingers with backspin
        AngularVelocity = velocity.Cross(Vector3.Up).Normalized() * (state == BallState.Shot ? 9f : 3f);
    }

    public bool FreeFor(Node3D who) => State != BallState.Held && (who != LastBy || Since > LetGo);

    // It went in, or can't any more
    public void Settle()
    {
        if (Shot is not { } shot) return;
        Shot = null;
        if (State == BallState.Shot) State = BallState.Loose;
        Missed?.Invoke(shot);
    }

    public ShotInfo? Score()
    {
        var shot = Shot;
        Shot = null;
        if (State != BallState.Held) State = BallState.Loose;
        return shot;
    }

    // The net takes the pace off
    public void Snag() => LinearVelocity = new Vector3(LinearVelocity.X * 0.25f, LinearVelocity.Y * 0.55f, LinearVelocity.Z * 0.25f);

    public override void _PhysicsProcess(double delta)
    {
        if (State == BallState.Held) return;
        Since += (float)delta;
        if (State == BallState.Loose || (State == BallState.Pass && Since > 2.5f)) { State = BallState.Loose; LooseFor += (float)delta; }
        if (Since > LetGo && LastBy is PhysicsBody3D body && IsInstanceValid(body)) RemoveCollisionExceptionWith(body);
        _was = LinearVelocity;
    }

    private void Hit(Node what)
    {
        if (State == BallState.Held) return;
        float hard = Mathf.Max(_was.Length() * 0.5f, (_was - LinearVelocity).Length() * 0.5f);
        string on = what.HasMeta("court") ? what.GetMeta("court").AsString() : what is CharacterBody3D ? "body" : "floor";
        if (hard > 0.4f) Bounced?.Invoke(GlobalPosition, hard, on);
        if (on == "body")
        {
            OffBody = State == BallState.Pass;
            if (what is IDamageable foe && _was.Length() > HurtsFrom) foe.TakeBlow(Hurt * _was.Length() / HurtsFrom, GlobalPosition, _was.Normalized());
            LinearVelocity *= 0.35f;
        }
        if (on is "body" or "floor")
        {
            Settle();
            // A bounce pass touches the floor once on its way
            if (State == BallState.Pass && (on == "body" || _touches++ > 0)) State = BallState.Loose;
        }
    }

    public bool OffBody { get; private set; }                   // a pass nobody caught, until someone has it
    private int _touches;
}

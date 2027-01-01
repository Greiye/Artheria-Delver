using Godot;

namespace SteamWagon;

// One corner: spring, damper, tyre and brake. The tread stretches as it is dragged and lets go as it rolls, so it holds a parked wagon on a
// slope and slides under a hard one, with one rule for both.
public sealed class WagonWheel
{
    public Node3D Node { get; init; }           // steered and sprung
    public Node3D Spins { get; init; }          // the part of it that turns
    public RayCast3D Ray { get; init; }
    public Vector3 Rest { get; init; }          // its middle when the wagon stands
    public bool Front { get; init; }
    public float Radius { get; init; }
    public float Inertia { get; init; }
    public float Spring { get; init; }
    public float Standing { get; init; }        // N on it when the wagon stands

    // 1 is sound. Damage and wear lower them
    public float Grips { get; set; } = 1f;
    public float Brakes { get; set; } = 1f;
    public float Damps { get; set; } = 1f;

    public float Angle { get; set; }
    public float Spin { get; set; }             // rad/s
    public float Turned { get; private set; }
    public bool Grounded { get; private set; }
    public GodotObject Under { get; private set; }      // what it stands on
    public Vector3 Contact { get; private set; }
    public float Compression { get; private set; }      // m from hanging free
    public float Load { get; private set; }
    public float Slip { get; private set; }             // 1 is the most grip, more is sliding
    public float SlipForward { get; private set; }
    public Vector3 Pushed { get; set; }                 // what it gave the ground over this step, N s

    public float Droop => Standing / Spring;
    public Vector3 Arm { get; private set; }

    private const float Lift = 0.35f;
    private Vector3 _normal, _forward, _side, _carried;
    private float _upright = 1f, _grip, _brake;
    private Vector2 _stretch;

    public void FindGround(Transform3D body, Vector3 middle, WagonTuning t, float grip)
    {
        Vector3 up = body.Basis.Y;
        Ray.ForceRaycastUpdate();
        Grounded = Ray.IsColliding() && Ray.GetCollisionNormal().Dot(up) > 0.3f;
        Pushed = Vector3.Zero;
        if (!Grounded)
        {
            (Compression, Load, Slip, SlipForward, _stretch, Under, _brake) = (0f, 0f, 0f, 0f, Vector2.Zero, null, 0f);
            return;
        }
        Contact = Ray.GetCollisionPoint();
        _normal = Ray.GetCollisionNormal();
        Compression = Reach - (body * (Rest + Vector3.Up * Lift)).DistanceTo(Contact);
        _upright = _normal.Dot(up);
        Arm = Contact - middle;
        _side = (-body.Basis.Z).Rotated(up, Angle).Cross(_normal).Normalized();
        _forward = _normal.Cross(_side);
        _grip = t.Grip * grip * Grips;
        Under = Ray.GetCollider();
        _carried = Under switch
        {
            RigidBody3D loose => loose.LinearVelocity + loose.AngularVelocity.Cross(Contact - loose.ToGlobal(loose.CenterOfMass)),
            AnimatableBody3D moves => Carried(moves),
            _ => Vector3.Zero,
        };
    }

    private static Vector3 Carried(AnimatableBody3D deck) => PhysicsServer3D.BodyGetState(deck.GetRid(), PhysicsServer3D.BodyState.LinearVelocity).AsVector3();

    public float Reach => Lift + Droop + Radius;
    public static Vector3 RayFrom(Vector3 rest) => rest + Vector3.Up * Lift;

    public void SetBrake(float torque, WagonTuning t) => _brake = torque * Brakes + (Grounded ? t.Rolls * Load * Radius : 2f);

    // The force on the wagon. other: how far the wheel across is pressed in
    public Vector3 Step(float dt, Vector3 going, Vector3 turning, float other, WagonTuning t, float torque)
    {
        Vector3 force = Vector3.Zero;
        float road = 0f;
        if (Grounded)
        {
            Vector3 patch = going + turning.Cross(Arm) - _carried;
            float closing = -patch.Dot(_normal) / _upright;
            Compression += closing * dt;
            float push = Compression * Spring + closing * t.Damping * Damps + (Compression - other) * t.AntiRoll, over = Compression - Droop - t.BumpTravel;
            if (over > 0f) push += over * Spring * 6f;
            Load = Compression > 0f ? Mathf.Max(push, 0f) : 0f;
            Vector2 tyre = Tyre(dt, patch, t);
            force = _normal * Load + _forward * tyre.X + _side * tyre.Y;
            road = tyre.X * Radius;
            Pushed -= force * dt;
        }
        Spin += (torque - road) / Inertia * dt;
        // Brakes stop a wheel and never turn it back
        Spin = Mathf.MoveToward(Spin, 0f, _brake / Inertia * dt);
        return force;
    }

    private Vector2 Tyre(float dt, Vector3 patch, WagonTuning t)
    {
        float along = patch.Dot(_forward), tread = Spin * Radius;
        var drag = new Vector2(tread - along, -patch.Dot(_side));
        float rolling = Mathf.Max(Mathf.Abs(along), Mathf.Abs(tread));
        _stretch = (_stretch + drag * dt) / (1f + rolling * dt / t.Relaxation);
        Vector2 scaled = new Vector2(_stretch.X / t.SlipRatio, _stretch.Y / t.SlipAngle) / t.Relaxation;
        float most = Mathf.Lerp(1f, 8f, Mathf.Clamp(drag.Length() / 3f, 0f, 1f));
        Slip = scaled.Length();
        if (Slip > most) { _stretch *= most / Slip; scaled *= most / Slip; Slip = most; }
        SlipForward = scaled.X;
        if (Slip < 0.0001f) return Vector2.Zero;
        // Up to the peak at 1, then down to four fifths
        float amount = Mathf.Sin(1.4f * Mathf.Atan(Mathf.Tan(Mathf.Pi / 2.8f) * Slip)), limit = _grip * Load;
        return (scaled / Slip * amount * limit + drag * Load * 0.05f * Mathf.Clamp(1f - rolling / 3f, 0f, 1f)).LimitLength(limit);
    }

    public void Show(float dt, WagonTuning t)
    {
        Turned = Mathf.Wrap(Turned - Spin * dt, -Mathf.Pi, Mathf.Pi);
        Node.Position = Rest + Vector3.Up * Mathf.Min(Compression - Droop, t.BumpTravel + 0.05f);
        Node.Rotation = new(0f, Angle, 0f);
        Spins.Rotation = new(Turned, 0f, 0f);
    }

    public void Stop() => (Spin, _stretch) = (0f, Vector2.Zero);
}

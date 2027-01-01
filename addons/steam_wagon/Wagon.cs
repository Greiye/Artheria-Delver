using System;
using Godot;
using Rideables;
using SteamPower;

namespace SteamWagon;

// A lorry driven by steam, and what anything else on four wheels is made from (steam_jeep): boiler and chimney in front, cab behind them, an open bed at the back. A body on four sprung wheels, the engine
// chained to the rear ones. Its origin is on the ground between the axles and it faces -Z.
// Forward on the stick opens the regulator, back brakes and then reverses, and left and right steer. Fast gives it all the steam there is.
public partial class Wagon : RigidBody3D, IRideable, ISteamDriven
{
    private const int Steps = 8;                                // the tyres need shorter steps than the physics has

    public WagonTuning Tuning { get; init; }
    public Func<Vector3, bool> Shuns { get; init; }             // ground it won't be driven onto, global: deep water
    [Export(PropertyHint.Layers3DPhysics)] public uint World { get; set; } = 1;
    [Export(PropertyHint.Layers3DPhysics)] public uint People { get; set; }     // whom the driver stops for. Not in the collision mask: somebody walked into it would throw it about
    [Export] public float GripScale { get; set; } = 1f;         // the weather: 0.8 wet, 0.6 snow
    [Export] public bool Governed { get; set; } = true;         // keeps to Cruise and Top, sets the reverser and eases off when the wheels spin

    // What the driver does. Drive sets them; so can anything else that drives
    public float Steer { get; set; }                            // -1 left .. 1 right
    public float Pull { get; set; }                             // 1 forward .. -1 back
    public bool Fast { get; set; }

    public float Steers { get; set; } = 1f;                     // 1 is sound. Damage and wear lower it
    public float Idling { get; set; }                           // rad/s the engine is turned over at, out of gear, while it is parked

    public Boiler Boiler { get; private set; }
    public SteamEngine Engine { get; private set; }
    public WagonWheel[] Wheels { get; private set; }            // front left, front right, rear left, rear right
    public SteamEffects Effects { get; private set; }
    public WagonModel Model { get; private set; }

    public float RoadSpeed => -LinearVelocity.Dot(GlobalBasis.Z);
    public bool Balked { get; private set; }                    // stopped before somebody, or ground it shuns
    public bool Fallen => GlobalBasis.Y.Y < 0.5f;
    public bool Parked => Freeze;
    public float Braking { get; private set; }
    public event Action<float, Vector3> Bumped;                 // m/s lost, and where, in its own space

    // ---------- somebody on it ----------
    public Node3D Seat { get; private set; }
    public string Pose => "drive_wagon";
    public float PoseAt => 0.5f + 0.49f * _steer / Mathf.DegToRad(Tuning.SteerDegrees);
    public Node3D Rider { get; private set; }
    public bool Occupied => Rider != null;
    public Vector3 Going => LinearVelocity;

    // ---------- what makes it this vehicle and no other ----------
    public Wagon() => Tuning = Made();
    protected virtual WagonTuning Made() => new();
    protected virtual WagonModel MakeModel() => new();
    protected virtual float Loudness => 1f;                     // SteamEffects.Size
    protected virtual Vector3 SeatAt => new(0.3f, 1.3f, 0.42f);
    protected virtual Vector3[] Sides => Standing;
    private static readonly Vector3[] Standing = StandingRoom.Round(1.55f, 3.5f);
    public virtual Vector2 ViewOver => Vector2.Zero;            // how much further back and up the camera goes to see past it, m
    protected virtual (Vector3 At, Vector3 Size)[] Solids =>
    [
        (new(0f, 1.05f, -1.45f), new(0.95f, 1.2f, 2.1f)),       // boiler and engine
        (new(0f, 0.95f, 0.1f), new(1.7f, 0.9f, 1.1f)),          // cab, up to the elbows
        (new(0f, 0.95f, 1.8f), new(1.9f, 0.5f, 2.4f)),          // bed
        (new(0f, 2.62f, 0.12f), new(1.8f, 0.1f, 1.5f)),         // roof
    ];
    // Anything else that pulls at it, worked out in the same short steps as the tyres: N, and where from its middle, global
    protected virtual Vector3 Drawn(Transform3D body, Vector3 linear, Vector3 angular, float step, out Vector3 arm) { arm = Vector3.Zero; return Vector3.Zero; }

    private readonly float[] _torques = new float[4];
    private Vector3 _last;
    private float _steer, _still, _bump;
    private readonly PhysicsRayQueryParameters3D _look = new();
    private readonly PhysicsShapeQueryParameters3D _ahead = new() { Shape = new BoxShape3D() };

    public override void _Ready()
    {
        var t = Tuning;
        Boiler = new(t.Boiler);
        Engine = new(Boiler, t.Engine);
        (Mass, Inertia, CustomIntegrator, CanSleep) = (t.Mass, t.Inertia, true, false);
        (CenterOfMassMode, CenterOfMass) = (CenterOfMassModeEnum.Custom, new(0f, t.MassHeight, Mathf.Lerp(t.AxleAt, -t.AxleAt, t.FrontWeight)));
        (ContactMonitor, MaxContactsReported, ContinuousCd, FreezeMode) = (true, 4, true, FreezeModeEnum.Static);
        foreach (var (at, size) in Solids) AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
        Model = MakeModel();
        Model.Name = "Model";
        AddChild(Model);
        AddChild(Seat = new Node3D { Name = "Seat", Position = SeatAt });

        float weight = t.Mass * 9.8f;
        Wheels = new WagonWheel[4];
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            float side = i % 2 == 0 ? -1f : 1f, radius = front ? t.FrontRadius : t.RearRadius;
            var rest = new Vector3(side * (front ? t.TrackFront : t.TrackRear), radius, front ? -t.AxleAt : t.AxleAt);
            var ray = new RayCast3D { Enabled = false, Position = WagonWheel.RayFrom(rest), CollisionMask = World };
            AddChild(ray);
            ray.AddException(this);
            var (node, spins) = Model.Wheel(i);
            Wheels[i] = new WagonWheel
            {
                Node = node, Spins = spins, Ray = ray, Rest = rest, Front = front, Radius = radius, Inertia = front ? t.FrontInertia : t.RearInertia,
                Spring = front ? t.FrontSpring : t.RearSpring, Standing = weight * (front ? t.FrontWeight : 1f - t.FrontWeight) * 0.5f,
            };
            ray.TargetPosition = Vector3.Down * Wheels[i].Reach;
            node.Position = rest;
        }
        AddChild(Effects = new SteamEffects { Name = "Effects", Engine = Engine, Size = Loudness, Chimney = Model.Vents.Chimney, Safety = Model.Vents.Safety, Whistle = Model.Vents.Whistle, Seams = Model.Vents.Seams, Going = () => LinearVelocity });
        _look.CollisionMask = World;
        _look.Exclude = [GetRid()];
    }

    public bool CanEnter(Node3D rider) => !Occupied && !Fallen;

    public void Enter(Node3D rider)
    {
        Rider = rider;
        if (rider is PhysicsBody3D body) { AddCollisionExceptionWith(body); body.AddCollisionExceptionWith(this); }
        _ahead.Exclude = rider is CollisionObject3D one ? [GetRid(), one.GetRid()] : [GetRid()];
        (Freeze, _still) = (false, 0f);
    }

    public void Drive(DriveInput input, float delta)
    {
        Steer = Mathf.Abs(input.Stick.X) < 0.1f ? 0f : input.Stick.X;
        Pull = Mathf.Abs(input.Stick.Y) < 0.15f ? 0f : -input.Stick.Y;
        Fast = input.Fast;
        // The rider is put on the seat before the body is moved on, so the seat runs one step ahead of it
        Basis turned = GlobalBasis;
        float spin = AngularVelocity.Length() * delta;
        if (spin > 1e-5f) turned = new Basis(AngularVelocity.Normalized(), spin) * turned;
        Vector3 middle = ToGlobal(CenterOfMass) + LinearVelocity * delta;
        Seat.GlobalTransform = new(turned.Orthonormalized(), middle + turned * (SeatAt - CenterOfMass));
    }

    public bool TryExit(out Vector3 spot)
    {
        spot = default;
        if (Rider == null) return false;
        var ignore = new Godot.Collections.Array<Rid> { GetRid() };
        if (Rider is CollisionObject3D body) ignore.Add(body.GetRid());
        if (!StandingRoom.Find(this, Sides, GlobalPosition.Y, World, ignore, out spot)) return false;
        Leave();
        return true;
    }

    public void Leave()
    {
        // Still let through for a moment: stepping down is a jump of a metre and a half in one step, and the physics would make a blow of it
        Part();
        (_leaving, _parts) = (Rider as PhysicsBody3D, 0.15f);
        Rider = null;
        (Steer, Pull, Fast, Engine.Whistling) = (0f, 0f, false, false);
    }

    private PhysicsBody3D _leaving;
    private float _parts;
    private void Part()
    {
        if (_leaving != null && IsInstanceValid(_leaving) && _leaving != Rider) { RemoveCollisionExceptionWith(_leaving); _leaving.RemoveCollisionExceptionWith(this); }
        _leaving = null;
    }

    // Somewhere else, stopped and upright, facing the same way as before unless told
    public virtual void PutAt(Vector3 at, float yaw)
    {
        Freeze = false;
        GlobalTransform = new(new Basis(Vector3.Up, yaw), at);
        // The physics server has its own idea of where it is until told
        PhysicsServer3D.BodySetState(GetRid(), PhysicsServer3D.BodyState.Transform, GlobalTransform);
        LinearVelocity = AngularVelocity = _last = Vector3.Zero;
        (_steer, _still, Engine.Regulator) = (0f, 0f, 0f);
        foreach (var wheel in Wheels) wheel.Stop();
    }

    // Back on its wheels where it lies
    public void SetUpright()
    {
        Vector3 nose = -GlobalBasis.Z with { Y = 0f };
        PutAt(GlobalPosition + Vector3.Up * 1.1f, nose.Length() < 0.1f ? 0f : Mathf.Atan2(-nose.X, -nose.Z));
    }

    // ---------- each step ----------
    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Freeze) { Engine.Regulator = 0f; Engine.Turn(dt, Idling); }
        Engine.Settle(dt);
        if (_leaving != null && (_parts -= dt) <= 0f) Part();
        if (Shuns != null && Boiler.Lit && Shuns(GlobalPosition + Vector3.Up * 0.35f)) Boiler.Douse();
        // Left standing it is fixed to the ground: nobody shoves it, it costs nothing, and it doesn't fall when the ground unloads
        bool still = !Occupied && Pull == 0f && LinearVelocity.Length() < 0.05f && AngularVelocity.Length() < 0.05f && Array.TrueForAll(Wheels, w => w.Under is StaticBody3D and not AnimatableBody3D);
        _still = still ? _still + dt : 0f;
        if (_still > 0.25f && !Freeze) Freeze = true;
        else if (Freeze && Pull != 0f) (Freeze, _still) = (false, 0f);
        Model.Show(this, _steer, dt);
    }

    public override void _IntegrateForces(PhysicsDirectBodyState3D state)
    {
        float dt = state.Step;
        var body = state.Transform;
        Vector3 middle = body * CenterOfMass, linear = state.LinearVelocity, angular = state.AngularVelocity;
        Bumps(state);
        float speed = -linear.Dot(body.Basis.Z);
        Look(body, speed);
        Work(dt, speed);
        Turn(dt, speed);
        var t = Tuning;
        foreach (var wheel in Wheels)
        {
            wheel.FindGround(body, middle, t, GripScale);
            wheel.SetBrake(Braking * t.BrakeTorque * (wheel.Front ? t.FrontBrakes : 1f - t.FrontBrakes) * 0.5f, t);
        }

        float step = dt / Steps;
        for (int i = 0; i < Steps; i++)
        {
            Shaft(step);
            Vector3 force = state.TotalGravity * t.Mass - linear * (0.6f * linear.Length() * t.DragArea), moment = Vector3.Zero;
            float fl = Wheels[0].Compression, fr = Wheels[1].Compression, rl = Wheels[2].Compression, rr = Wheels[3].Compression;
            for (int k = 0; k < 4; k++)
            {
                float across = k switch { 0 => fr, 1 => fl, 2 => rr, _ => rl };
                Vector3 push = Wheels[k].Step(step, linear, angular, across, t, _torques[k]);
                force += push;
                moment += Wheels[k].Arm.Cross(push);
            }
            Vector3 drawn = Drawn(body, linear, angular, step, out var arm);
            force += drawn;
            moment += arm.Cross(drawn);
            linear += force / t.Mass * step;
            // Turning in its own axes, where the inertia is three plain numbers
            Vector3 turn = body.Basis.Inverse() * angular;
            turn += (body.Basis.Inverse() * moment - turn.Cross(t.Inertia * turn)) / t.Inertia * step;
            angular = body.Basis * turn;
        }
        (state.LinearVelocity, state.AngularVelocity, _last) = (linear, angular, linear);
        // What it stands on feels its weight
        foreach (var wheel in Wheels)
        {
            if (wheel.Under is RigidBody3D { Freeze: false } loose) loose.ApplyImpulse(wheel.Pushed.LimitLength(loose.Mass * 6f), wheel.Contact - loose.GlobalPosition);
            wheel.Show(dt, t);
        }
    }

    // The driver's hands: which way, how much steam, how much brake
    private void Work(float dt, float speed)
    {
        float pull = Mathf.Clamp(Pull, -1f, 1f), regulator = 0f, reverser = Engine.Reverser;
        Braking = 0f;
        if (Balked && Mathf.Sign(pull) == Mathf.Sign(_shies)) { pull = 0f; Braking = 1f; }
        if (pull != 0f && speed * Mathf.Sign(pull) < -0.4f) Braking = Mathf.Abs(pull);
        else if (pull != 0f)
        {
            float way = Mathf.Sign(pull), fast = Mathf.Abs(speed), most = pull < 0f ? Tuning.Back : Fast ? Tuning.Top : Tuning.Cruise;
            regulator = Mathf.Abs(pull);
            reverser = way;
            if (Governed)
            {
                regulator *= Mathf.Clamp((most - fast) / 1.2f, 0f, 1f);
                // Notched up as it gathers way: less steam a stroke, and more work out of it
                reverser = way * Mathf.Lerp(1f, 0.3f, Mathf.Clamp(fast / 7f, 0f, 1f));
                float spins = Mathf.Max(Wheels[2].SlipForward * way, Wheels[3].SlipForward * way);
                regulator *= Mathf.Clamp(2.2f - spins * 1.2f, 0f, 1f);
                // Off the pedal, on the brake, if it runs away downhill
                if (fast > most + 1f) Braking = Mathf.Clamp((fast - most - 1f) * 0.15f, 0f, 0.5f);
            }
        }
        else if (Braking == 0f) Braking = !Occupied || Mathf.Abs(speed) < 0.7f ? 1f : 0.05f;
        Engine.Regulator = Mathf.MoveToward(Engine.Regulator, regulator, dt * (regulator < Engine.Regulator ? 5f : 1.6f));
        Engine.Reverser = Mathf.MoveToward(Engine.Reverser, reverser, dt * 2.5f);
    }

    // Crank, chain and differential
    private void Shaft(float step)
    {
        float front = Tuning.FrontDrive, spin = Mathf.Lerp(Wheels[2].Spin + Wheels[3].Spin, Wheels[0].Spin + Wheels[1].Spin, front) * 0.5f;
        float torque = Engine.Turn(step, spin * Tuning.Chain) * Tuning.Chain * 0.5f;
        Axle(2, torque * (1f - front), step);
        if (front > 0f) Axle(0, torque * front, step);
    }

    private void Axle(int at, float torque, float step)
    {
        var (left, right) = (Wheels[at], Wheels[at + 1]);
        float apart = left.Spin - right.Spin, most = Tuning.DiffLock * (400f + Mathf.Abs(torque) * 2f);
        float evens = Mathf.Clamp(apart * left.Inertia / step * 0.25f, -most, most);
        (_torques[at], _torques[at + 1]) = (torque - evens, torque + evens);
    }

    private void Turn(float dt, float speed)
    {
        float full = Mathf.DegToRad(Tuning.SteerDegrees) * Mathf.Clamp(Steers, 0.01f, 1f), want = -Mathf.Clamp(Steer, -1f, 1f) * full;
        // No more lock than the tyres can use at that speed
        if (speed > 3f) want *= Mathf.Min(1f, (Mathf.Atan(2f * Tuning.AxleAt * Tuning.Grip * GripScale * 9.8f * 0.8f / (speed * speed)) + 0.04f) / full);
        _steer = Mathf.MoveToward(_steer, want, Tuning.SteerSpeed * Steers * full * dt);
        for (int i = 0; i < 2; i++)
            Wheels[i].Angle = Mathf.Abs(_steer) < 0.001f ? 0f : Mathf.Atan(2f * Tuning.AxleAt / (2f * Tuning.AxleAt / Mathf.Tan(_steer) + Wheels[i].Rest.X));
    }

    // Looks along the way it goes, or is about to, as far as it needs to stop
    private float _shies;
    private void Look(Transform3D body, float speed)
    {
        float way = Mathf.Abs(speed) > 0.3f ? Mathf.Sign(speed) : Mathf.Sign(Pull), far = speed * speed / 7f + Mathf.Abs(speed) * 0.35f;
        (Balked, _shies) = (false, way);
        if (way == 0f) return;
        Vector3 nose = (-body.Basis.Z with { Y = 0f }).Normalized() * way;
        for (float at = 0f; Shuns != null && at <= 1f && !Balked; at += 0.5f)
        {
            Vector3 over = body.Origin + nose * (Tuning.Nose + 0.3f + far * at) + Vector3.Up * 2f;
            (_look.From, _look.To) = (over, over + Vector3.Down * 7f);
            using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_look);
            Balked = hit.Count > 0 && Shuns(hit["position"].AsVector3());
        }
        if (Balked || People == 0) return;
        float room = Mathf.Min(0.6f + far, 14f);
        ((BoxShape3D)_ahead.Shape).Size = new(Tuning.Width, 1.2f, room);
        (_ahead.CollisionMask, _ahead.Transform) = (People, new(body.Basis, body.Origin + body.Basis.Y * 1.1f + nose * (Tuning.Nose + room * 0.5f + (way < 0f ? 0.4f : 0f))));
        Balked = GetWorld3D().DirectSpaceState.IntersectShape(_ahead, 1).Count > 0;
    }

    private void Bumps(PhysicsDirectBodyState3D state)
    {
        _bump -= state.Step;
        if (_bump > 0f || state.GetContactCount() == 0) return;
        float lost = (state.LinearVelocity - _last).Length();
        if (lost < 1f) return;
        _bump = 0.2f;
        Vector3 at = Vector3.Zero;
        for (int i = 0; i < state.GetContactCount(); i++) at += state.GetContactLocalPosition(i) / state.GetContactCount();
        Bumped?.Invoke(lost, state.Transform.AffineInverse() * at);
    }
}

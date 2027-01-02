using System;
using Godot;
using Rideables;
using SteamPower;

namespace SteamMotorcycles;

// Goes where the stick points, seen from the camera, and leans to get there: it turns as hard as it leans, so a fast one turns wide and late.
// It keeps its own balance. What throws the rider: a hard knock, a hard landing, and a slide nobody catches. Its wheels stand at its origin and it faces -Z.
public partial class SteamMotorcycle : Mount, ISteamDriven
{
    private const float G = 9.8f;

    [ExportGroup("Engine")]
    [Export] public float Cruise { get; set; } = 10f;           // m/s with the stick pushed; half pushed is half of it
    [Export] public float Top { get; set; } = 19.8f;            // with sprint, 70 km/h
    [Export] public float Weighs { get; set; } = 330f;          // kg, with somebody on it
    [Export] public float Air { get; set; } = 0.0025f;          // m/s² held back for each (m/s)²
    [Export] public float Scale { get; set; } = 0.2f;           // of the wagon's boiler and cylinders. Set before it is in the scene
    [Export] public float Brakes { get; set; } = 8f;            // m/s²
    [Export] public float Backs { get; set; } = 1.2f;           // m/s, pushed back with the feet

    [ExportGroup("Balance")]
    [Export] public float MaxLean { get; set; } = 42f;          // degrees
    [Export] public float LeanRate { get; set; } = 2.2f;        // radians a second
    [Export] public float Tightest { get; set; } = 2.2f;        // metres, the smallest circle
    [Export] public float Catch { get; set; } = 0.7f;           // a second of holding the road wins this much of a slide back

    [ExportGroup("Falling")]
    [Export] public float CrashSpeed { get; set; } = 7f;        // m/s straight into something
    [Export] public float LandSpeed { get; set; } = 9f;         // m/s onto the ground: a drop of about 4 m on the flat
    [Export] public float LandLean { get; set; } = 28f;         // degrees
    [Export] public float LiftTime { get; set; } = 1.2f;        // seconds to stand it up again

    [Export] public float SeatHeight { get; set; } = 0.79f;
    [Export] public float Wheelbase { get; set; } = 1.5f;

    public Func<Vector3, float> Grip { get; set; }              // of the ground there, global: 1 is a dry road, 0.7 grass
    public Func<Vector3, bool> Sinks { get; set; }              // ground it is lost on, global: deep water. It comes back to where it was last dry

    public SteamEngine Engine { get; private set; }             // on the back wheel itself: no gears
    public SteamEffects Effects { get; private set; }
    public float RoadSpeed => Speed;
    public float Throttle { get; private set; }                 // 0..1
    public bool Braking { get; private set; }
    public float Lean { get; private set; }                     // radians, left is positive
    public float Pitch { get; private set; }
    public float Steered { get; private set; }                  // of the forks, radians
    public float Slide { get; private set; }                    // 0 holds the road, 1 is down
    public bool Down { get; private set; }                      // on its side
    public bool Airborne => _air > 0.05f;
    public float Rolled { get; private set; }                   // radians the wheels have turned
    public Vector3 Stepped { get; private set; }                // how far the last physics step took it
    public Node3D Body { get; private set; }                    // what leans: the model goes in here

    public event Action<Vector3> Threw;                         // the rider is off, at this velocity. The host lets the body fly
    public event Action<float> Fell;                            // how hard, m/s
    public event Action<float> Touched;                         // both wheels back on the ground

    public override string Pose => "ride_motorcycle";
    protected override Vector3[] Sides => StandingRoom.Round(1.05f, 1.75f);

    private const float Radius = 0.34f, Droop = 0.08f;
    private float _air, _yaw, _lift, _fell;
    private Vector3 _flight;                // velocity off the ground
    private bool _backing, _alone;
    private Transform3D _dry, _drier;
    private float _dryFor;

    public override void _Ready()
    {
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.28f, Height = 1.1f }, Position = Vector3.Up * 0.55f });
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.26f, Height = 2f }, Position = new(0f, 0.62f, 0f), RotationDegrees = new(90f, 0f, 0f) });
        AddChild(Body = new Node3D { Name = "Body" });
        Body.AddChild(Seat = new Node3D { Name = "Seat", Position = new(0f, SeatHeight, 0.23f) });
        Engine = new(new Boiler(new BoilerTuning().Scaled(Scale)), new EngineTuning().Scaled(Scale));
        Body.AddChild(Effects = new SteamEffects { Name = "Effects", Engine = Engine, Size = 0.45f, Chimney = MotorcycleModel.ChimneyAt, Safety = MotorcycleModel.SafetyAt, Whistle = MotorcycleModel.WhistleAt, Going = () => Velocity });
        (FloorSnapLength, FloorMaxAngle, FloorStopOnSlope) = (0.25f, Mathf.DegToRad(46f), true);
        Lean = Stand;
        _dry = _drier = GlobalTransform;
        Pose3D();
    }

    private static readonly float Stand = Mathf.DegToRad(9f);   // on its side stand

    public override bool CanEnter(Node3D rider) => !Occupied && !Down && _lift <= 0f;
    public override void Enter(Node3D rider) { base.Enter(rider); (_backing, _alone) = (false, false); }
    public override void Leave()
    {
        _alone = Mathf.Abs(Speed) > 2.5f;
        (Throttle, Braking, Engine.Regulator, Engine.Whistling) = (0f, false, 0f, false);
        base.Leave();
    }

    // Somewhere else, stopped and on its stand
    public void PutAt(Vector3 at, float yaw)
    {
        GlobalTransform = new(new Basis(Vector3.Up, yaw), at);
        (Speed, Velocity, _flight, _yaw, Slide, _air, _lift, Steered, Down, _alone, _backing) = (0f, Vector3.Zero, Vector3.Zero, 0f, 0f, 0f, 0f, 0f, false, false, false);
        (Lean, _dry, _drier) = (Stand, GlobalTransform, GlobalTransform);
        Pose3D();
    }

    // Somebody stands it up. It takes LiftTime
    public bool PickUp()
    {
        if (!Down || Mathf.Abs(Speed) > 0.1f || !IsOnFloor()) return false;
        (Down, _lift, _fell) = (false, LiftTime, Lean);
        return true;
    }

    public override void Drive(DriveInput input, float delta)
    {
        float push = Mathf.Min(input.Stick.Length(), 1f), want = 0f, turn = 0f, speed = Mathf.Abs(Speed);
        bool brake = false;
        if (push > 0.12f)
        {
            Vector3 way = new Vector3(input.Stick.X, 0f, input.Stick.Y).Rotated(Vector3.Up, input.ViewYaw);
            float off = Mathf.AngleDifference(Rotation.Y, Mathf.Atan2(-way.X, -way.Z));
            // Pulled back: brakes first, then backs round until it can go there forward
            if (Mathf.Abs(off) > 2f && speed < 0.4f) _backing = true;
            if (Mathf.Abs(off) < 1.2f) _backing = false;
            if (_backing) (want, turn) = (-Backs, Mathf.Clamp(off * 2f, -0.8f, 0.8f));
            else if (Mathf.Abs(off) > 2f) brake = true;
            else
            {
                want = input.Fast ? Top : Cruise * push;
                turn = off * 3f;
            }
        }
        else _backing = false;
        Move(want, turn, brake, delta);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Engine.Settle(dt);
        if (_lift > 0f)
        {
            _lift = Mathf.Max(_lift - dt, 0f);
            Lean = Mathf.Lerp(Stand, _fell, Mathf.SmoothStep(0f, 1f, _lift / LiftTime));
            Pose3D();
            return;
        }
        if (Occupied) return;
        Move(0f, 0f, false, dt);
        if (_alone && !Down && !Airborne && Mathf.Abs(Speed) < 2f) Fall(0f, Vector3.Zero);
    }

    private void Move(float want, float turn, bool brake, float delta)
    {
        bool floor = IsOnFloor();
        // Nothing to do for one that stands
        if (floor && !Occupied && !_carried && Speed == 0f && Mathf.Abs(Lean - Rest) < 0.001f && GlobalPosition == _stood) { Stepped = Velocity = Vector3.Zero; return; }

        Vector3 up = floor ? GetFloorNormal() : Vector3.Up, nose = Nose.Normalized();
        Vector3 along = floor ? nose.Slide(up).Normalized() : nose;
        float speed = Mathf.Abs(Speed), grade = floor ? G * along.Y : 0f;
        Steer(turn, floor && !Down, delta);

        if (floor)
        {
            float pull = Steam(delta), before = Speed, drag = Air * Speed * speed;
            if (Down) Speed = Mathf.MoveToward(Speed, 0f, 6.5f * delta);
            else
            {
                Braking = brake || (want == 0f && speed < 0.3f);
                // Opened by as much as what it should gain, the air and the hill come to, at about 5 m/s² wide open
                float opens = want > 0f && !Braking ? Mathf.Clamp(((want - Speed) * 4f + drag + grade) / 5f, 0f, 1f) : 0f;
                Throttle = Mathf.MoveToward(Throttle, opens, (opens < Throttle ? 5f : 2f) * delta);
                if (want < 0f) Speed = Mathf.MoveToward(Speed, want, 2f * delta);
                else if (Braking) Speed = Mathf.MoveToward(Speed, 0f, Brakes * delta);
                else
                {
                    float rolls = opens <= 0f ? 1.8f : 0f;       // the engine holds it back with the steam shut
                    Speed += (pull - drag - grade) * delta;
                    Speed = Mathf.MoveToward(Speed, 0f, rolls * delta);
                }
                Grips((Speed - before) / delta, delta);
            }
            Velocity = along * Speed;
            _flight = Velocity;
        }
        else
        {
            Steam(delta);
            _flight += Vector3.Down * G * delta;
            Velocity = _flight;
        }

        Vector3 went = Velocity, from = GlobalPosition;
        bool wasDown = Down;
        MoveAndSlide();
        Rolled += Speed / Radius * delta;
        Knocked(went, delta, wasDown);
        Landed(floor, went, delta);
        Follow(delta);
        Stepped = GlobalPosition - from;
        Wet(delta);
        _stood = GlobalPosition;
        Pose3D();
    }
    private Vector3 _stood;             // where the last step ended
    private bool _carried;              // on a ferry or a lift

    private float Rest => Down ? _fell : Occupied || Mathf.Abs(Speed) > 0.3f ? 0f : Stand;

    // m/s² from the engine as it is set. Notched up as it gathers speed: less steam for each turn
    private float Steam(float delta)
    {
        (Engine.Regulator, Engine.Reverser) = (Throttle, Mathf.Lerp(1f, 0.45f, Mathf.Clamp(Speed / Cruise, 0f, 1f)));
        return Engine.Turn(delta, Speed / Radius) / (Radius * Weighs);
    }

    // How far it wants to lean for the turn asked, and how fast it turns for the lean it has
    private void Steer(float turn, bool holds, float delta)
    {
        float speed = Mathf.Abs(Speed), was = Lean;
        if (!holds)
        {
            Lean = Down ? Mathf.MoveToward(Lean, _fell, 5f * delta) : Mathf.MoveToward(Lean, 0f, 0.6f * delta);
            if (!Down) Rotation = Rotation with { Y = Rotation.Y + _yaw * 0.3f * delta };
            return;
        }
        float most = Mathf.Min(speed / Tightest, G * Mathf.Tan(Mathf.DegToRad(MaxLean)) / Mathf.Max(speed, 1f));
        turn = Mathf.Clamp(turn, -most, most);
        float rolling = Mathf.SmoothStep(2f, 5f, speed);
        float lean = Mathf.Atan(speed * turn / G);
        if (speed < 0.3f && turn == 0f) lean = Rest;
        Lean = Mathf.MoveToward(Lean, Mathf.Lerp(Lean, lean, 1f - Mathf.Exp(-12f * delta)), LeanRate * delta);
        float leans = G * Mathf.Tan(Lean) / Mathf.Max(speed, 1f);
        _yaw = Mathf.Lerp(Mathf.Lerp(_yaw, turn, 1f - Mathf.Exp(-10f * delta)), leans, rolling);
        if (speed < 0.05f) _yaw = 0f;
        Rotation = Rotation with { Y = Rotation.Y + _yaw * delta };
        // The bars turn into the curve, and away from it for a moment to start it leaning
        float bars = Mathf.Atan(Wheelbase * _yaw / Mathf.Max(speed, 0.6f)) * Mathf.Sign(Speed == 0f ? 1f : Speed) - (Lean - was) / delta * 0.05f * rolling;
        Steered = Mathf.Lerp(Steered, Mathf.Clamp(bars, -0.6f, 0.6f), 1f - Mathf.Exp(-14f * delta));
    }

    // Turning and braking share one hold on the road. Over it the back steps out: easing off catches it, going on lays it down
    private void Grips(float push, float delta)
    {
        float hold = Mathf.Max(Grip?.Invoke(GlobalPosition) ?? 1f, 0.05f);
        float asks = new Vector2(Speed * _yaw, push).Length() / (G * hold);
        bool turning = Mathf.Abs(Lean) > 0.12f && Mathf.Abs(Speed) > 3f;
        if (asks > 1f && turning) { Slide += ((asks - 1f) * 3f + 0.5f) * delta; Speed = Mathf.MoveToward(Speed, 0f, 2f * Slide * delta); }
        else Slide = Mathf.Max(Slide - Catch * delta, 0f);
        if (Slide >= 1f) Fall(Mathf.Abs(Speed), Nose.Normalized() * Speed * 0.8f + Vector3.Up * 1f);
    }

    private void Knocked(Vector3 went, float delta, bool down)
    {
        float worst = 0f;
        _carried = false;
        Vector3 wall = Vector3.Zero;
        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            using var hit = GetSlideCollision(i);
            _carried |= hit.GetCollider() is AnimatableBody3D;
            for (int k = 0; k < hit.GetCollisionCount(); k++)
            {
                Vector3 n = hit.GetNormal(k);
                if (n.AngleTo(Vector3.Up) <= FloorMaxAngle + 0.02f) continue;
                float into = -(went with { Y = 0f }).Dot(n);
                if (into > worst) (worst, wall) = (into, (n with { Y = 0f }).Normalized());
            }
        }
        if (worst <= 0f) return;
        if (down) { Speed = 0f; return; }
        if (worst > CrashSpeed)
        {
            // Over the bars
            Vector3 over = went * 0.55f + Vector3.Up * Mathf.Min(2f + worst * 0.15f, 5f);
            Speed *= 0.1f;
            Fall(worst, over);
            return;
        }
        Vector3 nose = Nose.Normalized();
        if (Speed > 0f && -nose.Dot(wall) < 0.6f)
        {
            // Along a wall: it scrapes, and the wall turns it
            Vector3 past = nose.Slide(wall);
            float off = Mathf.AngleDifference(Rotation.Y, Mathf.Atan2(-past.X, -past.Z));
            Rotation = Rotation with { Y = Rotation.Y + Mathf.Clamp(off, -4f * delta, 4f * delta) };
            Speed = Mathf.MoveToward(Speed, 0f, 3f * delta);
            return;
        }
        float goes = GetRealVelocity().Dot(nose);
        Speed = Speed > 0f ? Mathf.Clamp(goes, 0f, Speed) : Mathf.Clamp(goes, Speed, 0f);
        _flight = new(Velocity.X, _flight.Y, Velocity.Z);
    }

    private void Landed(bool was, Vector3 went, float delta)
    {
        if (!IsOnFloor()) { _air += delta; if (_air > 0.05f) Throttle = 0f; return; }      // a step off a slope's edge isn't a jump
        float air = _air;
        _air = 0f;
        if (was || air < 0.05f) return;
        float hit = -went.Dot(GetFloorNormal());
        Touched?.Invoke(hit);
        if (Down) { Speed = went.Dot(Nose.Normalized()); return; }
        Speed = went.Slide(GetFloorNormal()).Dot(Nose.Slide(GetFloorNormal()).Normalized());
        if (hit > LandSpeed || (air > 0.3f && Mathf.Abs(Lean) > Mathf.DegToRad(LandLean))) Fall(hit, went with { Y = 0f } + Vector3.Up * 1.5f);
    }

    private void Fall(float hard, Vector3 flies)
    {
        if (Down) return;
        float side = Mathf.Abs(Lean) > 0.05f ? Mathf.Sign(Lean) : 1f;
        (Down, _fell, Throttle, Braking, Slide, _yaw) = (true, side * Mathf.DegToRad(76f), 0f, false, 0f, 0f);
        Fell?.Invoke(hard);
        Throw(flies);
    }

    private void Throw(Vector3 flies)
    {
        _alone = false;
        if (!Occupied) return;
        if (Threw != null) Threw(flies);
        if (Occupied) base.Leave();                 // nobody took them off
    }

    // Nose up and down with the ground under both wheels; off it, along the way it flies
    private void Follow(float delta)
    {
        float to = Pitch;
        Vector3 nose = Nose.Normalized(), at = GlobalPosition;
        float half = Wheelbase * 0.5f;
        // Put down against something, it can be pushed out of that and into the ground
        if (Hits(at + Vector3.Up, at, out var top) && top.Y > at.Y + 0.1f) GlobalPosition = at = at with { Y = top.Y };
        if (Airborne) to = Mathf.Clamp(Mathf.Atan2(_flight.Y, Mathf.Max(Mathf.Abs(Speed), 4f)), -0.7f, 0.7f) * 0.6f;
        else if (Hits(at + nose * half + Vector3.Up * 0.7f, at + nose * half + Vector3.Down * 0.7f, out var front) && Hits(at - nose * half + Vector3.Up * 0.7f, at - nose * half + Vector3.Down * 0.7f, out var back))
            to = Mathf.Atan2(front.Y - back.Y, Wheelbase);
        Pitch = Mathf.Lerp(Pitch, to, 1f - Mathf.Exp((Airborne ? -3f : -16f) * delta));
    }

    // Lost in deep water: off with the rider, and back to where it stood on dry ground a second or two before
    private void Wet(float delta)
    {
        if (Sinks == null) return;
        if (!Sinks(GlobalPosition))
        {
            if (IsOnFloor() && !Down && (_dryFor += delta) > 1f) (_dryFor, _drier, _dry) = (0f, _dry, GlobalTransform);
            return;
        }
        Throw(_flight * 0.2f);
        GlobalTransform = _drier;
        (Speed, Lean, Slide, _yaw, _flight, Velocity, Stepped, Down, _dry, _dryFor) = (0f, Stand, 0f, 0f, Vector3.Zero, Vector3.Zero, Vector3.Zero, false, _drier, 0f);
    }

    private void Pose3D()
    {
        // The back out in a slide. Lying down it rests on a bar and a peg, so the wheels come off the line
        float side = Mathf.Sign(Lean), flat = Mathf.Clamp((Mathf.Abs(Lean) - 0.9f) / 0.4f, 0f, 1f);
        Body.Basis = new Basis(Vector3.Up, Slide * 0.35f * side) * new Basis(Vector3.Right, Pitch) * new Basis(Vector3.Back, Lean);
        PoseAt = Mathf.Clamp(Mathf.Abs(Speed) / Top, 0f, 1f);
        Body.Position = new(0f, flat * 0.14f, 0f);
    }
}

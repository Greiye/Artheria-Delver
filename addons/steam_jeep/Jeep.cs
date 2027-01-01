using System;
using Godot;
using Rideables;
using SteamPower;
using SteamWagon;

namespace SteamJeep;

// A light wooden car driven by steam: the wagon's springs, tyres and engine with other numbers, all four wheels driven, and a winch on its nose.
public partial class Jeep : Wagon
{
    public static readonly Vector3 WinchAt = new(0f, 0.86f, -2.42f);
    [Export] public float RopeLong { get; set; } = 18f;
    [Export] public float WinchSpeed { get; set; } = 1.1f;      // m/s it winds in
    [Export] public float WinchPull { get; set; } = 17000f;     // N at the most: enough to lift the jeep's nose
    public float Winds { get; set; } = 1f;                      // 1 is sound. Damage and wear lower it, 0 is broken

    public bool Hooked { get; private set; }
    public Vector3 HookedTo { get; private set; }               // global
    public float RopeOut { get; private set; }                  // m
    public float Tight { get; private set; }                    // N on the rope
    public event Action<bool> Hooks;                            // hooked, or let go

    public new JeepModel Model => (JeepModel)base.Model;

    protected override WagonTuning Made() => new()
    {
        Boiler = new BoilerTuning().Scaled(0.6f), Engine = new EngineTuning().Scaled(0.55f),
        AxleAt = 1.5f, TrackFront = 1.23f, TrackRear = 1.23f, Nose = 2.5f, Width = 2.9f,
        Mass = 1900f, MassHeight = 0.72f, FrontWeight = 0.49f, Inertia = new(2900f, 3300f, 1050f), DragArea = 2.2f,
        FrontSpring = 34000f, RearSpring = 36000f, Damping = 3600f, AntiRoll = 16000f, BumpTravel = 0.16f,
        FrontRadius = 0.56f, RearRadius = 0.56f, FrontInertia = 6f, RearInertia = 9f, Grip = 0.95f,
        Chain = 2.6f, FrontDrive = 0.5f, DiffLock = 0.6f, BrakeTorque = 9500f, FrontBrakes = 0.58f, SteerDegrees = 30f, SteerSpeed = 2.6f,
        Cruise = 10f, Top = 17f, Back = 4f,
    };
    protected override WagonModel MakeModel() => new JeepModel();
    protected override float Loudness => 0.7f;
    protected override Vector3 SeatAt => new(-0.46f, 1.28f, 0.27f);
    public override Vector2 ViewOver => new(3.2f, 1.2f);        // over the boiler behind the driver
    protected override Vector3[] Sides => Standing;
    private static readonly Vector3[] Standing = StandingRoom.Round(1.95f, 3.1f);
    protected override (Vector3 At, Vector3 Size)[] Solids =>
    [
        (new(0f, 1.3f, -1.4f), new(1.7f, 0.75f, 1.1f)),         // hood
        (new(0f, 0.95f, -2.15f), new(1.9f, 0.35f, 0.35f)),      // bumper
        (new(0f, 1.1f, 0.1f), new(2f, 0.7f, 1.9f)),             // tub
        (new(0f, 1.45f, 1.6f), new(2.1f, 0.6f, 1.1f)),          // back
        (new(0f, 2.46f, 0.4f), new(1.9f, 0.14f, 1.5f)),         // cage
    ];

    // The nearest thing in front that a hook holds on: a wall, a tree, a rock
    public bool FindHold(out Vector3 at)
    {
        at = default;
        float near = float.MaxValue;
        for (int i = -4; i <= 4; i++)
        {
            Vector3 from = ToGlobal(WinchAt + Vector3.Forward * 0.1f), way = GlobalBasis * Vector3.Forward.Rotated(Vector3.Up, i * 0.13f);
            using var ask = PhysicsRayQueryParameters3D.Create(from, from + way * RopeLong, World, [GetRid()]);
            using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ask);
            if (hit.Count == 0 || hit["collider"].AsGodotObject() is not StaticBody3D or AnimatableBody3D || hit["normal"].AsVector3().Y > 0.5f) continue;
            Vector3 place = hit["position"].AsVector3();
            float far = place.DistanceTo(from) * (1f + Mathf.Abs(i) * 0.1f);
            if (far < near && far > 2f) (near, at) = (far, place);
        }
        return near < float.MaxValue;
    }

    public bool Hook()
    {
        if (Hooked || Winds <= 0.02f || !FindHold(out var at)) return false;
        (Hooked, HookedTo, RopeOut) = (true, at, at.DistanceTo(ToGlobal(WinchAt)) + 0.1f);
        Hooks?.Invoke(true);
        return true;
    }

    public void Unhook()
    {
        if (!Hooked) return;
        (Hooked, RopeOut, Tight) = (false, 0f, 0f);
        Hooks?.Invoke(false);
    }

    public override void PutAt(Vector3 at, float yaw) { Unhook(); base.PutAt(at, yaw); }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        if (!Hooked) return;
        float far = ToGlobal(WinchAt).DistanceTo(HookedTo);
        // Forward on the stick winds it in. It gives out on its own while driven back
        if (Pull > 0.1f && Boiler.HasSteam) RopeOut = Mathf.Max(RopeOut - WinchSpeed * Winds * (float)delta, far - 0.5f);
        else if (Pull < -0.1f || !Occupied) RopeOut = Mathf.Max(RopeOut, far);
        if (far < 1.2f || far > RopeLong + 2f || Winds <= 0.02f) Unhook();
    }

    protected override Vector3 Drawn(Transform3D body, Vector3 linear, Vector3 angular, float step, out Vector3 arm)
    {
        arm = body * WinchAt - body * CenterOfMass;
        Tight = 0f;
        if (!Hooked) return Vector3.Zero;
        Vector3 rope = HookedTo - body * WinchAt;
        float far = rope.Length(), over = far - RopeOut;
        if (over <= 0f) return Vector3.Zero;
        Vector3 way = rope / far;
        float closing = (linear + angular.Cross(arm)).Dot(way);
        Tight = Mathf.Clamp(over * 45000f - closing * 5000f, 0f, WinchPull * Mathf.Min(Winds, 1.5f));
        return way * Tight;
    }
}

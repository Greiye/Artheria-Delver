using System;
using Godot;

namespace Rideables;

// Goes where the stick points, seen from the camera. How far the stick is pushed is a walk or a trot, with sprint a gallop. The faster, the
// wider it turns. It won't go over an edge higher than MaxDrop. Its feet are at its origin and it faces -Z.
public partial class Horse : Mount
{
    [Export] public float Walk { get; set; } = 1.8f;            // m/s
    [Export] public float TrotSpeed { get; set; } = 4.5f;
    [Export] public float Gallop { get; set; } = 11f;
    [Export] public float Gains { get; set; } = 4.5f;           // m/s²
    [Export] public float Stops { get; set; } = 9f;
    [Export] public float TurnSlow { get; set; } = 2.6f;        // radians a second at a walk
    [Export] public float TurnFast { get; set; } = 1.05f;       // and at a gallop: a circle about 10 m across the radius
    [Export] public float MaxDrop { get; set; } = 1.2f;         // metres
    [Export] public float SeatHeight { get; set; } = 1.45f;

    public Func<Vector3, bool> Shuns { get; init; }             // ground it won't set foot on, global: deep water
    public Node3D Model { get; init; }                          // with an AnimationPlayer: idle, walk, trot, run
    public (float Walk, float Trot, float Run) Paces { get; init; } = (1.5f, 3.4f, 8f);     // m/s each clip was made for
    public string Gait { get; private set; } = "idle";
    public bool Balked { get; private set; }                    // stopped at an edge
    public event Action<string> Stepped;                        // a hoof comes down: the gait

    public override string Pose => "ride_horse";
    protected override Vector3[] Sides => StandingRoom.Round(1.05f, 1.75f);

    private AnimationPlayer _anim;
    private bool _carried;
    private float _fall, _pitch, _lean, _hoof;

    public override void _Ready()
    {
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.36f, Height = 1.7f }, Position = Vector3.Up * 0.86f });
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.32f, Height = 2.1f }, Position = new(0f, 1.15f, -0.1f), RotationDegrees = new(90f, 0f, 0f) });
        AddChild(Seat = new Node3D { Position = new(0f, SeatHeight, 0.05f) });
        (FloorSnapLength, FloorMaxAngle, FloorStopOnSlope) = (0.5f, Mathf.DegToRad(42f), true);
        if (Model == null) return;
        AddChild(Model);
        _anim = (AnimationPlayer)Model.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (string clip in new[] { "idle", "walk", "trot", "run" }) _anim.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
        _anim.Play("idle");
    }

    public override void Drive(DriveInput input, float delta)
    {
        float push = Mathf.Min(input.Stick.Length(), 1f), want = 0f;
        if (push > 0.12f)
        {
            // Pulled straight back it slows down first and turns round once it is slow
            Vector3 way = new Vector3(input.Stick.X, 0f, input.Stick.Y).Rotated(Vector3.Up, input.ViewYaw);
            float off = Mathf.AngleDifference(Rotation.Y, Mathf.Atan2(-way.X, -way.Z));
            want = push < 0.5f ? Walk : input.Fast ? Gallop : TrotSpeed;
            if (Mathf.Abs(off) > 2f) want = Speed > TrotSpeed ? 0f : Walk;
            else if (Mathf.Abs(off) > 0.9f) want = Mathf.Min(want, TrotSpeed);
            float turn = Mathf.Lerp(TurnSlow, TurnFast, Mathf.Clamp((Speed - Walk) / (Gallop - Walk), 0f, 1f)) * Mathf.Clamp(Speed / Walk, 0.35f, 1f);
            float turned = Mathf.Clamp(off * 4f, -turn, turn);
            Rotation = Rotation with { Y = Rotation.Y + turned * delta };
            _lean = Mathf.Lerp(_lean, turned * Speed * 0.012f, 1f - Mathf.Exp(-5f * delta));
        }
        else _lean = Mathf.Lerp(_lean, 0f, 1f - Mathf.Exp(-5f * delta));
        Move(want, delta);
    }

    // Left alone it comes to a stand. On something that moves it goes along
    public override void _PhysicsProcess(double delta)
    {
        if (!Occupied && (Speed > 0f || _fall < 0f || _carried)) Move(0f, (float)delta);
    }

    private void Move(float want, float delta)
    {
        // The room it needs to stop, looked at from over its nose
        float room = 1.5f + Speed * Speed / (2f * Stops) + Speed * delta * 2f;
        Balked = (want > 0f || Speed > 0.2f) && IsOnFloor() && Edge(room);
        if (Balked) want = 0f;
        Speed = Mathf.MoveToward(Speed, want, (want > Speed ? Gains : Stops) * delta);
        if (Balked && Edge(1.35f)) Speed = 0f;
        _fall = IsOnFloor() ? -0.1f : _fall - 9.8f * delta;
        Velocity = Nose.Normalized() * Speed + Vector3.Up * _fall;
        Vector3 from = GlobalPosition;
        MoveAndSlide();
        if (IsOnWall())
        {
            float went = (GlobalPosition - from).Dot(Nose.Normalized()) / delta;
            Speed = Mathf.Clamp(went, 0f, Speed);
        }
        _carried = false;
        for (int i = 0; i < GetSlideCollisionCount(); i++) { using var touch = GetSlideCollision(i); _carried |= touch.GetCollider() is AnimatableBody3D; }
        if (IsOnFloor() && Speed == 0f && want == 0f) _fall = 0f;
        Animate(delta);
    }

    // The ground falling away between here and there, all of the way
    private bool Edge(float far)
    {
        Vector3 nose = Nose.Normalized();
        for (float at = 1.2f; at < far + 0.6f; at += 0.6f)
        {
            Vector3 over = GlobalPosition + nose * Mathf.Min(at, far) + Vector3.Up * 1.2f;
            // Ground may slope: so much more is allowed the further away it is
            bool ground = Hits(over, over + Vector3.Down * (1.2f + MaxDrop + Mathf.Max(0f, at - 1.2f) * 0.5f), out Vector3 under);
            if (!ground || (Shuns?.Invoke(under) ?? false)) return true;
        }
        return false;
    }

    private void Animate(float delta)
    {
        Vector3 up = IsOnFloor() ? GetFloorNormal() : Vector3.Up;
        _pitch = Mathf.Lerp(_pitch, Mathf.Asin(Mathf.Clamp(-up.Dot(Nose.Normalized()), -0.7f, 0.7f)), 1f - Mathf.Exp(-6f * delta));
        if (Model != null) Model.Rotation = new(-_pitch, Model.Rotation.Y, 0f);
        Seat.Rotation = new(_pitch * 0.5f, 0f, _lean);
        Gait = Speed < 0.15f ? "idle" : Speed < 2.6f ? "walk" : Speed < 6.2f ? "trot" : "run";
        float made = Gait switch { "walk" => Paces.Walk, "trot" => Paces.Trot, "run" => Paces.Run, _ => 1f };
        float rate = Gait == "idle" ? 1f : Speed / made;
        if (_anim != null)
        {
            if (_anim.CurrentAnimation != Gait) _anim.Play(Gait, 0.25f);
            _anim.SpeedScale = rate;
            PoseAt = Gait == "idle" || _anim.CurrentAnimationLength <= 0.0 ? 0f : (float)(_anim.CurrentAnimationPosition / _anim.CurrentAnimationLength) % 1f;
        }
        if (Gait == "idle") { _hoof = 0f; return; }
        _hoof += delta * rate * (Gait == "run" ? 6f : Gait == "trot" ? 4f : 3f);
        if (_hoof < 1f) return;
        _hoof = 0f;
        Stepped?.Invoke(Gait);
    }
}

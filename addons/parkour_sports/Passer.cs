using System;
using Godot;
using ParkourMovement;

namespace ParkourSports;

// Someone to play with: stands on the wing, throws the ball back, and goes to fetch it when it gets away.
public partial class Passer : CharacterBody3D
{
    [Export] public PackedScene Model { get; set; }
    [Export] public float ModelScale { get; set; } = 1.8f / 2.79f;
    [Export] public float Pace { get; set; } = 5.2f;
    [Export] public float KeepsFor { get; set; } = 1f;          // seconds it holds on before it passes by itself
    [Export] public float FetchAfter { get; set; } = 1.3f;      // seconds a ball lies about before it goes for it

    public Basketball Ball { get; set; }
    public Node3D Friend { get; set; }                          // who it plays with. Null: nobody, and it waits with the ball
    public Vector3 Spot { get; set; }                           // where it stands, world space
    public Func<Vector3, bool> InPlay { get; set; } = _ => true;    // the ball is still on the court there

    public bool HasBall => Ball != null && Ball.State == BallState.Held && Ball.Holder == this;
    public Vector3 CatchPoint => GlobalPosition + Vector3.Up * 1.2f;
    public Node3D Body { get; private set; }                    // the model
    public event Action Passed;

    private AnimationPlayer _anim;
    private HandIK _ik;
    private float _kept, _lock, _hands, _called, _out;
    private bool _hard;
    private string _playing = "";

    private Vector3 Ahead => Body == null ? -GlobalBasis.Z : (Body.GlobalBasis.Z with { Y = 0f }).Normalized();

    public override void _Ready()
    {
        (CollisionLayer, CollisionMask) = (4, 1);
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.32f, Height = 1.8f }, Position = Vector3.Up * 0.9f });
        SetMeta("surface", "body");
        AddChild(Body = Model.Instantiate<Node3D>());
        Body.Scale = Vector3.One * ModelScale;
        _anim = (AnimationPlayer)Body.FindChildren("*", "AnimationPlayer", true, false)[0];
        ((Skeleton3D)Body.FindChildren("*", "Skeleton3D", true, false)[0]).AddChild(_ik = new HandIK());
        foreach (var clip in new[] { "idle", "jog", "walk" }) _anim.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
        Play("idle", 1f);
    }

    // They want it: now, and with a hard one if they say so
    public void Call(bool hard) => (_called, _hard) = (4f, hard);

    public void Give() { Ball.Take(this); _kept = 0f; }

    private void Play(string clip, float rate)
    {
        if (_lock > 0f) return;
        if (_playing != clip) _anim.Play(_playing = clip, 0.2f);
        _anim.SpeedScale = rate;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Ball == null) return;
        float dt = (float)delta;
        (_lock, _called) = (_lock - dt, _called - dt);
        Vector3 here = GlobalPosition;
        Vector3? go = null;
        if (HasBall)
        {
            _kept += dt;
            if ((Spot - here) is var back && (back with { Y = 0f }).Length() > 0.6f && Friend == null) go = Spot;
            else if (Friend != null && (_kept > KeepsFor || (_called > 0f && _kept > 0.25f))) Pass();
        }
        else if (Ball.State != BallState.Held)
        {
            if (Ball.FreeFor(this) && Ball.State != BallState.Shot && Ball.GlobalPosition.DistanceTo(here + Vector3.Up * 1.1f) < 1.15f) Give();
            // Off the court for good
            else if ((_out = InPlay(Ball.GlobalPosition) ? 0f : _out + dt) > 1.5f) { _out = 0f; Give(); }
            else if (Ball.State == BallState.Loose && (Ball.LooseFor > FetchAfter || _called > 0f || Friend == null)) go = Ball.GlobalPosition + Ball.LinearVelocity * 0.3f;
        }
        if (go == null && !HasBall && ((Spot - here) with { Y = 0f }).Length() > 0.5f && Ball.State != BallState.Loose) go = Spot;

        Vector3 way = go is { } to ? ((to - here) with { Y = 0f }) : Vector3.Zero;
        Vector3 want = way.Length() > 0.2f ? way.Normalized() * Mathf.Min(Pace, way.Length() * 3f) : Vector3.Zero;
        Vector3 v = Velocity;
        float lerp = 1f - Mathf.Exp(-8f * dt);
        Velocity = new Vector3(Mathf.Lerp(v.X, want.X, lerp), IsOnFloor() ? -0.5f : v.Y - ShotMath.Gravity * dt, Mathf.Lerp(v.Z, want.Z, lerp));
        MoveAndSlide();

        float speed = (Velocity with { Y = 0f }).Length();
        Vector3 look = speed > 0.6f ? Velocity : (HasBall && Friend != null ? Friend.GlobalPosition : Ball.GlobalPosition) - GlobalPosition;
        if ((look with { Y = 0f }).LengthSquared() > 0.05f) Body.Rotation = new Vector3(0f, Mathf.LerpAngle(Body.Rotation.Y, Mathf.Atan2(look.X, look.Z) - Rotation.Y, 1f - Mathf.Exp(-9f * dt)), 0f);
        if (speed > 2f) Play("jog", speed / 3.4f); else if (speed > 0.3f) Play("walk", speed / 1.5f); else Play("idle", 1f);
    }

    private void Pass()
    {
        Vector3 from = Ball.GlobalPosition, to = Friend.GlobalPosition + Vector3.Up * 1.2f;
        if (Friend is CharacterBody3D body) to += (body.Velocity with { Y = 0f }) * (from.DistanceTo(to) / 9f);
        bool hard = _hard && _called > 0f;
        Ball.PassTo(PassMath.Straight(from, to, hard ? 14f : 8.5f), Friend);
        (_kept, _called, _hard) = (0f, 0f, false);
        _lock = 0f;
        Play("shove", 1.6f);
        _lock = 0.45f;
        Passed?.Invoke();
    }

    public override void _Process(double delta)
    {
        _hands = Mathf.MoveToward(_hands, HasBall ? 1f : 0f, (float)delta * 7f);
        Vector3 ahead = Ahead, right = ahead.Cross(Vector3.Up), at = GlobalPosition + ahead * 0.36f + Vector3.Up * 1.12f, fingers = (ahead + Vector3.Up * 0.5f).Normalized();
        if (HasBall) Ball.Carry(at);
        _ik.Left = HandIK.Palm(at - right * (ShotMath.Radius + 0.03f) - fingers * 0.08f, _hands, fingers, right, false);
        _ik.Right = HandIK.Palm(at + right * (ShotMath.Radius + 0.03f) - fingers * 0.08f, _hands, fingers, -right, true);
    }
}

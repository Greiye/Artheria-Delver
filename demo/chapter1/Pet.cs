using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// A dog that comes along. It can't fight, be hurt or be in the way. What it is for: it goes and sits by secrets nearby, and when the
// player is getting nowhere it runs ahead to where the way goes on and barks. Climbs it goes round by a hole of its own.
public partial class Pet : Node3D
{
    public enum Mind { Follow, Secret, Way }

    public DemoPlayer Player { get; init; }
    public Mind Doing { get; private set; }
    public RouteRunner Runner { get; private set; }
    public Func<Vector3?> Way { get; set; }                         // where the player should be heading, global
    public Func<IEnumerable<Vector3>> Secrets { get; set; }         // the ones not yet found, global
    public event Action<Mind> Barked;

    private const float Beside = 2f, Smells = 8f, Lost = 40f, Trot = 3.4f, Dash = 7.6f, Idle = 6f;
    private AnimationPlayer _anim;
    private AudioStreamPlayer3D _voice;
    private float _speed, _bark, _stuck, _still, _nearest = float.MaxValue, _fall;
    private Vector3 _spot;

    public override void _Ready()
    {
        var model = GD.Load<PackedScene>("res://demo/chapter1/company/dog.glb").Instantiate<Node3D>();
        (model.RotationDegrees, model.Scale) = (new(0f, 180f, 0f), Vector3.One * 0.36f);
        AddChild(model);
        SwingTail(model);
        _anim = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (var name in new[] { "idle", "walk", "trot", "run", "sit" }) _anim.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;
        _anim.Play("idle");
        AddChild(_voice = new AudioStreamPlayer3D { Stream = GD.Load<AudioStream>("res://demo/chapter1/company/bark.wav"), Position = Vector3.Up * 0.5f, UnitSize = 6f, MaxDistance = 40f });
        Runner = null;
    }

    // Tail and ears lag behind the body. Stiffness, drag and gravity of each; stiffer ears only flick
    public static GodotObject SwingTail(Node3D model) => GD.Load<GDScript>("res://addons/verlet_ropes/tail_chain.gd").Call("grow", model, new Godot.Collections.Dictionary
    {
        ["tail_1"] = new Vector3(6f, 0.35f, 0f), ["ear_1_l"] = new Vector3(16f, 0.4f, 0f), ["ear_1_r"] = new Vector3(16f, 0.4f, 0f),
    }).AsGodotObject();

    public void Take(Route route)
    {
        Runner?.LetGo();
        Visible = true;
        (Runner, _nearest, _still) = (route == null ? null : new RouteRunner(this, route) { Climbs = false, Burrows = true, MaxJump = 4.2f }, float.MaxValue, 0f);
    }

    public void Bring()
    {
        Runner?.LetGo();
        GlobalPosition = ClassAlly.Spot(Player, 2) ?? Player.GlobalPosition;
        (_stuck, _fall) = (0f, 0f);
        ResetPhysicsInterpolation();
    }

    private static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _bark -= dt;
        Vector3 goal = Choose(dt);
        if (Runner != null)
        {
            bool carried = Runner.Tick(dt, goal, true);
            Visible = Runner.On?.Move != RouteMove.Burrow;
            if (carried) { (_speed, _stuck) = (Dash, 0f); if (Runner.On?.Move != RouteMove.Burrow) Turn(Runner.Heading, dt); Show("run", 1f); return; }
            if (Runner.Next is { } next) goal = next;
        }
        Walk(goal, dt);
    }

    private Vector3 Choose(float dt)
    {
        Vector3 player = Player.GlobalPosition;
        // Getting nowhere: no nearer to where the way leads for a while
        Vector3? way = Way?.Invoke();
        float left = way is { } end ? end.DistanceTo(player) : 0f;
        if (way == null || left < _nearest - 1.5f || left > _nearest + 12f) (_nearest, _still) = (way == null ? float.MaxValue : left, 0f);
        else _still += dt;

        foreach (var secret in Secrets?.Invoke() ?? [])
            if (Flat(secret - player) < Smells && Mathf.Abs(secret.Y - player.Y) < 2.5f) { Doing = Mind.Secret; return _spot = secret; }
        if (way is { } to && _still > Idle && Runner != null)
        {
            Doing = Mind.Way;
            // As far as the next jump or climb on the player's way, and no further
            var links = Runner.Route.Way(Runner.Route.Nearest(player), Runner.Route.Nearest(to), l => l.Open?.Invoke() != false && l.Move != RouteMove.Burrow);
            if (links is not { Count: > 0 }) return _spot = to;
            int first = links.FindIndex(l => l.Move != RouteMove.Walk);
            return _spot = Runner.Route.Stops[first == 0 ? links[0].From : first > 0 ? links[first].From : links[Mathf.Min(1, links.Count - 1)].To];
        }
        Doing = Mind.Follow;
        return player;
    }

    private void Walk(Vector3 goal, float dt)
    {
        Vector3 off = goal - GlobalPosition;
        float far = Flat(off), stop = Runner?.Next != null ? 0.3f : Doing == Mind.Follow ? Beside : 0.9f;
        if (GlobalPosition.DistanceTo(Player.GlobalPosition) > Lost && Player.IsOnFloor()) { Bring(); return; }
        bool goes = far > stop + (_speed < 0.1f && stop > 0.5f ? 0.7f : 0f);
        float pace = !goes ? 0f : far > 5f || Doing != Mind.Follow ? Dash : Trot;
        _speed = Mathf.MoveToward(_speed, pace, 18f * dt);
        if (goes && Step(off with { Y = 0f }, dt)) _stuck = 0f;
        else if (goes || (Doing == Mind.Follow && Mathf.Abs(off.Y) > 1.6f)) { _speed = 0f; if ((_stuck += dt) > 5f && Player.IsOnFloor()) { Bring(); return; } }
        else _stuck = 0f;
        Settle(dt);

        if (_speed > 0.2f) { Show(_speed > 5f ? "run" : _speed > 2f ? "trot" : "walk", 1f); return; }
        if (Doing != Mind.Follow && far <= stop + 0.7f)
        {
            Turn((Player.GlobalPosition - GlobalPosition) with { Y = 0f }, dt);
            if (_bark <= 0f)
            {
                _bark = 3.2f;
                _anim.Play("bark", 0.15f);
                _voice.PitchScale = (float)GD.RandRange(0.94, 1.06);
                _voice.Play();
                Barked?.Invoke(Doing);
            }
            else if (!_anim.IsPlaying() || _anim.CurrentAnimation != "bark") Show("sit", 1f);
        }
        else Show("idle", 1f);
    }

    // Round what is in the way, never off an edge
    private bool Step(Vector3 way, float dt)
    {
        way = way.Normalized();
        foreach (float turn in new[] { 0f, 0.6f, -0.6f, 1.2f, -1.2f, 1.9f, -1.9f })
        {
            Vector3 dir = way.Rotated(Vector3.Up, turn), ahead = GlobalPosition + dir * 0.55f;
            if (Cast(GlobalPosition + Vector3.Up * 0.45f, ahead + Vector3.Up * 0.45f, out _) || !Cast(ahead + Vector3.Up * 0.7f, ahead + Vector3.Down * 0.9f, out _)) continue;
            Turn(dir, dt);
            GlobalPosition += dir * _speed * dt;
            return true;
        }
        return false;
    }

    private void Settle(float dt)
    {
        if (Cast(GlobalPosition + Vector3.Up * 0.7f, GlobalPosition + Vector3.Down * (0.1f + _fall * dt), out var floor))
        {
            _fall = 0f;
            GlobalPosition = GlobalPosition with { Y = Mathf.Lerp(GlobalPosition.Y, floor.Y, 1f - Mathf.Exp(-20f * dt)) };
        }
        else GlobalPosition += Vector3.Down * (_fall = Mathf.Min(_fall + 9.8f * dt, 20f)) * dt;
    }

    private bool Cast(Vector3 from, Vector3 to, out Vector3 at)
    {
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, 1));
        at = hit.Count > 0 ? hit["position"].AsVector3() : to;
        return hit.Count > 0;
    }

    private void Turn(Vector3 dir, float dt)
    {
        if (dir.LengthSquared() > 0.001f) Rotation = new(0f, Mathf.LerpAngle(Rotation.Y, Mathf.Atan2(-dir.X, -dir.Z), 1f - Mathf.Exp(-9f * dt)), 0f);
    }

    private void Show(string clip, float rate) { if (_anim.CurrentAnimation != clip) _anim.Play(clip, 0.2f); _anim.SpeedScale = rate; }
}

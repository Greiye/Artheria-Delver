using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The shark of the run: sleeps in its den until somebody swims past, then hunts them down the current. Faster than a plain stroke and
// slower than a hard kick. A bite, or a blow against it, sends it off for a moment. It never leaves the run.
public partial class Shark : CharacterBody3D, IDamageable
{
    public enum Mind { Sleeps, Hunts, Turns, Goes, Dead }

    public SunkenTemple Temple { get; init; }
    public Combatant Combatant { get; } = new() { Team = 1, MaxHealth = 90f, Radius = 0.6f, Height = 1f, Weight = 2.5f };
    public Mind Doing { get; private set; }
    public int Bites { get; private set; }

    private const float Hunt = 3.8f, Cruise = 2f, Gain = 7f;            // m/s in the water, m/s²
    private const float Reach = 1.5f, Damage = 22f, Away = 3f;          // m from the snout, health, s
    private const float Notice = 72f;                                   // how far along somebody wakes it
    private Vector3 _den, _aim;
    private AnimationPlayer _anim;
    private float _left, _bite;
    private Quaternion _pose = Quaternion.Identity;

    private Combatant Prey => Temple.Player.Classes.Self;
    private Vector3 Them => Temple.Player.GlobalPosition + Vector3.Up * 0.9f - Temple.GlobalPosition;
    private Vector3 Snout => Position - Basis.Z * 1.1f;

    public override void _Ready()
    {
        _den = Position;
        (CollisionLayer, CollisionMask, MotionMode) = (Combatant.FighterLayer, 1, MotionModeEnum.Floating);
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.45f, Height = 2.4f }, RotationDegrees = new(90f, 0f, 0f) });
        AddChild(Combatant);
        var model = GD.Load<PackedScene>("res://demo/underwater/models/shark.glb").Instantiate<Node3D>();
        (model.RotationDegrees, model.Scale, model.Position) = (new(0f, 180f, 0f), Vector3.One * 0.57f, new(0f, 0f, -0.35f));
        AddChild(model);
        _anim = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        _anim.GetAnimation("swim").LoopMode = Animation.LoopModeEnum.Linear;
        _anim.PlaybackDefaultBlendTime = 0.15f;
        _anim.Play("swim");
        Combatant.Struck += (_, result, damage) => { if (result != HitResult.Evaded && damage > 0f && Combatant.IsAlive) Turn("hit"); };
        Combatant.Died += () => { Doing = Mind.Dead; _anim.SpeedScale = 1f; _anim.Play("dead"); (CollisionLayer, _left) = (0, 0f); };
        _pose = new Quaternion(Vector3.Up, Mathf.Pi * 0.5f);
    }

    public float TakeHit(float damage, Vector3 point, Vector3 direction)
    {
        float before = Combatant.Health;
        Combatant.Take(new() { Source = Prey, Damage = damage, Direction = direction, Cuts = true });
        return before - Combatant.Health;
    }

    private void Turn(string clip)
    {
        Vector3 back = (Position - Them) with { Y = 0f };
        // Back up the run and to the other side, not into the wall behind it
        (Doing, _left, _aim) = (Mind.Turns, Away, Within(Position + (back.Length() > 0.1f ? back.Normalized() : Vector3.Forward) * 7f + Vector3.Right * (Position.X > 0f ? -2.5f : 2.5f)));
        _anim.Play(clip);
        _anim.Queue("swim");
    }

    // The run without the den, and off its walls
    private static Vector3 Within(Vector3 at) => new(Mathf.Clamp(at.X, -2.8f, 2.8f), Mathf.Clamp(at.Y, -11.2f, -7.8f), Mathf.Clamp(at.Z, SunkenTemple.RunFrom + 1.5f, SunkenTemple.RunTo - 1f));

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Doing == Mind.Dead)
        {
            _left += dt;
            Velocity = Velocity.MoveToward(Vector3.Down * (_left < 6f ? 0.35f : 0f), dt);
            MoveAndSlide();
            return;
        }
        Vector3 them = Them;
        bool prey = Prey.IsAlive && them.Z is > SunkenTemple.RunFrom and < SunkenTemple.RunTo + 0.5f && them.Y < -6f && Mathf.Abs(them.X) < 5f;
        if (!Prey.IsAlive && Doing != Mind.Sleeps) Doing = Mind.Goes;
        switch (Doing)
        {
            case Mind.Sleeps when prey && them.Z > Notice: Doing = Mind.Hunts; break;
            case Mind.Hunts when !prey: Doing = Mind.Goes; break;
            case Mind.Turns when (_left -= dt) <= 0f: Doing = prey ? Mind.Hunts : Mind.Goes; break;
            case Mind.Goes when prey && them.Z > Notice: Doing = Mind.Hunts; break;
            case Mind.Goes when Position.DistanceTo(_den) < 0.6f:
                Doing = Mind.Sleeps;
                Combatant.Health = Combatant.MaxHealth;
                break;
        }
        Vector3 want = Vector3.Zero;
        bool inside = Position.X > 3.4f;            // in the den: out by its door first
        if (Doing == Mind.Hunts) want = (inside ? new Vector3(2.6f, -10f, 73f) : Round(Within(them))) - Position;
        else if (Doing == Mind.Turns) want = inside ? new Vector3(2.6f, -10f, 73f) - Position : _aim - Position;
        else if (Doing == Mind.Goes) want = (inside || Position.DistanceTo(new(2.6f, -10f, 73f)) < 1.8f ? _den : Round(new(2.6f, -10f, 73f))) - Position;
        float pace = Doing == Mind.Sleeps ? 0f : Doing == Mind.Hunts ? Hunt : Cruise;
        want = want.LimitLength() * pace;
        // The water carries it as it does the player
        Vector3 flow = inside || Doing == Mind.Sleeps ? Vector3.Zero : Vector3.Back * SunkenTemple.Current;
        Velocity = (Velocity - flow).MoveToward(want, Gain * dt) + flow;
        MoveAndSlide();

        Vector3 way = Velocity - flow;
        if (way.Length() > 0.4f && Mathf.Abs(way.Normalized().Y) < 0.95f) _pose = _pose.Slerp(Basis.LookingAt(way, Vector3.Up).GetRotationQuaternion(), 1f - Mathf.Exp(-4f * dt)).Normalized();
        Quaternion = _pose;
        if (_anim.CurrentAnimation == "swim") _anim.SpeedScale = Doing == Mind.Sleeps ? 0.35f : 0.7f + way.Length() * 0.2f;

        if ((_bite -= dt) > 0f || Doing != Mind.Hunts || Snout.DistanceTo(them) > Reach) return;
        _bite = 1.2f;
        Bites++;
        Vector3 at = Temple.ToGlobal(them), through = (them - Position).Normalized();
        Prey.Take(new() { Source = Combatant, Damage = Damage, Direction = (through with { Y = 0f }).Normalized(), Knockback = 3f, Stun = 0.25f, Poise = 20f, Cuts = true, At = at, Unblockable = true });
        Turn("bite");
    }

    // Past the pillars in the way: a little to the side of the nearest one
    private Vector3 Round(Vector3 to)
    {
        var ask = _ask ??= new PhysicsRayQueryParameters3D { CollisionMask = 1, Exclude = [GetRid()] };
        (ask.From, ask.To) = (GlobalPosition, Temple.ToGlobal(to));
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ask);
        if (hit.Count == 0) return to;
        Vector3 pillar = Temple.ToLocal(hit["position"].AsVector3());
        return Within(new(pillar.X > 0f ? pillar.X - 2.6f : pillar.X + 2.6f, to.Y, pillar.Z + Mathf.Sign(to.Z - Position.Z) * 0.8f));
    }
    private PhysicsRayQueryParameters3D _ask;
}

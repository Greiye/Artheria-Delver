using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Nails as long as a forearm. One takes whoever it hits along to the wall behind them and pins them there by the part it went into; more nails pin
// more of them. In a bare wall it is a handhold.
public class Nailgun : Toy
{
    public const float Every = 0.22f, Range = 45f;

    public override ToyKind Kind => ToyKind.Nailgun;
    public override string Name => "Nailgun";
    public override string Use => "fire";
    public override string Alt => "pull the nails out";
    private float _wait;

    public Nailgun()
    {
        Model = Made(Box(new(0f, 0.05f, -0.12f), new(0.07f, 0.1f, 0.34f), Brass, 0.4f), Box(new(0f, -0.05f, 0.02f), new(0.045f, 0.16f, 0.06f), Wood), Box(new(0f, -0.07f, -0.16f), new(0.05f, 0.2f, 0.07f), Iron, 0.4f),
            Tube(new(0f, 0.06f, -0.36f), 0.022f, 0.16f, Iron, 0.4f), Tube(new(0.06f, 0.06f, -0.06f), 0.03f, 0.2f, Iron, 0.4f));
        Muzzle = new(0f, 0.06f, -0.45f);
    }

    public override void Tick(float dt, bool use, bool useNow, bool alt, bool altNow)
    {
        _wait -= dt;
        if (altNow) { Nail.PullAll(); Sound("stick_wood", Player.GlobalPosition + Vector3.Up, 0f, 0.7f); }
        if (!use || _wait > 0f) return;
        _wait = Every;
        var seen = Look(Range);
        Vector3 from = Tip, way = (seen.At - from).Normalized();
        if (way.Dot(seen.Way) < 0.2f) (from, way) = (seen.From, seen.Way);       // up against something, past the muzzle
        World.AddChild(new Nail { Player = Player, Velocity = way * Nail.Flies, Position = from });
        CombatFx.Burst(World, from, CombatFx.Gold, 6, 3f, 0.05f, way);
        Sound("bow_shot", from, 2f, 1.5f);
        Player.Camera.Knock(0.12f);
    }
}

public partial class Nail : Node3D
{
    public const float Flies = 48f, Damage = 6f, Takes = 7f, Holds = 20f, Long = 0.34f;     // m/s, health, metres it carries someone to a wall, seconds one holds someone
    private const int Most = 40;
    public static readonly List<Nail> All = new();

    public DemoPlayer Player { get; init; }
    public Vector3 Velocity { get; set; }
    public CombatDummy Foe { get; private set; }
    public bool Holding => _pin != null;

    private enum State { Flies, Carries, Sits }
    private State _now;
    private float _age;
    private RigidBody3D _part;
    private Vector3 _to;
    private Node3D _pin;
    private Handhold _hold;

    public static void PullAll() { foreach (var nail in All.ToArray()) nail.QueueFree(); }

    public override void _EnterTree() { All.Add(this); if (All.Count > Most) All[0].QueueFree(); }
    public override void _ExitTree()
    {
        All.Remove(this);
        Release();
        if (_hold != null) Player.Motor.RemoveHandhold(_hold);
    }

    public override void _Ready()
    {
        AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.004f, BottomRadius = 0.013f, Height = Long, RadialSegments = 6, Rings = 1 }, CombatFx.Matt(new(0.62f, 0.64f, 0.68f), 0.4f), default, new(-90f, 0f, 0f)));
        AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.03f, Height = 0.012f, RadialSegments = 8, Rings = 1 }, CombatFx.Matt(new(0.62f, 0.64f, 0.68f), 0.4f), new(0f, 0f, Long * 0.5f), new(90f, 0f, 0f)));
        Face(Velocity);
    }

    private void Face(Vector3 way) => LookAtFromPosition(Position, Position + way, Mathf.Abs(way.Normalized().Y) > 0.95f ? Vector3.Right : Vector3.Up);

    private void Release()
    {
        if (IsInstanceValid(Foe)) Foe.Holders.Remove(this);
        if (IsInstanceValid(_pin)) _pin.QueueFree();
        _pin = null;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        switch (_now)
        {
            case State.Flies: Fly(dt); break;
            case State.Carries: Carry(); break;
            default:
                if (_part == null) return;
                // In somebody: gone with the body, and in the end it gives
                if (!IsInstanceValid(_part) || _age > Holds) { QueueFree(); return; }
                GlobalPosition = _pin != null ? _to : _part.GlobalPosition;
                break;
        }
    }

    private void Fly(float dt)
    {
        if (_age > 1.5f) { QueueFree(); return; }
        var self = Player.Classes.Self;
        Velocity += Vector3.Down * 3f * dt;
        Vector3 from = GlobalPosition, to = from + Velocity * dt, way = Velocity.Normalized();
        bool wall = Area.Ray(self, from, to, out Vector3 at, out Vector3 normal, out var what, 3);
        if (Toy.Someone(from, at, 0.03f) is { Foe: { } foe } hit) { Strike(foe, hit.Part, hit.At, way); return; }
        GlobalPosition = at;
        if (!wall) return;
        Player.Weapons.Sounds?.Play(HitSounds.SurfaceOf(what) == "wood" ? "stick_wood" : "stick_stone", at);
        if (what is IDamageable thing) { thing.TakePierce(Damage, at, way, Depths.Stab); QueueFree(); return; }
        GlobalPosition = at - way * Long * 0.3f;
        _now = State.Sits;
        if (what is StaticBody3D or CsgShape3D && Mathf.Abs(normal.Y) < 0.3f) _hold = Player.Motor.AddHandhold(at + Vector3.Up * 0.02f, normal);
    }

    private void Strike(CombatDummy foe, RigidBody3D part, Vector3 at, Vector3 way)
    {
        var self = Player.Classes.Self;
        foe.Combatant.Take(new HitInfo { Source = self, Damage = Damage, Direction = (way with { Y = 0f }).Normalized(), Path = way, Depth = Depths.Stab, At = at, Ranged = true, Unblockable = true, Cuts = true, Knockback = 0f });
        Player.Weapons.Sounds?.Play("cut", at, 2f);
        CombatFx.Burst(GetParent(), at, CombatFx.Blood, 10, 3f, 0.06f, way);
        bool behind = Area.Ray(self, at, at + way * Takes, out Vector3 wall, out Vector3 normal, out var what) && what is not (RigidBody3D or CharacterBody3D);
        // With nothing behind them to nail them to, it only hurts
        if (!behind || !foe.GoLimp(way * 7f)) { QueueFree(); return; }
        (Foe, _part, _to, _now, _age) = (foe, part ?? foe.Doll.PartNear(at, out _), wall + normal * 0.09f, State.Carries, 0f);
        foe.Holders.Add(this);
        foreach (var other in All) if (other != this && other.Holding && other._part == _part) { QueueFree(); return; }       // that one sits already
        Carry();
    }

    // The part goes ahead to its place on the wall and drags the rest along
    private void Carry()
    {
        if (!IsInstanceValid(_part) || Foe?.Doll is not { } doll) { QueueFree(); return; }
        Vector3 left = _to - _part.GlobalPosition;
        GlobalPosition = _part.GlobalPosition;
        if (left.Length() < 0.14f || (_age > 0.6f && left.Length() < 0.45f))
        {
            _to = _part.GlobalPosition;
            _pin = doll.Pin(_part);
            (_now, _age) = (State.Sits, 0f);
            Player.Weapons.Sounds?.Play("stick_wood", _to, 4f, 0.8f);
            return;
        }
        if (_age > 1f) { QueueFree(); return; }
        doll.Shove(left.Normalized() * Mathf.Min(18f, left.Length() * 30f) - _part.LinearVelocity, _part, 0.12f);
    }
}

using System.Collections.Generic;
using Godot;
using ParkourClasses;

// Thrown at the head it goes round the neck, lower down round the chest. It can be reeled in by hand, or its other end tied to a beam, a wall, a cart or
// somebody else, and then reeled just the same. Hung by the neck with their feet off the ground, people choke.
public class Lasso : Toy
{
    public const float Range = 16f, TieRange = 24f, Reels = 4f, Hoists = 2.2f, Shortest = 1.2f;    // metres, metres a second by hand and over a beam, metres

    public override ToyKind Kind => ToyKind.Lasso;
    public override string Name => "Lasso";
    public override string Use => Now == null ? "throw" : "reel in (hold)";
    public override string Alt => Now == null ? "-" : Now.Tied ? "new rope" : "tie the end there";
    public ToyRope Now { get => GodotObject.IsInstanceValid(_now) && !_now.IsQueuedForDeletion() ? _now : null; private set => _now = value; }
    private ToyRope _now;
    private float _wait;

    public Lasso()
    {
        var coil = Made();
        for (int i = 0; i < 3; i++) coil.AddChild(CombatFx.Shape(new TorusMesh { InnerRadius = 0.085f, OuterRadius = 0.105f, Rings = 12, RingSegments = 5 }, CombatFx.Matt(Hemp), new(0f, -0.06f + i * 0.018f, 0f), new(8f * i, 0f, 90f)));
        Model = coil;
        Muzzle = Vector3.Zero;
    }

    public override void Tick(float dt, bool use, bool useNow, bool alt, bool altNow)
    {
        _wait -= dt;
        if (Now is not { } rope)
        {
            if (!useNow || _wait > 0f) return;
            _wait = 0.5f;
            var seen = Look(Range, 0.3f);
            Sound("whoosh", Tip);
            Sound("swing", Tip, 0f, 0.8f);
            World.AddChild(Now = new ToyRope { Player = Player, Hand = () => Tip, Goal = seen.At, Prey = seen.Foe, ByNeck = seen.Part?.Name == "Head" || (seen.Foe is { IsLimp: false } up && seen.At.Y - up.GlobalPosition.Y > up.Combatant.Height * 0.72f) });
            return;
        }
        if (!rope.Caught) return;
        if (use) rope.Reel((rope.Tied ? Hoists : Reels) * dt, Shortest);
        if (!altNow) return;
        if (rope.Tied) { Now = null; return; }
        var end = Look(TieRange, 0.25f, rope.Foe);
        if (end.Foe != null ? rope.Tie(end.Foe, end.Part) : end.Solid && rope.Tie(end.What as RigidBody3D, end.At)) Sound("bind", end.At, 3f);
        else Player.Flash("Nothing there to tie it to");
    }

    public override void PutAway() { if (Now is { Tied: false } rope) rope.QueueFree(); }
}

// A rope with someone at one end. The pull is a limit on how fast its ends may part; the sagging line is only for looks (Verlet, after Jakobsen)
public partial class ToyRope : Node3D
{
    public const float Flies = 24f, Lasts = 60f, ChokeEvery = 0.5f, ChokeHurts = 5f;      // m/s, seconds tied, and seconds and health of hanging by the neck
    private const int Links = 14, Most = 6;
    public static readonly List<ToyRope> All = new();

    public DemoPlayer Player { get; init; }
    public System.Func<Vector3> Hand { get; init; }
    public Vector3 Goal { get; init; }
    public CombatDummy Prey { get; init; }
    public bool ByNeck { get; init; }

    public CombatDummy Foe { get; private set; }
    public CombatDummy Other { get; private set; }
    public bool Caught { get; private set; }
    public bool Tied { get; private set; }
    public float Length { get; private set; }
    public bool Hangs { get; private set; }

    private RigidBody3D _a, _b;     // the one who is caught, and what the far end is tied to if that can move
    private Vector3 _onA, _onB;     // in their own space, or the world's for what stands still
    private Vector3 _loop;
    private float _age, _choke;
    private readonly Vector3[] _at = new Vector3[Links + 1], _was = new Vector3[Links + 1];
    private readonly MeshInstance3D[] _line = new MeshInstance3D[Links];
    private MeshInstance3D _noose;

    public override void _EnterTree() { All.Add(this); if (All.Count > Most) All[0].QueueFree(); }
    public override void _ExitTree()
    {
        All.Remove(this);
        foreach (var one in new[] { Foe, Other }) if (IsInstanceValid(one)) one.Holders.Remove(this);
    }

    public override void _Ready()
    {
        TopLevel = true;
        ProcessPriority = 70;
        _loop = Hand();
        var hemp = CombatFx.Matt(Toy.Hemp);
        var link = new CylinderMesh { TopRadius = 0.014f, BottomRadius = 0.014f, Height = 1f, RadialSegments = 5, Rings = 1 };
        for (int i = 0; i < Links; i++) AddChild(_line[i] = CombatFx.Shape(link, hemp));
        AddChild(_noose = CombatFx.Shape(new TorusMesh { InnerRadius = 0.3f, OuterRadius = 0.33f, Rings = 16, RingSegments = 5 }, hemp));
        System.Array.Fill(_at, _loop);
        System.Array.Fill(_was, _loop);
    }

    public void Reel(float by, float shortest) => Length = Mathf.Max(Mathf.Min(shortest, Length), Length - by);

    public bool Tie(RigidBody3D to, Vector3 at)
    {
        (_b, _onB) = (to, to == null ? at : to.ToLocal(at));
        return Finish(at);
    }

    public bool Tie(CombatDummy foe, RigidBody3D part)
    {
        if (!foe.GoLimp(Vector3.Zero)) return false;
        Other = foe;
        foe.Holders.Add(this);
        _b = part is { } p && IsInstanceValid(p) ? p : foe.Doll.Limb("Chest");
        _onB = Vector3.Zero;
        return Finish(_b.GlobalPosition);
    }

    private bool Finish(Vector3 at)
    {
        Tied = true;
        _age = 0f;
        Length = Mathf.Max(End(_a, _onA).DistanceTo(at), 0.5f);
        return true;
    }

    private static Vector3 End(RigidBody3D body, Vector3 on) => body == null ? on : body.ToGlobal(on);
    private Vector3 Far => Tied ? End(_b, _onB) : Hand();

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _age += dt;
        if (!Caught) { Throw(dt); return; }
        if (!IsInstanceValid(_a) || (Tied && _b != null && !IsInstanceValid(_b)) || (Tied && _age > Lasts) || Player.Motor.IsRagdolling && !Tied) { QueueFree(); return; }
        Vector3 near = End(_a, _onA), far = Far, gap = far - near;
        float stretch = gap.Length() - Length;
        bool taut = stretch > -0.05f;
        if (stretch > 0f && gap.LengthSquared() > 0.01f)
        {
            Vector3 way = gap.Normalized();
            float parts = -_a.LinearVelocity.Dot(way) + (Tied && _b != null ? _b.LinearVelocity.Dot(way) : 0f);
            float change = parts + Mathf.Min(stretch * 7f, 9f);
            if (change > 0f)
            {
                float wa = 1f / 75f, wb = !Tied || _b == null ? 0f : Other != null ? 1f / 75f : 1f / _b.Mass;
                Foe.Doll?.Shove(way * change * wa / (wa + wb), _a, 0.55f);
                if (Other != null) Other.Doll?.Shove(-way * change * wb / (wa + wb), _b, 0.55f);
                else if (wb > 0f) _b.ApplyImpulse(-way * change / (wa + wb), _b.GlobalBasis * _onB);
            }
        }
        if (Tied && taut && Foe.Doll is { } swings) foreach (var body in swings.Bodies) body.LinearVelocity *= 1f - 0.9f * dt;       // or they would swing for ever
        // Their weight on the neck
        var doll = Foe.Doll;
        Hangs = ByNeck && taut && gap.Normalized().Y > 0.6f && doll?.OnGround(out _) == false;
        if (!Hangs || !Foe.Combatant.IsAlive) { _choke = Mathf.Max(0f, _choke - dt); return; }
        if ((_choke += dt) < ChokeEvery) return;
        _choke = 0f;
        Foe.Combatant.Suffer(ChokeHurts, [BodyZone.Head]);
        doll.Shove(new Vector3((float)GD.RandRange(-1.0, 1.0), 0f, (float)GD.RandRange(-1.0, 1.0)) * 1.6f, doll.Limb(GD.Randf() < 0.5f ? "LeftShin" : "RightShin"), 0.05f);      // kicks
    }

    private void Throw(float dt)
    {
        Vector3 goal = IsInstanceValid(Prey) ? Prey.Doll is { } lying ? lying.Limb(ByNeck ? "Head" : "Chest").GlobalPosition : Prey.GlobalPosition + Vector3.Up * Prey.Combatant.Height * (ByNeck ? 0.88f : 0.68f) : Goal;
        _loop = _loop.MoveToward(goal, Flies * dt);
        if (_loop.DistanceTo(goal) > 0.05f) return;
        Vector3 back = (Hand() - goal).Normalized();
        if (!IsInstanceValid(Prey) || !Prey.GoLimp(back * 2.5f)) { QueueFree(); return; }
        Foe = Prey;
        Foe.Holders.Add(this);
        _a = Foe.Doll.Limb(ByNeck ? "Head" : "Chest");
        _onA = ByNeck ? _a.ToLocal(_a.GlobalPosition - Vector3.Up * 0.1f) : Vector3.Zero;
        Length = goal.DistanceTo(Hand());
        Caught = true;
        Player.Weapons.Sounds?.Play("bind", goal, 3f);
    }

    public override void _Process(double delta)
    {
        if (Caught && (!IsInstanceValid(_a) || (_b != null && !IsInstanceValid(_b)))) return;
        float dt = Mathf.Min((float)delta, 1f / 30f);
        Vector3 from = Caught ? End(_a, _onA) : _loop, to = Far;
        float link = Mathf.Max(Caught ? Length : 0f, from.DistanceTo(to) * 1.02f) / Links, floor = Mathf.Min(from.Y, Mathf.Min(to.Y, Player.GlobalPosition.Y + 0.03f));
        for (int i = 1; i < Links; i++)
        {
            Vector3 now = _at[i];
            _at[i] += (now - _was[i]) * 0.96f + Vector3.Down * 9.8f * dt * dt;
            _was[i] = now;
        }
        for (int pass = 0; pass < 8; pass++)
        {
            (_at[0], _at[Links]) = (from, to);
            for (int i = 0; i < Links; i++)
            {
                Vector3 off = _at[i + 1] - _at[i];
                float far = off.Length();
                if (far < 0.0001f) { _at[i + 1] += Vector3.Down * 0.001f; continue; }
                off *= 0.5f * (far - link) / far;
                _at[i] += off;
                _at[i + 1] -= off;
            }
        }
        (_at[0], _at[Links]) = (from, to);
        for (int i = 1; i < Links; i++) _at[i].Y = Mathf.Max(_at[i].Y, floor);
        for (int i = 0; i < Links; i++)
        {
            float far = _at[i].DistanceTo(_at[i + 1]);
            if (_line[i].Visible = far > 0.001f) _line[i].GlobalTransform = CombatFx.Along(_at[i], _at[i + 1]) * new Transform3D(Basis.FromScale(new(1f, far, 1f)), Vector3.Zero);
        }
        _noose.Scale = Vector3.One * (Caught ? ByNeck ? 0.3f : 0.62f : 1f);
        _noose.GlobalPosition = from;
        _noose.Rotation = Caught ? _a.Rotation : new(0.3f, _age * 14f, 0f);
    }
}

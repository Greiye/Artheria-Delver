using System;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Puts a sword in the right hand, and both arms where the blade is steered, over whatever the body is doing.
// Add it after StrikeArms: both write to the same HandIK, and this one should have the last word while the blade is up.
public partial class SwordArms : Node
{
    public Sword Sword { get; init; }
    public HandIK Ik { get; init; }
    public Skeleton3D Skeleton { get; init; }
    public Func<Vector3> Offset { get; init; } = () => Vector3.Zero;    // of the model from the body
    public bool Owns { get; init; }                                     // nobody else sets this HandIK
    public System.Func<bool> OffHandBusy { get; set; }                  // the host's, for something of its own in the left hand: the weapon is held in the right alone
    public bool Left { get; init; }                                     // for the left one of a pair (Sword.Left)
    [Export] public float FreeArm { get; set; } = 0.7f;                 // how far the empty hand of a one-handed weapon is taken out for balance, 0..1

    public Node3D Mesh { get; private set; }
    public Vector3 Tip => Mesh.GlobalTransform * (Vector3.Forward * Sword.Kind.Tip);

    private readonly int[] _shoulder = new int[2];
    private Transform3D _inHand;
    private float _up;
    private SteeredWeapon _shown;
    private Node _holder;
    private SwordBody _body;
    private WeaponLine _line;
    public WeaponLine Hanging => _line;                     // the part of it that is not stiff, if it has one
    private Vector3 _hilt, _hiltSpeed, _end, _endSpeed;     // where the weapon is shown, in the body's space: it trails where it is steered
    private bool _trailing;
    private float _grip;                                    // metres along a long one from the hand that steers it to the other

    private Vector3 _sway, _swaySpeed, _was;                // the slow swing of its end, body space
    private float _loose, _breath;
    private const float SpringRate = 120f;                  // steps a second, at the least

    [Export] public float SwayTime { get; set; } = 3f;      // seconds a swing of it takes to die down
    [Export] public float SwayScale { get; set; } = 1f;     // 0 holds it as still as it is steered

    public SwordBody Body => _body;
    public Vector3 Sway => _sway * _loose * SwayScale;      // as shown, metres
    public Vector3 Trail { get; private set; }              // how far its end is shown from where it is steered, body space, metres

    public override void _Ready()
    {
        ProcessPriority = 2;
        Sword.Disarmed += won =>
        {
            if (won) return;
            if (Sword.Kind.Tied) Haul();
            else if (!LooseWeapon.Drops.Real) Fling();
        };
        Sword.Yanked += Haul;
    }

    // The skeleton's size is only settled once the host has run
    private void Attach()
    {
        int Bone(string ending) { for (int i = 0; i < Skeleton.GetBoneCount(); i++) if (Skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }
        (_shoulder[0], _shoulder[1]) = (Bone("LeftArm"), Bone("RightArm"));
        _holder?.QueueFree();
        _shown = Sword.Kind;
        Mesh = WeaponModels.InHand(Skeleton, _shown.Model(), Left ? "Left" : "Right");
        _holder = Mesh.GetParent();
        _line = null;
        foreach (var part in Mesh.GetChildren()) if (part is WeaponLine line) _line = line;
        _inHand = Mesh.Transform;
        _body ??= SwordBody.On(Skeleton, Ik);
    }

    // The weapon as it is shown: its hand a little behind where it is steered, its end further, and both carry on past where they stop.
    // The heavier the more. What it hits and stops is Sword.Pose still.
    private Transform3D Heavy(Transform3D pose, float dt)
    {
        float heft = Sword.Kind.Heft, length = Sword.Kind.Tip;
        Vector3 end = pose.Origin - pose.Basis.Z * length;
        if (!_trailing || dt <= 0f) (_hilt, _end, _hiltSpeed, _endSpeed, _trailing, _was, _sway, _swaySpeed, _loose, _breath) = (pose.Origin, end, Vector3.Zero, Vector3.Zero, true, end, Vector3.Zero, Vector3.Zero, 0f, 0f);
        dt = Mathf.Min(dt, 1f / 30f);
        static void Spring(ref Vector3 at, ref Vector3 speed, Vector3 to, float hertz, float most, float dt)
        {
            float w = Mathf.Tau * hertz;
            int parts = Mathf.CeilToInt(dt * SpringRate);       // one long step of a stiff spring overshoots by more than it was off, and it shakes: below 40 frames a second
            for (float step = dt / parts; parts > 0; parts--)
            {
                speed += (w * w * (to - at) - 2f * 0.5f * w * speed) * step;
                at += speed * step;
            }
            if ((at - to).Length() > most) at = to + (at - to).Normalized() * most;
        }
        Spring(ref _hilt, ref _hiltSpeed, pose.Origin, Mathf.Lerp(9f, 5f, heft), Mathf.Lerp(0.02f, 0.06f, heft), dt);
        Spring(ref _end, ref _endSpeed, end, Mathf.Lerp(7f, 3f, heft), Mathf.Lerp(0.03f, 0.3f, heft) * Mathf.Min(1f, length), dt);
        Vector3 sway = Loosely(end, heft, dt), hilt = _hilt + sway * 0.25f;
        sway += _end;
        Trail = sway - end;
        Vector3 z = hilt - sway;
        if (z.LengthSquared() < 1e-4f) return pose;
        z = z.Normalized();
        Vector3 y = pose.Basis.Y - z * pose.Basis.Y.Dot(z);
        if (y.LengthSquared() < 1e-4f) return pose;
        y = y.Normalized();
        return new Transform3D(new Basis(y.Cross(z), y, z), hilt);
    }

    // Over that quick trail, a slow one: its end is left behind by every move, and swings to and fro past where it is steered until
    // SwayTime has gone by. Nor is it ever quite still in a hand that breathes. Gone while there is a blow in it or one coming, so
    // that what is seen is what hits and stops.
    private Vector3 Loosely(Vector3 end, float heft, float dt)
    {
        float most = Mathf.Lerp(0.015f, 0.35f, Mathf.Pow(heft, 0.9f)), w = Mathf.Tau * Mathf.Lerp(1.2f, 0.7f, heft), fade = 4f / Mathf.Max(SwayTime, 0.1f);
        _sway -= (end - _was) * 0.6f * Mathf.Max(0f, 1f - _sway.Length() / most);
        _sway = _sway.LimitLength(most);
        _was = end;
        _swaySpeed += (-w * w * _sway - 2f * fade * _swaySpeed) * dt;
        _sway += _swaySpeed * dt;
        bool exact = Sword.State is not (SwordState.Ready or SwordState.Recover) || Sword.Threatened;
        _loose = Mathf.MoveToward(_loose, exact ? 0f : 1f, dt * (exact ? 14f : 3f));
        _breath += dt;
        float size = Mathf.Lerp(0.01f, 0.025f, heft);
        var breath = new Vector3(Mathf.Sin(_breath * 1.1f) * 0.8f, Mathf.Sin(_breath * 1.7f + 0.6f), 0.3f * Mathf.Sin(_breath * 0.9f)) * size;
        return (_sway + breath) * _loose * SwayScale;
    }

    // What the weapon asks of the body that holds it
    private SwordBody.Ask Behind(Transform3D pose, float weight)
    {
        var kind = Sword.Kind;
        float much = weight * (0.75f + 0.5f * kind.Heft), side = (Left ? -1f : 1f) * kind.On(pose, 0.35f).X, ahead = -pose.Origin.Z;
        var step = Sword.State switch
        {
            SwordState.WindUp => new Vector3(0f, 0f, 0.03f),
            SwordState.Swing => new Vector3(0f, -0.03f, -0.08f),
            SwordState.Recover => new Vector3(0f, -0.01f, -0.03f),
            _ => Vector3.Zero,
        };
        step.X = Mathf.Clamp(side * 0.05f, -0.04f, 0.04f);
        return new SwordBody.Ask
        {
            Twist = -Mathf.Clamp(side * (kind.Second > 0f ? 1.4f : 0.9f), -0.5f, 0.5f) * much,     // further for one held in both hands, to bring the other shoulder round
            Lean = new Vector2(Mathf.Clamp(side * 0.15f, -0.12f, 0.12f), Mathf.Clamp((ahead - 0.3f) * 0.5f + Mathf.Max(0f, 0.95f - pose.Origin.Y) * 0.3f, -0.08f, 0.3f)) * much,
            Step = Sword.Fighter.Body.GlobalBasis.Orthonormalized() * (step * much),
        };
    }

    private Vector3 Shoulder(int side) => Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_shoulder[side]).Origin;

    public override void _Process(double delta)
    {
        if (Mesh == null || _shown != Sword.Kind) Attach();
        Mesh.Visible = Sword.Drawn;
        Line((float)delta);
        _up = Mathf.MoveToward(_up, Sword.Drawn && Sword.Able && Sword.Fighter.HeldBy == null && Sword.Fighter.Floored <= 0f && Sword.Fighter.IsAlive ? 1f : 0f, (float)delta * 7f);
        if (_up <= 0f)
        {
            Mesh.Transform = _inHand;
            _line?.Drop();
            (_body.Asks[Left ? 0 : 1], _trailing, Trail, _grip) = (default, false, Vector3.Zero, 0f);
            if (Owns) Ik.Left = Ik.Right = default;
            return;
        }
        var body = Sword.Fighter.Body;
        float weight = Mathf.SmoothStep(0f, 1f, _up);
        var steered = Sword.WasPose.InterpolateWith(Sword.Pose, (float)Engine.GetPhysicsInterpolationFraction());
        var shown = Heavy(steered, (float)delta);
        _body.Asks[Left ? 0 : 1] = Behind(shown, weight);
        var blade = new Transform3D(body.GlobalBasis.Orthonormalized(), body.GlobalPosition + Offset()) * shown;
        int side = Left ? 0 : 1;
        if (Left)
        {
            // Its pose is the right hand's. Mirrored through the body, and made a turn again
            var pose = shown;
            var frame = new Transform3D(body.GlobalBasis.Orthonormalized(), body.GlobalPosition + Offset());
            Vector3 z = frame.Basis * (pose.Basis.Z * new Vector3(-1f, 1f, 1f)), y = frame.Basis * (pose.Basis.Y * new Vector3(-1f, 1f, 1f));
            blade = new Transform3D(new Basis(y.Cross(z), y, z), frame * (pose.Origin * new Vector3(-1f, 1f, 1f)));
        }

        // The wrist gives part of the way toward the blade, and the blade turns in the hand for the rest
        Vector3 way = -blade.Basis.Z, thumb = blade.Basis.Y, forearm = (blade.Origin - Shoulder(side)).Normalized();
        Vector3 aim = forearm.Slerp(way, forearm.Dot(way) < -0.98f ? 0f : 0.45f).Normalized();
        Vector3 up = thumb - aim * thumb.Dot(aim);
        up = up.LengthSquared() > 0.01f ? up.Normalized() : aim.Cross(blade.Basis.X).Normalized();
        var hand = new Basis(aim.Cross(up), up, -aim);
        var held = new HandIK.Hand { Target = blade.Origin - aim * 0.09f, Weight = weight, Aim = aim, Up = up, AimWeight = weight, Reach = 0.22f, Joint = Vector3.Down + body.GlobalBasis.X * (Left ? -0.7f : 0.7f) };
        if (Left && Sword.Readied is { } ready) Ik.Left = Throws(ready); else if (Left) Ik.Left = held; else Ik.Right = held;
        Mesh.Transform = _inHand * new Transform3D(Basis.Identity.Slerp(hand.Transposed() * blade.Basis, weight), Vector3.Zero);
        if (_line != null)
        {
            // Straight where it strikes or has to stop something, and hanging otherwise. Steered, it is led along
            bool flies = Sword.Kind.Far > 0f, strikes = flies ? Sword.Flung : Sword.State == SwordState.Swing || Sword.Threatened && Sword.Steering;
            float taut = strikes && Sword.State != SwordState.WindUp ? 1f : flies ? 0f : Sword.State == SwordState.WindUp ? 0.02f : Sword.Steering ? 0.0004f : 0f;
            _line.Drive(blade, blade.Origin + way * (flies ? Sword.Kind.Far : Sword.Kind.Tip), taut, flies && strikes, body.GlobalPosition.Y + 0.012f, (float)delta);
        }

        // The left on the end of the grip, or up the shaft of a long one, when it can get there and has nothing of its own
        if (Left || Sword.Pair is { Drawn: true } || OffHandBusy?.Invoke() == true) return;
        if (Sword.Readied is { } throws) { Ik.Left = Throws(throws); return; }
        float second = Sword.Kind.Second;
        if (second == 0f)
        {
            // Nothing for it to hold: out on its own side, against the weight of the weapon
            float across = Mathf.Clamp(shown.Origin.X, -0.3f, 0.5f);
            Vector3 out_ = new Transform3D(body.GlobalBasis.Orthonormalized(), body.GlobalPosition + Offset()) * new Vector3(-0.3f - across * 0.2f, 1.02f, -0.16f + across * 0.15f);
            float free = weight * FreeArm;
            var joint = Vector3.Down - body.GlobalBasis.X * 0.8f;
            if (Sword.Kind.Free is { } place)
                (out_, free, joint) = (new Transform3D(body.GlobalBasis.Orthonormalized(), body.GlobalPosition + Offset()) * place, weight, body.GlobalBasis.Z - body.GlobalBasis.X - Vector3.Up * 0.3f);
            if (free > 0.01f || Owns) Ik.Left = new HandIK.Hand { Target = out_, Weight = free, Joint = joint };
            return;
        }
        if (second > 0f)
        {
            // A long one is held wherever along its shaft that hand comes to it best, ahead of the other or behind, a hand's width clear of it
            Vector3 handy = Shoulder(0) + body.GlobalBasis.Orthonormalized() * new Vector3(0.05f, -0.28f, -0.3f);
            float best = (handy - blade.Origin).Dot(way);
            if (Mathf.Abs(best) < 0.22f) best = (_grip == 0f ? 1f : Mathf.Sign(_grip)) * 0.22f;
            best = Mathf.Clamp(best, -second - 0.1f, second + 0.1f);
            _grip = _grip == 0f ? best : Mathf.MoveToward(_grip, best, (float)delta * 1.6f);
            second = _grip;
        }
        Vector3 pommel = blade.Origin + way * second;
        float far = second == Sword.Kind.Second && second < 0f ? 0f : 0.1f;
        float near = weight * (1f - Mathf.SmoothStep(0.52f + far, 0.66f + far, pommel.DistanceTo(Shoulder(0))));
        if (near > 0.01f || Owns) Ik.Left = new HandIK.Hand { Target = pommel - aim * 0.09f, Weight = near, Aim = aim, Up = up, AimWeight = near, Reach = far * 2f, Joint = Vector3.Down - body.GlobalBasis.X * 0.7f };
    }

    private HandIK.Hand Throws(Vector3 place)
    {
        var body = Sword.Fighter.Body;
        _throws = _threw == Engine.GetProcessFrames() - 1 ? _throws.Lerp(place, 1f - Mathf.Exp(-16f * (float)GetProcessDeltaTime())) : place;
        _threw = Engine.GetProcessFrames();
        return new() { Target = new Transform3D(body.GlobalBasis.Orthonormalized(), body.GlobalPosition + Offset()) * _throws, Weight = 1f, Joint = Vector3.Down - body.GlobalBasis.X * 0.9f };
    }
    private Vector3 _throws;
    private ulong _threw;

    // Knocked out of the hand, it spins away
    private void Fling()
    {
        if (Mesh == null) return;
        var loose = Sword.Kind.Model();
        loose.TopLevel = true;
        var body = Sword.Fighter.Body;
        body.GetParent().AddChild(loose);
        loose.GlobalTransform = Mesh.GlobalTransform.Orthonormalized();
        Vector3 from = loose.GlobalPosition, to = body.GlobalPosition + body.GlobalBasis.X * 1.9f + body.GlobalBasis.Z * 0.6f + Vector3.Up * 0.03f;
        var tween = loose.CreateTween().SetParallel();
        tween.TweenMethod(Callable.From<float>(t => loose.GlobalPosition = from.Lerp(to, t) + Vector3.Up * 2.6f * t * (1f - t)), 0f, 1f, 0.7f);
        tween.TweenProperty(loose, "rotation", new Vector3(0f, loose.Rotation.Y + 9f, 0f), 0.7f);
        tween.Chain().TweenInterval(4f);
        tween.Chain().TweenCallback(Callable.From(loose.QueueFree));
    }
}

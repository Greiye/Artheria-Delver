using System;
using Godot;
using ParkourClasses;
using ParkourMovement;

namespace ParkourSports;

public sealed class BasketballRules
{
    public bool ManualDribble;      // off: the ball bounces by itself. On: every bounce is a press
    public bool HoopCamera = true;  // with a pad, the view keeps coming round to the hoop while the ball is in hand
}

public enum BallPlay { Free, Hold, Dribble, Shoot, Layup, Dunk, Pass, Spin, Leap }
public enum DribbleMove { None, Left, Right, Behind, Hesitate }

// Plays basketball as the video games do: dribble moves on the right stick, a shot button held and let go in time, layups and dunks near the
// ring, three passes, turbo. It only says how the body should move and which pose it is in; the host applies that (see Driven).
public sealed class BasketballKit : ClassKit
{
    public static BasketballRules Rules { get; set; } = new();

    private const string Protect = "ball_protect", Turbo = "ball_turbo", Shoot = "ball_shoot", Chest = "ball_chest_pass", Bounce = "ball_bounce_pass", Lob = "ball_lob_pass", SpinMove = "ball_spin", Push = "ball_push";

    public override ClassDefinition Definition { get; } = new("Basketball Player", 10, 1f, MoveSet.Movement, [], 100f) { Shirt = new(1f, 0.3f, 0f) };
    public override KitAction[] Actions { get; } =
    [
        new(Protect, PadSlot.LT), new(Turbo, PadSlot.RT), new(Shoot, PadSlot.X), new(Chest, PadSlot.A),
        new(Bounce, PadSlot.B), new(Lob, PadSlot.Y), new(SpinMove, PadSlot.RB), new(Push, PadSlot.LB),
    ];

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.RT => "Turbo",
        PadSlot.LT => HasBall ? "Protect the ball" : "",
        PadSlot.X => !HasBall ? "Catch and shoot" : DunkReady ? "Dunk" : LayupReady ? "Layup" : "Shoot: hold, let go",
        PadSlot.A => HasBall ? "Chest pass" : "Catch",
        PadSlot.B => HasBall ? "Bounce pass" : "",
        PadSlot.Y => HasBall ? "Lob pass" : "Rebound",
        PadSlot.RB => HasBall ? "Spin move" : "",
        PadSlot.LB => !HasBall ? "Call for the ball" : Rules.ManualDribble ? "Dribble" : "",
        _ => "",
    };

    public override PadLayer[] Sheet =>
    [
        new("With the ball", "",
        [
            (PadPart.FaceLeft, "Shoot: hold, let go in the green. Tap: pump fake. Moving near the ring: layup, with RT a dunk"),
            (PadPart.FaceBottom, "Chest pass, with RT: harder"), (PadPart.FaceRight, "Bounce pass"), (PadPart.FaceTop, "Lob pass"),
            (PadPart.RB, "Spin move"), (PadPart.LB, "Dribble, with manual dribbling: a press for every bounce"),
            (PadPart.RT, "Turbo"), (PadPart.LT, "Protect the ball"),
            (PadPart.RightStick, "Left, right: crossover. Down: behind the back. Up: hesitation"),
        ]),
        new("Without it", "",
        [
            (PadPart.LB, "Call for the ball, hold: a hard pass"), (PadPart.FaceBottom, "Catch a hard pass, in time"),
            (PadPart.FaceLeft, "Hold as it comes: catch and shoot"), (PadPart.FaceTop, "Jump for the rebound"),
            (PadPart.RT, "Turbo"), (PadPart.RightStick, "Look round"),
        ]),
    ];
    public override string SheetNote => "Only on the basketball court, which makes anyone this class until they leave it. A slow pass is caught by itself.";

    // --- what the host gives it, and hears back

    public Basketball Ball { get; init; }
    public Hoop Hoop { get; init; }
    public Passer Mate { get; init; }
    public Func<Vector3> Front { get; set; }                // the way the model faces, along the floor
    public Func<bool> UsesPad { get; set; } = () => true;   // the mouse always looks round
    public ShotHud Hud { get; private set; }
    public BallHands Hands { get; set; }                    // optional: arms and the ball between them

    // How the body is to move this frame. Null leaves it to the player
    public Vector3? Drive { get; private set; }
    public bool Airborne { get; private set; }              // Drive counts up and down as well
    public string Clip { get; private set; }
    public float ClipAt { get; private set; }
    public float Twist { get; private set; }                // radians the model is turned round itself
    public bool Squares { get; private set; }               // the body faces the hoop
    public event Action Driven;                             // those are ready

    public BallPlay Play { get; private set; }
    public DribbleMove Move { get; private set; }
    public bool HasBall => Ball != null && Ball.State == BallState.Held && Ball.Holder == Self.Body;
    public int Hand { get; private set; } = 1;              // which has the dribble: 0 left, 1 right
    public int Next => _to;                                 // and which gets it off this bounce
    public float Phase { get; private set; }                // through one bounce. Up to InHand of it the ball is in the hand
    public float Meter { get; private set; }                // seconds since the shot began
    public ShotCall? LastCall { get; private set; }
    public int Made { get; private set; }
    public int Taken { get; private set; }
    public int Points { get; private set; }
    public int Streak { get; private set; }
    public bool TurboOn { get; private set; }
    public bool Protecting { get; private set; }

    // Seconds into the clip: off the floor, the ball leaves the hand at its best, back down
    public const float JumpAt = 0.33f, IdealAt = 0.5f, JumpAir = 0.54f, TooLate = 0.74f, FakeUnder = 0.18f, SoonestOut = 0.42f;
    public const float LayupJump = 0.38f, LayupOut = 0.65f, LayupAir = 0.6f, DunkJump = 0.22f, DunkRise = 4.6f, HangFor = 0.35f;
    public const float InHand = 0.34f;
    private const float AutoCatch = 9.5f, LostAfter = 0.6f, SpinTime = 0.5f, MoveTime = 0.24f;

    private float _t, _vy, _from, _held, _waited, _moveLeft, _flick, _callHeld, _rhythm = 1f;
    private bool _left, _out, _hanging, _flicked, _bounced;
    private float? _letGo;
    private int _to = 1;
    private Vector3 _way, _slam;

    private CharacterBody3D Body => (CharacterBody3D)Self.Body;
    private Vector3 Flat => Body.Velocity with { Y = 0f };
    private Vector3 Ahead => Front?.Invoke() ?? Self.Facing;
    private Vector3 ToHoop => (Hoop.GlobalPosition - Body.GlobalPosition) with { Y = 0f };
    public float Distance => Hoop == null ? 0f : ToHoop.Length();
    private bool Closing => Distance < 1.3f || (Flat.Length() > 1.6f && Flat.Normalized().Dot(ToHoop.Normalized()) > 0.35f);
    private bool LayupReady => Hoop != null && Distance < 3.8f && Closing;
    private bool DunkReady => Hoop != null && TurboOn && Distance < 4.2f && Closing;
    private float Reach => ShotMath.Range(Self.Stats.ThrowPower);
    public float Green => ShotMath.Window(Distance, Reach);

    public override bool Performing => true;        // nobody slides or grapples here
    public override bool BlocksJump => true;
    public override bool ClaimsFlick => true;
    public override bool FacesLook => Squares || Protecting;
    public override bool TakesLook => HasBall && UsesPad();
    public override Control Overlay => Hud;
    protected override float Memory => 0.3f;
    protected internal override PadSlot? SwordOn(PadSlot verb) => null;
    public override string Status => HasBall ? Play == BallPlay.Hold ? "Ball in hand" : "Dribbling" : "Off the ball";
    public override float MoveScale => Play switch
    {
        BallPlay.Hold when Rules.ManualDribble => 0.35f,        // it was picked up: no running with it
        BallPlay.Pass => 0.5f,
        _ when Protecting => 0.55f,
        _ => (TurboOn && !Host.Sprinting && !Self.Tired ? 1.4f : 1f) * (Play == BallPlay.Dribble ? 0.92f * _rhythm : 1f),
    };

    public override void Equip()
    {
        base.Equip();
        Hud = new ShotHud { Kit = this };
        if (Hoop != null) Hoop.Swished += Swish;
        if (Ball != null) Ball.Missed += Miss;
    }

    public override void Unequip()
    {
        if (Hoop != null) Hoop.Swished -= Swish;
        if (Ball != null) Ball.Missed -= Miss;
        if (HasBall) Ball.Drop(Vector3.Zero);
        Hud.QueueFree();
        base.Unequip();
    }

    public override void Exit()
    {
        if (HasBall) Ball.Drop(Flat);
        Go(BallPlay.Free);
        Still();
        Driven?.Invoke();
    }

    private void Swish(Basketball ball)
    {
        if (ball.Score() is not { } shot || shot.By != Self.Body) return;
        (Made, Points, Streak) = (Made + 1, Points + shot.Points, Streak + 1);
        Host.Say(shot.Kind == "Dunk" ? "Slam dunk" : Hoop.Clean ? "Swish" : $"{shot.Points} points");
    }

    private void Miss(ShotInfo shot) { if (shot.By == Self.Body) Streak = 0; }

    private void Go(BallPlay play) => (Play, _t, _left, _out, _hanging, _letGo) = (play, 0f, false, false, false, null);

    private void Still() => (Drive, Airborne, Clip, ClipAt, Twist, Squares) = (null, false, null, 0f, 0f, false);

    public override void Tick(float dt, Vector3 wishDir)
    {
        if (Ball == null) return;
        Still();
        _t += dt;
        TurboOn = Held(Turbo) && wishDir != Vector3.Zero;
        if (TurboOn) Self.Spend(9f * dt);
        Protecting = Held(Protect) && HasBall && Play is BallPlay.Hold or BallPlay.Dribble;
        // Knocked out of the hands, or taken away
        if (!HasBall && Play is BallPlay.Hold or BallPlay.Dribble or BallPlay.Spin) Go(BallPlay.Free);
        switch (Play)
        {
            case BallPlay.Free: OffBall(dt); break;
            case BallPlay.Hold: Holding(wishDir); break;
            case BallPlay.Dribble: Dribbling(dt, wishDir); break;
            case BallPlay.Spin: Spinning(dt); break;
            case BallPlay.Pass: if (_t > 0.32f) Go(BallPlay.Free); break;
            case BallPlay.Shoot: Shooting(dt); break;
            case BallPlay.Layup: LayingUp(dt); break;
            case BallPlay.Dunk: Dunking(dt); break;
            case BallPlay.Leap: Leaping(dt); break;
        }
        Driven?.Invoke();
    }

    // --- without the ball

    private void OffBall(float dt)
    {
        if (TryCatch(1.1f, Body.GlobalPosition + Vector3.Up * 1.15f)) return;
        if (Held(Push)) { if ((_callHeld += dt) > 0.3f && _callHeld - dt <= 0.3f) Mate?.Call(true); }
        else { if (_callHeld is > 0f and <= 0.3f) Mate?.Call(false); _callHeld = 0f; }
        if (Pressed(Lob) && Body.IsOnFloor()) { Go(BallPlay.Leap); (_vy, _way) = (4.2f, Flat); }
    }

    private bool TryCatch(float reach, Vector3 around)
    {
        if (!Ball.FreeFor(Self.Body)) return false;
        Vector3 gap = Ball.GlobalPosition - around;
        bool low = Ball.State == BallState.Loose && (gap with { Y = 0f }).Length() < 0.95f && Ball.GlobalPosition.Y - Body.GlobalPosition.Y is > -0.2f and < 1.6f;
        if (gap.Length() > reach && !low) return false;
        // Off the chest and away: it takes a moment to go after it
        if (Ball.State == BallState.Loose && Ball.OffBody && Ball.LooseFor < 0.8f) return false;
        // Its own shot is let fall through first
        if (Ball.State == BallState.Shot && Ball.LinearVelocity.Y > 0f) return false;
        if (Ball.LinearVelocity.Length() > AutoCatch && Ball.State == BallState.Pass && !Pressed(Chest) && !Held(Shoot)) return false;
        Catch();
        return true;
    }

    private void Catch()
    {
        Ball.Take(Self.Body);
        Hands?.Begin();
        Host.Sound("seize", Ball.GlobalPosition, -8f, 1.3f);
        Forget(PadSlot.A);
        Go(BallPlay.Hold);
        if (Held(Shoot) && Body.IsOnFloor()) Begin();
    }

    // Straight up, both hands high
    private void Leaping(float dt)
    {
        (Clip, ClipAt) = ("jump_air", 0.3f);
        if (!Rise(dt, _way, 0.05f) && _t > 0.2f) { Go(HasBall ? BallPlay.Hold : BallPlay.Free); return; }
        if (!HasBall && Ball.FreeFor(Self.Body) && Ball.GlobalPosition.DistanceTo(Body.GlobalPosition + Vector3.Up * 2f) < 1.05f)
        {
            Ball.Take(Self.Body);
            Hands?.Begin();
            Host.Sound("seize", Ball.GlobalPosition, -6f, 1.2f);
            Host.Say("Rebound");
        }
    }

    // --- with it

    private void Holding(Vector3 wish)
    {
        if (Decide()) return;
        if (Protecting) return;
        if (Rules.ManualDribble ? Pressed(Push) : _t > 0.12f) StartDribble();
    }

    private void StartDribble()
    {
        Go(BallPlay.Dribble);
        (Phase, _waited, _to, _rhythm, _bounced) = (InHand, 0f, Hand, 1f, false);
    }

    // Shots, passes and the spin, from a dribble or not
    private bool Decide()
    {
        if (!Body.IsOnFloor()) return false;
        if (Pressed(Shoot)) { Begin(); return true; }
        if (Pressed(Chest)) return Throw(Chest);
        if (Pressed(Bounce)) return Throw(Bounce);
        if (Pressed(Lob)) return Throw(Lob);
        if (Pressed(SpinMove))
        {
            _way = Flat.Length() > 0.8f ? Flat.Normalized() : Ahead;
            Go(BallPlay.Spin);
            Host.Say("Spin move");
            return true;
        }
        return false;
    }

    private void Dribbling(float dt, Vector3 wish)
    {
        if (Decide()) return;
        ReadStick();
        if (_moveLeft > 0f)
        {
            _moveLeft -= dt;
            if (Move == DribbleMove.Hesitate) Drive = _way * 0.6f;
            else if (Move != DribbleMove.None) Drive = _way;
        }
        float round = Protecting ? 0.46f : TurboOn || _moveLeft > 0f ? 0.5f : 0.62f;
        bool inHand = Phase < InHand;
        float next = Phase + dt / round;
        if (inHand && next >= InHand)
        {
            // About to go down again: by itself, or when told
            if (Rules.ManualDribble)
            {
                _waited += dt;
                if (Waits(Push) && Pressed(Push)) _rhythm = _waited < 0.22f ? 1.05f : 0.88f;
                else if (_waited > LostAfter) { Host.Say($"Picked it up. {PadLayout.Name(PadSlot.LB, UsesPad())} dribbles again"); Go(BallPlay.Hold); return; }
                else next = InHand - 0.001f;
            }
            if (next >= InHand) { _waited = 0f; _bounced = false; }
        }
        if (!_bounced && next >= InHand + (1f - InHand) * 0.5f)
        {
            _bounced = true;
            Host.Sound("ball_bounce", Ball.GlobalPosition with { Y = Body.GlobalPosition.Y }, Protecting ? -7f : -3f);
        }
        if (next >= 1f) { next -= 1f; Hand = _to; if (_moveLeft <= 0f) Move = DribbleMove.None; }
        Phase = next;
    }

    // A flick, then back to the middle before the next
    private void ReadStick()
    {
        Vector2 stick = UsesPad() ? Host.LookStick : Vector2.Zero;
        if (stick.Length() < 0.35f) { _flicked = false; return; }
        if (_flicked || stick.Length() < 0.7f) return;
        _flicked = true;
        Do(Mathf.Abs(stick.X) > Mathf.Abs(stick.Y) ? stick.X < 0f ? DribbleMove.Left : DribbleMove.Right : stick.Y > 0f ? DribbleMove.Behind : DribbleMove.Hesitate);
    }

    // The ball changes hands on its next bounce, and the feet go with it
    public void Do(DribbleMove move)
    {
        if (Play != BallPlay.Dribble) return;
        Vector3 view = Host.LookFlat, right = view.Cross(Vector3.Up).Normalized();
        (Move, _moveLeft) = (move, move == DribbleMove.Hesitate ? 0.34f : MoveTime);
        if (move == DribbleMove.Hesitate) { _way = Flat; Host.Say("Hesitation"); return; }
        bool swap = move == DribbleMove.Behind;
        int to = swap ? 1 - Hand : move == DribbleMove.Left ? 0 : 1;
        _way = (move == DribbleMove.Left || (swap && to == 0) ? -right : right) * 3.8f * Host.Motor.ScaleGroundSpeed(1f) + Flat * 0.45f;
        Host.Say(swap ? "Behind the back" : to == Hand ? "In and out" : "Crossover");
        _to = to;
        // Down it goes at once
        if (Phase < InHand || Phase > 0.8f) (Phase, _waited, _bounced) = (InHand, 0f, false);
    }

    private void Spinning(float dt)
    {
        float t = _t / SpinTime;
        Twist = Mathf.SmoothStep(0f, 1f, t) * Mathf.Tau * (Hand == 1 ? 1f : -1f);
        Drive = _way * Mathf.Lerp(5f, 3.6f, t);
        if (t < 1f) return;
        Hand = 1 - Hand;
        StartDribble();
        Drive = _way * 3.6f;
    }

    private bool Throw(string how)
    {
        Vector3 from = Ball.GlobalPosition;
        bool aimed = Mate != null;
        Vector3 to = aimed ? Mate.CatchPoint + Mate.Velocity * 0.4f : Body.GlobalPosition + Ahead * 8f + Vector3.Up * 1.2f;
        Vector3 v;
        float step = 1f / Engine.PhysicsTicksPerSecond;
        if (how == Lob) v = ShotMath.Launch(from, to, Mathf.DegToRad(52f), step: step);
        else if (how == Bounce) v = PassMath.OffTheFloor(from, to, 10f, Body.GlobalPosition.Y);
        else v = PassMath.Straight(from, to, Held(Turbo) ? 15f : 11f);
        Ball.PassTo(v, Mate);
        Host.Perform("two_hand_shove", 0.32f);
        Host.Sound("swing", from, -10f, 1.2f);
        Go(BallPlay.Pass);
        return true;
    }

    // --- at the hoop

    private void Begin()
    {
        if (Hoop == null) return;
        LastCall = null;
        var kind = DunkReady ? BallPlay.Dunk : LayupReady ? BallPlay.Layup : BallPlay.Shoot;
        Go(kind);
        Hands?.Begin();
        (_way, Meter, _from) = (Flat, 0f, Distance);
        if (kind == BallPlay.Shoot) return;
        // To the near side of the ring, from in front of the board
        Vector3 off = -ToHoop;
        if (off.Dot(Hoop.Front) < 0.25f) off += Hoop.Front * (0.25f - off.Dot(Hoop.Front) + 0.3f);
        off = off.Normalized() * (kind == BallPlay.Dunk ? 0.5f : 0.8f);
        Vector3 to = Hoop.GlobalPosition + off - Body.GlobalPosition;
        _way = ((to with { Y = 0f }) / (kind == BallPlay.Dunk ? DunkJump + DunkRise / ShotMath.Gravity : LayupOut)).LimitLength(8f);
    }

    // Up and down by our own reckoning, so the pose and the jump keep step. False once back on the floor
    private bool Rise(float dt, Vector3 along, float from)
    {
        if (_t < from) { Drive = along; return true; }
        if (_left && _t > from + 0.12f && Body.IsOnFloor()) return false;
        _left = true;
        (Drive, Airborne) = (along with { Y = _vy }, true);
        _vy -= ShotMath.Gravity * dt;
        return true;
    }

    private void Shooting(float dt)
    {
        Meter = _t;
        Squares = true;
        if (_letGo == null && !Held(Shoot))
        {
            _letGo = _t;
            if (_t < FakeUnder) { Host.Say("Pump fake"); Go(BallPlay.Hold); Squares = true; return; }
        }
        (Clip, ClipAt) = ("ball_jump_shot", _t);
        if (!_left) _vy = ShotMath.Gravity * JumpAir * 0.5f;
        if (!Rise(dt, _way * Mathf.Lerp(1f, 0.55f, Mathf.Clamp(_t / JumpAt, 0f, 1f)), JumpAt)) { Go(HasBall ? BallPlay.Hold : BallPlay.Free); return; }
        if (_out) return;
        if ((_letGo ?? (_t > TooLate ? _t : null)) is not { } at || _t < SoonestOut) return;
        float offset = at - IdealAt, window = Green, off = ShotMath.Miss(offset, window, Distance, Reach);
        LetFly(off, ShotMath.Judge(offset, window), "Jump shot");
    }

    private void LayingUp(float dt)
    {
        Meter = _t;
        (Clip, ClipAt) = ("ball_layup", _t);
        if (!_left) _vy = ShotMath.Gravity * LayupAir * 0.5f;
        if (!Rise(dt, _out ? _way * 0.4f : _way, LayupJump)) { Go(HasBall ? BallPlay.Hold : BallPlay.Free); return; }
        if (!_out && _t >= LayupOut) LetFly(-Mathf.Max(0f, Distance - 1.9f) * 0.3f, Distance < 1.9f ? ShotCall.Excellent : ShotCall.Early, "Layup");
    }

    private void Dunking(float dt)
    {
        (Clip, ClipAt) = ("ball_layup", Mathf.Min(_t < DunkJump ? _t / DunkJump * 0.38f : 0.38f + (_t - DunkJump) * 0.55f, 0.65f));
        float top = DunkJump + DunkRise / ShotMath.Gravity;
        if (_hanging && _t < _held + HangFor) { (Drive, Airborne, _vy) = (Vector3.Zero, true, 0f); return; }
        if (!_left) _vy = DunkRise;
        if (!Rise(dt, _out ? Vector3.Zero : _way, DunkJump)) { Go(HasBall ? BallPlay.Hold : BallPlay.Free); return; }
        if (_out || _t < top - 0.02f) return;
        if (Distance > 0.95f) { LetFly(-(Distance - 0.95f) * 0.4f, ShotCall.Early, "Layup"); return; }      // took off too far out
        Ball.GlobalPosition = Hoop.Ring + Vector3.Up * 0.2f;
        Count("Dunk", ShotCall.Excellent, Vector3.Down * 5.5f);
        (_hanging, _held) = (true, _t);
        Host.Sound("ball_board", Hoop.Ring, 2f, 0.85f);
        Self.Spend(6f);
    }

    private void LetFly(float past, ShotCall call, string kind)
    {
        Vector3 from = Ball.GlobalPosition, to = Hoop.Ring;
        Vector3 along = ((to - from) with { Y = 0f }).Normalized();
        to += along * past;
        Count(kind, call, ShotMath.Launch(from, to, ShotMath.Angle(from, to, kind == "Layup" ? 62f : 52f), step: 1f / Engine.PhysicsTicksPerSecond));
    }

    private void Count(string kind, ShotCall call, Vector3 velocity)
    {
        _out = true;
        Taken++;
        LastCall = call;
        Ball.Shoot(velocity, new ShotInfo(Self.Body, _from, ShotMath.Points(_from), call, kind));
        Hud.Tell(kind == "Jump shot" ? ShotMath.Text(call) : kind, call);
    }
}

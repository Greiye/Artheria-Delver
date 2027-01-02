using Godot;
using ParkourClasses;
using ParkourMovement;

// An enemy with one of the player's classes: that class's shirt over red pants, its moves, and a mind to use them.
public partial class ClassEnemy : CombatDummy
{
    public string Kind { get; init; }
    public EnemyType Type => EnemyType.For(Kind);
    public bool Leader { get; init; }           // as tough as the types that are
    public EnemySquad Squad { get; init; }
    public ClassController Classes { get; private set; }
    public EnemyBrain Brain { get; private set; }
    public Vector3? RunsTo { get; set; }        // drops everything and runs there
    public RouteRunner Runner { get; set; }     // one who can climb: takes the level's route where walking doesn't get there
    public ParkourMotor Motor { get; private set; }
    public HealthKits Kits { get; private set; }

    public static readonly Color RedPants = new(0.75f, 0.04f, 0.03f);
    private const float WalkSpeed = 2.4f, RunSpeed = 5.2f, Accelerate = 12f, Turn = 9f, HopSpeed = 3.1f, OutOfWater = 5.6f;     // a hop is 0.5 m, the hands do the rest

    private static readonly System.Collections.Generic.Dictionary<string, float> Paces = new();
    private Vector3 _push, _facing;
    private readonly StepCycle _boxSteps = new();   // grounded steps while boxing
    private const float BackAfter = 20f;
    private bool _away;
    private float _stuckInMove, _jammed;
    public float Shade { get; set; }                // 0..1 darker than the class's own color, to tell them from someone else in it
    public bool Human { get; set; } = true;         // someone who can go down on their knees

    public override void _Ready()
    {
        var kit = DemoPlayer.KitNamed(Type?.Class ?? Kind);
        Shirt = kit.Definition.Shirt.Darkened(Shade);
        _facing = -GlobalBasis.Z;
        base._Ready();
        foreach (var name in new[] { "jog", "sprint", "strafe_left", "strafe_right", "walk_back", "box_stance", "karate_front_stance", "karate_back_stance", "taekwondo_bounce", "grapple_stance", "bjj_stance", "lucha_stance", "brawl_stance", "duel_stance" }) PoseClips.Loop(_anim.GetAnimation(name));

        // None of the player's buttons reach it
        PadLayout.Register(ClassController.Unused);
        StringName none = ClassController.Unused;
        AddChild(Motor = new ParkourMotor { Body = this, Agility = new ParkourAgility(), JumpAction = none, DashAction = none, SlideAction = none, FlipAction = none, FreerunAction = none, ProneAction = none, RagdollAction = none });
        Motor.UseStamina = false;
        Motor.AutoVaultSpeed = 1.5f;
        Motor.BraceAtWalls = false;     // hands on the wall, it would stand there for as long as its way led along it
        AddChild(Classes = new ClassController { Motor = Motor, Self = Combatant, Striker = Striker, Pad = new VirtualPad() });
        Classes.Use(kit);
        Type?.Shape(Combatant);
        Combatant.MaxHealth = Combatant.Health = Most;
        Classes.Performed += (clip, seconds) => OneShot(clip, 0f, 0.99f, seconds);
        Striker.Thrown += strike => { if (strike.Lands > 0f && Current == strike.Clip) OneShot(strike.Clip, strike.Lands, 0.99f, strike.Recover, 0f); };
        Motor.Refuses = (way, far) => Brain?.Crosses(way, far) == true;
        Motor.Dashed += StepAside;
        Motor.Rolled += Combatant.Smother;
        Motor.Rolled += () => OneShot(Motor.Roll == RollKind.Back ? "back_roll" : "forward_roll", 0f, 0.99f, Motor.RollDuration);
        Motor.CartwheelKicked += () => { var (clip, _, to, blend) = FlipPose.Of(Motor); OneShot(clip, Motor.FlipProgress, to, Motor.FlipDuration * (1f - Motor.FlipProgress), blend); };
        Motor.FlipStarted += _ => { var (clip, from, to, blend) = FlipPose.Of(Motor); OneShot(clip, from, to, Motor.FlipDuration, blend); };
        Combatant.WentDown += () => { Classes.StandDown(); Motor.CancelAll(); Striker.Cancel(); };
        Combatant.Died += () => { Classes.StandDown(); Motor.CancelAll(); GoLimp(); };
        Combatant.Raised += () => Motor.CancelAll();
        Motor.Collider ??= _collider;
        if (Human) _skeleton.AddChild(new ParkourRagdoll { Motor = Motor, Lifeless = true, LimbControl = false, CanGrab = false });

        // Out of sight. Practice ones come back to where they stood once they have calmed down
        Combatant.GotAway += () => { Classes.StandDown(); Motor.CancelAll(); (Visible, CollisionLayer, _down, _away) = (false, 0, BackAfter, true); };
        Combatant.Raised += () => { if (_away) (Visible, _away, _floored, GlobalPosition, Velocity) = (true, false, false, _home, Vector3.Zero); };

        var arms = new HandIK();
        _skeleton.AddChild(_bend = new SlipBody { Classes = Classes });
        _skeleton.AddChild(arms);
        _skeleton.AddChild(new HandSway { Grip = () => Combatant.Trembles, Amount = () => !(Classes.InCombat || Classes.KeepsWeaponOut) || !Combatant.IsAlive || Striker.IsBusy || Classes.Sword.IsBusy || Classes.LimbsOut ? 0f : Classes.Sword.Drawn ? 1f : Classes.Kit.Prop != KitProp.None ? 0.8f : 0f, Tired = () => 1f - Combatant.Stamina / Combatant.FullStamina });
        AddChild(new StrikeArms { Classes = Classes, Ik = arms, Skeleton = _skeleton, Slip = _bend });
        AddChild(new SwordArms { Sword = Classes.Sword, Ik = arms, Skeleton = _skeleton, Offset = () => Vector3.Down * Sunk });
        AddChild(new GloveArms { Classes = Classes, Ik = arms, Hunch = true, Offset = () => Vector3.Down * Sunk });
        AddChild(new KitProps { Classes = Classes, Skeleton = _skeleton });
        AddChild(new StaffArms { Classes = Classes, Ik = arms, Skeleton = _skeleton, Owns = true });
        LimpLimbs.On(Combatant, _skeleton);
        if (kit.UsesProps) AddChild(new PropHands { Classes = Classes, Ik = arms, Skeleton = _skeleton, Listens = false });
        AddChild(Kits = new HealthKits { Classes = Classes, Action = ClassController.Unused });
        AddChild(new KitInHand { Kits = Kits, Ik = arms, Skeleton = _skeleton });
        Brain = new EnemyBrain(Classes, Squad, GlobalPosition, _facing) { Type = Type, Kits = Kits };
        Squad.Brains.Add(Brain);
        Racket.Ears.Add(Brain);
        Motor.VaultStarted += () => OneShot(Motor.Vault switch { VaultKind.Kong => "vault_kong", VaultKind.Step => "vault_step", VaultKind.Speed => "vault_speed" + VaultSide, _ => "vault_lazy" + VaultSide }, 0f, 0.99f, Motor.VaultDuration);
        Motor.MantleStarted += () => OneShot("mantle", 0f, 0.62f, Motor.ScaleDuration(Motor.MantleBaseDuration));
    }

    protected override void LastOn(Skeleton3D skeleton) { }     // its arms aren't on yet

    public override void _ExitTree() { Squad.Brains.Remove(Brain); Racket.Ears.Remove(Brain); }

    private string VaultSide => Motor.VaultSide < 0f ? "_left" : "_right";

    protected override bool GetsUp => Squad.Tuning.GetUp;
    protected override string Thought => Squad.Tuning.ShowThoughts && Brain.Doing != "" ? $"{Kind}: {Brain.Doing}{(Brain.HasTurn ? " *" : "")}\n{(Brain.Said == "" ? "" : $"\"{Brain.Said}\"\n")}" : "";

    private float Most => Classes.Kit.Definition.Health * Squad.Tuning.Health * (Type?.Health ?? 1f);

    public static bool Ragdolls { get; set; } = true;       // the beaten drop as bodies do, not as a clip has them

    // Down the way the last blow sent them, and over backwards from it
    private void GoLimp()
    {
        if (!Ragdolls || Motor.Ragdoll == null || Combatant.HeldBy != null || Combatant.Carried || !IsInsideTree()) return;
        Vector3 way = Combatant.Blow is { } blow && blow.Direction.LengthSquared() > 0.01f ? (blow.Direction with { Y = 0f }).Normalized() : GlobalBasis.Z;
        Velocity = way * Mathf.Clamp(1.5f + (Combatant.Blow?.Knockback ?? 0f) * 0.6f, 1.5f, 5f) + Vector3.Up * 1.2f;
        Motor.StartRagdoll(Vector3.Up.Cross(way) * 2.5f);
    }

    protected virtual void Tune()
    {
        float most = Most;
        Combatant.Kneels = Human && Squad.Tuning.Kneel;
        Combatant.Tough = Squad.Tuning.Tough && (Leader || Type is { Tough: true });
        if (!Mathf.IsEqualApprox(most, Combatant.MaxHealth)) (Combatant.Health, Combatant.MaxHealth) = (Combatant.Health * most / Combatant.MaxHealth, most);
        (Combatant.Might, Combatant.BlowPace) = (Squad.Tuning.Damage, Squad.Tuning.Blows);
        (Combatant.Fearless, Combatant.Dread) = (Leader || !Human, Leader ? 0.4f : 0f);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Rise(dt);
        if (Motor.IsRagdolling && Combatant.IsAlive) Motor.CancelAll();        // brought round by something other than time
        if (_away || Motor.IsRagdolling) { if (Squad.Brains[0] == Brain) Squad.Tick(dt); if (!_away) Velocity = Vector3.Zero; return; }      // the first of them keeps time for the rest
        KeepLow(dt);
        Tune();
        if (Squad.Brains[0] == Brain) Squad.Tick(dt);
        Brain.Tick(dt);
        if (Combatant.IsAlive && Combatant.Lured > 0f && !Brain.Fighting) Brain.HeadFor(Combatant.LuredTo);
        if (Combatant.IsAlive && RunsTo is { } safety) Brain.RunFor(safety);

        if (Runner != null && OnRoute(dt)) return;

        // As the player's own: last frame's knockback out, this one's in
        Vector3 v = Velocity, wish = Brain.Wish;
        if (_push != Vector3.Zero) v -= _push.Normalized() * Mathf.Clamp(v.Dot(_push.Normalized()), 0f, _push.Length());
        Classes.AimPitch = 0f;
        Classes.Running = Brain.Run && new Vector2(v.X, v.Z).Length() > RunSpeed * 0.7f;
        Classes.StickPush = wish.Length();
        Classes.Tick(dt, wish.LimitLength());
        Cover(Combatant.IsAlive && Combatant.Stunned <= 0f && Combatant.HeldBy == null && !_floored && !IsCrawling);
        if (Combatant.Carried) { (Velocity, _push) = (Vector3.Zero, Vector3.Zero); return; }

        if (Brain.Face.LengthSquared() > 0.01f && Combatant.IsAlive && Combatant.Stunned <= 0f && Motor.FreeToAct && !Classes.Sword.Committed)
            Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-Brain.Face.X, -Brain.Face.Z), Mathf.Min((Striker.IsBusy || Classes.LimbsBusy || IsCrawling ? 0.4f : 1f) * Turn, Striker.TurnRate) * dt), 0f);
        Vector3 target = wish * (Brain.Run ? RunSpeed : WalkSpeed) * Squad.Tuning.Speed * Classes.MoveScale * Kits.MoveScale;
        // Boxer enemies take the same grounded discrete steps as the player.
        bool boxSteps = Classes.Kit is BoxerKit && Brain.Fighting && IsOnFloor() && !Brain.Run && !IsCrawling;
        if (boxSteps)
        {
            Vector3 right = (GlobalBasis.X with { Y = 0f }).Normalized(), fwd = (-GlobalBasis.Z with { Y = 0f }).Normalized();
            Vector2 local = _boxSteps.Tick(dt, new Vector2(wish.Dot(right), wish.Dot(fwd)), attacking: Striker.IsBusy || Classes.LimbsBusy);
            target = (right * local.X + fwd * local.Y) * Classes.MoveScale;
        }
        else _boxSteps.Plant();
        if (IsCrawling) target = wish.LimitLength(1f) * CrawlSpeed * (Classes.MoveScale > 0f ? 1f : 0f) * (Striker.IsBusy ? CombatControls.RootScale : 1f);
        float ease = boxSteps ? 1f - Mathf.Exp(-40f * dt) : 1f - Mathf.Exp(-(IsOnFloor() || Combatant.Swims ? Accelerate * Classes.Grip : 1.5f) * dt);
        (v.X, v.Z) = (Mathf.Lerp(v.X, target.X, ease), Mathf.Lerp(v.Z, target.Z, ease));
        if (!IsOnFloor()) v.Y -= _gravity * dt;
        if (Combatant.Swims)
        {
            // Up to the surface, and out where it meets the side
            v.Y = IsOnWall() && wish != Vector3.Zero ? OutOfWater : LiquidHarm.Swim(v.Y, true, dt);
            Motor.BreakFall();
        }
        else if (IsOnFloor() && Brain.Hop && !Classes.BlocksJump) v = v with { Y = HopSpeed } + wish.Normalized() * 1.5f;
        // A push still takes it over an edge or into lava, its own feet and blows don't
        if (IsOnFloor() && !Combatant.Swims && !Combatant.Carried && !_onHead) v = Brain.Heed(Edges.Keep(Combatant, v + Combatant.Lunge)) - Combatant.Lunge;
        v += _push = Combatant.Push;

        Motor.FaceView = true;
        Motor.AutoVault = Brain.Crossing && !Striker.IsBusy;
        var step = Motor.Step(delta, v, IsOnFloor() ? wish : Vector3.Zero);
        if (step.TookOver) _push = Vector3.Zero;
        else
        {
            // Nor does a step aside or a roll
            bool moved = IsOnFloor() && !_onHead && !Motor.FreeToAct && !Combatant.Carried;
            Vector3 own = step.Velocity - _push;
            Velocity = moved ? Edges.Keep(Combatant, own) + _push : step.Velocity;
            Vector3 stood = GlobalPosition, meant = Velocity * dt;
            bool footed = IsOnFloor() && !_onHead && !Combatant.Carried && !Combatant.Swims && (Combatant.Push - Combatant.Lunge).LengthSquared() < 0.25f;
            MoveAndSlide();
            if (footed) HoldGround(stood, meant);
            // Beside something solid the floor can jam the capsule: every way counts as blocked, up too. A hair's breadth higher it is free
            _jammed = step.Velocity.LengthSquared() > 0.25f && GetRealVelocity() == Vector3.Zero ? _jammed + dt : 0f;
            if (_jammed > 0.1f) GlobalPosition += Vector3.Up * 0.002f;
            Prop.RunInto(this, step.Velocity); SlideOffHeads();
        }
        // It can't work its way out of a ledge or a bar it happened to catch
        _stuckInMove = Motor.FreeToAct ? 0f : _stuckInMove + dt;
        if (_stuckInMove > 1.5f) Motor.CancelAll();
        Tread((Velocity with { Y = 0f }).Length() * dt);
        if (GlobalPosition.Y < -20f) { GlobalPosition = _home; Velocity = Vector3.Zero; Motor.CancelAll(); }
    }

    // Somebody standing in the same place is moved out of the way by the physics, over an edge too: that much is taken back
    private void HoldGround(Vector3 stood, Vector3 meant)
    {
        Vector3 shoved = (GlobalPosition - stood - meant) with { Y = 0f };
        if (shoved.LengthSquared() < 0.0001f) return;
        if (!Edges.Floor(Combatant, GlobalPosition + shoved.Normalized() * 0.45f) && Edges.Floor(Combatant, stood)) GlobalPosition = stood;
    }

    // Where one with a route is trying to get to. Null: nowhere
    protected virtual Vector3? Goal => Brain.Foe?.Body is { } foe ? foe.GlobalPosition : null;
    private Vector3? _goal;

    private bool OnRoute(float dt)
    {
        bool up = Combatant.IsAlive && Combatant.Stunned <= 0f && Combatant.HeldBy == null && !Combatant.Carried && !_floored && !IsCrawling;
        if (Runner.On != null && (!Combatant.IsAlive || Combatant.HeldBy != null || Combatant.Carried || _floored)) Runner.LetGo();
        // In mid-air is no place to go to: the last one that was
        if (Goal is { } goal) { if (_goal == null || (Brain.Foe?.Body ?? Squad.Leader?.Body) is not CharacterBody3D body || body.IsOnFloor()) _goal = goal; } else _goal = null;
        if (_goal is not { } there) { if (Runner.On == null) return false; there = GlobalPosition; }
        bool was = Runner.On != null;
        if (!Runner.Tick(dt, there, up && IsOnFloor() && !Striker.IsBusy))
        {
            if (Runner.Next is { } next) Brain.RunFor(next);
            return false;
        }
        if (!was) Motor.CancelAll();
        (Velocity, _push) = (Vector3.Zero, Vector3.Zero);
        Rotation = new(0f, Mathf.LerpAngle(Rotation.Y, Mathf.Atan2(-Runner.Heading.X, -Runner.Heading.Z), 1f - Mathf.Exp(-12f * dt)), 0f);
        Classes.Tick(dt, Vector3.Zero);
        return true;
    }

    // Come down on someone after a leap, it would stand there
    private bool _onHead;
    private void SlideOffHeads()
    {
        _onHead = false;
        for (int i = 0; i < GetSlideCollisionCount(); i++)
        {
            using var hit = GetSlideCollision(i);
            if (hit.GetNormal().Y < 0.5f || hit.GetCollider() is not CharacterBody3D under) continue;
            _onHead = true;
            Vector3 off = (GlobalPosition - under.GlobalPosition) with { Y = 0f };
            off = off.LengthSquared() > 0.001f ? off.Normalized() : GlobalBasis.X with { Y = 0f };
            // Off to a side with floor, if there is one
            foreach (float turn in new[] { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f })
                if (off.Rotated(Vector3.Up, Mathf.DegToRad(turn)) is var way && Edges.Floor(Combatant, under.GlobalPosition + way * 1.1f)) { off = way; break; }
            Velocity = off * 4f;
        }
    }

    protected override void Swing(Strike strike)
    {
        float time = strike.WindUp + strike.Recover;
        if (strike.Whole && Motor.IsFlipping) return;      // the flip is the blow
        if (OwnClip(strike)) return;
        if (strike.Both) OneShot("two_hand_shove", 0f, 0.99f, time);
    }

    private void StepAside()
    {
        Vector3 way = GlobalBasis.Inverse() * Motor.DashDirection;
        float time = Mathf.Max(Motor.StepDuration * 1.1f, 0.32f);
        if (Classes.Kit.StepClip == "") return;
        if (Classes.Kit.StepClip is { } own) OneShot(own + (way.X < 0f ? "_left" : "_right"), 0f, 0.99f, time * 1.2f);
        else if (way.Z > 0.75f) OneShot("dodge_back", 0.08f, 0.72f, time);
        else OneShot(way.X < 0f ? "side_step_left" : "side_step_right", 0f, 0.99f, time);
    }

    protected override Transform3D Moved(Transform3D body) => FlipPose.Turned(Motor, body);

    protected override bool Gait(Vector3 velocity)
    {
        if (IsCrawling) return false;
        if (Runner?.On is { } link)
        {
            if (Runner.OverTop) OneShot("ledge_climb", 0f, 2.6f, RouteRunner.Pull);
            else if (link.Move == RouteMove.Climb) Play("wall_climb", 1.2f, 0.12f);
            else Play("jump_air", 1f, 0.12f);
            return true;
        }
        velocity.Y = 0f;
        float speed = velocity.Length() / Size;     // longer legs take fewer steps
        if (Motor.IsProne) Play("prone_aim");
        else if (!IsOnFloor()) Play("jump_air");
        else if (Classes.KitHasButtons && Classes.Kit.StandsIn is { } stance && (speed < 0.25f || stance.Walks)) { Play(stance.Clip, stance.Rate); if (!_anim.IsPlaying() || stance.At > 0f && Mathf.Abs(stance.At - (float)_anim.CurrentAnimationPosition) is > 0.08f and < 0.92f) _anim.Seek(stance.At); }
        else if (speed < 0.25f) Play(Classes.InCombat || Classes.KeepsWeaponOut ? "guard" : "idle");
        else
        {
            Vector3 way = GlobalBasis.Inverse() * velocity.Normalized();
            string clip = Mathf.Abs(way.X) > 0.75f ? way.X < 0f ? "strafe_left" : "strafe_right" : way.Z > 0f ? "walk_back" : speed > 4.4f ? "sprint" : speed > 2.6f ? "jog" : "walk";
            Play(clip, clip.StartsWith("strafe") ? Mathf.Max(speed / 1.6f, 0.4f) : speed / Pace(clip));
        }
        return true;
    }

    private float Pace(string clip)
    {
        if (!Paces.TryGetValue(clip, out float pace)) Paces[clip] = pace = Mathf.Max(0.5f, Mathf.Abs(PoseClips.GaitSpeed(_anim, _skeleton, clip, clip == "walk_back" ? -1f : 1f)) * (1.8f / 2.79f));
        return pace;
    }
}

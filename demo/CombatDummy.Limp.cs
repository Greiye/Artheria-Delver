using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Limp while still alive: thrown about, nailed up, roped or slipping. Nobody is at home until nothing holds the body and it has come to rest; then
// they get up. Hitting something hard hurts, and so does being hit by someone flying past.
public partial class CombatDummy
{
    public const float HurtFrom = 7f, HurtPer = 4f, KnockAgain = 0.35f;     // m/s lost in one knock, health for each above that, seconds until the next counts
    public const float Bowls = 5.5f, BowlHurts = 8f, RestsFor = 0.7f;       // m/s at which a body takes others off their feet, what that costs them, seconds lying still

    public static event Action<CombatDummy, float> Slammed;                 // hit something, at this speed

    public HashSet<object> Holders { get; } = new();                        // what has hold of the body
    public bool IsLimp => LimpMotor is { IsRagdolling: true, Ragdoll.IsActive: true };
    public ParkourRagdoll Doll => IsLimp ? LimpMotor.Ragdoll : null;
    public float LimpFor { get; private set; }
    public float SinceLimp { get; private set; } = 100f;

    private ParkourMotor _limpMotor;
    protected virtual ParkourMotor LimpMotor => _limpMotor;
    private float _stillFor, _knockWait;
    private PhysicsShapeQueryParameters3D _near;

    // None of the player's buttons reach it
    protected ParkourMotor NewMotor()
    {
        PadLayout.Register(ClassController.Unused);
        StringName none = ClassController.Unused;
        return new ParkourMotor { Body = this, Agility = new ParkourAgility(), JumpAction = none, DashAction = none, SlideAction = none, FlipAction = none, FreerunAction = none, ProneAction = none, RagdollAction = none };
    }

    protected static ParkourRagdoll NewDoll(ParkourMotor motor) => new() { Motor = motor, Lifeless = true, LimbControl = false, CanGrab = false };

    // False when this one can't: not a person, or in somebody's grip. Limp already, it gets the speed on top
    public bool GoLimp(Vector3 velocity, Vector3 spin = default)
    {
        if (IsLimp) { Doll.Shove(velocity); _stillFor = 0f; return true; }
        if (!IsInsideTree() || Combatant.HeldBy != null || Combatant.Carried) return false;
        if (LimpMotor == null)
        {
            AddChild(_limpMotor = NewMotor());
            _limpMotor.Collider = _collider;
            _skeleton.AddChild(NewDoll(_limpMotor));
        }
        var motor = LimpMotor;
        if (motor.Ragdoll == null) return false;
        motor.CancelAll();
        Striker.Cancel();
        if (Combatant.IsAlive) LetGoOfAll();
        Velocity = velocity;
        motor.StartRagdoll(spin);
        if (!IsLimp) return false;
        motor.Ragdoll.FeelsKnocks = true;
        motor.Ragdoll.Impact -= Knocked;
        motor.Ragdoll.Impact += Knocked;
        (LimpFor, _stillFor, _knockWait) = (0f, 0f, 0.1f);
        Holders.Clear();
        return true;
    }

    protected virtual void LetGoOfAll() { if (Sword != null) { Sword.Cancel(); Sword.Drawn = false; } }

    // True for as long as the body is nobody's to move
    protected bool TickLimp(float dt)
    {
        if (!IsLimp) { SinceLimp += dt; return false; }
        SinceLimp = 0f;
        var doll = Doll;
        LimpFor += dt;
        _knockWait -= dt;
        Velocity = Vector3.Zero;
        if (Combatant.IsAlive) { Combatant.Stunned = Mathf.Max(Combatant.Stunned, 0.2f); Combatant.Guarding = false; }
        Combatant.Tick(dt);
        if (!IsLimp) return true;       // the fire or a wound was the end of them, and that ended this
        Bowl(doll);
        if (doll.Center.Y < -20f) { EndLimp(false); GlobalPosition = _home; return true; }
        bool ground = doll.OnGround(out Vector3 floor);
        _stillFor = Holders.Count == 0 && ground && doll.Speed < 0.8f ? _stillFor + dt : 0f;
        if (!Combatant.IsAlive || (_stillFor < RestsFor && !(Holders.Count == 0 && ground && LimpFor > 15f))) return true;
        var (facing, onFront) = doll.Lying();
        (GlobalPosition, Rotation) = (floor + Vector3.Up * 0.02f, new Vector3(0f, Mathf.Atan2(-facing.X, -facing.Z), 0f));
        EndLimp(true);
        (_floored, _onFront, Combatant.FaceDown, Combatant.Floored) = (true, onFront, onFront, 0.35f);
        if (onFront) OneShot("fall_front", 3.84f, 3.85f, 0.05f, 0f); else OneShot("fall_back", 0.55f, 0.56f, 0.05f, 0f);
        return true;
    }

    protected void EndLimp(bool ease)
    {
        Holders.Clear();
        if (ease) Doll?.EaseOut();
        LimpMotor?.CancelAll();
    }

    private void Knocked(string part, float speed)
    {
        if (_knockWait > 0f || speed < HurtFrom || part is not ("Hips" or "Chest" or "Head") || Doll?.Limb(part) is not { } body) return;
        // A yank on a rope is a change of speed as well: only what is up against something counts
        _near ??= new PhysicsShapeQueryParameters3D { Shape = new SphereShape3D { Radius = 0.35f }, CollisionMask = 3 };
        _near.Transform = new Transform3D(Basis.Identity, body.GlobalPosition);
        if (GetWorld3D().DirectSpaceState.IntersectShape(_near, 1).Count == 0) return;
        _knockWait = KnockAgain;
        Slammed?.Invoke(this, speed);
        if (Combatant.IsAlive) Combatant.Suffer((speed - HurtFrom) * HurtPer + 3f, part == "Head" ? [BodyZone.Head] : null);
    }

    private void Bowl(ParkourRagdoll doll)
    {
        if (doll.Speed < Bowls) return;
        Vector3 way = doll.Limb("Hips").LinearVelocity;
        for (int i = 0; i < Combatant.All.Count; i++)
        {
            var other = Combatant.All[i];
            if (other == Combatant || other.Team != Combatant.Team || !other.IsAlive || other.Body is not CombatDummy { IsLimp: false } pin || (Area.Middle(other) - doll.Center) is var gap && (gap.Length() > 0.95f || gap.Dot(way) < 0f)) continue;
            if (!pin.GoLimp(way * 0.6f + Vector3.Up * 1.5f, Vector3.Up.Cross(way.Normalized()) * 3f)) continue;
            doll.Shove(way * -0.35f);
            other.Suffer(BowlHurts);
            Slammed?.Invoke(pin, doll.Speed);
            return;
        }
    }
}

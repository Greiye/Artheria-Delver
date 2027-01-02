using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Timed shoulder push (weapons away or out): press push as you reach an opponent and both hands shove them off. Sprinting into
// them alone does nothing — the input must be timed (a short buffer lets a press just before contact land). It costs stamina,
// and until the arms are back up the shover is exposed, so a blow that lands in that time hurts more. A whiff still recovers.
public partial class Shover : Node
{
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float Reach { get; set; } = 1.6f;          // gap between the bodies, metres
    [Export] public float MinSpeed { get; set; } = 2.2f;
    [Export] public float Duration { get; set; } = 0.6f;
    [Export] public float Knockback { get; set; } = 10f;
    [Export] public float Cost { get; set; } = 22f;             // of the fighter's stamina, out of 100
    [Export] public float RunnerCost { get; set; } = 0.12f;     // of the motor's, out of 1
    [Export] public float BalanceCost { get; set; } = 15f;      // of the fighter's balance, out of 100. All costs double when out of breath
    [Export] public float ObjectCost { get; set; } = 0.0005f;   // of the motor's stamina, for each kg m/s given to an object
    [Export] public float ObjectBalance { get; set; } = 0.05f;  // and of balance
    [Export] public float ExposedTime { get; set; } = 1.2f;

    public ParkourMotor Motor { get; set; }
    public ClassController Classes { get; set; }

    public Combatant Target { get; private set; }
    public bool IsShoving => _time < Duration;
    public float Progress => Mathf.Clamp(_time / Duration, 0f, 1f);
    public float MoveScale => IsShoving ? 0.3f : 1f;

    public event Action<Combatant> Shoved;

    public const string PushAction = "dash";   // timed dash into them = shoulder push, weapons away; sprint contact alone never pushes
    private const float Contact = 0.3f;     // the arms are straight after this share of it
    private const float Buffer = 0.25f;     // press this early and the push still lands on contact; earlier is a whiff
    private float _time = 10f, _cooldown, _buffer;
    private bool _landed, _strong;

    private float Hard => Motor.IsWinded ? 2f : 1f;

    // Something heavy was pushed along by walking into it
    public void Pushed(float push)
    {
        if (push <= 0f || Classes.Self.Endless) return;
        float hard = Hard;
        Motor.Tire(push * ObjectCost * hard);
        Classes.Self.Unbalance(push * ObjectBalance * hard, 0f);
    }

    // Called by the host every physics frame, before the motor's step. velocity: how the body is moving
    public void Tick(float dt, Vector3 velocity, Vector3 wishDir)
    {
        _cooldown -= dt;
        var self = Classes.Self;
        if (IsShoving)
        {
            _time += dt;
            // The dash that starts the push takes FreeToAct away (IsDashing/IsLunging are not
            // free), so allow those here as the start below does, or the push cancels itself
            // the frame after it begins and never lands.
            if ((!Motor.FreeToAct && !Motor.IsDashing && !Motor.IsLunging) || self.Stunned > 0f || (Target != null && (!IsInstanceValid(Target) || !Target.IsAlive))) { _time = 10f; return; }
            if (_landed || Target == null || Progress < Contact) return;   // whiff: arms out, recovery only
            _landed = true;
            bool strong = self.Spend(Cost) && _strong;
            float hard = Hard;
            Motor.Tire(RunnerCost * hard);
            if (!self.Endless) self.Unbalance(BalanceCost * hard, 0f);
            self.Exposed = ExposedTime;
            Vector3 way = (Target.Body.GlobalPosition - self.Body.GlobalPosition) with { Y = 0f };
            Target.Take(new HitInfo { Source = self, Direction = way.Normalized(), Damage = 2f, Knockback = strong ? Knockback : Knockback * 0.35f, Stun = strong ? 0.6f : 0f, Unblockable = true });
            Shoved?.Invoke(Target);
            return;
        }
        // No automatic push: contact and sprinting alone never shove. Only a timed press does.
        if (Classes is { Shares: true, InCombat: true } or { OnlyTrained: true, Trained: false }) _buffer = 0f;      // nor does any button, in a fight (ClassController.Shared.cs), or for those without a dash
        else if (Input.IsActionJustPressed(ButtonMap.Id(PushAction))) _buffer = Buffer;
        else _buffer -= dt;
        if (!Enabled || _cooldown > 0f || (!Motor.FreeToAct && !Motor.IsDashing && !Motor.IsLunging) || !self.Body.IsOnFloor() || !self.IsAlive || self.Stunned > 0f || self.HeldBy != null) return;
        if (_buffer <= 0f) return;
        Vector3 flat = velocity with { Y = 0f };
        Vector3 facing = wishDir.LengthSquared() > 0.01f ? wishDir.Normalized()
            : flat.LengthSquared() > 0.01f ? flat.Normalized() : -self.Body.GlobalTransform.Basis.Z with { Y = 0f };
        foreach (var foe in Classes.Foes(3.5f))
        {
            Vector3 to = (foe.Body.GlobalPosition - self.Body.GlobalPosition) with { Y = 0f };
            if (to.Length() > self.Radius + foe.Radius + Reach || to.Normalized().Dot(facing) < 0.6f) continue;
            (Target, _time, _landed, _cooldown, _buffer) = (foe, 0f, false, Duration + 0.35f, 0f);
            _strong = flat.Length() >= MinSpeed;   // sprinting in makes a timed push land harder; it never pushes by itself
            return;
        }
        if (_buffer <= dt)   // pressed, nobody in reach as the buffer runs out: whiff with recovery
            (Target, _time, _landed, _cooldown, _buffer) = (null, 0f, true, Duration + 0.35f, 0f);
    }
}

using System;
using Godot;

namespace ParkourMovement;

public partial class ParkourMotor
{
    [ExportGroup("Locomotion actions")]
    [Export] public StringName PrimeStanceAction { get; set; } = "prime_stance";
    [Export] public StringName FlowAction { get; set; } = "flow";
    [Export] public StringName SpinModifierAction { get; set; } = "spin_modifier";
    [Export] public StringName RollAction { get; set; } = "roll";
    [Export] public StringName PrecisionModeAction { get; set; } = "precision_mode";
    [Export] public float VaultPrimeLeadTime { get; set; } = 0.15f;
    [Export] public float PlyoChargeStartTime { get; set; } = 0.25f;
    [Export] public float PlyoMaxChargeTime { get; set; } = 1.2f;
    [Export] public float PlyoForwardImpulse { get; set; } = 2f;
    [Export] public float FlowTapDuration { get; set; } = 0.2f;
    [Export] public float FlowBufferMultiplier { get; set; } = 1.35f;
    [Export] public float FlowLandingFrictionScale { get; set; } = 0.75f;
    [Export] public float RollBufferWindow { get; set; } = 0.12f;
    [Export] public float PrecisionMoveSpeed { get; set; } = 1.5f;
    [Export] public float AirSpinRate { get; set; } = 3.2f;

    private readonly LocomotionInputState _locomotionInput = new();

    public bool PrimeStanceEnabled { get; set; } = true;
    public bool FlowEnabled { get; set; } = true;
    public bool SpinModifierEnabled { get; set; } = true;
    public bool PrecisionModeEnabled { get; set; } = true;
    public bool IsVaultPrimed => _locomotionInput.IsVaultPrimed;
    public bool IsPlyoCharging => _locomotionInput.IsPlyoCharging;
    public float PlyoChargeFactor => _locomotionInput.ChargeFactor;
    public bool IsFlowActive => _locomotionInput.IsFlowActive;
    public bool SpinModifierHeld => _locomotionInput.SpinModifierHeld;
    public bool IsRollBuffered => _locomotionInput.IsRollBuffered;
    public bool PrecisionModeActive { get; private set; }
    public Vector2 AirSpinInput { get; set; }
    public Vector2 AirSpinRotation { get; private set; }
    public float InputBufferMultiplier => IsFlowActive ? FlowBufferMultiplier : 1f;
    public float LandingBlendOutFrictionScale => IsFlowActive ? FlowLandingFrictionScale : 1f;

    public event Action<float> PlyoReleased;
    public event Action<bool> FlowChanged;
    public event Action<bool> PrecisionModeChanged;
    public event Action FacingRecenterRequested;

    private void ClampPrecisionSpeed(ref StepResult result)
    {
        if (!PrecisionModeActive || result.TookOver || !Body.IsOnFloor() || !(FreeToAct || IsBalancing)) return;

        Vector3 horizontal = new(result.Velocity.X, 0f, result.Velocity.Z);
        float speed = horizontal.Length();
        float limit = Mathf.Max(0f, PrecisionMoveSpeed);
        if (speed > limit)
            result.Velocity = horizontal * (limit / speed) + Vector3.Up * result.Velocity.Y;
    }

    private void UpdateLocomotionInputs(float delta)
    {
        bool flowAvailable = FlowEnabled && InputMap.HasAction(FlowAction);
        bool flowHeld = flowAvailable && Input.IsActionPressed(FlowAction);
        bool wasFlowing = IsFlowActive;
        bool spinHeld = SpinModifierEnabled && InputMap.HasAction(SpinModifierAction) && Input.IsActionPressed(SpinModifierAction);
        bool recenterChord = flowHeld && spinHeld;
        _locomotionInput.Update(
            delta,
            PrimeStanceEnabled && Body.IsOnFloor() && !InMove,
            PrimeStanceEnabled && InputMap.HasAction(PrimeStanceAction) && Input.IsActionPressed(PrimeStanceAction),
            flowHeld,
            flowAvailable && Input.IsActionJustPressed(FlowAction),
            spinHeld,
            recenterChord,
            VaultPrimeLeadTime,
            PlyoChargeStartTime,
            PlyoMaxChargeTime,
            FlowTapDuration);

        if (InputMap.HasAction(RollAction) && Input.IsActionJustPressed(RollAction))
            _locomotionInput.BufferRoll(RollBufferWindow * InputBufferMultiplier);
        if (PrecisionModeEnabled && InputMap.HasAction(PrecisionModeAction) && Input.IsActionJustPressed(PrecisionModeAction))
        {
            PrecisionModeActive = !PrecisionModeActive;
            PrecisionModeChanged?.Invoke(PrecisionModeActive);
        }
        else if (!PrecisionModeEnabled && PrecisionModeActive)
        {
            PrecisionModeActive = false;
            PrecisionModeChanged?.Invoke(false);
        }
        if (wasFlowing != IsFlowActive) FlowChanged?.Invoke(IsFlowActive);
        if (_locomotionInput.RecenterReleased) FacingRecenterRequested?.Invoke();
    }

    private void StepAirSpin(float delta)
    {
        if (ManualPower) { StepManualSpin(delta); return; }
        if (Body.IsOnFloor())
        {
            AirSpinRotation = Vector2.Zero;
            return;
        }

        AirSpinRotation += AirSpinInput * (AirSpinRate * delta);
    }

    private bool TryReleasePlyo(ref StepResult result, Vector3 velocity, Vector3 wishDir)
    {
        if (!_locomotionInput.TryConsumePlyoRelease(out float charge)) return false;
        if (!Body.IsOnFloor() || InMove) return false;

        Vector3 forward = Flat(wishDir).Normalized();
        result.Velocity = velocity;
        result.Velocity.Y = 0f;
        result.PlyoJump = true;
        result.PlyoChargeScale = 0.5f + charge * charge;
        result.PlyoForwardImpulse = forward * PlyoForwardImpulse * charge * charge;
        if (ManualPower) PowerJump(charge, velocity, wishDir, ref result);
        result.JumpConsumed = true;
        _wasOnFloor = false;
        _lastFallSpeed = 0f;
        PlyoReleased?.Invoke(charge);
        return true;
    }

    private void ResetLocomotionInputs()
    {
        bool wasFlowing = IsFlowActive;
        _locomotionInput.Reset();
        AirSpinInput = AirSpinRotation = Vector2.Zero;
        if (wasFlowing) FlowChanged?.Invoke(false);
    }
}

internal sealed class LocomotionInputState
{
    private float _primeHoldTime;
    private float _flowRemaining;
    private float _releasedCharge;
    private float _rollBufferRemaining;
    private bool _primeWasHeld;
    private bool _wasCharging;
    private bool _recenterChordHeld;
    private bool _plyoReleasePending;

    public bool IsVaultPrimed { get; private set; }
    public bool IsPlyoCharging { get; private set; }
    public float ChargeFactor { get; private set; }
    public bool IsFlowActive { get; private set; }
    public bool SpinModifierHeld { get; private set; }
    public bool IsRollBuffered => _rollBufferRemaining > 0f;
    public bool RecenterReleased { get; private set; }

    public void Update(
        float delta,
        bool canPrime,
        bool primeHeld,
        bool flowHeld,
        bool flowPressed,
        bool spinHeld,
        bool recenterChordHeld,
        float vaultPrimeLeadTime,
        float chargeStartTime,
        float maxChargeTime,
        float flowTapDuration)
    {
        float dt = Mathf.Max(0f, delta);
        _rollBufferRemaining = Mathf.Max(0f, _rollBufferRemaining - dt);
        RecenterReleased = _recenterChordHeld && !recenterChordHeld;
        _recenterChordHeld = recenterChordHeld;
        _flowRemaining = Mathf.Max(0f, _flowRemaining - dt);
        if (flowPressed) _flowRemaining = Mathf.Max(_flowRemaining, Mathf.Max(0f, flowTapDuration));
        IsFlowActive = flowHeld || _flowRemaining > 0f;
        SpinModifierHeld = spinHeld;

        if (_primeWasHeld && !primeHeld && _wasCharging && canPrime)
        {
            _releasedCharge = ChargeFactor;
            _plyoReleasePending = true;
        }

        if (!canPrime)
        {
            ClearPrime();
            return;
        }

        if (!primeHeld)
        {
            ClearPrime();
            return;
        }

        _primeHoldTime = _primeWasHeld ? _primeHoldTime + dt : dt;
        _primeWasHeld = true;
        float lead = Mathf.Max(0f, vaultPrimeLeadTime);
        float start = Mathf.Max(lead, chargeStartTime);
        float maximum = Mathf.Max(start, maxChargeTime);
        IsPlyoCharging = _primeHoldTime >= start;
        IsVaultPrimed = _primeHoldTime >= lead && !IsPlyoCharging;
        ChargeFactor = Mathf.Clamp(_primeHoldTime / maximum, 0f, 1f);
        _wasCharging = IsPlyoCharging;
    }

    public bool TryConsumePlyoRelease(out float charge)
    {
        charge = _releasedCharge;
        if (!_plyoReleasePending) return false;
        _plyoReleasePending = false;
        _releasedCharge = 0f;
        return true;
    }

    public void BufferRoll(float seconds) => _rollBufferRemaining = Mathf.Max(_rollBufferRemaining, Mathf.Max(0f, seconds));

    public bool TryConsumeRoll()
    {
        if (!IsRollBuffered) return false;
        _rollBufferRemaining = 0f;
        return true;
    }

    public void Reset()
    {
        ClearPrime();
        _flowRemaining = 0f;
        _rollBufferRemaining = 0f;
        IsFlowActive = false;
        SpinModifierHeld = false;
        RecenterReleased = false;
        _recenterChordHeld = false;
        _plyoReleasePending = false;
        _releasedCharge = 0f;
    }

    private void ClearPrime()
    {
        _primeHoldTime = 0f;
        _primeWasHeld = false;
        _wasCharging = false;
        IsVaultPrimed = false;
        IsPlyoCharging = false;
        ChargeFactor = 0f;
    }
}

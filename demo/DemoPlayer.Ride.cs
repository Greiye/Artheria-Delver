using System;
using Godot;
using ParkourMovement;
using Rideables;
using SteamPower;

// On a horse, in a boat, on a bench, or with a book open: the usual controls stand aside. The class, the weapons and the way of moving
// stay as they were, so there is nothing to put back afterwards.
public partial class DemoPlayer
{
    public IRideable Ride { get; private set; }
    public event Action<IRideable> Mounted, Dismounted;

    // Standing with a book: the world goes on, and so does a ferry under the feet
    public bool Reading
    {
        get => _reading;
        set
        {
            if (_reading == value || (value && !CanRead)) return;
            _reading = value;
            StepAside(value);
            WipClip = value ? "read_book" : null;
        }
    }
    public bool CanRead => Ride == null && IsOnFloor() && Classes.Self.IsAlive && Motor.FreeToAct && !Motor.IsRagdolling && !Classes.InCombat;

    public string RideNote { get; private set; } = "";          // why getting off didn't work
    private const float SitsAbove = 0.87f;                      // the hips over the feet, less what is under them
    private bool _reading, _justOn;
    private float? _cabYaw;
    private uint _layer, _mask;
    private Vector3 _still;

    private bool Aside => Ride != null || _reading;

    public bool GetOn(IRideable ride)
    {
        if (Aside || !Classes.Self.IsAlive || Motor.IsRagdolling || !ride.CanEnter(this)) return false;
        PropHands.PutDown();
        StepAside(true);
        (_layer, _mask) = (CollisionLayer, CollisionMask);
        CollisionMask = 0;
        CollisionLayer &= ParkourClasses.Combatant.FighterLayer;      // can still be hit
        Ride = ride;
        (_justOn, RideNote) = (true, "");
        ride.Enter(this);
        WipClip = ride.Pose;
        Sit();
        Mounted?.Invoke(ride);
        return true;
    }

    // By the button. Stays on where there is nowhere to stand
    public bool GetOff()
    {
        if (Ride == null) return false;
        if (!Ride.TryExit(out var spot)) { RideNote = "No room to get off here"; Flash(RideNote); return false; }
        Off(spot);
        return true;
    }

    // For a death, a cutscene or a trip elsewhere: off whatever the ground is like
    public void ThrowOff()
    {
        Reading = false;
        if (Ride == null) return;
        if (Ride.TryExit(out var spot)) { Off(spot); return; }
        Vector3 up = Ride.Seat.GlobalPosition + Vector3.Up * 0.15f;
        Ride.Leave();
        Off(up);
    }

    // Off a motorcycle that fell: the body goes on by itself
    public void FlungOff(Vector3 velocity)
    {
        if (Ride == null) return;
        Vector3 up = Ride.Seat.GlobalPosition + Vector3.Down * 0.6f;
        Ride.Leave();
        Off(up);
        Velocity = velocity;
        if (velocity.Length() > 3f) Motor.Tumble(Vector3.Up.Cross(velocity.Normalized()) * 5f);
    }

    private void Off(Vector3 spot)
    {
        var was = Ride;
        (Ride, _cabYaw) = (null, null);
        (CollisionLayer, CollisionMask) = (_layer, _mask);
        GlobalPosition = spot;
        Velocity = Vector3.Zero;
        (WipClip, WipVisualPose, RideNote) = (null, null, "");
        StepAside(false);
        Dismounted?.Invoke(was);
    }

    private void StepAside(bool on)
    {
        if (on)
        {
            Classes.StandDown();
            Weapons.Draw(ParkourWeapons.Weapon.None);
            Motor.CancelAll();
            (_push, IsSprinting, _sprintToggled, _promptText) = (Vector3.Zero, false, false, "");
        }
        Weapons.ProcessMode = on ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
    }

    // True when it took the frame
    private bool TickAside(float dt)
    {
        if (!Aside) return false;
        if (!Classes.Self.IsAlive || Motor.IsRagdolling || (Reading && Motor.IsFallen)) { ThrowOff(); return false; }
        Look(dt / (float)Engine.TimeScale);
        if (Ride != null) TickRide(dt); else TickReading(dt);
        UpdateHud(dt);
        return true;
    }

    private void TickReading(float dt)
    {
        InteractPrompt = "";
        Velocity = new(0f, IsOnFloor() ? 0f : Velocity.Y - _gravity * dt, 0f);
        MoveAndSlide();
        if (!IsOnFloor() && Velocity.Y < -3f) Reading = false;
        WipClipAt = 0.5f + 0.49f * Mathf.Sin(Time.GetTicksMsec() * 0.0012f);
    }

    private void TickRide(float dt)
    {
        Vector2 stick = Input.GetVector(ButtonMap.Id("left"), ButtonMap.Id("right"), ButtonMap.Id("forward"), ButtonMap.Id("backward"));
        if (Input.IsActionPressed(ButtonMap.Id("walk"))) stick = stick.LimitLength(0.45f);
        if (stick.Length() < 0.5f) _sprintToggled = false;
        bool fast = _sprintToggled || Input.IsActionPressed(ButtonMap.Id("sprint"));
        InteractPrompt = $"[{MoveList.ButtonFor(InteractAction, _usingPad)}] {(RideNote == "" ? "Get off" : RideNote)}";
        if (!_justOn && Input.IsActionJustPressed(ButtonMap.Id(InteractAction)) && GetOff()) return;
        _justOn = false;
        // In a cab one looks round with it, whatever the mouse does; a mount goes where one looks. The whistle is on the jump button
        var steam = Ride as ISteamDriven;
        if (steam != null)
        {
            steam.Engine.Whistling = Input.IsActionPressed(ButtonMap.Id("jump"));
            float yaw = ((Node3D)Ride).GlobalRotation.Y;
            if (_cabYaw is { } was && Ride is not Mount) RotateY(Mathf.AngleDifference(was, yaw));
            _cabYaw = yaw;
        }
        Ride.Drive(new(stick, fast, Rotation.Y), dt);
        if (Ride == null) return;       // thrown
        if (Ride.Going.Length() > 0.5f) RideNote = "";
        Sit();
        // Where one looks from comes round with the animal, unless one looks elsewhere
        if ((Ride is Mount { Speed: > 1f } || steam?.RoadSpeed > 1f) && Classes.LookStick.Length() < 0.15f && _usingPad)
            RotateY(Mathf.AngleDifference(Rotation.Y, Ride.Seat.GlobalRotation.Y) * (1f - Mathf.Exp(-1.2f * dt)));
        Camera.Sprinting = Ride.Going.Length() > 8f;
    }

    private void Sit()
    {
        var seat = Ride.Seat.GlobalTransform;
        GlobalPosition = seat.Origin + Vector3.Down * SitsAbove;
        Velocity = Ride.Going;
        // The model looks along +Z and is turned from the player, who looks where the camera does
        WipVisualPose = (GlobalBasis.GetRotationQuaternion().Inverse() * seat.Basis.GetRotationQuaternion() * new Quaternion(Vector3.Up, Mathf.Pi)).Normalized();
        WipClipAt = Mathf.Clamp(Ride.PoseAt, 0f, 0.99f);
    }

    // The gauges, in words
    private static void SteamHud(System.Text.StringBuilder hud, ISteamDriven steam)
    {
        var boiler = steam.Engine.Boiler;
        void Say(string name, float value, string format, string unit) { hud.Append(name); AppendNum(hud, value, format); hud.Append(unit); }
        Say("Steam ", boiler.Pressure, "0.0", " bar   ");
        Say("Water ", boiler.TankLevel * 100f, "0", "%   ");
        Say("Coal ", boiler.BunkerLevel * 100f, "0", "%   ");
        Say("", Mathf.Abs(steam.RoadSpeed) * 3.6f, "0", " km/h\n");
        hud.Append(boiler.PlugMelted ? "Boiler ran dry: fill the tank and light the fire again\n" : !boiler.Lit ? "The fire is out\n" : boiler.Level < Boiler.LowWater ? "Boiler nearly dry: fill the tank\n" : boiler.Pressure < 4f ? "Low steam: let it build up\n" : "");
    }

    private string RideButton(ParkourClasses.PadSlot slot) => (slot, Ride) switch
    {
        (ParkourClasses.PadSlot.X, not null) => "Get off",
        (ParkourClasses.PadSlot.L3, Horse) => "Gallop",
        (ParkourClasses.PadSlot.L3, ISteamDriven) => "Full steam",
        (ParkourClasses.PadSlot.Y, ISteamDriven) => "Whistle",
        _ => "",
    };
}

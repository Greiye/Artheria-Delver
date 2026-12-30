using Godot;
using ParkourMovement;
using ParkourWeapons;
using Swimming;

// In water too deep to stand in: the stick swims where the camera looks, jump goes up, crouch goes down, sprint kicks hard and roll
// (dash on keys) darts aside. At the surface jump is the old one, so that the way out over an edge is the motor's own, for any agility.
public partial class DemoPlayer
{
    public Breath Air { get; } = new();
    public bool IsSwimming { get; private set; }            // moved by the water, not by the motor
    public UnderwaterView Under { get; private set; }

    private const float Rolls = 7f;                         // how fast the body turns to where it goes
    private const float Coast = 0.4f;                       // m/s: slower than this one treads water
    private readonly SwimMotion _swim = new();
    private SwimSounds _wetSounds;
    private GpuParticles3D _bubbles;
    private Quaternion _swimPose;
    private float _stroke, _drowned, _out, _breathOut, _wet;
    private bool _drying;
    private string _swimClip;

    // True when it has moved the body this step
    private bool Swim(float dt, Vector3 v, Vector2 input)
    {
        var water = Classes.Self.Swims || Classes.Self.Wading < 1f ? WaterWatch.Under(GlobalPosition) : null;
        bool under = Classes.Self.Submerged && Classes.Self.IsAlive;
        Air.Lungs = Classes.Self.Stats.HoldTime;
        Breathe(Air.Tick(dt, under, IsSprinting && input != Vector2.Zero), under, dt);
        Weapons.Drowned = under;
        // Nobody is too clumsy to get out: the water carries them as far as the edge
        _wet = Classes.Self.Swims ? 1f : _wet - dt;
        Motor.Borne = _wet > 0f && !IsOnFloor();
        if (Motor.IsHanging && water != null && Input.IsActionPressed(ButtonMap.Id("jump"))) Motor.PullUp();
        if (water is not { Dive: true } here || !Classes.Self.Swims || !Classes.Self.IsAlive || Ragdolled || !Motor.TryStand() || !Motor.FreeToAct)
        {
            // A bob over the surface doesn't end it: that would show a jump
            if (IsSwimming || _drying) Dry(dt);
            return false;
        }
        float feet = here.Surface - GlobalPosition.Y;
        bool up = Input.IsActionPressed(ButtonMap.Id("jump")), down = !Classes.InCombat && Input.IsActionPressed(Motor.SlideAction);
        if (!IsSwimming)
        {
            if (Under == null)
            {
                AddChild(Under = new UnderwaterView { Air = () => Air.Left, Dulled = [AudioBuses.Movement, AudioBuses.Fight, AudioBuses.Music, AudioBuses.Ambience] });
                AddChild(_wetSounds = new SwimSounds { Bus = AudioBuses.Movement });
                AddChild(_bubbles = UnderwaterView.Bubbles(14, 1.6f, 0.035f, 0.08f));
            }
            if (!_drying) { _swimPose = Upright(-GlobalBasis.Z); if (v.Y < -3f) _wetSounds.Splash(-v.Y); }
            (IsSwimming, _drying) = (true, false);
        }
        Motor.BreakFall();
        if (up && feet < SwimMotion.Float + 0.15f) { Show(dt, v, feet, here.Flow); return false; }

        // Level with the stick at the surface, else where one looks
        Basis look = GlobalBasis * new Basis(Vector3.Right, Camera.Pitch);
        Vector3 wish = (look * new Vector3(input.X, 0f, input.Y)).LimitLength();
        if (up) wish.Y = 1f; else if (down) wish.Y = -1f;
        if (!Classes.InCombat && (Input.IsActionJustPressed(ButtonMap.Id("roll")) || (!_usingPad && Input.IsActionJustPressed(ButtonMap.Id("dash")))))      // roll has no key
        {
            Vector3 way = GlobalBasis * (input == Vector2.Zero || input.Y < -0.7f ? Vector3.Back : new Vector3(input.X, 0f, Mathf.Max(input.Y, 0f)));
            if (_swim.TryDart(way)) { Air.Spend(SwimMotion.DartBreath); _wetSounds.Dart(); _breathOut = 0f; }
        }
        float fit = Motor.Row.MoveSpeed * Classes.MoveScale / Mathf.Max(Classes.Self.Wading, 0.01f);
        v = _swim.Step(v, wish, feet, IsSprinting, fit, here.Flow, dt);
        Velocity = v + (_push = Classes.Self.Push);
        MoveAndSlide();
        Show(dt, v - here.Flow, feet, here.Flow);
        return true;
    }

    private bool Ragdolled => Motor.IsRagdolling || Classes.Self.HeldBy != null;

    // The body lies along the way it goes, and stands up to tread water or to fight
    private void Show(float dt, Vector3 v, float feet, Vector3 flow)
    {
        bool fights = Classes.InCombat && (Classes.Striker.IsBusy || Classes.Self.Guarding || Classes.FacesTarget) || Weapons.IsRaised;
        if (_swim.AtSurface) v.Y = 0f;
        float pace = v.Length();
        if (fights) { if (WipClip == _swimClip) (WipClip, WipVisualPose) = (null, null); _swimClip = null; _swimPose = Upright(-GlobalBasis.Z); return; }
        bool goes = pace > Coast && !_swim.IsDarting;
        string clip = !goes ? "swim_idle" : IsSprinting ? "swim_under" : "swim";
        Vector3 along = goes ? v.Normalized() : _swim.IsDarting ? -GlobalBasis.Z : _swimPose * Vector3.Forward;
        Quaternion want = goes && Mathf.Abs(along.Y) < 0.98f ? Basis.LookingAt(along, Vector3.Up).GetRotationQuaternion() : goes ? _swimPose : Upright(along);
        _swimPose = _swimPose.Slerp(want, 1f - Mathf.Exp(-Rolls * dt)).Normalized();
        if (clip != _swimClip) (_swimClip, _stroke) = (clip, 0f);
        float once = clip switch { "swim" => 1.62f, "swim_under" => 2f, _ => 4.12f }, rate = goes ? Mathf.Clamp(pace / (clip == "swim" ? SwimMotion.Stroke : SwimMotion.Kick), 0.6f, 1.6f) * (clip == "swim_under" ? 1.7f : 1f) : 1f;
        float was = _stroke;
        _stroke = (_stroke + dt * rate / once) % 1f;
        if (goes && (was < 0.5f) != (_stroke < 0.5f)) _wetSounds.Stroke(!_swim.AtSurface);
        (WipClip, WipClipAt) = (clip, _stroke);
        WipVisualPose = GlobalBasis.GetRotationQuaternion().Inverse() * _swimPose * new Quaternion(Vector3.Up, Mathf.Pi);
    }

    private static Quaternion Upright(Vector3 ahead)
    {
        ahead.Y = 0f;
        return ahead.LengthSquared() < 0.001f ? Quaternion.Identity : Basis.LookingAt(ahead.Normalized(), Vector3.Up).GetRotationQuaternion();
    }

    // Air out of the mouth now and then, and harm once there is none
    private void Breathe(float harm, bool under, float dt)
    {
        _drowned = under ? _drowned + harm : 0f;
        if (_drowned >= Breath.Drowning * 0.5f) { Classes.Self.Suffer(_drowned); (_drowned, _sinceHurt) = (0f, 0f); }
        if (_bubbles == null) return;
        _bubbles.GlobalPosition = GlobalPosition + _swimPose * new Vector3(0f, 0.75f, -0.35f) + Vector3.Up * 0.85f;
        _breathOut = (_breathOut + dt) % 3.2f;
        _bubbles.Emitting = under && !Air.IsOut && (_breathOut < 0.9f || IsSprinting);
    }

    private void Dry(float dt)
    {
        if (IsSwimming) (IsSwimming, _drying, _out) = (false, true, 0.3f);
        bool grounded = IsOnFloor() || !Motor.FreeToAct || !Classes.Self.IsAlive;
        if (!grounded && (_out -= dt) > 0f) return;
        LeaveWater();
    }

    private void LeaveWater()
    {
        if (WipClip == _swimClip) (WipClip, WipVisualPose) = (null, null);
        (IsSwimming, _drying, _swimClip) = (false, false, null);
        _swim.Reset();
        if (_bubbles != null) _bubbles.Emitting = false;
    }
}

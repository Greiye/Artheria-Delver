using System;
using Godot;
using ParkourClasses;

// Literal Trickster in the world (WIP bay only): the butterfly kick as a
// procedural flat spin — body horizontal, legs scissoring via the pose seam,
// momentum carried through into a run. Expression only, no hitbox, and a
// separate module from Sword-rider. Pure rules live in TricksterCore;
// Michael adds mocap later, replacing the procedural pose.
public partial class TricksterController : Node3D
{
    public DemoPlayer Player { get; set; }
    public Action<string> Readout { get; set; }
    public Vector3 StationStart { get; set; }

    private LiteralTricksterKit Kit => Player?.Classes?.Kit as LiteralTricksterKit;
    private TricksterCore Core => Kit?.Core;
    private Vector3 _heading = Vector3.Forward;
    private float _vy, _tumble, _landTime;
    private bool _wasOnFloor = true, _driving, _clipOwned;

    public bool Active => Kit != null;
    public bool Spinning => Core?.Spinning == true;

    public override void _Ready() => ProcessPhysicsPriority = -10;

    public void Tick(float dt, bool inBay)
    {
        if (Kit == null || !inBay)
        {
            Core?.Reset();
            _landTime = 0f;
            Release();
            ClearClip();
            return;
        }
        int agility = Player.Motor.Row.Rating;

        if (_tumble > 0f)
        {
            _tumble -= dt;
            float t = 1f - Mathf.Max(0f, _tumble) / 0.6f;
            SetClip("wip_bail", t);
            Player.WipVisualPose = new Quaternion(Vector3.Right, t * Mathf.Tau);
            _driving = true;
            Player.WipVelocity = _heading * 2f * (1f - t);
            if (_tumble <= 0f)
            {
                Player.GlobalPosition = StationStart;   // bail = tumble + reset, no injury
                Player.Velocity = Vector3.Zero;
                Release();
            }
            return;
        }

        // Launch: jump + trick modifier (RB), controller-first. Direction of
        // travel is the direction of the kick; standing, it goes where you face.
        bool modifier = Input.IsActionPressed(PadLayout.ActionOf(PadSlot.RB));
        if (!Core.Spinning && modifier && Input.IsActionJustPressed("jump") && Player.IsOnFloor())
            Launch();

        if (!Core.Spinning)
        {
            Release();
            if (_landTime > 0f)
            {
                // Absorb into the run: tail of the butterfly clip while the
                // handed-back velocity carries the player forward
                _landTime -= dt;
                SetClip("butterfly_kick", Mathf.Lerp(1f, 0.85f, Mathf.Clamp(_landTime / 0.35f, 0f, 1f)));
                if (_landTime <= 0f) ClearClip();
            }
            return;
        }

        Vector2 stick = Input.GetVector("left", "right", "forward", "backward");
        bool completed = Core.Tick(dt, agility, stick.X);
        _vy -= 9.8f * dt;

        // Procedural pose: pitch to horizontal, spin flat about the vertical,
        // limbs scissoring through the butterfly_kick clip scrubbed by phase.
        SetClip("butterfly_kick", Core.Phase);
        float flat = Core.Flatness;
        var pose = new Quaternion(Vector3.Up, -Core.SpinAngle)
                   * new Quaternion(Vector3.Right, flat * Mathf.Pi * 0.46f);
        Player.WipVisualPose = pose;
        Player.WipVisualLift = flat * 0.55f;
        Player.WipOwnsVertical = true;
        _driving = true;
            _driving = true;
        Player.WipVelocity = _heading * TricksterCore.TravelSpeed(agility) + Vector3.Up * _vy;

        bool onFloor = Player.IsOnFloor();
        if (onFloor && !_wasOnFloor && Core.Phase > 0.2f)
        {
            var quality = TricksterCore.JudgeLanding(Mathf.Abs(1f - Core.Phase));
            Readout?.Invoke(LandingText.Of(quality, "Butterfly kick"));
            Core.Reset();
            if (quality == LandingQuality.Bail) { _tumble = 0.6f; return; }
            // Clean/sketchy: momentum chains into the run — hand velocity back,
            // absorb pose plays out over the first strides.
            Player.Velocity = _heading * (quality == LandingQuality.Clean ? 5.5f : 2.5f);
            _landTime = 0.35f;
            Release();
            return;
        }
        _wasOnFloor = onFloor;
        if (completed && onFloor) { Core.Reset(); _landTime = 0.35f; Release(); }
    }

    private void Launch()
    {
        Vector3 flat = new(Player.Velocity.X, 0f, Player.Velocity.Z);
        _heading = flat.Length() > 1f ? flat.Normalized()
            : (Player.GlobalBasis * Vector3.Forward).Normalized();
        _heading.Y = 0f;
        _heading = _heading.Normalized();
        // Airtime ~0.7 s at Agility 8: vy for a symmetric arc over that span.
        _vy = 9.8f * TricksterCore.Airtime(Player.Motor.Row.Rating) * 0.5f;
        _wasOnFloor = true;
        Core.Launch();
        Readout?.Invoke("Butterfly kick…");
    }

    // Test/capture hook: same launch path, without a pad.
    public void ForceLaunch() { if (Kit != null && Player.IsOnFloor()) Launch(); }

    private void SetClip(string clip, float at)
    {
        Player.WipClip = clip;
        Player.WipClipAt = Mathf.Clamp(at, 0f, 0.99f);
        _clipOwned = true;
    }

    private void ClearClip()
    {
        if (!_clipOwned || Player == null) return;
        _clipOwned = false;
        Player.WipClip = null;
    }

    private void Release()
    {
        if (_landTime <= 0f && _tumble <= 0f) ClearClip();
        if (Player == null || !_driving) return;   // never clear the other module's drive
        _driving = false;
        Player.WipVelocity = null;
        Player.WipOwnsVertical = false;
        Player.WipVisualPose = null;
        Player.WipVisualLift = 0f;
    }
}

using System;
using Godot;
using ParkourClasses;

// Sword-rider in the world (WIP bay only): drives the player root while
// riding, animates the one normal-size sword between back slot, feet and
// ground, and reads Flick-It off the right stick. Independent module — it
// knows nothing about the trickster. The pure rules live in SwordRiderCore.
public partial class SwordRiderController : Node3D
{
    public DemoPlayer Player { get; set; }
    public Action<string> Readout { get; set; }     // clean/sketchy/bail text, no scoring
    public Vector3 StationStart { get; set; }       // bail resets here; the sword stays where it fell

    private SwordRiderKit Kit => Player?.Classes?.Kit as SwordRiderKit;
    private SwordRiderCore Core => Kit?.Core;
    private Node3D _sword;
    private float _heading, _speed, _vy, _trickTime = -1f, _bladeRoll, _tumble;
    private SwordTrick _trick;
    private bool _airborne, _driving, _clipOwned, _forcePulse;
    private float _animTime, _landTime, _forceLean, _forceLeanTime;
    private SwordTrick _landTrick;
    private Vector3 _droppedAt;
    private float _droppedYaw;

    public bool Active => Kit != null;
    public bool Riding => Core?.Riding == true;
    public string StateName => Core?.State.ToString() ?? "none";
    public float Speed => _speed;

    public override void _Ready()
    {
        ProcessPhysicsPriority = -10;   // set WipVelocity before the player moves
        _sword = BuildSword();
        AddChild(_sword);
        _sword.Visible = false;
    }

    // One normal-size magical sword, greybox: flat blade, guard, hilt, mana edge.
    // Tip is +Z (nose), hilt -Z (tail). No imported assets, nothing to license.
    private static Node3D BuildSword()
    {
        var root = new Node3D { Name = "RiderSword" };
        var steel = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.88f, 0.95f), Metallic = 0.85f, Roughness = 0.25f };
        var mana = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.35f, 0.85f, 1f), EmissionEnabled = true,
            Emission = new Color(0.2f, 0.7f, 1f), EmissionEnergyMultiplier = 2.2f,
        };
        var leather = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.22f, 0.14f), Roughness = 0.9f };
        void Part(Vector3 pos, Vector3 size, Material mat) => root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = mat }, Position = pos,
        });
        Part(new Vector3(0f, 0f, 0.22f), new Vector3(0.16f, 0.025f, 0.86f), steel);          // blade
        Part(new Vector3(0f, 0f, 0.68f), new Vector3(0.05f, 0.02f, 0.1f), steel);           // tip
        Part(new Vector3(0f, 0.016f, 0.22f), new Vector3(0.05f, 0.01f, 0.84f), mana);      // mana fuller
        Part(new Vector3(0f, 0f, -0.24f), new Vector3(0.3f, 0.035f, 0.05f), mana);          // guard
        Part(new Vector3(0f, 0f, -0.38f), new Vector3(0.045f, 0.045f, 0.24f), leather);     // hilt
        Part(new Vector3(0f, 0f, -0.53f), new Vector3(0.08f, 0.08f, 0.06f), mana);          // pommel
        return root;
    }

    public void Tick(float dt, bool inBay)
    {
        if (Kit == null || !inBay)
        {
            if (Core != null && Core.State != RiderSwordState.BackSlot) Core.ForceBackSlot();
            Release();
            ClearClip();
            _sword.Visible = false;
            return;
        }
        _sword.Visible = true;
        _animTime += dt;
        if (_forceLeanTime > 0f) _forceLeanTime -= dt;
        int agility = Player.Motor.Row.Rating;

        if (Input.IsActionJustPressed(PadLayout.ActionOf(PadSlot.Y)))
        {
            if (Core.Toggle(SwordRiderCore.DeployTime(agility)))
            {
                if (Core.State == RiderSwordState.Deploying)
                {
                    _heading = Player.Rotation.Y;
                    _speed = HorizontalSpeed();
                    Readout?.Invoke("Sword-rider: drawing from back slot");
                }
                else Readout?.Invoke("Sword-rider: sheathing to back slot");
            }
            else if (Core.State == RiderSwordState.Dropped) Readout?.Invoke("Sword is on the ground — walk over it");
        }
        if (Core.Riding && Input.IsActionJustPressed(PadLayout.ActionOf(PadSlot.B))) Bail("Bail");
        Core.Tick(dt);

        // Walk-over retrieval of a dropped sword.
        if (Core.State == RiderSwordState.Dropped
            && Player.GlobalPosition.DistanceTo(_droppedAt) < 1.1f && Player.IsOnFloor())
        {
            Core.Retrieve();
            Readout?.Invoke("Sword sheathed (back slot)");
        }

        if (_tumble > 0f)
        {
            _tumble -= dt;
            float t = 1f - Mathf.Max(0f, _tumble) / 0.6f;
            SetClip("wip_bail", t);
            Player.WipVisualPose = new Quaternion(Vector3.Right, t * Mathf.Tau);
            _driving = true;
        Player.WipVelocity = Forward() * _speed * (1f - t);
            if (_tumble <= 0f)
            {
                Player.WipVisualPose = null;
                Player.GlobalPosition = StationStart;   // bail = tumble + reset; sword stays dropped
                Player.Velocity = Vector3.Zero;
                _speed = 0f;
                Release();
            }
            PlaceSword(dt);
            return;
        }

        if (!Core.Riding && !Core.Busy)
        {
            Release();
            ClearClip();
            PlaceSword(dt);
            return;
        }

        Drive(dt, agility);
        PlaceSword(dt);
    }

    private void Drive(float dt, int agility)
    {
        Vector2 stick = Input.GetVector("left", "right", "forward", "backward");
        if (_forceLeanTime > 0f) stick.X = _forceLean;
        bool pulse = _forcePulse || Input.IsActionPressed(PadLayout.ActionOf(PadSlot.RT)) || stick.Y < -0.35f;
        float top = SwordRiderCore.TopSpeed(agility);

        if (Core.Riding)
        {
            // Carve: left stick turns, less at speed. Pulse accelerates, drag
            // settles to a cruise, pulling back brakes.
            _heading -= stick.X * dt * Mathf.Max(0.7f, 1.9f - _speed * 0.11f);
            if (pulse) _speed = Mathf.MoveToward(_speed, top, dt * 7f);
            else if (stick.Y > 0.4f) _speed = Mathf.MoveToward(_speed, 0f, dt * 9f);
            else _speed = Mathf.MoveToward(_speed, Mathf.Min(_speed, top * 0.45f), dt * 1.6f);
            // Slope pump: descending feeds speed, climbing bleeds it.
            if (Player.IsOnFloor())
                _speed = Mathf.Clamp(_speed - Player.GetFloorNormal().Dot(Forward()) * 9.8f * 0.55f * dt, 0f, top * 1.15f);

            // Flick-It: right stick up = ollie, up+corner = kickflip.
            var trick = Kit.Flick.Feed(RightStick());
            if (trick != SwordTrick.None && Player.IsOnFloor()) StartTrick(trick);
        }

        // Vertical: tricks own it, gravity otherwise (mid-air deploy lands riding).
        bool onFloor = Player.IsOnFloor();
        if (_trickTime >= 0f)
        {
            _trickTime += dt;
            if (_trick == SwordTrick.Kickflip)
                _bladeRoll = Mathf.Tau * Mathf.Min(1f, _trickTime / 0.55f);
            _vy -= 9.8f * dt;
            if (onFloor && _trickTime > 0.12f) LandTrick();
        }
        else if (!onFloor)
        {
            _vy -= 9.8f * dt;
            _airborne = true;
        }
        else
        {
            if (_airborne && Core.Riding) Readout?.Invoke(LandingText.Of(LandingQuality.Clean, "Landing"));
            _airborne = false;
            _vy = 0f;
        }

        Animate(dt, stick, pulse);
        Player.Rotation = new Vector3(0f, Mathf.LerpAngle(Player.Rotation.Y, _heading, 1f - Mathf.Exp(-10f * dt)), 0f);
        Player.WipSuppressLook = Core.Riding;   // camera auto-follows behind the heading
        Player.WipOwnsVertical = _trickTime >= 0f || !onFloor;
        _driving = true;
        Player.WipVelocity = Forward() * _speed + Vector3.Up * _vy;
        Player.WipVisualLift = Core.Riding ? SwordRiderCore.HoverHeight + 0.06f : 0f;
    }

    private void StartTrick(SwordTrick trick)
    {
        _trick = trick;
        _trickTime = 0f;
        _bladeRoll = 0f;
        _vy = trick == SwordTrick.Kickflip ? 4.6f : 4.2f;   // ollie clears a waist-high barrier
        _airborne = true;
        Readout?.Invoke(trick == SwordTrick.Kickflip ? "Kickflip…" : "Ollie…");
    }

    private void LandTrick()
    {
        float error = Mathf.Abs(Mathf.AngleDifference(_bladeRoll, 0f));
        bool caught = _trick != SwordTrick.Kickflip || _bladeRoll >= Mathf.Tau * 0.8f;
        var quality = SwordRiderCore.JudgeLanding(_trick == SwordTrick.Kickflip ? error : 0f, caught);
        Readout?.Invoke(LandingText.Of(quality, _trick.ToString()));
        _landTrick = _trick;
        _landTime = quality == LandingQuality.Bail ? 0f : 0.28f;   // absorb crouch, tail of the trick clip
        _trickTime = -1f;
        _bladeRoll = 0f;
        _vy = 0f;
        if (quality == LandingQuality.Bail) Bail("Bail");
        else if (quality == LandingQuality.Sketchy) _speed *= 0.45f;
    }

    // Test/capture hooks: same code paths as the stick, without a pad.
    public void ForceToggle()
    {
        _heading = Player.Rotation.Y;
        _speed = HorizontalSpeed();
        Core?.Toggle(SwordRiderCore.DeployTime(Player.Motor.Row.Rating));
    }
    public void ForceTrick(SwordTrick trick) { if (Core?.Riding == true && Player.IsOnFloor()) StartTrick(trick); }
    public void ForceSpeed(float speed) => _speed = speed;

    public void ForceLean(float lean, float seconds = 1.4f) { _forceLean = lean; _forceLeanTime = seconds; }
    public void ForceHeading(float yaw) { _heading = yaw; Player.Rotation = new Vector3(0f, yaw, 0f); }
    public void ForcePulse(bool on) => _forcePulse = on;

    // Animation follows the mechanic: deploy/dismiss scrubbed by the transition,
    // tricks by airtime (absorb tail after touchdown), riding loops by speed,
    // carve/pulse while those inputs are held.
    private void Animate(float dt, Vector2 stick, bool pulse)
    {
        switch (Core.State)
        {
            case RiderSwordState.Deploying: SetClip("sword_deploy", Core.Transition); return;
            case RiderSwordState.Dismissing: SetClip("sword_dismiss", Core.Transition); return;
        }
        if (_trickTime >= 0f)
        {
            float air = _trick == SwordTrick.Kickflip ? 0.94f : 0.86f;   // 2*vy/g at the pop speeds
            SetClip(_trick == SwordTrick.Kickflip ? "sword_kickflip" : "sword_ollie",
                0.1f + 0.76f * Mathf.Clamp(_trickTime / air, 0f, 1f));
            return;
        }
        if (_landTime > 0f)
        {
            _landTime -= dt;
            SetClip(_landTrick == SwordTrick.Kickflip ? "sword_kickflip" : "sword_ollie",
                Mathf.Lerp(1f, 0.86f, Mathf.Clamp(_landTime / 0.28f, 0f, 1f)));
            return;
        }
        float bob = _animTime * (0.75f + _speed * 0.09f) % 1f;
        if (pulse && Core.Riding) SetClip("sword_pulse", _animTime * 1.7f % 1f);
        else if (Core.Riding && Mathf.Abs(stick.X) > 0.35f && _speed > 1f)
            SetClip(stick.X < 0f ? "sword_carve_left" : "sword_carve_right", bob);
        else if (Core.Riding) SetClip("sword_ride", bob);
    }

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

    private void Bail(string label)
    {
        if (!Core.Riding) return;
        Core.Bail();
        _droppedAt = Player.GlobalPosition + Forward() * 1.2f;
        _droppedYaw = _heading + 0.7f;
        _tumble = 0.6f;
        _trickTime = -1f;
        _landTime = 0f;
        Readout?.Invoke($"{label}: sword down where it fell");
    }

    private void Release()
    {
        ClearClip();
        if (Player == null || !_driving) return;   // never clear the other module's drive
        _driving = false;
        Player.WipVelocity = null;
        Player.WipOwnsVertical = false;
        Player.WipSuppressLook = false;
        Player.WipVisualLift = 0f;
        if (_tumble <= 0f) Player.WipVisualPose = null;
    }

    private Vector3 Forward() => new(-Mathf.Sin(_heading), 0f, -Mathf.Cos(_heading));
    private float HorizontalSpeed() => new Vector2(Player.Velocity.X, Player.Velocity.Z).Length();

    private static Vector2 RightStick()
    {
        foreach (int pad in Input.GetConnectedJoypads())
            return new Vector2(Input.GetJoyAxis(pad, JoyAxis.RightX), Input.GetJoyAxis(pad, JoyAxis.RightY));
        return Vector2.Zero;
    }

    // Sword placement per state: diagonal on the back, arcing out/in during
    // deploy/dismiss, flat under the feet (rolling in a kickflip), or dropped.
    private void PlaceSword(float dt)
    {
        Vector3 feet = Player.GlobalPosition;
        Vector3 back = feet + Player.GlobalBasis * new Vector3(0.16f, 1.35f, 0.24f);
        var backPose = new Basis(new Quaternion(Vector3.Right, -0.9f) * new Quaternion(Vector3.Up, Player.Rotation.Y + Mathf.Pi));
        Vector3 rideAt = feet + Vector3.Up * SwordRiderCore.HoverHeight;
        var ridePose = new Basis(new Quaternion(Forward(), _bladeRoll) * new Quaternion(Vector3.Up, _heading + Mathf.Pi));

        switch (Core.State)
        {
            case RiderSwordState.BackSlot:
                _sword.GlobalTransform = new Transform3D(backPose, back);
                break;
            case RiderSwordState.Deploying:
                float t = Mathf.SmoothStep(0f, 1f, Core.Transition);
                _sword.GlobalTransform = new Transform3D(
                    backPose.Slerp(ridePose, t),
                    back.Lerp(rideAt, t) + Vector3.Up * Mathf.Sin(t * Mathf.Pi) * 0.35f);
                break;
            case RiderSwordState.Dismissing:
                float d = Mathf.SmoothStep(0f, 1f, Core.Transition);
                _sword.GlobalTransform = new Transform3D(
                    ridePose.Slerp(backPose, d),
                    rideAt.Lerp(back, d) + Vector3.Up * Mathf.Sin(d * Mathf.Pi) * 0.3f);
                break;
            case RiderSwordState.Riding:
                _sword.GlobalTransform = new Transform3D(ridePose, rideAt);
                break;
            case RiderSwordState.Dropped:
                _sword.GlobalTransform = new Transform3D(
                    new Basis(new Quaternion(Vector3.Up, _droppedYaw) * new Quaternion(Vector3.Forward, 0.12f)),
                    _droppedAt + Vector3.Up * 0.05f);
                break;
        }
    }
}

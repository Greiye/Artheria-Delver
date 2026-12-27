using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Combat controls batch (2026-12-26 defaults): mode radial (tap = last
// mode, hold 0.25 s = wheel), R2 directional attacks for every weapon
// like the sword, Fight Night boxing flicks + RB lean, soft lock-on,
// grapple throw. Controller-first, keyboard/mouse fallback same actions.
public partial class DemoPlayer
{
    private float _modeHeld = -1f;
    private ModeWheel _modeWheel;
    private Vector2 _prevStick;
    private readonly List<Vector2> _gesturePath = [];
    private float _gestureTime;
    private float _slideTime = -1f;
    private SlideQte _slideQte;
    private Label _qteLabel;
    private QteKind _qteKind;
    private float _qteTime = -1f;
    public string LastQte { get; private set; } = "";
    private float _leanHeld;
    public Vector2 HeadLean { get; private set; }
    public Combatant SoftTarget { get; private set; }
    public string LastCombatMove { get; private set; } = "";
    // Boxing Full Spectrum state (2026-12-26)
    private readonly ArmStamina _arms = new();
    private readonly CounterWindow _counter = new();
    private readonly FakePunch _fake = new();
    private bool _southpaw, _leanBonusGuard, _clinchedThisFrame;
    private float _sinceBlock = 9f;
    private Vector2 _leanStick;
    public bool Southpaw => _southpaw;
    public bool CounterOpen => _counter.Open;

    private void SetUpCombatControls()
    {
        Motor.ManualMode = true;
        EnsureAction("grapple_throw", Key.F, JoyButton.LeftShoulder);
        EnsureAction("lean_dodge", Key.Shift, JoyButton.RightShoulder);
        EnsureAction("boxing_block", Key.B, JoyButton.B);
        EnsureAction("boxing_stance", Key.T, JoyButton.DpadUp);
        EnsureAction("boxing_body", Key.C, JoyButton.LeftStick);
        EnsureAction("boxing_power", Key.V, JoyButton.RightStick);
        Classes.Self.Struck += OnBoxingStruck;
        Classes.Self.Parried += _ => _counter.OpenNow();
        Hud.GetParent().AddChild(_modeWheel = new ModeWheel());
        Hud.GetParent().AddChild(_qteLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, Visible = false });
        _qteLabel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _qteLabel.OffsetTop = 140f;
        _qteLabel.AddThemeFontSizeOverride("font_size", 30);
        Motor.SlideStarted += () => { _slideTime = 0f; _slideQte = SlideQte.None; };
        Motor.WallRunStarted += () => StartQte(QteKind.WallRunBoost);
        Motor.LedgeGrabbed += () => StartQte(QteKind.LedgeMantle);
        Motor.VaultStarted += () => { if (SoftTarget != null) StartQte(QteKind.VaultThrow); };
    }

    private static void EnsureAction(string name, Key key, JoyButton button)
    {
        if (InputMap.HasAction(name)) return;
        InputMap.AddAction(name, 0.5f);
        InputMap.ActionAddEvent(name, new InputEventKey { PhysicalKeycode = key, Device = -1 });
        InputMap.ActionAddEvent(name, new InputEventJoypadButton { ButtonIndex = button, Device = -1 });
    }

    private Vector2 RightStick => Classes.LookStick;

    private void ReadCombatControls(float dt)
    {
        bool fullSpectrumBoxer = Classes.Kit is BoxerKit && Classes.InCombat;
        if (!fullSpectrumBoxer) ReadModeRadial(dt);
        SoftTarget = SoftLock.Pick(Classes.Self);
        bool r2 = Input.IsActionPressed("attack");
        // Soft lock: face nearest foe in cone while R2 held / attacking.
        if ((r2 || Classes.Striker.IsBusy) && SoftTarget != null)
        {
            Vector3 to = (SoftTarget.Body.GlobalPosition - GlobalPosition) with { Y = 0f };
            if (to.LengthSquared() > 0.01f)
                Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-to.X, -to.Z), 10f * dt), 0f);
        }
        if (!fullSpectrumBoxer) ReadDirectional(r2);
        _clinchedThisFrame = false;
        ReadBoxing(dt);
        if (!fullSpectrumBoxer) ReadGesture(dt, r2);
        ReadSlideQte(dt);
        ReadParkourQte(dt);
        ReadGrapple();
        _prevStick = RightStick;
    }

    private void ReadModeRadial(float dt)
    {
        bool pressed = InputMap.HasAction(Motor.FreerunAction) && Input.IsActionPressed(Motor.FreerunAction);
        bool open = CombatControls.RadialTick(ref _modeHeld, pressed, dt, out bool tapped);
        if (open && !_modeWheel.IsOpen) _modeWheel.Open(Motor.Mode);
        if (_modeWheel.IsOpen)
        {
            _modeWheel.Point(RightStick);
            if (!pressed)
            {
                if (_modeWheel.Picked != Motor.Mode)
                {
                    Motor.Mode = _modeWheel.Picked;
                    Flash($"Mode: {Motor.Mode}");
                }
                _modeWheel.Close();
            }
        }
        else if (tapped)
        {
            Motor.NextMode();
            Flash($"Mode: {Motor.Mode}");
        }
    }

    // R2 held + stick direction, every weapon like the sword. Flick the
    // stick to swing from that side; plain taps fall through to ParkourWeapons.Attack()
    // (preserving swing timers, sounds, decals, and familiarity).
    private void ReadDirectional(bool r2)
    {
        if (!r2) return;
        Vector2 stick = RightStick;
        bool flick = _prevStick.Length() < 0.4f && stick.Length() >= CombatControls.FlickThreshold;
        bool tap = Input.IsActionJustPressed("attack");
        if (!flick && !tap) return;
        var dir = CombatControls.Directional(stick);
        if (Classes.Sword.Drawn)
        {
            Classes.Sword.Steering = true;
            Classes.Sword.Steer = new Vector2(stick.X, -stick.Y);
            if (Classes.Sword.Swing()) LastCombatMove = $"Sword {dir}";
            return;
        }
        if (!flick) return;
        Weapon w = Weapons.Current;
        if (Classes.Striker.IsBusy) return;
        Classes.Striker.Begin(CombatControls.DirectionalStrike(w, dir));
        LastCombatMove = $"{w} {dir}";
        Flash(LastCombatMove);
    }

    private void OnBoxingStruck(HitInfo hit, HitResult result, float damage)
    {
        if (Classes.Kit is not BoxerKit) return;
        if (result == HitResult.Evaded) { _counter.OpenNow(); Flash("Counter!"); return; }
        // Leaning into it hurts more.
        if (result == HitResult.Hit && damage > 0f && !_leanBonusGuard
            && BoxingFullSpectrum.LeanDamageMult(_leanStick, hit.Direction.X < 0f) > 1f)
        {
            _leanBonusGuard = true;
            Classes.Self.Suffer(damage * (BoxingFullSpectrum.LeanIntoMult - 1f));
            _leanBonusGuard = false;
            Flash("Leaned into it!");
        }
    }

    private static bool TriggerHeld(JoyAxis axis, string action)
        => Input.IsActionPressed(action) || Input.GetJoyAxis(0, axis) > 0.4f;

    // Full Spectrum boxing: right stick is a clock (angle = punch, side =
    // hand), LT/body + RT/power modifiers, hold RB lean + left stick
    // upper body (feet planted, head hitbox moves), tap block = parry,
    // hold = weak/directional guard, counter window, per-arm stamina,
    // stepping punches, fakes, clinch/push-away, stance switch.
    private void ReadBoxing(float dt)
    {
        bool lean = Input.IsActionPressed("lean_dodge");
        _leanHeld = lean ? _leanHeld + dt : 0f;
        Vector2 move = Input.GetVector("left", "right", "forward", "backward");
        HeadLean = lean ? CombatControls.Lean(move) : Vector2.Zero;
        _leanStick = lean ? move.LimitLength(1f) : Vector2.Zero;
        Classes.HostLean = lean && Classes.Kit is BoxerKit
            ? BoxingFullSpectrum.LeanFromStick(move) : default;
        _counter.Tick(dt); _fake.Tick(dt);
        _arms.Tick(dt, Classes.InCombat);
        if (Classes.Kit is not BoxerKit boxer) return;
        boxer.FullSpectrumHost = true;

        if (Input.IsActionJustPressed("boxing_stance"))
        { _southpaw = !_southpaw; Flash(_southpaw ? "Southpaw" : "Orthodox"); }

        // Guard: tap = parry window, hold = weak/directional by stick.
        _sinceBlock = Input.IsActionJustPressed("boxing_block") ? 0f : _sinceBlock + dt;
        var guard = BoxingFullSpectrum.Guard(_sinceBlock, Input.IsActionPressed("boxing_block"), RightStick);
        if (guard == BoxingFullSpectrum.GuardKind.Parry) Classes.Self.Parrying = CombatControls.ParryWindow;
        Classes.Self.Guarding = guard is BoxingFullSpectrum.GuardKind.Weak or BoxingFullSpectrum.GuardKind.Directional;
        if (Classes.Self.Guarding) Classes.Self.Leak = BoxingFullSpectrum.GuardLeak(guard);

        // Fake: block tap inside the fake window cancels the punch, foes bite.
        if (_fake.Active && Input.IsActionJustPressed("boxing_block") && Classes.Striker.IsBusy)
        {
            _fake.Cancel(); Classes.Striker.Cancel();
            SoftTarget?.Fool(0.7f); _counter.OpenNow();
            LastCombatMove = "Fake " + _fake.Kind; Flash(LastCombatMove); return;
        }

        // Clinch / push-away on grapple button at close range.
        if (Input.IsActionJustPressed("grapple_throw") && SoftTarget != null)
        {
            float dist = (SoftTarget.Body.GlobalPosition - GlobalPosition).Length();
            if (BoxingFullSpectrum.CanClinch(dist))
            {
                bool push = move.Y > 0.4f;   // stick back = push away
                var (back, speed) = BoxingFullSpectrum.ClinchBreak(push);
                SoftTarget.Shove(Classes.Self.Facing, speed);
                Classes.Self.Stamina = Mathf.Min(Classes.Self.FullStamina, Classes.Self.Stamina + back);
                LastCombatMove = push ? "Push away" : "Clinch"; Flash(LastCombatMove); _clinchedThisFrame = true; return;
            }
        }

        var (punch, left) = BoxingFullSpectrum.ClockFlick(_prevStick, RightStick, _southpaw);
        if (punch == PunchKind.None || Classes.Striker.IsBusy) return;
        bool body = TriggerHeld(JoyAxis.TriggerLeft, "boxing_body") || _leanStick.Y < -0.55f;
        bool power = TriggerHeld(JoyAxis.TriggerRight, "boxing_power");
        float range = BoxingFullSpectrum.Table(punch).Range;
        float distTo = SoftTarget == null ? 99f : (SoftTarget.Body.GlobalPosition - GlobalPosition).Length();
        bool stepping = BoxingFullSpectrum.IsStepping(distTo, range, -move.Y * 3f);
        bool missed = distTo > range + (stepping ? 0.7f : 0.15f);
        var mods = new BoxingFullSpectrum.Mods(body, power, _counter.Open,
            BoxingFullSpectrum.LeanLoad(_leanStick, left), stepping);
        float cost = BoxingFullSpectrum.StaminaCost(punch, mods, missed);
        if (!_arms.Spend(left, cost) || !Classes.Self.Spend(cost * 0.5f)) { Flash("Arm tired"); return; }
        if (mods.Counter) _counter.Consume();
        var strike = BoxingFullSpectrum.StrikeFor(punch, left, mods);
        if (_arms.Tired(left)) strike = strike with { WindUp = strike.WindUp * _arms.SpeedMult(left) };
        if (stepping) Velocity += Classes.Self.Facing * 2.2f;
        Classes.Striker.Begin(strike);
        _fake.Start(punch);
        LastCombatMove = $"{(mods.Counter ? "Counter " : "")}{(power ? "Power " : "")}{(body ? "Body " : "")}{(left ? "L " : "R ")}{punch}";
        Flash(LastCombatMove);
    }

    // Crimson basic: grapple simple throw, no wall slam yet.
    private void ReadGrapple()
    {
        if (_clinchedThisFrame || !Input.IsActionJustPressed("grapple_throw") || SoftTarget == null) return;
        Vector3 to = SoftTarget.Body.GlobalPosition - GlobalPosition;
        if ((to with { Y = 0f }).Length() > 1.8f) return;
        if (!Classes.Self.Spend(12f)) return;
        SoftTarget.Floored = Mathf.Max(SoftTarget.Floored, 1.1f);
        SoftTarget.Stunned = Mathf.Max(SoftTarget.Stunned, 0.8f);
        LastCombatMove = "Grapple throw";
        Flash(LastCombatMove);
    }

    // Full-spectrum gesture sampling (docs/full-spectrum-control.md):
    // path while R2 held or taekwondo stance; classify on deadzone return.
    private void ReadGesture(float dt, bool r2)
    {
        bool active = r2 || Classes.Kit is TaekwondoKit;
        Vector2 stick = RightStick;
        if (!active) { _gesturePath.Clear(); return; }
        if (stick.Length() > Gesture.Deadzone)
        {
            _gesturePath.Add(stick);
            _gestureTime += dt;
            if (_gestureTime < Gesture.MaxGestureTime) return;
        }
        if (_gesturePath.Count < 2) { _gesturePath.Clear(); _gestureTime = 0f; return; }
        var (kind, power, height) = Gesture.Classify(_gesturePath, Mathf.Max(_gestureTime, 0.05f));
        _gesturePath.Clear(); _gestureTime = 0f;
        if (kind == GestureKind.None || Classes.Striker.IsBusy) return;
        if (Classes.Kit is TaekwondoKit)
        {
            var kick = Gesture.KickFor(kind);
            if (kick == KickKind.None) return;
            if (!Classes.Self.Spend(8f)) { Flash("No stamina"); return; }
            Classes.Striker.Begin(Gesture.KickStrike(kick, power, height));
            LastCombatMove = kick + " kick";
        }
        else if (Weapons.Current != Weapon.None && !Classes.Sword.Drawn)
        {
            Classes.Striker.Begin(Gesture.FullSpectrum(Weapons.Current, kind, power, height));
            LastCombatMove = $"{Weapons.Current} {kind}";
        }
        else return;
        Flash(LastCombatMove);
    }

    // Slide QTE: window prompt, A roll / B run / miss slow.
    private void ReadSlideQte(float dt)
    {
        if (_slideTime < 0f) { _qteLabel.Visible = false; return; }
        _slideTime += dt;
        bool inWindow = SlideQteRules.InWindow(_slideTime);
        _qteLabel.Visible = inWindow && _slideQte == SlideQte.None;
        const string prompt = "[Jump] Roll    [Dash] Run";
        if (_qteLabel.Visible && _qteLabel.Text != prompt) _qteLabel.Text = prompt;
        if (_slideQte == SlideQte.None)
            _slideQte = SlideQteRules.Judge(_slideTime,
                Input.IsActionJustPressed("jump"), Input.IsActionJustPressed("dash"));
        if (_slideTime <= SlideQteRules.WindowEnd && Motor.IsSliding) return;
        if (_slideQte == SlideQte.None && _slideTime < SlideQteRules.WindowStart)
        {
            _slideTime = -1f;
            _qteLabel.Visible = false;
            return;
        }
        var result = _slideQte == SlideQte.None ? SlideQte.Miss : _slideQte;
        float keep = SlideQteRules.MomentumKeep(result);
        Velocity = new Vector3(Velocity.X * keep, Velocity.Y, Velocity.Z * keep);
        LastCombatMove = "Slide " + result;
        Flash(LastCombatMove);
        _slideTime = -1f;
        _qteLabel.Visible = false;
    }

    private void StartQte(QteKind kind) { _qteKind = kind; _qteTime = 0f; }

    // QTE parkour set: wall-run boost, ledge mantle/drop, vault throw,
    // fall roll, grapple release, slide rise strike (slide window + attack).
    private void ReadParkourQte(float dt)
    {
        if (_qteTime < 0f)
        {
            if (!IsOnFloor() && Velocity.Y < -6f) StartQte(QteKind.FallRoll);
            else return;
        }
        _qteTime += dt;
        var (a, b) = QteRules.Window(_qteKind);
        bool inWindow = _qteTime >= a && _qteTime <= b;
        if (_slideTime < 0f)
        {
            _qteLabel.Visible = inWindow;
            string prompt = QteRules.Prompt(_qteKind);
            if (inWindow && _qteLabel.Text != prompt) _qteLabel.Text = prompt;
        }
        bool pressed = _qteKind switch
        {
            QteKind.LedgeDrop => Input.IsActionJustPressed("slide"),
            QteKind.VaultThrow => Input.IsActionJustPressed("grapple_throw"),
            QteKind.FallRoll => Input.IsActionJustPressed("slide"),
            _ => Input.IsActionJustPressed("jump"),
        };
        var result = QteRules.Judge(_qteKind, _qteTime, pressed);
        if (result is QteResult.Perfect or QteResult.Good)
        {
            float m = QteRules.Momentum(result);
            Velocity = new Vector3(Velocity.X * m, _qteKind == QteKind.WallRunBoost ? Mathf.Max(Velocity.Y, 3.5f) : Velocity.Y, Velocity.Z * m);
            if (_qteKind == QteKind.VaultThrow && SoftTarget != null)
            {
                SoftTarget.Floored = Mathf.Max(SoftTarget.Floored, 1.0f);
                SoftTarget.Stunned = Mathf.Max(SoftTarget.Stunned, 0.7f);
            }
            LastQte = $"{_qteKind} {result}";
            Flash(LastQte);
            _qteTime = -1f; _qteLabel.Visible = false;
        }
        else if (result == QteResult.Miss || _qteTime > b + 0.3f)
        {
            LastQte = $"{_qteKind} Miss";
            _qteTime = -1f; _qteLabel.Visible = false;
        }
    }
}

// Movement-mode radial: Default / Parkour / Free-running.
public partial class ModeWheel : Control
{
    private static readonly string[] Names = ["Default", "Parkour", "Free-running"];
    public bool IsOpen { get; private set; }
    public int Index { get; private set; }
    public LocomotionMode Picked => (LocomotionMode)Index;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    public void Open(LocomotionMode now) { Index = (int)now; IsOpen = Visible = true; QueueRedraw(); }
    public void Close() => IsOpen = Visible = false;
    public void Point(Vector2 stick)
    {
        int i = CombatControls.RadialIndex(stick, Names.Length, Index);
        if (i != Index) { Index = i; QueueRedraw(); }
    }

    public override void _Draw()
    {
        Vector2 middle = Size * 0.5f;
        float each = Mathf.Tau / Names.Length;
        for (int i = 0; i < Names.Length; i++)
        {
            float at = i * each - Mathf.Pi * 0.5f, half = each * 0.5f - 0.03f;
            var color = i == Index ? new Color(0.35f, 0.75f, 1f, 0.85f) : new Color(0.05f, 0.07f, 0.1f, 0.72f);
            DrawArc(middle, 105f, at - half, at + half, 32, color, 90f, true);
            DrawString(ThemeDB.FallbackFont, middle + Vector2.FromAngle(at) * 105f + new Vector2(-60f, 5f),
                Names[i], HorizontalAlignment.Center, 120f, 16, i == Index ? Colors.Black : Colors.White);
        }
    }
}

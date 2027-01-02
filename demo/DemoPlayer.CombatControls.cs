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
    // Boxer revision state: head control, grounded steps, flick sidestep.
    private readonly HeadControl _head = new();
    private readonly PunchGesture _gesture = new();
    private readonly GuardControl _guardCtl = new();
    private float _lbHeld = -1f;
    private bool _lbStanceDone, _ltWasHeld;
    public GuardHeight? GuardHeightNow { get; private set; }
    private Label _stanceLabel;
    private readonly StepCycle _steps = new();
    private readonly FlickSidestep _flick = new();
    private float _clinchTime;
    private readonly List<(MeshInstance3D Mesh, float Left)> _flashes = [];
    public HeadControl Head => _head;
    public bool BoxerStepping { get; private set; }       // grounded steps own the root velocity
    public Vector3 BoxerStepVelocity { get; private set; }
    public bool Southpaw => _southpaw;
    public bool CounterOpen => _counter.Open;

    private void SetUpCombatControls()
    {
        Motor.ManualMode = true;
        EnsureAction("grapple_throw", Key.F, JoyButton.LeftShoulder);
        EnsureAction("lean_dodge", Key.Shift, JoyButton.RightShoulder);
        // No face-button block (Michael, 2026-12-26): LT is the one
        // guard. Keyboard B stays as the fake-cancel key only.
        if (!InputMap.HasAction(ButtonMap.Id("boxing_block")))
        {
            InputMap.AddAction("boxing_block", 0.5f);
            InputMap.ActionAddEvent("boxing_block", new InputEventKey { PhysicalKeycode = Key.B, Device = -1 });
        }
        if (!InputMap.HasAction(ButtonMap.Id("boxing_stance")))      // on the pad it is LB held; D-pad up changes the layout
        {
            InputMap.AddAction("boxing_stance", 0.5f);
            InputMap.ActionAddEvent("boxing_stance", new InputEventKey { PhysicalKeycode = Key.T, Device = -1 });
        }
        // Power is RT / V. R3 is the lock toggle alone; body shots come
        // from head control, not a modifier button.
        if (!InputMap.HasAction(ButtonMap.Id("boxing_power")))
        {
            InputMap.AddAction("boxing_power", 0.5f);
            InputMap.ActionAddEvent("boxing_power", new InputEventKey { PhysicalKeycode = Key.V, Device = -1 });
        }
        if (!InputMap.HasAction(ButtonMap.Id("boxing_guard")))
        {
            InputMap.AddAction("boxing_guard", 0.5f);
            InputMap.ActionAddEvent("boxing_guard", new InputEventKey { PhysicalKeycode = Key.G, Device = -1 });
        }
        Classes.Striker.Landed += OnBoxingLanded;
        _stanceLabel = new Label { Visible = false };
        _stanceLabel.AddThemeFontSizeOverride("font_size", 22);
        _stanceLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _stanceLabel.AddThemeConstantOverride("outline_size", 6);
        Hud.GetParent().AddChild(_stanceLabel);
        _stanceLabel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, 24);
        _stanceLabel.GrowVertical = Control.GrowDirection.Begin;
        Classes.Self.Struck += OnBoxingStruck;
        Classes.Self.Parried += _ => _counter.OpenNow();
        foreach (var limb in new[] { Classes.Limb, Classes.OffLimb })
            limb.Met += (kind, mine, _) => { if (!mine && kind == BladeMeeting.Parry) { _counter.OpenNow(); Flash("Parry!"); } else if (kind == BladeMeeting.Block) Flash(mine ? "Blocked" : "Guard"); };
        Hud.GetParent().AddChild(_modeWheel = new ModeWheel());
        Hud.GetParent().AddChild(_qteLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center, Visible = false });
        _qteLabel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _qteLabel.OffsetTop = 140f;
        _qteLabel.AddThemeFontSizeOverride("font_size", 30);
        Motor.SlideStarted += () => { _slideTime = 0f; _slideQte = SlideQte.None; };
        Motor.RollJudged += press => Flash(press switch { ParkourMotor.RollPress.Perfect => "Perfect roll", ParkourMotor.RollPress.Good => "Good roll", ParkourMotor.RollPress.Early => "Too early to roll", _ => "No roll" });
        Motor.WallRunStarted += () => StartQte(QteKind.WallRunBoost);
        Motor.LedgeGrabbed += () => StartQte(QteKind.LedgeMantle);
        Motor.VaultStarted += () => { if (SoftTarget != null) StartQte(QteKind.VaultThrow); };
    }

    private static void EnsureAction(string name, Key key, JoyButton button)
    {
        if (InputMap.HasAction(ButtonMap.Id(name))) return;
        InputMap.AddAction(name, 0.5f);
        InputMap.ActionAddEvent(name, new InputEventKey { PhysicalKeycode = key, Device = -1 });
        InputMap.ActionAddEvent(name, new InputEventJoypadButton { ButtonIndex = button, Device = -1 });
    }

    private Vector2 RightStick => Classes.LookStick;

    private void ReadCombatControls(float dt)
    {
        bool shared = (Classes.Fighting || Classes.Shares) && Classes.InCombat, fullSpectrumBoxer = Classes.Kit is BoxerKit && Classes.InCombat && !shared;     // in the fighting layout the right stick only looks
        if (!fullSpectrumBoxer) ReadModeRadial(dt);
        if (Classes.Kit is ParkourSports.BasketballKit) { ReadBoxing(dt); return; }     // the triggers and the stick are for the ball
        if (InTown) ReadBoxing(dt);       // puts its own signs away
        if (InTown || Classes.Kit is { NonCombat: true } || LineHasRight || (LineHasLeft && Input.IsActionPressed(ButtonMap.Id(RopePullAction))))       // no foe is ever picked out, faced or struck
        {
            SoftTarget = null;
            ReadSlideQte(dt);
            ReadParkourQte(dt);
            _prevStick = RightStick;
            return;
        }
        SoftTarget = Classes.Kit is BoxerKit && !shared ? Classes.Target : SoftLock.Pick(Classes.Self);
        bool r2 = Input.IsActionPressed(ButtonMap.Id("attack")) && !(Motor.PrimeStanceEnabled && Input.IsActionPressed(Motor.PrimeStanceAction));
        // Soft lock: face nearest foe in cone while R2 held / attacking.
        if ((Classes.Kit is not BoxerKit || shared || Classes.BladeHeld) && (r2 || Classes.Striker.IsBusy) && SoftTarget != null)
        {
            Vector3 to = (SoftTarget.Body.GlobalPosition - GlobalPosition) with { Y = 0f };
            if (to.LengthSquared() > 0.01f)
                Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-to.X, -to.Z), 10f * dt), 0f);
        }
        if (Classes.BladeHeld)       // nothing but the blade listens
        {
            ReadBoxing(dt);
            _gesturePath.Clear();
            _prevStick = RightStick;
            return;
        }
        bool legs = Classes.Kit is TaekwondoKit { Steers: true };       // the stick and RT are its knee and its kick
        if (!fullSpectrumBoxer && !shared && !legs) ReadDirectional(r2);
        _clinchedThisFrame = false;
        ReadBoxing(dt);
        if (legs) _gesturePath.Clear();
        else if (!fullSpectrumBoxer && !shared) ReadGesture(dt, r2);
        ReadSlideQte(dt);
        ReadParkourQte(dt);
        ReadGrapple();
        _prevStick = RightStick;
    }

    private void ReadModeRadial(float dt)
    {
        bool dpadClaimed = Classes.Kit is ParkourClasses.BardKit { Playing: true };
        bool mine = !dpadClaimed && !Classes.BladeHeld && Motor.FreerunAction != ClassController.Unused;
        bool pressed = mine && !_healShared && InputMap.HasAction(Motor.FreerunAction) && Input.IsActionPressed(Motor.FreerunAction);
        bool open = CombatControls.RadialTick(ref _modeHeld, pressed, dt, out bool tapped);
        tapped |= mine && _healTapped;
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
        bool tap = Input.IsActionJustPressed(ButtonMap.Id("attack"));
        if (!flick && !tap) return;
        var dir = CombatControls.Directional(stick);
        if (Classes.Sword.Drawn) return;      // steered with LT or not at all
        if (!flick) return;
        Weapon w = Weapons.Current;
        if (Classes.Striker.IsBusy) return;
        Classes.Striker.Begin(CombatControls.DirectionalStrike(w, dir));
        LastCombatMove = $"{w} {dir}";
        Flash(LastCombatMove);
    }

    private void OnBoxingStruck(HitInfo hit, HitResult result, float damage)
    {
        if (Classes.Kit is not BoxerKit || Classes.Fighting) return;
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
        => Input.IsActionPressed(ButtonMap.Id(action)) || Input.GetJoyAxis(0, axis) > 0.4f;

    // Boxer revision: left stick takes grounded discrete steps (flick
    // sideways = sidestep), RB is head control on the right-stick clock
    // (10-2 head low = body shots, 4-8 head high, 9/3 slip, persists on
    // release, never punches), right-stick flicks punch, R3 alone
    // toggles the lock, clinch always resolves. Keyboard: WASD steps /
    // double-tap A,D sidesteps, Shift+WASD sets the head, arrows punch
    // the clock, V power, B block/parry, F clinch/push, Tab lock.
    private void ReadBoxing(float dt)
    {
        TickFlashes(dt);
        bool boxer = Classes.Kit is BoxerKit && !Classes.Fighting && !Classes.Shares;
        bool lean = !(Classes.Shares && Classes.InCombat) && Input.IsActionPressed(ButtonMap.Id("lean_dodge"));
        _leanHeld = lean ? _leanHeld + dt : 0f;
        Vector2 move = Input.GetVector(ButtonMap.Id("left"), ButtonMap.Id("right"), ButtonMap.Id("forward"), ButtonMap.Id("backward"));
        HeadLean = lean && !boxer ? CombatControls.Lean(move) : Vector2.Zero;
        _counter.Tick(dt); _fake.Tick(dt);
        _arms.Tick(dt, Classes.InCombat);
        bool ltNow = Input.GetJoyAxis(0, JoyAxis.TriggerLeft) > 0.4f || Input.IsActionPressed(ButtonMap.Id("boxing_guard"));
        BoxerStepping = boxer && Classes.InCombat && IsOnFloor() && (!IsSprinting || ltNow);
        BoxerStepVelocity = Vector3.Zero;
        if (!boxer)
        {
            Classes.HostLean = default; Classes.HostCoil = default; Classes.HostGuard = null; Classes.HostAvoid = Avoid.None;
            _leanStick = Vector2.Zero; if (_stanceLabel != null) _stanceLabel.Visible = false; return;
        }
        ((BoxerKit)Classes.Kit).FullSpectrumHost = true;
        Classes.HostSouthpaw = _southpaw;
        Classes.HostLean = _head.Lean;   // coil adds to this below
        _leanStick = new Vector2(_head.Slip, _head.HeadLow ? -0.6f : 0f);

        if (Input.IsActionJustPressed(ButtonMap.Id("boxing_stance"))) ToggleStance();
        Classes.Self.LeadLeft = StanceRules.LeadLeft(_southpaw);
        _stanceLabel.Visible = Classes.InCombat && Ui.Effective != UiMode.Hidden;
        _stanceLabel.Text = (_southpaw ? "SOUTHPAW" : "ORTHODOX")
            + (_head.HeadLow ? " · head low (body)" : " · head high")
            + (GuardHeightNow is { } gh ? $" · {gh} guard" : "");
        // LB: tap = clinch/push (torso grab), hold = stance switch.
        bool lbTap = false;
        if (Input.IsActionJustPressed(ButtonMap.Id("grapple_throw"))) (_lbHeld, _lbStanceDone) = (0f, false);
        else if (_lbHeld >= 0f && Input.IsActionPressed(ButtonMap.Id("grapple_throw")))
        {
            _lbHeld += dt;
            if (_lbHeld >= StanceRules.HoldSeconds && !_lbStanceDone && Classes.Kit != null) { _lbStanceDone = true; ToggleStance(); }
        }
        else if (_lbHeld >= 0f) { lbTap = !_lbStanceDone && _lbHeld < StanceRules.HoldSeconds; _lbHeld = -1f; }

        // Head control: RB held, right stick on the clock. Keyboard
        // fallback is Shift+WASD in the same clock positions. RB click,
        // hold and release move nothing: head only.
        bool ltHeld = ltNow;
        bool ltPressed = ltHeld && !_ltWasHeld;
        _ltWasHeld = ltHeld;
        bool headByMove = false;
        if (lean && !ltHeld)   // LT guard wins; head height persists underneath
        {
            Vector2 clock = RightStick.Length() > 0.45f ? RightStick : move;
            headByMove = RightStick.Length() <= 0.45f && move.Length() > 0.45f;
            int slip = _head.Slip;
            if (_head.Apply(clock))
            {
                // With a blade on its way the head goes as far as that takes
                if (_head.Slip != 0 && _head.Slip != slip) ((BoxerKit)Classes.Kit).SlipBlade((GlobalBasis.X with { Y = 0f }).Normalized() * _head.Slip);
                LastCombatMove = _head.Slip != 0 ? (_head.Slip < 0 ? "Slip L" : "Slip R")
                    : _head.HeadLow ? "Head low: body shots" : "Head high";
            }
        }

        // Grounded steps + flick sidestep. Sidesteps only while locked
        // on, never while guarding (guard creeps instead). Attacking
        // plants the feet.
        bool clinchedNow = ((BoxerKit)Classes.Kit).ClinchVictim != null;
        if (BoxerStepping)
        {
            int side = headByMove ? 0 : _flick.Tick(move);
            if (side != 0 && BoxerInput.SidestepAllowed(Classes.Target != null, ltHeld, Punching))
            {
                Vector3 right = (GlobalBasis.X with { Y = 0f }).Normalized();
                if (((BoxerKit)Classes.Kit).SlipBlade(right * side) || Motor.TryDodgeStep(right * side, 0.55f, 0.26f, eased: true))
                { _steps.Plant(); LastCombatMove = side < 0 ? "Sidestep L" : "Sidestep R"; Flash(LastCombatMove); }
            }
            Vector2 wish = headByMove ? Vector2.Zero : new Vector2(move.X, -move.Y);
            // No stepping through the foe inside clinch range.
            if (SoftTarget != null && wish.Length() > StepCycle.Deadzone)
            {
                Vector3 to = SoftTarget.Body.GlobalPosition - GlobalPosition;
                if ((to with { Y = 0f }).Length() < ClinchRules.MinSeparation + 0.1f)
                {
                    Vector3 fwd = (-GlobalBasis.Z with { Y = 0f }).Normalized();
                    Vector3 rgt = (GlobalBasis.X with { Y = 0f }).Normalized();
                    Vector2 toward = new Vector2(to.Dot(rgt), to.Dot(fwd)).Normalized();
                    if (wish.Normalized().Dot(toward) > 0.3f) wish = Vector2.Zero;
                }
            }
            Vector2 local = _steps.Tick(dt, wish, attacking: Punching,
                speedScale: BoxerInput.MoveScale(ltHeld, clinchedNow));
            Vector3 right2 = (GlobalBasis.X with { Y = 0f }).Normalized();
            Vector3 fwd2 = (-GlobalBasis.Z with { Y = 0f }).Normalized();
            BoxerStepVelocity = right2 * local.X + fwd2 * local.Y;
        }
        else _steps.Plant();

        // Guard: LT is the one block. LT + right-stick clock selects
        // height (10-2 high, neutral/side medium, 4-8 low timed leg
        // dodge); the LT press itself parries. No face button blocks.
        // Guarding creeps at BoxerInput.GuardMoveScale, never roots.
        _sinceBlock = ltPressed ? 0f : _sinceBlock + dt;
        var guardHeight = _guardCtl.Tick(dt, ltHeld, RightStick);
        GuardHeightNow = guardHeight;
        Classes.HostGuard = guardHeight;
        if (guardHeight is { } height)
        {
            Classes.Self.Guarding = height != GuardHeight.Low;
            Classes.Self.Leak = BoxingFullSpectrum.GuardLeak(BoxingFullSpectrum.GuardKind.Directional);
            Classes.Self.Covers = hit => _guardCtl.Covers(hit.Height ?? StrikeHeight.Middle);
            Classes.HostAvoid = _guardCtl.DodgesLegs ? Avoid.LegLift : Avoid.None;
            if (ltPressed) Classes.Self.Parrying = CombatControls.ParryWindow;
            LastCombatMove = height + " guard" + (_guardCtl.LowDodging ? " (leg dodge)" : "");
        }
        else
        {
            Classes.Self.Covers = null;
            Classes.HostAvoid = Avoid.None;
            Classes.Self.Guarding = false;
        }

        // Fake: LT tap (or keyboard B) inside the fake window cancels
        // the punch into a feint instead of guarding.
        if (_fake.Active && (ltPressed || Input.IsActionJustPressed(ButtonMap.Id("boxing_block"))) && Punching)
        {
            _fake.Cancel(); Classes.Striker.Cancel(); Classes.Limb.Cancel(); Classes.OffLimb.Cancel();
            SoftTarget?.Fool(0.7f); _counter.OpenNow();
            LastCombatMove = "Fake " + _fake.Kind; Flash(LastCombatMove); return;
        }

        // Clinch through the existing torso grab (LB tap): reach in and
        // seize the torso; tap again / stick back pushes away; a clinch
        // held too long breaks itself. No permanent body-lock.
        var boxerKit = (BoxerKit)Classes.Kit;
        // Range maths use the nearest foe, locked or not: punching and
        // clinching unlocked still measure honestly (lock is facing).
        Combatant nearest = SoftTarget;
        float distTo = nearest == null ? 99f : (nearest.Body.GlobalPosition - GlobalPosition).Length();
        if (nearest == null)
            foreach (var foe in Classes.Foes(4f))
            {
                float d = (foe.Body.GlobalPosition - GlobalPosition).Length();
                if (d < distTo) (nearest, distTo) = (foe, d);
            }
        bool clinched = boxerKit.ClinchVictim != null;
        _clinchTime = clinched ? _clinchTime + dt : 0f;
        if (lbTap)
        {
            if (clinched)
            {
                bool push = move.Y > 0.4f;
                boxerKit.BreakClinch(push);
                Classes.Self.Stamina = Mathf.Min(Classes.Self.FullStamina,
                    Classes.Self.Stamina + BoxingFullSpectrum.ClinchBreak(push).StaminaBack);
                _clinchTime = 0f;
                LastCombatMove = push ? "Push away" : "Clinch break"; Flash(LastCombatMove); _clinchedThisFrame = true; return;
            }
            if (nearest != null && distTo <= ClinchRules.ClinchRange && boxerKit.TryClinch())
            { LastCombatMove = "Clinch (torso grab)"; Flash(LastCombatMove); _clinchedThisFrame = true; return; }
        }
        if (clinched && ClinchRules.ShouldBreak(_clinchTime, distTo))
        {
            boxerKit.BreakClinch(false);
            _clinchTime = 0f;
            LastCombatMove = "Clinch broken"; Flash(LastCombatMove);
        }

        // Punches: gesture grammar on the right stick (flick jab/cross,
        // rolled hook/uppercut), only with RB/LT released. Height is
        // whatever head control last set. While RB/LT own the stick the
        // gesture is suppressed, so releasing with the stick at the rim
        // cannot fire an instant punch.
        if (lean || ltHeld)
        {
            _gesture.Suppress();
            // The gloves go where the stick points, or up at the cheeks while it moves the head
            Boxer.Guard(ltHeld ? Up(RightStick) : Vector2.Zero, ltHeld);
            Classes.HostCoil = default;
            Classes.HostLean = _head.Lean;
            return;
        }
        var (punch, left) = _gesture.Tick(dt, RightStick, _southpaw);
        // Coil tell: arm + torso wind up with the roll (StrikeArms).
        Classes.HostCoil = _gesture.Coil;
        if (Classes.LimbsOut) SteerGloves(punch != PunchKind.None);
        var coil = CoilRules.Offset(_gesture.Coil.Kind, _gesture.Coil.Progress);
        Classes.HostLean = _head.Lean + new BodyLean(0f, -coil.Back * 0.5f,
            (_gesture.Coil.Left ? -1f : 1f) * coil.Turn, coil.Down * 0.4f);
        if (punch == PunchKind.None || Punching) return;
        bool body = _head.HeadLow;
        bool power = TriggerHeld(JoyAxis.TriggerRight, "boxing_power");
        float range = BoxingFullSpectrum.Table(punch).Range;
        bool stepping = BoxingFullSpectrum.IsStepping(distTo, range, -move.Y * 3f);
        // Whiff penalty only when there was someone to whiff on, and
        // measured to their body surface like the hit test itself.
        bool missed = nearest != null && distTo - nearest.Radius > range + (stepping ? 0.7f : 0.15f);
        var mods = new BoxingFullSpectrum.Mods(body, power, _counter.Open,
            BoxingFullSpectrum.LeanLoad(new Vector2(_head.Slip, 0f), left), stepping);
        float cost = BoxingFullSpectrum.StaminaCost(punch, mods, missed);
        if (!_arms.Spend(left, cost) || !Classes.Self.Spend(cost * 0.5f)) { Flash("Arm tired"); return; }
        if (mods.Counter) _counter.Consume();
        var strike = BoxingFullSpectrum.StrikeFor(punch, left, mods);
        if (_arms.Tired(left)) strike = strike with { WindUp = strike.WindUp * _arms.SpeedMult(left) };
        if (boxerKit.ClinchVictim != null) boxerKit.BreakClinch(false);   // punch out of the clinch
        if (stepping && !Classes.LimbsOut) Classes.Self.Lunge = Classes.Self.Facing * 2.2f;   // step-in root motion, feet then plant
        // A quick roll is a quicker punch, a slow one slower and lighter
        bool round = punch is not (PunchKind.Jab or PunchKind.Cross);
        Boxer.Punch(strike, round ? Drawn : 0f, round ? Mathf.Clamp(_gesture.Took / 0.35f, 0.85f, 1.25f) : 1f);
        _fake.Start(punch);
        LastCombatMove = $"{(mods.Counter ? "Counter " : "")}{(power ? "Power " : "")}{(body ? "Body " : "")}{(left ? "L " : "R ")}{punch}";
        Flash(LastCombatMove);
    }

    private BoxerKit Boxer => (BoxerKit)Classes.Kit;
    private bool Punching => Classes.Striker.IsBusy || Classes.LimbsBusy;
    private static Vector2 Up(Vector2 stick) => new(stick.X, -stick.Y);

    // With nothing held, the stick's left half is the left glove's and the right half the right one's. While a hook or an uppercut is drawn the
    // glove goes along that punch's own path, and the punch takes over from there.
    private const float Drawn = 0.3f;       // the share of the path the stick takes it along
    private const float StickFeint = 0.6f, StickFeintFools = 0.5f;      // how much of the draw it takes, and the seconds it holds a guard
    private (PunchKind Kind, float Most) _coiled;
    private void SteerGloves(bool thrown)
    {
        Boxer.Guard(Vector2.Zero, false);
        var coil = _gesture.Coil;
        // A hook or an uppercut drawn most of the way and let go of is a feint: whoever watched the glove guards against it
        if (coil.Progress <= 0f && !thrown && !Punching && _coiled.Most >= StickFeint && Classes.Self.Spend(CombatRules.FeintCost))
        {
            if (SoftTarget?.Fool(StickFeintFools) == true) _counter.OpenNow();
            LastCombatMove = "Fake " + _coiled.Kind; Flash(LastCombatMove);
        }
        _coiled = coil.Progress > 0f ? (coil.Kind, Mathf.Max(_coiled.Most, coil.Progress)) : default;
        if (coil.Progress > 0f)
        {
            var hand = Classes.LimbOn(coil.Left);
            if (!hand.IsBusy) hand.Cocked = (GlovePath.Of(coil.Kind, _head.HeadLow), GlovePath.From(coil.Kind), Drawn * coil.Progress);
            return;
        }
        Vector2 spot = Up(RightStick);
        if (thrown || spot.Length() < 0.2f) return;
        bool left = spot.X < 0f;
        Classes.LimbOn(left).Steer = new Vector2(Mathf.Abs(spot.X), spot.Y);
    }

    private void ToggleStance()
    {
        _southpaw = !_southpaw;
        Classes.Self.LeadLeft = StanceRules.LeadLeft(_southpaw);
        Classes.HostSouthpaw = _southpaw;
        // No root movement: the model blades through square to the
        // mirrored stance (SoldierAnimator), lead foot/hand swap.
        LastCombatMove = _southpaw ? "Southpaw" : "Orthodox";
        Flash(LastCombatMove);
    }

    // Struck-side flash: a brief lit marker on the anatomical side hit.
    private void OnBoxingLanded(Strike strike, Combatant target, HitResult result)
    {
        if (!strike.Boxing || result is HitResult.None or HitResult.Evaded || target.LastBoxZone is not { } zone) return;
        Vector3 right = target.Facing.Cross(Vector3.Up).Normalized();
        Vector3 at = target.PointOn(BoxerZones.WoundZone(zone))
            + right * (BoxerZones.IsLeft(zone) ? -0.30f : 0.30f)
            + (BoxerZones.IsBody(zone) ? Vector3.Down * 0.28f : Vector3.Zero);
        var mesh = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.20f, Height = 0.40f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.25f, 0.1f, 0.85f),
                EmissionEnabled = true, Emission = new Color(1f, 0.2f, 0.05f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
        GetTree().CurrentScene.AddChild(mesh);
        mesh.GlobalPosition = at;   // after AddChild: setting it off-tree errors and drops the transform
        _flashes.Add((mesh, 0.35f));
        Flash(BoxerZones.Name(zone) + (result == HitResult.Blocked ? " blocked" : ""));
    }

    private void TickFlashes(float dt)
    {
        for (int i = _flashes.Count - 1; i >= 0; i--)
        {
            var (mesh, left) = _flashes[i];
            left -= dt;
            if (left <= 0f || !IsInstanceValid(mesh)) { if (IsInstanceValid(mesh)) mesh.QueueFree(); _flashes.RemoveAt(i); continue; }
            mesh.Scale = Vector3.One * (0.7f + left);
            _flashes[i] = (mesh, left);
        }
    }

    // Crimson basic: grapple simple throw, no wall slam yet.
    private void ReadGrapple()
    {
        if (Classes.Shares || _clinchedThisFrame || Classes.Kit is BoxerKit || (Classes.InCombat && Classes.Kit?.ActionOn(PadSlot.LB) != null) || !(Classes.Kit == null ? _lbTapped : Input.IsActionJustPressed(ButtonMap.Id("grapple_throw"))) || SoftTarget == null) return;   // LB is a move of the class's own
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
                Input.IsActionJustPressed(ButtonMap.Id("jump")), Input.IsActionJustPressed(ButtonMap.Id("dash")));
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
        if (Motor.RollByHand && _qteTime < 0f)
        {
            if (Motor.LandingCue <= 0f || Motor.IsFlipping) return;
            _qteLabel.Visible = true;
            string press = Motor.IsLandingWindow ? "{roll}: roll" : "Wait...";
            _qteLabel.Text = MoveList.Fill(press, _usingPad);
            return;
        }
        if (_qteTime < 0f)
        {
            if (!IsOnFloor() && Velocity.Y < -6f && Motor.RollAction != "") StartQte(QteKind.FallRoll);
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
            QteKind.LedgeDrop => Input.IsActionJustPressed(ButtonMap.Id("slide")),
            QteKind.VaultThrow => Input.IsActionJustPressed(ButtonMap.Id("grapple_throw")),
            QteKind.FallRoll => Input.IsActionJustPressed(Motor.RollAction),
            _ => Input.IsActionJustPressed(ButtonMap.Id("jump")),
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

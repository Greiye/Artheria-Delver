using Godot;
using ParkourClasses;

// Boxing Full Spectrum layers: clock sectors, modifiers, lean hitbox,
// counter, per-arm stamina, guard, fake/clinch, enemy decisions.
// Run: godot --headless --fixed-fps 60 --path . res://tests/boxing_full_spectrum_test.tscn
public partial class BoxingFullSpectrumTest : Node
{
    private int _failures;
    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    public override void _Ready()
    {
        try
        {
            // Clock sectors: angle picks punch, side picks hand.
            Check("Clock 12L jab", BoxingFullSpectrum.ClockPunch(new Vector2(-0.2f, -1f)) == (PunchKind.Jab, true));
            Check("Clock 12R cross", BoxingFullSpectrum.ClockPunch(new Vector2(0.2f, -1f)) == (PunchKind.Cross, false));
            Check("Clock 2 overhand R", BoxingFullSpectrum.ClockPunch(new Vector2(0.75f, -0.66f)) == (PunchKind.Overhand, false));
            Check("Clock 10 overhand L", BoxingFullSpectrum.ClockPunch(new Vector2(-0.75f, -0.66f)) == (PunchKind.Overhand, true));
            Check("Clock 3 hook R", BoxingFullSpectrum.ClockPunch(new Vector2(1f, 0f)) == (PunchKind.Hook, false));
            Check("Clock 9 hook L", BoxingFullSpectrum.ClockPunch(new Vector2(-1f, 0f)) == (PunchKind.Hook, true));
            Check("Clock 5 hookercut", BoxingFullSpectrum.ClockPunch(new Vector2(0.75f, 0.66f)).Kind == PunchKind.Hookercut);
            Check("Clock 6 uppercut", BoxingFullSpectrum.ClockPunch(new Vector2(0.1f, 1f)).Kind == PunchKind.Uppercut);
            Check("Clock centre none", BoxingFullSpectrum.ClockPunch(new Vector2(0.1f, -0.1f)).Kind == PunchKind.None);
            Check("Southpaw swaps hand", BoxingFullSpectrum.ClockPunch(new Vector2(-0.2f, -1f), southpaw: true).Left == false);
            Check("Flick needs rim", BoxingFullSpectrum.ClockFlick(Vector2.Zero, new Vector2(0.3f, -0.3f)).Kind == PunchKind.None);
            Check("Flick from centre", BoxingFullSpectrum.ClockFlick(Vector2.Zero, new Vector2(-0.2f, -1f)).Kind == PunchKind.Jab);
            Check("Table jab fastest", BoxingFullSpectrum.Table(PunchKind.Jab).WindUp < BoxingFullSpectrum.Table(PunchKind.Overhand).WindUp);
            Check("Table uppercut short range", BoxingFullSpectrum.Table(PunchKind.Uppercut).Range < BoxingFullSpectrum.Table(PunchKind.Jab).Range);

            // Modifiers: body drains, power costs/recovers, counter boosts.
            var plain = BoxingFullSpectrum.StrikeFor(PunchKind.Cross, false, default);
            var body = BoxingFullSpectrum.StrikeFor(PunchKind.Cross, false, new BoxingFullSpectrum.Mods(true, false, false, 0f, false));
            var power = BoxingFullSpectrum.StrikeFor(PunchKind.Cross, false, new BoxingFullSpectrum.Mods(false, true, false, 0f, false));
            var counter = BoxingFullSpectrum.StrikeFor(PunchKind.Cross, false, new BoxingFullSpectrum.Mods(false, false, true, 0f, false));
            Check("Body drains stamina", body.Drain > 0f && plain.Drain == 0f && body.Damage < plain.Damage);
            Check("Body targets torso", body.On is [BodyZone.Torso] && plain.On is [BodyZone.Head]);
            Check("Power heavier slower recover", power.Damage > plain.Damage && power.Recover > plain.Recover);
            Check("Power stamina cost", BoxingFullSpectrum.StaminaCost(PunchKind.Cross, new BoxingFullSpectrum.Mods(false, true, false, 0f, false))
                > BoxingFullSpectrum.StaminaCost(PunchKind.Cross, default) * 2f);
            Check("Miss costs extra", BoxingFullSpectrum.StaminaCost(PunchKind.Jab, default, missed: true)
                > BoxingFullSpectrum.StaminaCost(PunchKind.Jab, default));
            Check("Counter damage+speed", counter.Damage > plain.Damage && counter.WindUp < plain.WindUp);
            var loaded = BoxingFullSpectrum.StrikeFor(PunchKind.Hook, true, new BoxingFullSpectrum.Mods(false, false, false, 1f, false));
            Check("Lean load bonus", loaded.Damage > BoxingFullSpectrum.StrikeFor(PunchKind.Hook, true, default).Damage);
            var stepping = BoxingFullSpectrum.StrikeFor(PunchKind.Jab, true, new BoxingFullSpectrum.Mods(false, false, false, 0f, true));
            Check("Stepping extends range", stepping.Range > plain.Range);
            Check("Stepping window", BoxingFullSpectrum.IsStepping(1.8f, 1.45f, 2f) && !BoxingFullSpectrum.IsStepping(3f, 1.45f, 2f)
                && !BoxingFullSpectrum.IsStepping(1.8f, 1.45f, -1f));

            // Lean rig: head moves off line, slips straights, duck slips hooks.
            var leanRight = BoxingFullSpectrum.LeanFromStick(new Vector2(1f, 0f));
            Vector3 head = leanRight.Head(Vector3.Forward);
            Check("Lean head off line", head.Length() > 0.2f, $"{head.Length():0.00} m");
            Check("Lean feet planted (sink only)", leanRight.Sink > 0f && leanRight.Side > 0.4f);
            Check("Slip straight sideways", BoxingFullSpectrum.LeanSlips(new Vector2(0.8f, 0f), round: false));
            Check("Hook needs duck", !BoxingFullSpectrum.LeanSlips(new Vector2(0.8f, 0f), round: true)
                && BoxingFullSpectrum.LeanSlips(new Vector2(0f, 0.8f), round: true));
            Check("Lean loads opposite hand", BoxingFullSpectrum.LeanLoad(new Vector2(1f, 0f), leftHand: true) == 1f
                && BoxingFullSpectrum.LeanLoad(new Vector2(1f, 0f), leftHand: false) == 0f);
            Check("Lean into punch hurts", BoxingFullSpectrum.LeanDamageMult(new Vector2(-0.8f, 0f), incomingFromLeft: true) > 1f
                && BoxingFullSpectrum.LeanDamageMult(new Vector2(0.8f, 0f), incomingFromLeft: true) == 1f);

            // Counter window 0.6 s.
            var cw = new CounterWindow();
            Check("Counter closed", !cw.Open);
            cw.OpenNow(); cw.Tick(0.5f);
            Check("Counter open at 0.5", cw.Open);
            cw.Tick(0.2f);
            Check("Counter shut after 0.6", !cw.Open);
            cw.OpenNow();
            Check("Counter consume", cw.Consume() && !cw.Open);

            // Per-arm stamina.
            var arms = new ArmStamina();
            for (int i = 0; i < 12; i++) arms.Spend(left: true, 8f);
            Check("Left arm tired, right fresh", arms.Tired(true) && !arms.Tired(false));
            Check("Tired arm slower", arms.SpeedMult(true) > 1f && arms.SpeedMult(false) == 1f);
            float maxBefore = arms.Max;
            arms.BodyHit(20f);
            Check("Body hit cuts max", arms.Max < maxBefore);
            arms.Tick(2f, inCombat: false);
            Check("Arms regen", arms.Left > 25f);

            // Guard: tap parry, hold weak, stick directional.
            Check("Tap = parry", BoxingFullSpectrum.Guard(0.05f, true, Vector2.Zero) == BoxingFullSpectrum.GuardKind.Parry);
            Check("Hold = weak", BoxingFullSpectrum.Guard(1f, true, Vector2.Zero) == BoxingFullSpectrum.GuardKind.Weak);
            Check("Hold+stick = directional", BoxingFullSpectrum.Guard(1f, true, new Vector2(-1f, 0f)) == BoxingFullSpectrum.GuardKind.Directional);
            Check("Directional covers its side", BoxingFullSpectrum.GuardCovers(BoxingFullSpectrum.GuardKind.Directional, new Vector2(-1f, -0.5f), punchLeft: true, punchBody: false)
                && !BoxingFullSpectrum.GuardCovers(BoxingFullSpectrum.GuardKind.Directional, new Vector2(-1f, -0.5f), punchLeft: false, punchBody: false));
            Check("Weak leaks more than directional", BoxingFullSpectrum.GuardLeak(BoxingFullSpectrum.GuardKind.Weak)
                > BoxingFullSpectrum.GuardLeak(BoxingFullSpectrum.GuardKind.Directional));

            // Fake / clinch / push.
            var fake = new FakePunch();
            fake.Start(PunchKind.Hook);
            Check("Fake active then cancels", fake.Active && fake.Cancel() && !fake.Active);
            Check("Clinch range", BoxingFullSpectrum.CanClinch(1f) && !BoxingFullSpectrum.CanClinch(2f));
            Check("Clinch rests, push spaces", BoxingFullSpectrum.ClinchBreak(false).StaminaBack > BoxingFullSpectrum.ClinchBreak(true).StaminaBack
                && BoxingFullSpectrum.ClinchBreak(true).PushSpeed > BoxingFullSpectrum.ClinchBreak(false).PushSpeed);

            // Enemy decisions.
            Check("Enemy clinches winded", EnemyBoxing.Decide(1f, 10f, 0.8f, 0, 0, 0.5f) == EnemyBoxing.Move.Clinch);
            Check("Enemy guards body level", EnemyBoxing.Decide(1.2f, 80f, 0.8f, 0, 6, 0.2f) == EnemyBoxing.Move.GuardBody);
            Check("Enemy guards head level", EnemyBoxing.Decide(1.2f, 80f, 0.8f, 6, 0, 0.2f) == EnemyBoxing.Move.GuardHigh);
            Check("Enemy telegraph slower", EnemyBoxing.TelegraphWindUp(PunchKind.Hook) > BoxingFullSpectrum.Table(PunchKind.Hook).WindUp);

            // ---- Boxer revision: grounded steps ----
            var steps = new StepCycle();
            float travelled = 0f; bool footLocked = true;
            Vector2 planted = Vector2.Zero;
            for (int i = 0; i < 60 && steps.StepsTaken == 0; i++)
            {
                Vector2 v = steps.Tick(1f / 60f, new Vector2(0f, 1f));
                if (i == 0) planted = steps.PlantedFoot;
                if (steps.StepsTaken == 0 && steps.PlantedFoot != planted) footLocked = false;
                travelled += v.Length() / 60f;
            }
            Check("Step planted foot world-locked", footLocked);
            Check("Full-tilt step travels its length", System.Math.Abs(travelled - StepCycle.MaxLength) < 0.04f, $"{travelled:0.00} m");
            Check("Step length/time by tilt", StepCycle.LengthFor(0.2f) < StepCycle.LengthFor(1f) && StepCycle.TimeFor(0.2f) > StepCycle.TimeFor(1f));
            Check("8-way snap diagonal", StepCycle.Snap8(new Vector2(0.8f, 0.9f)).DistanceTo(new Vector2(0.707f, 0.707f)) < 0.01f);
            var midStep = new StepCycle();
            midStep.Tick(0.05f, new Vector2(0f, 1f));
            Vector2 midVel = midStep.Tick(0.05f, new Vector2(1f, 0f));
            Check("Direction steers slowly mid-step (grip, not rails)", midVel.X > 0f && midVel.X < midVel.Y);

            // Playtest fix 2026-12-26: locked walking never stop-starts.
            var smooth = new StepCycle();
            float minSpeed = 99f, maxSpeed = 0f;
            for (int i = 0; i < 180; i++)
            {
                Vector2 v = smooth.Tick(1f / 60f, new Vector2(0f, 1f));
                minSpeed = System.Math.Min(minSpeed, v.Length());
                maxSpeed = System.Math.Max(maxSpeed, v.Length());
            }
            float avgSpeed = StepCycle.MaxLength / StepCycle.MinTime;
            Check("Locked walk velocity continuous (no zero, no pulse)",
                minSpeed > avgSpeed * 0.5f && maxSpeed < avgSpeed * 1.5f, $"min {minSpeed:0.00} max {maxSpeed:0.00} avg {avgSpeed:0.00} m/s");
            Check("Step speed share never zero", StepCycle.SpeedShare(0f) > 0.5f && StepCycle.SpeedShare(0.5f) < 1.5f);
            // Guard creep: capped, not rooted, no sidestep burst.
            var creep = new StepCycle();
            float creepMax = 0f;
            for (int i = 0; i < 120; i++)
                creepMax = System.Math.Max(creepMax, creep.Tick(1f / 60f, new Vector2(0f, 1f), speedScale: BoxerInput.GuardMoveScale).Length());
            Check("Guard move extremely slow but moving", creepMax > 0.1f && creepMax < avgSpeed * 0.3f, $"max {creepMax:0.00} m/s");
            Check("Sidestep only while locked on", BoxerInput.SidestepAllowed(true, false, false)
                && !BoxerInput.SidestepAllowed(false, false, false)
                && !BoxerInput.SidestepAllowed(true, true, false)
                && !BoxerInput.SidestepAllowed(true, false, true));
            Check("RS is not camera in boxing combat", !BoxerInput.RightStickIsCamera(true) && BoxerInput.RightStickIsCamera(false));
            Check("RB moves nothing, face button never blocks", !BoxerInput.RbMovesBody && !BoxerInput.FaceButtonBlocks);
            Check("Stance blade mirrors", StanceRules.Blade(false) == -StanceRules.Blade(true) && StanceRules.Blade(true) > 0.3f);
            var attacking = new StepCycle();
            Check("Attacking plants feet", attacking.Tick(0.05f, new Vector2(0f, 1f), attacking: true) == Vector2.Zero && !attacking.Stepping);
            var feet = new StepCycle();
            bool firstFoot = false, alternates = false;
            for (int s = 0; s < 2; s++)
            {
                feet.Tick(0.01f, new Vector2(0f, 1f));
                if (s == 0) firstFoot = feet.LeftFootPlanted; else alternates = feet.LeftFootPlanted != firstFoot;
                int taken = feet.StepsTaken;
                while (feet.StepsTaken == taken) feet.Tick(0.05f, Vector2.Zero);   // finish this step, start no next
            }
            Check("Steps alternate feet", alternates);

            // Flick sidestep off RB: LS flick only, re-arms at centre.
            var flick = new FlickSidestep();
            Check("LS flick sidesteps right", flick.Tick(Vector2.Zero) == 0 && flick.Tick(new Vector2(0.95f, 0.1f)) == 1);
            Check("Held strafe does not re-fire", flick.Tick(new Vector2(0.95f, 0.1f)) == 0);
            Check("LS flick sidesteps left after centre", flick.Tick(Vector2.Zero) == 0 && flick.Tick(new Vector2(-0.95f, 0f)) == -1);
            Check("Diagonal push is a step, not sidestep", new FlickSidestep().Tick(new Vector2(0.9f, 0.9f)) == 0);

            // Head control: 10-2 low, 4-8 high, 9/3 slip, persists.
            var headCtl = new HeadControl();
            Check("Head starts high", !headCtl.HeadLow);
            Check("RB clock 12 = head low", headCtl.Apply(new Vector2(0f, -1f)) && headCtl.HeadLow);
            Check("Head low persists on release", headCtl.HeadLow && !headCtl.Apply(Vector2.Zero) && headCtl.HeadLow);
            Check("RB clock 10 = head low", headCtl.Apply(new Vector2(-0.87f, -0.5f)) && headCtl.HeadLow);
            Check("RB clock 2 = head low", headCtl.Apply(new Vector2(0.87f, -0.5f)) && headCtl.HeadLow);
            Check("RB clock 6 = head high", headCtl.Apply(new Vector2(0f, 1f)) && !headCtl.HeadLow);
            Check("RB clock 5 = head high", headCtl.Apply(new Vector2(0.87f, 0.5f)) && !headCtl.HeadLow);
            Check("RB clock 9 slips left, height kept", headCtl.Apply(new Vector2(-1f, 0f)) && headCtl.Slip == -1 && !headCtl.HeadLow);
            Check("RB clock 3 slips right", headCtl.Apply(new Vector2(1f, 0f)) && headCtl.Slip == 1);
            Check("Slip lean moves head off line", headCtl.Lean.Head(Vector3.Forward).Length() > 0.2f);
            Check("Low lean ducks", new HeadControl().Lean.Sink < 0.1f);

            // Exactly four zones; wounds only headCtl/torso.
            Check("Four zones", System.Enum.GetValues<BoxZone>().Length == 4);
            Check("Zone from head+hand", BoxerZones.ZoneFor(true, true) == BoxZone.LowerTorsoLeft
                && BoxerZones.ZoneFor(true, false) == BoxZone.LowerTorsoRight
                && BoxerZones.ZoneFor(false, true) == BoxZone.HeadLeft
                && BoxerZones.ZoneFor(false, false) == BoxZone.HeadRight);
            bool woundsOk = true;
            foreach (BoxZone z in System.Enum.GetValues<BoxZone>())
                woundsOk &= BoxerZones.WoundZone(z) is BodyZone.Head or BodyZone.Torso;
            Check("Boxing wounds never limbs", woundsOk);
            Check("StrikeFor marked boxing", plain.Boxing && !plain.BodyShot && body.Boxing && body.BodyShot);

            // Anatomical flash side: enemy faces -Z, right is +X.
            Vector3 facing = new(0f, 0f, -1f);
            Check("Front: left hand lands their right", BoxerZones.LandedZone(false, facing, new Vector3(0f, 0f, -1f), true) == BoxZone.HeadRight);
            Check("Front: right hand lands their left", BoxerZones.LandedZone(false, facing, new Vector3(0f, 0f, -1f), false) == BoxZone.HeadLeft);
            Check("Rear: left hand lands their left", BoxerZones.LandedZone(true, facing, new Vector3(0f, 0f, 1f), true) == BoxZone.LowerTorsoLeft);
            Check("Rear: right hand lands their right", BoxerZones.LandedZone(true, facing, new Vector3(0f, 0f, 1f), false) == BoxZone.LowerTorsoRight);
            Check("Side: attacker on their left flashes left", BoxerZones.LandedZone(false, facing, new Vector3(-1f, 0f, 0f), true) == BoxZone.HeadLeft);
            Check("Side: attacker on their right flashes right", BoxerZones.LandedZone(false, facing, new Vector3(1f, 0f, 0f), false) == BoxZone.HeadRight);

            // R3 toggle only; no flick retarget, no auto-retarget.
            Check("R3 deselects, stance kept", BoxerLock.OnR3(true, true) == BoxerLock.Press.Deselect);
            Check("R3 again acquires", BoxerLock.OnR3(true, false) == BoxerLock.Press.Acquire);
            Check("Dead target clears, never replaced", !BoxerLock.Keep(true, false, 1f, 10f) && BoxerLock.Keep(true, true, 1f, 10f));
            Check("Boxer claims flick (no stick retarget/called shots)", new BoxerKit { FullSpectrumHost = true }.ClaimsFlick);

            // Clinch resolves.
            Check("Separation inside minimum", ClinchRules.SeparationSpeed(0.5f) > 0f && ClinchRules.SeparationSpeed(1f) == 0f);
            Check("Held clinch breaks itself", ClinchRules.ShouldBreak(1f, 0.9f) && !ClinchRules.ShouldBreak(0.3f, 0.9f));

            // Enemy boxing reactions.
            Check("Enemy breaks held clinch", EnemyBoxing.Decide2(0.9f, 80f, 0.8f, 0, 0, 0.5f, clinchSeconds: 1f) == EnemyBoxing.Move.BreakClinch);
            Check("Enemy counters off guard", EnemyBoxing.Decide2(1.2f, 80f, 0.8f, 0, 0, 0.5f, counterOpen: true) == EnemyBoxing.Move.Counter);
            Check("Enemy covers crippled head", EnemyBoxing.Decide2(1.1f, 80f, 0.8f, 0, 0, 0.2f, headCrippled: true) == EnemyBoxing.Move.GuardHigh);
            Check("Enemy move buttons", EnemyBoxing.ButtonsFor(EnemyBoxing.Move.Jab) == "X"
                && EnemyBoxing.ButtonsFor(EnemyBoxing.Move.GuardBody).StartsWith("LT")
                && EnemyBoxing.ButtonsFor(EnemyBoxing.Move.LeanSlip) == "RB");


            // ---- Punch grammar: flicks jab/cross, rolls hook/uppercut ----
            Vector2 Clock(float deg, float mag = 0.9f)
            {
                float r = Mathf.DegToRad(deg);
                return new Vector2(Mathf.Sin(r), -Mathf.Cos(r)) * mag;
            }
            (PunchKind, bool) Feed(PunchGesture g, bool southpaw, float dt, params float[] angles)
            {
                var got = (PunchKind.None, true);
                foreach (float a in angles)
                {
                    var r = g.Tick(dt, Clock(a), southpaw);
                    if (r.Kind != PunchKind.None) got = r;
                }
                return got;
            }
            Check("Orthodox jab flick 11", Feed(new PunchGesture(), false, 0.03f, -30f) == (PunchKind.Jab, true));
            Check("Orthodox cross flick 1", Feed(new PunchGesture(), false, 0.03f, 30f) == (PunchKind.Cross, false));
            Check("Southpaw jab flick 1 (right lead)", Feed(new PunchGesture(), true, 0.03f, 30f) == (PunchKind.Jab, false));
            Check("Southpaw cross flick 11 (left rear)", Feed(new PunchGesture(), true, 0.03f, -30f) == (PunchKind.Cross, true));
            Check("Flick at 12 rejected", Feed(new PunchGesture(), false, 0.03f, 0f).Item1 == PunchKind.None);
            var slowFlick = new PunchGesture();
            Feed(slowFlick, false, 0.1f, -30f, -30f, -30f);
            Check("Slow flick rejected", slowFlick.Tick(0.03f, Clock(-30f), false).Kind == PunchKind.None);
            var hookL = new PunchGesture();
            Check("Hook roll no premature jab", Feed(hookL, false, 0.05f, -90f, -60f, -30f).Item1 == PunchKind.None);
            Check("Left hook roll 9-10-11-12", hookL.Tick(0.05f, Clock(0f), false) == (PunchKind.Hook, true));
            Check("Right hook roll mirrored", Feed(new PunchGesture(), false, 0.05f, 90f, 60f, 30f, 0f) == (PunchKind.Hook, false));
            Check("Hook hand-keyed in southpaw", Feed(new PunchGesture(), true, 0.05f, -90f, -60f, -30f, 0f) == (PunchKind.Hook, true));
            Check("Left uppercut roll", Feed(new PunchGesture(), false, 0.05f, -90f, -120f, -150f, 180f, -150f, -120f, -90f) == (PunchKind.Uppercut, true));
            Check("Right uppercut roll mirrored", Feed(new PunchGesture(), true, 0.05f, 90f, 120f, 150f, 180f, 150f, 120f, 90f) == (PunchKind.Uppercut, false));
            var partial = new PunchGesture();
            Feed(partial, false, 0.05f, -90f, -60f);
            partial.Tick(0.03f, Vector2.Zero, false);
            Check("Partial roll then centre: nothing", Feed(partial, false, 0.05f, -30f, 0f).Item1 != PunchKind.Hook);
            Check("Roll too slow rejected", Feed(new PunchGesture(), false, 0.2f, -90f, -120f, -150f, 180f, -150f, -120f, -90f).Item1 == PunchKind.None);
            Check("Uppercut path does not fire hook", Feed(new PunchGesture(), false, 0.05f, -90f, -120f, -150f).Item1 == PunchKind.None);

            // Coil tell builds with the roll, clears on release/centre.
            var coilG = new PunchGesture();
            Feed(coilG, false, 0.05f, -90f);
            float coilEarly = coilG.Coil.Progress;
            Feed(coilG, false, 0.05f, -60f, -30f);
            Check("Hook coil builds during roll", coilEarly > 0f && coilG.Coil.Progress > coilEarly
                && coilG.Coil.Kind == PunchKind.Hook && coilG.Coil.Left);
            Check("Hook fires, coil clears", coilG.Tick(0.05f, Clock(0f), false).Kind == PunchKind.Hook && coilG.Coil.Progress == 0f);
            var coilU = new PunchGesture();
            Feed(coilU, false, 0.05f, -90f, -120f, -150f, 180f);
            Check("Uppercut coil identified after divergence", coilU.Coil.Kind == PunchKind.Uppercut && coilU.Coil.Progress > 0.4f);
            Check("Coil offsets: hook out, uppercut down",
                CoilRules.Offset(PunchKind.Hook, 1f).Out > CoilRules.Offset(PunchKind.Uppercut, 1f).Out
                && CoilRules.Offset(PunchKind.Uppercut, 1f).Down > CoilRules.Offset(PunchKind.Hook, 1f).Down
                && CoilRules.Offset(PunchKind.Hook, 0f).Back == 0f
                && CoilRules.Offset(PunchKind.Hook, 0.5f).Turn > 0f);
            // Suppress: releasing RB/LT with stick at rim fires nothing
            // until the stick returns near centre.
            var suppressed = new PunchGesture();
            suppressed.Suppress();
            Check("Modifier release at rim: no instant punch", suppressed.Tick(0.03f, Clock(-30f), false).Kind == PunchKind.None);
            suppressed.Tick(0.03f, Vector2.Zero, false);
            Check("After centre, flick works again", suppressed.Tick(0.03f, Clock(-30f), false).Kind == PunchKind.Jab);

            // Guard heights + low timed dodge.
            Check("Guard high arc", GuardControl.HeightFor(new Vector2(0f, -1f)) == GuardHeight.High);
            Check("Guard low arc", GuardControl.HeightFor(new Vector2(0f, 1f)) == GuardHeight.Low);
            Check("Guard medium side/neutral", GuardControl.HeightFor(new Vector2(1f, 0f)) == GuardHeight.Medium
                && GuardControl.HeightFor(Vector2.Zero) == GuardHeight.Medium);
            var guardCtl = new GuardControl();
            guardCtl.Tick(0.01f, true, new Vector2(0f, 1f));
            Check("Low guard opens dodge window", guardCtl.DodgesLegs);
            guardCtl.Tick(0.3f, true, new Vector2(0f, 1f));
            Check("Low window expires, vulnerable", !guardCtl.DodgesLegs && !guardCtl.Covers(StrikeHeight.Low));
            guardCtl.Tick(0.01f, true, Vector2.Zero);
            guardCtl.Tick(0.01f, true, new Vector2(0f, 1f));
            Check("Re-selecting low reopens window", guardCtl.DodgesLegs);
            Check("High/medium cover their height", new GuardControl().Covers(StrikeHeight.Middle));
            var highGuard = new GuardControl();
            highGuard.Tick(0.01f, true, new Vector2(0f, -1f));
            Check("High guard covers high only", highGuard.Covers(StrikeHeight.High) && !highGuard.Covers(StrikeHeight.Low));

            // Stance lead weighting.
            Check("Lead side weighted 65/35", StanceRules.LeadInjured(0.5f) && !StanceRules.LeadInjured(0.8f)
                && StanceRules.LeadLeft(false) && !StanceRules.LeadLeft(true));

            // Integration: boxing hit wounds/flash/flinch/knockdown.
            var bodyNode = new CharacterBody3D();
            var foe = new Combatant { MaxHealth = 1000f, Health = 1000f };
            bodyNode.AddChild(foe);
            AddChild(bodyNode);
            foe.Body = bodyNode;
            foe.Guarding = true;
            foe.Take(new HitInfo { Direction = new Vector3(0f, 0f, 1f), Damage = 10f, Boxing = true, BodyShot = true, LeftHand = true, On = [BodyZone.Torso] });
            Check("Blocked body shot: no arm wound", foe.Wounds.Health(BodyZone.LeftArm) == 1f && foe.Wounds.Health(BodyZone.RightArm) == 1f);
            Check("Blocked body shot flashes anatomical side", foe.LastBoxZone == BoxZone.LowerTorsoRight && foe.BoxFlash > 0f);
            foe.Guarding = false;
            foe.Take(new HitInfo { Direction = new Vector3(0f, 0f, 1f), Damage = 21f, Boxing = true, LeftHand = false, On = [BodyZone.Head] });
            Check("Clean head hit flinches", foe.Stunned > 0f && foe.LastBoxZone == BoxZone.HeadLeft);
            foe.Take(new HitInfo { Direction = new Vector3(0f, 0f, 1f), Damage = 21f, Boxing = true, LeftHand = false, On = [BodyZone.Head] });
            Check("Crippled head knocks down", foe.Wounds.Crippled(BodyZone.Head) && foe.Floored > 0f);
            Check("No limb injury from boxing", foe.Wounds.Health(BodyZone.LeftLeg) == 1f && foe.Wounds.Health(BodyZone.RightLeg) == 1f
                && foe.Wounds.Health(BodyZone.LeftArm) == 1f && foe.Wounds.Health(BodyZone.RightArm) == 1f);
            bodyNode.QueueFree();
        }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}

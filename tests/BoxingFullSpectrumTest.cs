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
        }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}

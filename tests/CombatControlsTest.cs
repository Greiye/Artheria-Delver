using Godot;
using ParkourClasses;
using ParkourWeapons;

// Combat controls batch rules: radial, root motion, directional mapping,
// boxing flick/lean, string, counter, launcher.
// Run: godot --headless --fixed-fps 60 --path . res://tests/combat_controls_test.tscn
public partial class CombatControlsTest : Node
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
            // Radial: tap < 0.25 s, hold opens wheel, release after hold selects.
            float held = -1f;
            bool open = CombatControls.RadialTick(ref held, true, 0.1f, out bool tapped);
            Check("Radial tap no wheel", !open && !tapped);
            open = CombatControls.RadialTick(ref held, false, 0.016f, out tapped);
            Check("Radial tap = last mode", !open && tapped);
            held = -1f;
            CombatControls.RadialTick(ref held, true, 0.2f, out _);
            open = CombatControls.RadialTick(ref held, true, 0.1f, out tapped);
            Check("Radial hold opens wheel", open && !tapped, $"held {held:0.00}");
            open = CombatControls.RadialTick(ref held, false, 0.016f, out tapped);
            Check("Radial release selects", !open && !tapped);
            Check("Radial index up", CombatControls.RadialIndex(new Vector2(0, -1), 3, 0) == 0);
            Check("Radial index right", CombatControls.RadialIndex(new Vector2(1, 0.4f), 3, 0) == 1);
            Check("Radial index rest keeps", CombatControls.RadialIndex(Vector2.Zero, 3, 2) == 2);

            // Root motion: displacement capped, no slide.
            float disp = CombatControls.AttackDisplacement(0.4f, 5.5f, busy: true, landed: false);
            Check("Root displacement cap", disp < 0.65f, $"{disp:0.00} m in 0.4 s at run speed");
            Check("Root scale planted", CombatControls.RootMoveScale(true, false, false) <= 0.1f);
            Check("Recover scale low", CombatControls.RootMoveScale(false, true, true) <= 0.2f);
            Check("Free scale full", CombatControls.RootMoveScale(false, false, false) == 1f);

            // Directional mapping, every weapon same controls, stats differ.
            Check("Dir overhead", CombatControls.Directional(new Vector2(0, -1)) == SwingDir.Overhead);
            Check("Dir right", CombatControls.Directional(new Vector2(1, 0)) == SwingDir.Right);
            Check("Dir left", CombatControls.Directional(new Vector2(-1, 0)) == SwingDir.Left);
            Check("Dir rising", CombatControls.Directional(new Vector2(0, 1)) == SwingDir.Rising);
            Check("Dir thrust centre", CombatControls.Directional(Vector2.Zero) == SwingDir.Thrust);
            foreach (Weapon w in new[] { Weapon.Knife, Weapon.Hammer, Weapon.Sword, Weapon.Pistol, Weapon.None })
            {
                var s = CombatControls.DirectionalStrike(w, SwingDir.Overhead);
                Check($"Directional {w}", s.Damage > 0f && s.Range > 1f, $"dmg {s.Damage:0} reach {s.Range:0.00}");
            }
            Check("Hammer heavier than knife",
                CombatControls.WeaponStats(Weapon.Hammer).Damage > CombatControls.WeaponStats(Weapon.Knife).Damage
                && CombatControls.WeaponStats(Weapon.Hammer).WindUp > CombatControls.WeaponStats(Weapon.Knife).WindUp);

            // Boxing flicks.
            Check("Flick jab", CombatControls.Flick(Vector2.Zero, new Vector2(-0.7f, -0.7f)) == PunchKind.Jab);
            Check("Flick cross", CombatControls.Flick(Vector2.Zero, new Vector2(0.7f, -0.7f)) == PunchKind.Cross);
            Check("Flick hook", CombatControls.Flick(new Vector2(-0.8f, 0), new Vector2(0.8f, 0)) == PunchKind.Hook);
            Check("Flick uppercut", CombatControls.Flick(Vector2.Zero, new Vector2(0.1f, 0.9f)) == PunchKind.Uppercut);
            Check("Flick haymaker", CombatControls.Flick(Vector2.Zero, new Vector2(0.7f, -0.7f), true) == PunchKind.Haymaker);
            Check("Flick none small", CombatControls.Flick(Vector2.Zero, new Vector2(0.2f, -0.2f)) == PunchKind.None);
            Check("Frame timing jab<hook<haymaker",
                CombatControls.PunchStats(PunchKind.Jab).WindUp < CombatControls.PunchStats(PunchKind.Hook).WindUp
                && CombatControls.PunchStats(PunchKind.Hook).WindUp < CombatControls.PunchStats(PunchKind.Haymaker).WindUp);
            Check("Stamina jab<hook", CombatControls.PunchStats(PunchKind.Jab).Stamina < CombatControls.PunchStats(PunchKind.Hook).Stamina);
            Check("Lean clamped", CombatControls.Lean(new Vector2(2, 0)).Length() <= 0.46f);
            Check("Parry window", CombatControls.InParryWindow(0.1f) && !CombatControls.InParryWindow(0.3f));

            // Tekken string + counter + launcher/juggle.
            var str = new PunchString();
            Check("String 1", str.Hit(9f) == 1 && str.DamageMult == 1f);
            Check("String 2", str.Hit(0.3f) == 2 && str.DamageMult > 1f);
            Check("String 3 bonus", str.Hit(0.3f) == 3 && str.DamageMult >= 1.3f);
            Check("String resets late", str.Hit(2f) == 1);
            Check("Counter mult", CombatControls.CounterDamage(10f, true) == 15f && CombatControls.CounterDamage(10f, false) == 10f);
            Check("Launcher uppercut", CombatControls.Launches(PunchKind.Uppercut) && !CombatControls.Launches(PunchKind.Jab));
            Check("Juggle keep up", CombatControls.JuggleKeepUp(0f) >= 2f);

            // Full-spectrum gestures + taekwondo + slide QTE.
            var up = Gesture.Classify([Vector2.Zero, new Vector2(0, -0.5f), new Vector2(0, -1f)], 0.15f);
            Check("Gesture flick up = front kick", up.Kind == GestureKind.FlickUp && Gesture.KickFor(up.Kind) == KickKind.Front, $"{up.Kind} p{up.Power:0.00}");
            var sweep = Gesture.Classify([new Vector2(-0.9f, 0), Vector2.Zero, new Vector2(0.9f, 0)], 0.2f);
            Check("Gesture sweep = roundhouse", Gesture.KickFor(sweep.Kind) == KickKind.Roundhouse, sweep.Kind.ToString());
            var arc = Gesture.Classify([new Vector2(-0.9f, 0.4f), new Vector2(-0.4f, -0.7f), new Vector2(0.4f, -0.7f), new Vector2(0.9f, 0.4f)], 0.3f);
            Check("Gesture arc = crescent", Gesture.KickFor(arc.Kind) == KickKind.Crescent, $"{arc.Kind}");
            var down = Gesture.Classify([Vector2.Zero, new Vector2(0, 0.5f), new Vector2(0, 1f)], 0.15f);
            Check("Gesture flick down = axe", Gesture.KickFor(down.Kind) == KickKind.Axe);
            Check("Kick power scales", Gesture.KickStrike(KickKind.Roundhouse, 1.5f, 0.5f).Damage > Gesture.KickStrike(KickKind.Roundhouse, 0.5f, 0.5f).Damage);
            Check("Full spectrum hammer arc", Gesture.FullSpectrum(Weapon.Hammer, GestureKind.ArcRight, 1f, 0.9f).Damage > 0f);
            Check("Slide QTE roll", SlideQteRules.Judge(0.5f, true, false) == SlideQte.Roll);
            Check("Slide QTE run", SlideQteRules.Judge(0.5f, false, true) == SlideQte.Run);
            Check("Slide QTE early none", SlideQteRules.Judge(0.1f, true, false) == SlideQte.None);
            Check("Slide momentum miss<roll<run", SlideQteRules.MomentumKeep(SlideQte.Miss) < SlideQteRules.MomentumKeep(SlideQte.Roll)
                && SlideQteRules.MomentumKeep(SlideQte.Roll) < SlideQteRules.MomentumKeep(SlideQte.Run));
            // QTE parkour set + per-style gestures.
            Check("QTE perfect middle", QteRules.Judge(QteKind.WallRunBoost, 0.75f, true) == QteResult.Perfect);
            Check("QTE good edge", QteRules.Judge(QteKind.WallRunBoost, 0.58f, true) == QteResult.Good);
            Check("QTE miss late", QteRules.Judge(QteKind.FallRoll, 0.9f, false) == QteResult.Miss);
            Check("QTE momentum perfect>miss", QteRules.Momentum(QteResult.Perfect) > QteRules.Momentum(QteResult.Miss));
            Check("Style luchador circle", StyleGestures.MoveFor("Luchador", GestureKind.Circle) == "Spin throw");
            Check("Style staff circle", StyleGestures.MoveFor("Staff", GestureKind.Circle) == "Spin guard");
            Check("Style bow hold", StyleGestures.MoveFor("Ranger", GestureKind.HoldRelease) == "Full draw release");
            Check("Style magic rune stub", StyleGestures.RuneStub("Wizard") && StyleGestures.MoveFor("Wizard", GestureKind.Circle) == "Rune: ring");
        }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}

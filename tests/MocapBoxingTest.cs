using Godot;
using ParkourClasses;

// Mocap curve loading + pose conversion + punch playback.
// Run: godot --headless --fixed-fps 60 --path . res://tests/mocap_boxing_test.tscn
public partial class MocapBoxingTest : Node
{
    private int _failures;
    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        try
        {
            var curves = MocapCurves.Load("res://demo/mocap/curves.json");
            Check("Curves load", curves.Count >= 3, $"{curves.Count} curves");
            foreach (string type in new[] { "jab", "cross", "hook" })
            {
                bool has = curves.TryGetValue(type, out var c);
                Check($"Curve {type}", has && c.T.Length >= 8 && c.PeakExtension() > 0.7f,
                    has ? $"keys {c.T.Length} peakExt {c.PeakExtension():0.00} dur {c.Duration:0.00} conf {c.Confidence:0.00}" : "missing");
                if (has)
                {
                    var poses = MocapCurves.ToPoses(c);
                    Check($"Poses {type}", poses.Length == c.T.Length && poses[0].At == 0f && poses[^1].At == 1f);
                    float mid = c.Sample(c.Extension, 0.5f);
                    Check($"Sample {type}", mid >= 0f && mid <= c.PeakExtension() + 0.01f, $"{mid:0.00}");
                }
            }
            // Build-up: full guard->windup->peak->recovery windows at real
            // timing, not compressed strike-only clips.
            foreach (string type in new[] { "jab", "cross", "hook" })
            {
                var c = curves[type];
                Check($"Buildup {type}", c.Duration >= 0.7f && c.PeakT > 0.25f && c.PeakT < 0.75f
                    && c.WindupT < c.PeakT && c.T.Length >= 20,
                    $"dur {c.Duration:0.00}s windup_t {c.WindupT:0.00} peak_t {c.PeakT:0.00} keys {c.T.Length}");
                float extWind = c.Sample(c.Extension, c.WindupT), extPeak = c.Sample(c.Extension, c.PeakT);
                Check($"Windup<peak {type}", extPeak > extWind + 0.15f, $"{extWind:0.00} -> {extPeak:0.00}");
            }

            // Full body: every curve carries leg/head/guard channels, and the
            // cross visibly moves legs, head and guard hand (not just the arm).
            foreach (string type in new[] { "jab", "cross", "hook", "uppercut", "guard_bounce" })
            {
                bool has = curves.TryGetValue(type, out var fc);
                Check($"FullBody channels {type}", has
                    && fc.Ch("left_knee_deg").Length >= 20 && fc.Ch("right_heel_lift").Length >= 20
                    && fc.Ch("head_x").Length >= 20 && fc.Ch("spine_lean").Length >= 20
                    && fc.Ch("left_ext").Length >= 20 && fc.Ch("right_ext").Length >= 20,
                    has ? $"kneeL {fc.Range("left_knee_deg"):0.0} headX {fc.Range("head_x"):0.000}" : "missing");
            }
            var cross = curves["cross"];
            Check("Cross leg amplitude", cross.Range("left_knee_deg") > 8f
                || cross.Range("right_knee_deg") > 8f,
                $"L {cross.Range("left_knee_deg"):0.0} R {cross.Range("right_knee_deg"):0.0} deg");
            Check("Cross foot pivot", cross.Range("right_heel_lift") > 0.04f
                || cross.Range("left_heel_lift") > 0.04f,
                $"heel L {cross.Range("left_heel_lift"):0.000} R {cross.Range("right_heel_lift"):0.000}");
            Check("Cross head amplitude", cross.Range("head_x") + cross.Range("head_y") > 0.08f,
                $"x {cross.Range("head_x"):0.000} y {cross.Range("head_y"):0.000}");
            Check("Cross guard moves", cross.Range("left_ext") + cross.Range("left_height") > 0.15f,
                $"guard ext {cross.Range("left_ext"):0.00} h {cross.Range("left_height"):0.00}");
            var cposes = MocapCurves.ToPoses(cross);
            float KneeRange(bool left) { float lo = 1e9f, hi = -1e9f;
                foreach (var q in cposes) { float v = left ? q.Left.Knee : q.Right.Knee;
                    lo = System.Math.Min(lo, v); hi = System.Math.Max(hi, v); } return hi - lo; }
            float ToeRange(bool left) { float lo = 1e9f, hi = -1e9f;
                foreach (var q in cposes) { float v = left ? q.Left.Toe : q.Right.Toe;
                    lo = System.Math.Min(lo, v); hi = System.Math.Max(hi, v); } return hi - lo; }
            float NodRange() { float lo = 1e9f, hi = -1e9f;
                foreach (var q in cposes) { lo = System.Math.Min(lo, q.Nod); hi = System.Math.Max(hi, q.Nod); }
                return hi - lo; }
            Check("Cross pose legs move", KneeRange(true) + KneeRange(false) > 12f,
                $"knee L {KneeRange(true):0.0} R {KneeRange(false):0.0} deg");
            Check("Cross pose pivot", ToeRange(false) + ToeRange(true) > 6f,
                $"toe L {ToeRange(true):0.0} R {ToeRange(false):0.0} deg");
            Check("Cross pose head moves", NodRange() > 3f, $"nod range {NodRange():0.0} deg");
            var gbPoses = MocapCurves.ToPoses(curves["guard_bounce"]);
            float gbKnee = 0f; { float lo = 1e9f, hi = -1e9f;
                foreach (var q in gbPoses) { lo = System.Math.Min(lo, q.Left.Knee);
                    hi = System.Math.Max(hi, q.Left.Knee); } gbKnee = hi - lo; }
            Check("Guard bounce legs move", gbKnee > 2f, $"knee range {gbKnee:0.0} deg");

            var scene = GD.Load<PackedScene>("res://demo/mocap/mocap_boxing.tscn").Instantiate<Node3D>();
            AddChild(scene);
            for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var boxer = scene.GetNode<MocapBoxer>("Boxer");
            var bag = scene.GetNode<PhysicsBag>("Bag");
            Check("Boxer clips built", boxer.Anim.HasAnimation("mocap_jab") && boxer.Anim.HasAnimation("mocap_cross") && boxer.Anim.HasAnimation("mocap_guard_bounce"));
            Check("Bag wired", boxer.Bag == bag && bag.Mass >= 20f, $"mass {bag.Mass}");
            Check("Bag hangs high/long", bag.BagHeight >= 1.7f && bag.TopY > 1.95f && bag.BottomY < 0.45f,
                $"h {bag.BagHeight:0.00} top {bag.TopY:0.00} bottom {bag.BottomY:0.00}");
            Check("Play jab", boxer.PlayPunch("jab") && boxer.LastPlayed == "jab");
            // Free motion primary: CMU clips present, mocap parked path intact.
            Check("Free clips primary", boxer.UseFreeMotion
                && boxer.Anim.HasAnimation("box_jab") && boxer.Anim.HasAnimation("box_cross")
                && boxer.Anim.HasAnimation("box_hook") && boxer.Anim.HasAnimation("box_uppercut")
                && boxer.Anim.HasAnimation("box_stance"));
            Check("Free buildup", boxer.BuildupSeconds("cross") > 0.2f && boxer.BuildupSeconds("cross") < 0.8f,
                $"{boxer.BuildupSeconds("cross"):0.00}s");
            Check("Parked mocap plays", boxer.PlayMocapPunch("jab"));

            // Physics bag: a cross at contact must swing the bag measurably,
            // then it settles (damping) instead of spinning forever.
            Vector3 rest = bag.GlobalPosition;
            boxer.PlayPunch("cross");
            for (int i = 0; i < 150; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check("Bag struck", bag.Strikes >= 1, $"{bag.Strikes} strikes");
            Check("Bag swings", bag.MaxSwing > 0.04f, $"max swing {bag.MaxSwing:0.000} m");
            float speedLate = bag.LinearVelocity.Length();
            for (int i = 0; i < 240; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            Check("Bag settles", bag.LinearVelocity.Length() < speedLate + 0.05f
                && bag.GlobalPosition.DistanceTo(rest) < 0.6f,
                $"v {speedLate:0.00} -> {bag.LinearVelocity.Length():0.00}, offset {bag.GlobalPosition.DistanceTo(rest):0.00} m");

            boxer.PlaySequence([(0.6f, "cross"), (1.6f, "hook")]);
            for (int i = 0; i < 140; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check("Sequence plays in order", boxer.LastPlayed == "hook", boxer.LastPlayed);
        }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}

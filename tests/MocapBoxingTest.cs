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

            var scene = GD.Load<PackedScene>("res://demo/mocap/mocap_boxing.tscn").Instantiate<Node3D>();
            AddChild(scene);
            for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var boxer = scene.GetNode<MocapBoxer>("Boxer");
            var bag = scene.GetNode<PhysicsBag>("Bag");
            Check("Boxer clips built", boxer.Anim.HasAnimation("mocap_jab") && boxer.Anim.HasAnimation("mocap_cross"));
            Check("Bag wired", boxer.Bag == bag && bag.Mass >= 20f, $"mass {bag.Mass}");
            Check("Play jab", boxer.PlayPunch("jab") && boxer.LastPlayed == "jab");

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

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
            var scene = GD.Load<PackedScene>("res://demo/mocap/mocap_boxing.tscn").Instantiate<Node3D>();
            AddChild(scene);
            for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            var boxer = scene.GetNode<MocapBoxer>("Boxer");
            Check("Boxer clips built", boxer.Anim.HasAnimation("mocap_jab") && boxer.Anim.HasAnimation("mocap_cross"));
            Check("Play jab", boxer.PlayPunch("jab") && boxer.LastPlayed == "jab");
            boxer.PlaySequence([(0.1f, "cross"), (0.5f, "hook")]);
            for (int i = 0; i < 50; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Check("Sequence plays in order", boxer.LastPlayed == "hook", boxer.LastPlayed);
        }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
}

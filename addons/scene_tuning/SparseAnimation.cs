using Godot;

namespace SceneTuning;

// Plays a bystander's animation less often the farther off it is, and not at all while nobody sees it. Put it next to an
// AnimationPlayer. Not for anyone whose hits or footsteps are timed by their clips.
public partial class SparseAnimation : Node
{
    public AnimationPlayer Player { get; init; }
    public Node3D Body { get; init; }
    public float Near { get; init; } = 12f;                 // every frame up to here, 30 a second to twice as far, then 15

    public int Steps { get; private set; }                  // for tests and measuring

    private VisibleOnScreenNotifier3D _seen;
    private float _owed;

    public override void _Ready()
    {
        if (!SceneTuner.Enabled) { SetProcess(false); return; }
        Player.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        Body.AddChild(_seen = new VisibleOnScreenNotifier3D { Aabb = new(new(-1f, -0.2f, -1f), new(2f, 2.6f, 2f)) });
    }

    public override void _Process(double delta)
    {
        _owed += (float)delta;
        if (!_seen.IsOnScreen() || GetViewport().GetCamera3D() is not { } camera) { _owed = Mathf.Min(_owed, 0.1f); return; }
        float away = camera.GlobalPosition.DistanceTo(Body.GlobalPosition);
        if (_owed < (away < Near ? 0f : away < Near * 2f ? 1f / 30f : 1f / 15f) - 0.002f) return;
        Player.Advance(_owed);
        _owed = 0f;
        Steps++;
    }
}

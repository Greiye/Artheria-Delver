using Godot;

// State transitions of the idle behaviour, then the real player walking to the bowl in the demo map
public partial class IdleTest : Node
{
    private int _failures;

    private void Check(string what, bool ok)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")} {what}");
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        Vector3[] spots = [new(8f, 0f, 0f), new(3f, 0f, 0f), new(1f, 5f, 0f)];
        var brain = new IdleBrain();
        brain.Tick(9.9f, Vector3.Zero, false, spots);
        Check("Waits out the whole time", brain.Doing == IdleBrain.State.Waiting);
        var way = brain.Tick(0.2f, Vector3.Zero, false, spots);
        Check("Then seeks the nearest on its own level", brain.Doing == IdleBrain.State.Seeking && brain.Spot == spots[1] && way == Vector3.Right);
        brain.Tick(0.1f, new(2.5f, 0f, 0f), false, spots);
        Check("Acts on arrival", brain.Doing == IdleBrain.State.Acting);
        brain.Tick(6.1f, new(2.5f, 0f, 0f), false, spots);
        Check("And goes back to waiting", brain.Doing == IdleBrain.State.Waiting);
        brain.Tick(10f, Vector3.Zero, false, spots);
        brain.Tick(0.1f, Vector3.Zero, true, spots);
        Check("Being busy cancels", brain.Doing == IdleBrain.State.Waiting && !brain.Due(9.9f));
        brain.Tick(10f, Vector3.Zero, false, spots);
        brain.Tick(1.5f, Vector3.Zero, false, spots);
        brain.Tick(1f, Vector3.Zero, false, spots);
        Check("Gives up when it gets no nearer", brain.Doing == IdleBrain.State.Waiting);
        brain.Tick(10f, new(30f, 0f, 0f), false, spots);
        Check("Nothing in range, nothing done", brain.Doing == IdleBrain.State.Waiting);

        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        var bowl = map.GetNode<Node3D>("WaterBowl");
        Check("The player is shown as KORI", player.Dog == null && player.Visual.Visible);
        player.PlayAsDog = true;
        player.Dress();
        player.Idling.After = 1f;
        await Frames(600, () => player.Idling.Doing == IdleBrain.State.Acting);
        Check("The player walks to the bowl", player.Idling.Doing == IdleBrain.State.Acting && player.GlobalPosition.DistanceTo(bowl.GlobalPosition) < 1f);
        await Frames(30, () => false);
        Check("And drinks", player.Animator.Current == "drink");
        Check("The player is shown as a dog", player.Dog != null && !player.Visual.Visible);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.W, PhysicalKeycode = Key.W, Pressed = true });
        await Frames(10, () => false);
        Check("A key press stops it", player.Idling.Doing == IdleBrain.State.Waiting && player.Animator.Current != "drink");

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async System.Threading.Tasks.Task Frames(int most, System.Func<bool> done)
    {
        for (int i = 0; i < most && !done(); i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}

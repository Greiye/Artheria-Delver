using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

public partial class ParkourKitTest : Node
{
    private int _failures;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        var player = scene.GetNode<DemoPlayer>("Player");
        await Frames(5);

        var visualizer = scene.FindChildren("*", "Control", true, false)
            .OfType<ControllerInputVisualizer>()
            .FirstOrDefault();
        Check("A hidden controller visualizer does not poll each frame", visualizer != null && !visualizer.Visible && !visualizer.IsProcessing());
        if (visualizer != null)
        {
            visualizer.SetDisplayed(true);
            bool shownAndProcessing = visualizer.Visible && visualizer.IsProcessing();
            visualizer.SetDisplayed(false);
            Check("Showing and hiding the controller visualizer starts and stops polling",
                shownAndProcessing && !visualizer.Visible && !visualizer.IsProcessing());
        }

        var namedKit = DemoPlayer.KitNamed("Parkour");
        var classBindings = System.Enum.GetValues<PadSlot>()
            .ToDictionary(slot => slot, slot => ButtonMap.BindingCodes(PadLayout.ActionOf(slot)));
        Check("Parkour is selectable", DemoPlayer.ClassNames.Contains("Parkour") && namedKit is ParkourKit);
        namedKit?.Discard();
        player.UseClass("Parkour");
        await Frames(40);
        Check("Parkour enables its full movement set and locomotion controls",
            player.Classes.Kit is ParkourKit && player.Motor.Mode == LocomotionMode.Parkour
            && player.Motor.Moves == MoveSet.All && player.Motor.PrimeStanceEnabled
            && player.Motor.FlowEnabled && player.Motor.SpinModifierEnabled
            && player.Motor.PrecisionModeEnabled && player.Motor.RollAction == "roll"
            && player.Classes.Kit.Actions.Length == 0);
        Check("Parkour leaves existing class pad bindings intact",
            classBindings.All(binding => binding.Value.SequenceEqual(ButtonMap.BindingCodes(PadLayout.ActionOf(binding.Key)))));

        player.Motor.PrecisionMoveSpeed = 1.5f;
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.N, PhysicalKeycode = Key.N, Pressed = true });
        await Frames(1);
        var precisionStep = player.Motor.Step(1.0 / 60.0, new Vector3(3f, 0f, 0f), Vector3.Zero);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.N, PhysicalKeycode = Key.N, Pressed = false });
        Check("Precision mode clamps ordinary grounded movement",
            player.Motor.PrecisionModeActive && new Vector2(precisionStep.Velocity.X, precisionStep.Velocity.Z).Length() <= 1.5001f,
            $"active={player.Motor.PrecisionModeActive}, floor={player.IsOnFloor()}, free={player.Motor.FreeToAct}, balance={player.Motor.IsBalancing}, speed={new Vector2(precisionStep.Velocity.X, precisionStep.Velocity.Z).Length():0.00}");

        player.UseClass("Fighter");
        await Frames(2);
        Check("A combat class keeps its controls instead of receiving Parkour inputs",
            player.Classes.Kit is FighterKit && !player.Motor.PrimeStanceEnabled
            && !player.Motor.FlowEnabled && !player.Motor.SpinModifierEnabled
            && !player.Motor.PrecisionModeEnabled && !player.Motor.PrecisionModeActive && player.Motor.RollAction == "");

        player.UseClass("None");
        await Frames(2);
        Check("Without a class movement is simple and automatic",
            player.Classes.Kit == null && player.Motor.Mode == LocomotionMode.Default && !player.Motor.PrimeStanceEnabled
            && !player.Motor.FlowEnabled && !player.Motor.SpinModifierEnabled && !player.Motor.ManualPower
            && !player.Motor.PrecisionModeEnabled && player.Motor.RollAction == "");

        scene.QueueFree();
        await Frames(2);
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string name, bool passed, string detail = "")
    {
        GD.Print($"{(passed ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? $": {detail}" : "")}");
        if (!passed) _failures++;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}

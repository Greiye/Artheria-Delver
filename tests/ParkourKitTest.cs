using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

public partial class ParkourKitTest : Node
{
    private int _failures;
    private DemoPlayer _player;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        var player = _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(5);

        var visualizer = scene.FindChildren("*", "Control", true, false)
            .OfType<PadOverlay>()
            .FirstOrDefault();
        visualizer?.SetDisplayed(false);        // it is on from the start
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
            && player.Motor.SpinModifierEnabled && player.Motor.Agility.Rating == 16 && !player.Motor.AimedJumps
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
        Check("With weapons away a combat class moves by hand too",
            !player.Classes.InCombat && player.Motor.PrimeStanceEnabled && player.Motor.SpinModifierEnabled && player.Motor.ManualPower && player.Motor.AimedJumps
            && player.Motor.RollAction == "roll" && player.Motor.Mode == LocomotionMode.Default);
        Input.ActionPress("prime_stance"); Input.ActionPress("fighter_palette1");
        await Frames(5);
        Check("RT draws nothing on foot", !player.Classes.InCombat && player.Motor.IsVaultPrimed == false);
        await Frames(20);
        Check("It builds up a jump", player.Motor.IsPlyoCharging);
        Input.ActionRelease("prime_stance"); Input.ActionRelease("fighter_palette1");
        await Rest();
        Input.ActionPress("fighter_palette2");
        await Frames(3);
        Input.ActionRelease("fighter_palette2");
        await Frames(2);
        Check("LT still draws", player.Classes.InCombat);
        Check("A combat class keeps its controls instead of receiving Parkour inputs",
            player.Classes.Kit is FighterKit && !player.Motor.PrimeStanceEnabled
            && !player.Motor.SpinModifierEnabled
            && !player.Motor.PrecisionModeEnabled && !player.Motor.PrecisionModeActive && player.Motor.RollAction == "");

        player.UseClass("Gymnast");
        var gym = (GymnastKit)player.Classes.Kit;
        await Frames(60);
        async Task Tap(string action, int after) { Input.ActionPress(action); await Frames(3); Input.ActionRelease(action); await Frames(after); }
        await Tap(ClassController.LockAction, 3);
        Check("The Gymnast has nothing to draw or lock on to", !player.Classes.InCombat && player.Classes.Target == null);
        await Tap("gym_cartwheel", 90);
        Check("Cartwheel on foot, no dash", gym.Routine.Contains("Cartwheel") && player.Motor.FreeToAct, string.Join(", ", gym.Routine));
        await Tap("gym_stand", 40);
        bool up = player.Motor.IsHandstanding;
        await Tap("gym_stand", 60);
        Check("Handstand and down", up && !player.Motor.IsHandstanding, $"{up}");
        (float Score, bool Timed) stuck = (-1f, false);
        gym.Stuck += (score, timed) => stuck = (score, timed);
        player.GlobalPosition = new Vector3(50f, 0.1f, 36f); // open floor: a flip into a wall is a bail
        player.Velocity = Vector3.Zero;
        await Rest();
        await Tap("gym_over", 0);
        for (int i = 0; i < 120 && !(player.Motor.IsFlipping && player.Motor.FlipProgress > 0.85f); i++) await Frames(1);
        await Tap("gym_stand", 60);
        Check("High flip, stuck in time", stuck is (> 1f, true) && !player.Classes.InCombat, $"{stuck}, {string.Join(", ", gym.Routine)}");
        Check("Both are non-combat classes", SkillBook.TypeOf("Gymnast") == SkillBook.NonCombat && SkillBook.TypeOf("Parkour") == SkillBook.NonCombat && !DemoPlayer.FighterNames.Contains("Gymnast"));

        player.UseClass("None");
        await Frames(2);
        Check("Without a class movement is simple and automatic",
            player.Classes.Kit == null && player.Motor.Mode == LocomotionMode.Default && !player.Motor.PrimeStanceEnabled
            && !player.Motor.SpinModifierEnabled && !player.Motor.ManualPower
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

    // Standing free for a while: a landing is planted a moment after touching down
    private async Task Rest() { for (int i = 0, free = 0; i < 300 && free < 10; i++) { await Frames(1); free = _player.IsOnFloor() && _player.Motor.FreeToAct ? free + 1 : 0; } }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }
}

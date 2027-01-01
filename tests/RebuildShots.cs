using System.Linq;
using System.Threading.Tasks;
using Godot;

// One picture of a screen the class rebuild changed, by the same presses in any version: shot=book, menu, classes or pack.
// Run with a display: godot --rendering-driver vulkan --resolution 1280x720 --fixed-fps 60 --path . res://tests/rebuild_shots.tscn -- shot=book out=/tmp/book.png
public partial class RebuildShots : Node
{
    public override async void _Ready()
    {
        string Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..];
        string shot = Arg("shot"), path = Arg("out");
        var tree = GetTree();
        if (shot is "menu" or "classes")
        {
            await Frames(2);
            tree.CurrentScene = null;       // outlive the scene this opens
            tree.ChangeSceneToFile(StartMenu.Scene);
            for (int i = 0; i < 200 && tree.CurrentScene is not StartMenu; i++) await Frames(1);
            await Frames(10);
            // Works In Progress, and for the classes on to the arena and down its screen's rows
            await Press(JoyButton.DpadDown); await Press(JoyButton.A);
            if (shot == "classes")
            {
                for (int i = 0; i < 20 && tree.CurrentScene.GetViewport().GuiGetFocusOwner()?.Name != "arena"; i++) await Press(JoyButton.DpadDown);
                await Press(JoyButton.A);
                for (int i = 0; i < 4; i++) await Press(JoyButton.DpadDown);
                await Press(JoyButton.DpadRight);
            }
        }
        else
        {
            var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
            AddChild(map);
            var player = map.GetNode<DemoPlayer>("Player");
            player.Enemies = false;
            await Frames(20);
            if (shot == "book")
            {
                var library = (Library)map.FindChild("Library", true, false);
                (player.GlobalPosition, player.Rotation, player.Velocity) = (library.BookGlobal(1) + new Vector3(0f, 0.1f, -1.4f), new(0f, Mathf.Pi, 0f), Vector3.Zero);
                await Frames(40);
                await Press(JoyButton.X);       // to interact
                Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 1f });     // and to attack, which opened it before
                await Frames(4);
                Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 0f });
            }
            else
            {
                player.OpenPack();
                await Frames(10);
                PackScreen.Open(player);
                for (int i = 0; i < 8; i++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
                await Press(JoyButton.RightShoulder);      // tidy
            }
        }
        for (int i = 0; i < 12; i++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(path);
        tree.Quit();
    }

    private async Task Press(JoyButton button)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

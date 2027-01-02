using System.Linq;
using System.Threading.Tasks;
using Godot;

// A picture of the training grounds after some buttons: the same moves for a before and an after.
// Run windowed: res://tests/button_shot.tscn -- out=/tmp/a.png press=pause,ui_down,ui_accept [wait=80]
public partial class ButtonShot : Node
{
    public override async void _Ready()
    {
        string Arg(string key, string none) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? none;
        AddChild(GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate());
        await Frames(90);
        foreach (string action in Arg("press", "").Split(',').Where(a => a != ""))
        {
            Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
            await Frames(3);
            Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
            await Frames(int.Parse(Arg("wait", "80")));
        }
        RenderingServer.ForceDraw();    // a still menu may be drawing nothing by now
        await Frames(1);
        GetViewport().GetTexture().GetImage().SavePng(Arg("out", "/tmp/button_shot.png"));
        // As the window's own cross does it: a menu that draws nothing while it is still needs a few frames before the end
        GetTree().Root.PropagateNotification((int)NotificationWMCloseRequest);
        await Frames(30);
        GetTree().Quit();
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}

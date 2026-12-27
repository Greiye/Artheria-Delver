using System.Threading.Tasks;
using Godot;

// Renders the starting class screen for visual checks:
//   godot --path . res://tests/class_select_capture.tscn -- --out=<dir>
// Saves one PNG per archetype (warrior/hunter/assassin/mage) at 1920x1080.
public partial class ClassSelectCapture : Node
{
    public override async void _Ready()
    {
        string outDir = "user://class-select-capture";
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--out=")) outDir = arg["--out=".Length..];
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(outDir));
        GetWindow().Size = new Vector2I(1920, 1080);
        var screen = new ClassSelectScreen();
        AddChild(screen);
        screen.Open();
        foreach (var archetype in ClassSelectScreen.Archetypes)
        {
            screen.Highlight(System.Array.IndexOf(ClassSelectScreen.Archetypes, archetype));
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var image = GetViewport().GetTexture().GetImage();
            string path = $"{outDir}/{archetype.Name.ToLowerInvariant()}.png";
            image.SavePng(path);
            GD.Print("saved " + ProjectSettings.GlobalizePath(path));
        }
        GetTree().Quit(0);
    }
}

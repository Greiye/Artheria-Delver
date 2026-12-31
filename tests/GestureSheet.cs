using System.Linq;
using Godot;

// A still of every gesture that goes with a word, from the front, on one page.
// Run: godot --fixed-fps 60 --path . res://tests/gesture_sheet.tscn -- sheet.png
public partial class GestureSheet : Node3D
{
    public override async void _Ready()
    {
        var all = TalkGestures.All.Select(w => (Word: w, Gesture: TalkGestures.Of(w))).DistinctBy(g => g.Gesture).ToArray();
        AddChild(new DirectionalLight3D { RotationDegrees = new(-35f, 200f, 0f) });
        AddChild(new WorldEnvironment { Environment = new() { BackgroundMode = Environment.BGMode.Color, BackgroundColor = new("8a8f96"), AmbientLightSource = Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.6f } });
        AddChild(new Camera3D { Position = new(0f, 0f, -12f), RotationDegrees = new(0f, 180f, 0f), Projection = Camera3D.ProjectionType.Orthogonal, Size = 4.4f, Current = true });
        var people = all.Select((g, i) =>
        {
            Vector3 at = new(3.3f - i % 7 * 1.1f, i < 7 ? 0.1f : -2.05f, 0f);
            var who = new Townsfolk { Name = $"P{i}", Called = "", Position = at };
            AddChild(who);
            AddChild(new Label3D { Text = $"{g.Word}\n{g.Gesture.Name}", Position = at + new Vector3(0f, -0.08f, -1f), RotationDegrees = new(0f, 180f, 0f), FontSize = 22, PixelSize = 0.004f });
            return who;
        }).ToArray();
        for (int i = 0; i < 30; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (int i = 0; i < people.Length; i++)
            TalkMotion.On(people[i], (Skeleton3D)people[i].FindChildren("*", "Skeleton3D", true, false)[0]).Speak("suspicious", people[i].Position + new Vector3(0f, 1.6f, -5f), [(0.18f, all[i].Gesture)]);
        for (int i = 0; i < 40; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng(OS.GetCmdlineUserArgs()[0]);
        GetTree().Quit();
    }
}

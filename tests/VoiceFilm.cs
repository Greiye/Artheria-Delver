using System.Linq;
using System.Threading.Tasks;
using Godot;

// The recorded voices on film. shop: a whole talk with the weapon seller, who shows two weapons. lesson: the first Japanese phrases of the island lesson, one after another.
// Run: godot --write-movie voices.avi --fixed-fps 30 --path . res://tests/voice_film.tscn -- shop|lesson
// Prints FILM and the frame it begins at.
public partial class VoiceFilm : Node
{
    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        map.ProcessMode = ProcessModeEnum.Pausable;
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Frames(5);
        if (OS.GetCmdlineUserArgs().FirstOrDefault() == "lesson") await Lesson(player);
        else await Shop(map, player);
        await Frames(30);
        GetTree().Quit();
    }

    private async Task Shop(Node3D map, DemoPlayer player)
    {
        Chapter1.Open(player);
        var intro = map.GetNode<DelveIntro>("DelveIntro");
        await Frames(3);
        intro.Shot.End();
        await Frames(10);
        player.GoTo(DelveIntro.Site + new Vector3(-3.6f, 0.1f, 34f), Mathf.Pi / 2f, 8);
        await Frames(30);
        GD.Print($"FILM {Engine.GetFramesDrawn()}");
        await Frames(15);
        Input.ActionPress("interact");
        await Frames(3);
        Input.ActionRelease("interact");
        var talk = intro.Dialogue;
        for (int i = 0; i < 60 && !talk.IsActive; i++) await Frames(1);
        int[] answers = [0, 1, 3, 0];               // the longsword, another, the spear, that one
        for (int answered = 0; talk.IsActive;)
        {
            await Frames(3);
            while (talk.IsActive && (talk.Voice.Speaking || talk.Balloon.Typing)) await Frames(1);
            if (!talk.IsActive) break;
            GD.Print($"{talk.Balloon.Speaker}: {talk.Balloon.BodyText}");
            await Frames(25);
            if (talk.Balloon.ResponseCount == 0) talk.Balloon.Advance();
            else talk.Balloon.ChooseResponse(answers[Mathf.Min(answered++, answers.Length - 1)]);
        }
    }

    private async Task Lesson(DemoPlayer player)
    {
        var panel = LanguageCornerPanel.Open(this, default, player);
        GetViewport().Disable3D = true;             // the page covers the world
        panel.ShowLesson();
        await Frames(15);
        GD.Print($"FILM {Engine.GetFramesDrawn()}");
        await Frames(15);
        for (int i = 0; i < 6; i++)
        {
            Button Hear() => panel.FindChildren("*", "Button", true, false).Cast<Button>().Where(b => b.Text == "Hear it" && !b.IsQueuedForDeletion()).ElementAt(i);
            Hear().GrabFocus();
            await Frames(8);
            Hear().EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            Hear().GrabFocus();
            await Frames(55);
        }
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}

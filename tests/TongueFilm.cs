using System.Linq;
using System.Threading.Tasks;
using Godot;

// One whole talk in the Speakers' ring on film, with its sound: walk up, talk, listen, answer, until it is over.
// Run: godot --write-movie talk.avi --fixed-fps 30 --path . res://tests/tongue_film.tscn -- [language] [groups known] [answers, like 0,2]
// "Spanish" is Catfolk with real-world languages on. Prints FILM and the frame it begins at. With a folder last it saves a picture of every line there instead of waiting it out. "sheet 0 0 folder" pictures every word.
public partial class TongueFilm : Node
{
    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        string tongue = args.ElementAtOrDefault(0) ?? "Orcish", stills = args.ElementAtOrDefault(3);
        int level = int.Parse(args.ElementAtOrDefault(1) ?? "3"), answered = 0, shot = 0;
        int[] answers = [.. (args.ElementAtOrDefault(2) ?? "0,2").Split(',').Select(int.Parse)];
        if (tongue == "sheet") { await Sheet(stills); return; }
        if (tongue == "Spanish") (tongue, Tongues.RealWorld) = ("Catfolk", true);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(map);
        await Frames(20);
        var player = map.GetNode<DemoPlayer>("Player");
        var ring = SpeakersRing.Open(player);
        ring.Level = level;
        Vector3 to = ring.People[tongue].Position, way = to.Normalized();
        player.GoTo(SpeakersRing.Site + to - way * 5f, Mathf.Atan2(-way.X, -way.Z), 8);
        await Frames(75);
        GD.Print($"FILM {Engine.GetFramesDrawn()}");
        await Frames(20);
        Input.ActionPress("forward");
        for (int i = 0; i < 120 && player.GlobalPosition.DistanceTo(SpeakersRing.Site + to) > 2.3f; i++) await Frames(1);
        Input.ActionRelease("forward");
        await Frames(25);
        ring.Talk(tongue);
        var talk = ring.Talking;
        while (IsInstanceValid(talk) && talk.IsActive)
        {
            await Frames(3);
            while (IsInstanceValid(talk) && talk.IsActive && (talk.Voice.Speaking || talk.Balloon.Typing) && stills == null) await Frames(1);
            if (!IsInstanceValid(talk) || !talk.IsActive) break;
            await Frames(35);
            if (stills != null) { talk.Balloon.CompleteTyping(); await Frames(2); GetViewport().GetTexture().GetImage().SavePng($"{stills}/{tongue}{level}_{shot++}.png"); }
            GD.Print($"{talk.Balloon.Speaker}: {talk.Balloon.BodyText}");
            if (talk.Balloon.ResponseCount == 0) { talk.Balloon.Advance(); continue; }
            await Frames(stills == null ? 40 : 1);
            talk.Balloon.ChooseResponse(answers[Mathf.Min(answered++, answers.Length - 1)]);
        }
        await Frames(45);
        GetTree().Quit();
    }

    // Every word of every language on one page
    private async Task Sheet(string to)
    {
        var page = new ColorRect { Color = new("eee6cf") };
        page.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(page);
        Vector2 room = GetViewport().GetVisibleRect().Size;
        float side = Mathf.Min(room.X / 20f, (room.Y - 40f) / 12f);
        for (int t = 0; t < Tongues.All.Length; t++)
            for (int i = 0; i < 40; i++)
            {
                Vector2 at = new(i % 20 * side, (t * 2 + i / 20) * side + t * 6f);
                page.AddChild(new GlyphArt { Tongue = Tongues.All[t], Word = Tongues.All[t].Words[i], Position = at, Size = new(side, side) });
            }
        await Frames(5);
        GetViewport().GetTexture().GetImage().SavePng($"{to}/sheet.png");
        GetTree().Quit();
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}

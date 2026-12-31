using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SkillTree;

// Stills of the island teacher in her tavern corner and every page of the
// corner conversation. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/language_corner_shots.tscn -- out=/tmp/language
public partial class LanguageCornerShots : Node
{
    private DemoPlayer _player;
    private DelveIntro _intro;
    private string _dir;

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _dir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "/tmp/language";
        DirAccess.MakeDirRecursiveAbsolute(_dir);
        OptionsStore.File = "user://language_corner_shots.cfg";
        LanguageCornerStore.MasteryFile = "user://language_corner_shots_mastery.json";
        foreach (string file in new[] { OptionsStore.File, LanguageCornerStore.MasteryFile })
        {
            string path = ProjectSettings.GlobalizePath(file);
            if (File.Exists(path)) File.Delete(path);
        }
        // A player mid-puzzle: every word seen twice, most guessed, a few hearts
        var who = new LanguageCharacter { Hearts = 2 };
        for (int i = 0; i < Elven.Scenes.Length; i++) who.See(i);
        foreach (var w in Elven.Of(Elven.Greetings)) who.Guess(w.Id, w.Gloss);
        who.Guess("yes", "please");
        who.Guess("please", "yes");
        LanguageCornerStore.SaveCharacter(who);
        LanguageCornerStore.SaveMastery(new LanguageMastery { LessonSessions = 1 });

        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        map.ProcessMode = ProcessModeEnum.Pausable;
        _player = map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        Chapter1.Open(_player);
        _intro = map.GetNode<DelveIntro>("DelveIntro");
        await Frames(30);
        _intro.Shot?.End();
        await Frames(20);
        Input.ActionPress("hud_all");
        await Frames(3);
        Input.ActionRelease("hud_all");

        _player.Task = "";
        // Her corner, from across the taproom
        _player.GoTo(DelveIntro.Site + new Vector3(3.4f, 0.1f, 63.6f), -2.2f, 8);
        await Frames(30);
        await Shot("0_corner", new(2.6f, 2.1f, 62.4f), new(7f, 1f, 66.4f));

        var panel = LanguageCornerPanel.Open(_intro, LanguageMode.Both, _player, _intro.Teacher);
        await Frames(10);
        await Shot("1_menu");
        panel.ShowChat();
        await Frames(60);
        panel.ShowMenu();                                                       // again, without the first talk's note
        panel.ShowChat();
        await Frames(25);
        await Shot("2_chat");
        panel.ShowNotebook();
        await Frames(10);
        await Shot("3_notebook");

        // Page locked in, for the sentence reply
        foreach (var w in Elven.Words) panel.Character.Validated.Add(w.Id);
        panel.ShowSentence();
        await Frames(10);
        await Shot("4_sentence");
        panel.ShowLesson();
        await Frames(10);
        await Shot("5_lesson");
        panel.ShowKana();
        await Frames(10);
        await Shot("6_kana");
        foreach (string g in new[] { Elven.Greetings, Elven.Things, Elven.Warnings }) foreach (var w in Elven.Of(g)) panel.Character.Validated.Remove(w.Id);
        _player.Learning.GiveWords(Elven.Things);
        panel.Close();
        await Frames(5);
        var stone = LanguageCornerPanel.Read(_intro, _player, Elven.TempleStone);
        await Frames(10);
        await Shot("7_stone_page");
        stone.Close();
        await Frames(5);
        var tree = SkillTreeScreen.Open(_player);
        await Frames(10);
        var words = SkillTreeData.Node(SkillTreeData.IdOfWords(Elven.Warnings));
        typeof(SkillTreeScreen).GetProperty("Selected").SetValue(tree, words.Id);
        tree.Look(new(words.X, words.Y), 1.3f);
        await Frames(5);
        await Shot("8_tree");
        GD.Print("language shots done, teacher made: ", _intro.Teacher != null);
        GetTree().Quit();
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Shot(string name, Vector3? from = null, Vector3? to = null)
    {
        Camera3D camera = null;
        if (from is { } eye)
        {
            _intro.AddChild(camera = new Camera3D { Far = 300f });
            camera.LookAtFromPosition(DelveIntro.Site + eye, DelveIntro.Site + to.Value);
            camera.MakeCurrent();
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
        GD.Print("shot ", name);
        if (camera != null) { _player.Camera.Camera.MakeCurrent(); camera.QueueFree(); }
    }
}

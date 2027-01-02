using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Pictures of the player's book. Run windowed: res://tests/field_book_shots.tscn -- out=/tmp/book page=Map|Journal|Tasks|Codex|Pack|Skills [dark=1] [steps=3] [film=1] [fight=1]. With clip=1 and --write-movie it opens, turns a page and closes, and says where that starts
public partial class FieldBookShots : Node
{
    public override async void _Ready()
    {
        string Arg(string key, string none = "") => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? none;
        string page = Arg("page", "Map"), dir = Arg("out", "/tmp/book");
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Frames(2);
        RenderingServer.RenderLoopEnabled = false;      // nothing to see yet. Needs --fixed-fps
        if (Arg("dark") == "1")
        {
            player.UseClass("Fighter");
            Chapter1.Open(player, 3);
            await Frames(20);
            for (int i = 0; i < 400 && !player.CanProcess(); i++) await Frames(1);
        }
        if (Arg("fight") == "1")
        {
            // Sword in hand, and a foe as near as one gets
            player.LineUp = DemoPlayer.EveryWeapon;
            player.Enemies = true;
            player.DummyDrive = 0f;
            await Frames(10);
            player.UseClass("Fighter");
            var foe = player.Dummies.First(d => d.Mode == DummyMode.Sword);
            player.GlobalPosition = foe.GlobalPosition + foe.Combatant.Facing * 1f;
            player.LookAt(foe.GlobalPosition with { Y = player.GlobalPosition.Y });
            if (!player.Classes.Sword.Drawn) player.Classes.ToggleSword();
        }
        await Frames(90);
        if (Arg("pictures") != "") OptionsPage.PicturesFrom = Arg("pictures");
        var menu = FieldBookMenu.Of(player);
        menu.Seen.LookAll();
        if (Arg("clip") == "1")
        {
            RenderingServer.RenderLoopEnabled = true;
            GD.Print("clip from ", Engine.GetProcessFrames());
            await Frames(15);
            menu.Open(page);
            await Frames(35);
            menu.Reader.TurnTo(menu.Reader.At + 1);
            await Frames(35);
            menu.Reader.Close();
            await Frames(30);
            GetTree().Quit();
            return;
        }
        menu.Open(page);
        int shot = 0;
        async Task Shot(string name)
        {
            RenderingServer.RenderLoopEnabled = true;
            RenderingServer.ForceDraw();
            await Frames(1);
            GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
        }
        if (Arg("film") == "1")
        {
            RenderingServer.RenderLoopEnabled = true;
            for (int i = 0; i < 30; i += 3) { await Frames(3); await Shot($"film-{shot++:00}"); GD.Print("film ", shot - 1, " inside ", player.Camera.Inside, " body ", player.Visual.Visible); }
            await Frames(20);
            menu.Reader.TurnTo(menu.Reader.At + 1);
            for (int i = 0; i < 24; i += 4) { await Frames(3); await Shot($"film-{shot++:00}"); }
            await Frames(20);
            menu.Reader.Close();
            for (int i = 0; i < 24; i += 3) { await Frames(2); await Shot($"film-{shot++:00}"); GD.Print("film ", shot - 1, " inside ", player.Camera.Inside, " body ", player.Visual.Visible); }
        }
        else
        {
            await Frames(50);
            for (int i = 0; i < int.Parse(Arg("steps", "0")); i++) menu.Reader.Leaf.Step(1);
            // into=4 opens the picture picked, and goes that many rows down its page
            if (Arg("into") != "")
            {
                menu.Reader.Leaf.Hear(new InputEventAction { Action = "ui_accept", Pressed = true });
                await Frames(40);
                for (int i = 0; i < int.Parse(Arg("into")); i++) menu.Reader.Leaf.Step(1);
            }
            RenderingServer.RenderLoopEnabled = true;
            await Frames(6);
            await Shot(page.ToLower());
        }
        GD.Print("shot ", page, " draws ", Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame));
        // Idle: how many pictures are drawn in a second of nothing
        int drawn = Engine.GetFramesDrawn();
        RenderingServer.RenderLoopEnabled = true;
        await Frames(12);
        GD.Print("idle 12 steps: ", Engine.GetFramesDrawn() - drawn, " frames drawn, low ", OS.LowProcessorUsageMode);
        // As the window's own cross does it: quitting while the book lies still has hung before
        GetTree().Root.PropagateNotification((int)NotificationWMCloseRequest);
        await Frames(30);
        GetTree().Quit();
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}

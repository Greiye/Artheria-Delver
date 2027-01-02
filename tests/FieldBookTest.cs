using System;
using System.Linq;
using System.Threading.Tasks;
using FieldBook;
using Godot;
using PaperJournal;
using ParkourMovement;

// The player's book: it comes up in first person with the game stopped, its tabs and pages turn by pad, keys and mouse, each page shows what it
// should, and everything is as it was once it is down.
// Run: godot --headless --fixed-fps 60 --path . res://tests/field_book_test.tscn
public partial class FieldBookTest : Node
{
    private int _failures;
    private DemoPlayer _player;
    private Node3D _map;
    private FieldBookMenu _menu;
    private Reader Reader => _menu.Reader;

    private void Check(string what, bool ok, string saw = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")} {what}   {saw}");
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        GetWindow().Size = new(1280, 720);      // without a display it is a small square
        try { await Load(); Words(); await Opens(); await Tabs(); await Options(); await Mouse(); await Walls(); await Draws(); await Goes(); await Story(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private async Task Until(Func<bool> ready, int most = 240) { for (int i = 0; i < most && !ready(); i++) await Frames(1); }
    private async Task Open(string tab) { _menu.Open(tab); await Until(() => Reader.Settled); }
    private async Task Shut() { Reader.Close(); await Until(() => !Reader.IsOpen); await Frames(2); }

    private async Task Key(string action)
    {
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
        await Frames(2);
    }

    private async Task Pad(JoyButton button)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
        await Frames(2);
    }

    private async Task Mouse(Vector2 at, MouseButton button = MouseButton.None, bool pressed = true, MouseButtonMask held = 0)
    {
        if (button == MouseButton.None) Reader._Input(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = held });
        else Reader._Input(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = pressed, ButtonMask = held });
        await Frames(1);
    }

    private void Words()
    {
        string bad = string.Join(", ", Codex.All.Where(e => MoveList.Fill(e.Text, true) is var t && (t.Contains('{') || t.Contains("not bound"))).Select(e => $"{e.Name}: {MoveList.Fill(e.Text, true)}"));
        Check("Every button a lesson names exists", bad == "", bad);
        Check("No two entries share a name", Codex.All.Select(e => e.Id).Distinct().Count() == Codex.All.Length);
        Check("Every entry is under a heading", Codex.All.All(e => Codex.Groups.Contains(e.Group)));
    }

    private async Task Load()
    {
        foreach (string path in new[] { CodexWatch.Path }) if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path);
        foreach (string folder in new[] { "user://journal", "user://maps/the-temple" }) if (DirAccess.DirExistsAbsolute(folder)) foreach (string file in DirAccess.GetFilesAt(folder)) DirAccess.RemoveAbsolute(folder.PathJoin(file));
        _map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        _map.ProcessMode = ProcessModeEnum.Pausable;     // this test goes on while the game stands still
        AddChild(_map);
        _player = _map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(60);
        _menu = FieldBookMenu.Of(_player);
        await Frames(2);
    }

    private async Task Opens()
    {
        var hud = _map.GetNode<CanvasLayer>("HUD");
        var (view, at, mouse) = (_player.Camera.View, _player.GlobalPosition, Input.MouseMode);
        Check("It opens", _menu.Open("Tasks") && GetTree().Paused && Reader.Leaf.Tab == "Tasks");
        int frames = 0;
        for (; frames < 240 && !Reader.Settled; frames++) await Frames(1);
        Check("And is still within a second", Reader.Settled && frames < 60, $"{frames} frames");
        Check("In first person", _player.Camera.View == CameraView.FirstPerson && GetViewport().GetCamera3D() == Reader.Camera && Reader.Camera.GlobalPosition.DistanceTo(_player.Camera.Camera.GlobalPosition) < 0.02f);
        // KORI's clothes are put on after the camera has cut the head off the first ones
        var body = (MeshInstance3D)_player.FindChild("KORI", true, false);
        var head = body.GetParent().GetChildren().OfType<MeshInstance3D>().Where(m => m != body && m.Name.ToString().StartsWith("KORIHead") && !m.IsQueuedForDeletion()).ToArray();
        int Highest(Mesh mesh) { var a = mesh.SurfaceGetArrays(0); var v = a[(int)Mesh.ArrayType.Vertex].AsVector3Array(); return a[(int)Mesh.ArrayType.Index].AsInt32Array().Count(i => v[i].Y > 2.5f); }
        Check("The player's own head is not in the way", head is [{ CastShadow: GeometryInstance3D.ShadowCastingSetting.ShadowsOnly }] && Highest(body.Mesh) < Highest(head[0].Mesh) / 5, $"{head.Length} heads, {Highest(body.Mesh)} of it left on the body");
        Check("With the overlays out of the way", !hud.Visible);
        float high = Reader.Camera.GetViewport().GetVisibleRect().Size.Y;
        float top = Reader.Camera.UnprojectPosition(Reader.Book.ToGlobal(new(0f, Reader.Book.FullHigh - Book.High * 0.5f, 0f))).Y, low = Reader.Camera.UnprojectPosition(Reader.Book.ToGlobal(new(0f, -Book.High * 0.5f, 0f))).Y;
        Check("Over about 95% of the height", (low - top) / high is > 0.9f and < 1f && top >= 0f && low <= high, $"{(low - top) / high:0.00}");
        var ik = _player.Weapons.Ik;
        Check("Both hands on it", ik.Left.Weight > 0.99f && ik.Right.Weight > 0.99f, $"{ik.Left.Weight} {ik.Right.Weight} near {Reader.Near}");
        Check("And nothing is drawn while nothing changes", OS.LowProcessorUsageMode && !_player.Camera.CanProcess() && !_player.Weapons.Skeleton.CanProcess(), $"{OS.LowProcessorUsageMode} {_player.Camera.CanProcess()} {_player.Weapons.Skeleton.CanProcess()}");
        Check("Not twice", !_menu.Open("Map"));
        // B, on letting go
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = true });
        await Frames(3);
        Check("B held doesn't close it yet", !Reader.Closing);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = false });
        await Until(() => !Reader.IsOpen);
        Check("B closes it", !Reader.IsOpen && !GetTree().Paused && !Reader.Book.Visible);
        Check("And everything is as it was", _player.Camera.View == view && hud.Visible && Input.MouseMode == mouse && !OS.LowProcessorUsageMode && GetViewport().GetCamera3D() == _player.Camera.Camera && _player.GlobalPosition.DistanceTo(at) < 0.05f);
        await Frames(5);
        Check("The hands are free", _player.Weapons.Ik.Left.Weight < 0.01f);
        await Open("Map");
        var pause = new InputEventAction { Action = "pause", Pressed = true };
        Input.ParseInputEvent(pause);
        await Frames(2);
        Check("The old menu doesn't hear the pause button", !_map.GetNode<PauseMenu>("PauseMenu").Visible);
        Input.ParseInputEvent(new InputEventAction { Action = "pause", Pressed = false });
        await Until(() => !Reader.IsOpen);
        Check("It closes the book", !Reader.IsOpen && !GetTree().Paused && !_map.GetNode<PauseMenu>("PauseMenu").Visible);
    }

    private async Task Tabs()
    {
        Check("Inventory, journal and skill tree come first", Reader.Leaves.Take(3).Select(l => l.Tab).SequenceEqual(["Inventory", "Journal", "Skill tree"]), string.Join(", ", Reader.Leaves.Select(l => l.Tab)));
        await Open("Inventory");
        await Pad(JoyButton.RightShoulder);
        await Frames(3);
        Check("RB turns to the next tab", Reader.Leaf.Tab == "Journal" && Reader.Book.Open == 1 && Reader.Book.Turning);
        await Until(() => Reader.Settled);
        Check("The page comes to lie", !Reader.Book.Turning);
        await Pad(JoyButton.LeftShoulder);
        await Pad(JoyButton.LeftShoulder);
        await Until(() => Reader.Settled);
        Check("LB twice in a hurry goes back two, round the end", Reader.Leaf.Tab == "Options", Reader.Leaf.Tab);

        // The options are pictures, three by three on each side
        var gallery = (Gallery)Reader.Leaf;
        Check("A picture for each part of the options", gallery.Rows.Count is > 9 and <= Gallery.OnSpread && gallery.At == 0, $"{gallery.Rows.Count}");
        for (int i = 0; i < 3; i++) await Key("ui_right");
        Check("Right goes across the fold", gallery.At == 9 && Gallery.Place(9).Position.X > Book.Across / 2, $"{gallery.At}");
        await Key("ui_down");
        await Key("ui_left");
        Check("Down, and left back across it", gallery.At == 5, $"{gallery.At}");
        for (int i = 0; i < 4; i++) await Key("ui_right");
        await Key("ui_down");
        Check("Where no picture is, the last one of that line", gallery.At == gallery.Rows.Count - 1, $"{gallery.At} of {gallery.Rows.Count}");
        Check("One page is shown", Reader.Leaves.Count(l => l.Visible) == 1);
        Check("Buttons are called by the pad's names", Reader.Pad && Reader.ButtonName("back") == PadButtons.Name(JoyButton.B));
        foreach (var leaf in Reader.Leaves)
        {
            Reader.TurnTo(Reader.Leaves.ToList().IndexOf(leaf));
            await Until(() => Reader.Settled);
            for (int i = 0; i < 5; i++) await Pad(JoyButton.DpadDown);
            await Frames(2);
        }
        Check("Every page opens and takes the D-pad", Reader.IsOpen && Reader.Leaf == Reader.Leaves[^1]);
        await Shut();
    }

    // The screen point that looks at a point of the sheet, by halving
    private Vector2 Seen(Vector2 sheet)
    {
        var screen = GetViewport().GetVisibleRect().Size;
        Vector2 best = screen * 0.5f;
        float step = screen.X * 0.5f;
        float Off(Vector2 p) => Reader.Book.PointAt(Reader.Camera.ProjectRayOrigin(p), Reader.Camera.ProjectRayNormal(p)) is { } at ? at.DistanceTo(sheet) : 1e6f;
        for (; step > 0.05f; step *= 0.7f)
            foreach (var way in new[] { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down }) if (Off(best + way * step) < Off(best)) best += way * step;
        return best;
    }

    private async Task Options()
    {
        var menu = _map.GetNode<PauseMenu>("PauseMenu");
        Input.ParseInputEvent(new InputEventAction { Action = "pause", Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventAction { Action = "pause", Pressed = false });
        await Until(() => Reader.Settled);
        Check("The pause button brings the book, open at its options", Reader.IsOpen && Reader.Leaf.Tab == "Options" && !menu.Visible && GetTree().Paused);
        var page = (OptionsPage)Reader.Leaf;
        async Task Into(string picture)
        {
            page.Go(page.Rows.ToList().FindIndex(r => r.Text == picture));
            await Key("ui_accept");
            await Until(() => Reader.Settled);
        }
        async Task Back() { await Key("ui_cancel"); await Until(() => Reader.Settled); }
        int Line(string starts) => page.Rows.ToList().FindIndex(r => r.Text.StartsWith(starts));

        await Into("Movement");
        Check("A picture opens its page of settings", page.Title == "Movement" && page.Picked?.Text == "Stamina", $"{page.Title}: {page.Picked?.Text}");
        Check("Every row the menu has there, the folded ones too", page.Rows.Count(r => !r.Heading) == menu.Settings("Movement").Count(s => s.Control is not Label) && Line("Handstand walking speed") > 0, $"{page.Rows.Count}");
        bool stamina = _player.Motor.UseStamina;
        await Key("ui_accept");
        Check("The accept button flips a switch", _player.Motor.UseStamina != stamina);
        await Key("ui_accept");
        Check("And back", _player.Motor.UseStamina == stamina);
        page.Go(Line("Handstand walking speed"));
        float speed = _player.Motor.HandstandSpeed;
        await Key("ui_right");
        Check("Right takes a slider up a step, and the row says so", Mathf.IsEqualApprox(_player.Motor.HandstandSpeed, speed + 0.1f, 0.001f) && page.Picked.Text.EndsWith($"{speed + 0.1f:0.0} m/s"), page.Picked.Text);
        await Key("ui_left");
        Check("Left takes it down again", Mathf.IsEqualApprox(_player.Motor.HandstandSpeed, speed, 0.001f), $"{_player.Motor.HandstandSpeed}");
        page.Go(Line("Flip with left or right"));
        string flips = page.Picked.Note;
        await Key("ui_right");
        Check("And a list of choices to the next one", page.Picked.Note != flips && page.Picked.Note != "", $"{flips} -> {page.Picked.Note}");
        await Key("ui_left");
        await Back();
        Check("Back goes to the pictures, on the one it came from", Reader.IsOpen && page.Title == "Options" && page.Picked?.Text == "Movement", $"{page.Title}: {page.Picked?.Text}");

        var empty = new System.Collections.Generic.List<string>();
        foreach (string picture in new[] { "Class", "Moves and buttons", "Combat", "Classes", "World", "Practice", "Graphics", "Sound", "Camera and screen", "System", "Developer" })
        {
            await Into(picture);
            if (page.Title != picture || page.Rows.Count(r => !r.Heading) < 3) empty.Add(picture);
            await Back();
        }
        Check("Each of the others has its page", empty.Count == 0, string.Join(", ", empty));

        await Into("Graphics");
        page.Go(Line("Preset"));
        int preset = SceneTuning.GraphicsSettings.Preset;
        await Key(preset > 0 ? "ui_left" : "ui_right");
        Check("The graphics preset is set from its page", SceneTuning.GraphicsSettings.Preset != preset);
        await Key(preset > 0 ? "ui_right" : "ui_left");
        await Back();

        page.Go(page.Rows.Count - 1);
        await Key("ui_accept");
        Check("Quit asks once more first", Reader.IsOpen && !Reader.Closing && page.Picked.Text == "Quit" && page.Picked.Note.Contains("again"), page.Picked.Note);
        await Key("ui_left");
        await Frames(2);
        Check("And forgets it when something else is picked", !page.Rows.Any(r => r.Note.Contains("again")));

        OptionsPage.WoundCare = null;
        page.Refill();
        page.Go(0);
        await Key("ui_accept");
        Check("Wound care waits for its game", Reader.IsOpen && !Reader.Closing && page.Title == "Options");
        DemoPlayer treated = null;
        OptionsPage.WoundCare = who => treated = who;
        page.Refill();
        await Key("ui_accept");
        await Until(() => !Reader.IsOpen);
        await Frames(2);
        Check("Once it is there, it is opened with the book away", treated == _player && !GetTree().Paused);
        OptionsPage.WoundCare = player => WoundCareScreen.Open(player);

        await Open("Options");
        await Into("Closet");
        await Until(() => !Reader.IsOpen);
        await Frames(3);
        var closet = GetTree().Root.GetNodeOrNull<Closet>("Closet");
        Check("The closet opens in place of the book", closet != null && !Reader.IsOpen, $"{closet != null}");
        closet?.Free();
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        await Frames(2);
    }

    private async Task Mouse()
    {
        await Open("Map");
        Vector2 third = Seen(new(Leaf.Left + 100f, Leaf.Top + Leaf.FirstRow + 2 * Leaf.RowHigh - 12f));
        await Mouse(third, MouseButton.Left);
        Check("A click picks a row", Reader.Leaf.At == 2, $"{Reader.Leaf.At}");
        await Mouse(third, MouseButton.WheelDown);
        Check("The wheel goes on", Reader.Leaf.At == 3);
        await Mouse(Seen(Reader.Book.TabRect(5).GetCenter()), MouseButton.Left);
        await Until(() => Reader.Settled);
        Check("A click on the brass turns to it", Reader.Leaf.Tab == "Codex", Reader.Leaf.Tab);
        Check("Beside the book there is nothing", Reader.Book.PointAt(Reader.Camera.GlobalPosition, Reader.Camera.ProjectRayNormal(new(1f, GetViewport().GetVisibleRect().Size.Y * 0.5f))) == null, $"{Reader.Book.PointAt(Reader.Camera.GlobalPosition, Reader.Camera.ProjectRayNormal(new(1f, GetViewport().GetVisibleRect().Size.Y * 0.5f)))} of {GetViewport().GetVisibleRect().Size}");
        await Shut();
    }

    private async Task Walls()
    {
        var wall = new StaticBody3D { CollisionLayer = 1 };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(4f, 4f, 0.2f) } });
        _map.AddChild(wall);
        wall.GlobalPosition = _player.GlobalPosition - _player.GlobalBasis.Z * 0.6f + Vector3.Up;
        await Frames(10);
        await Open("Map");
        var far = Reader.Camera.GlobalPosition.DistanceTo(Reader.Book.GlobalPosition);
        Check("At a wall it is held nearer, and looks as large", Reader.Near < 0.9f && far < 0.6f, $"{Reader.Near:0.00}, {far:0.00} m");
        Check("With no hands in the picture", _player.Weapons.Ik.Left.Weight < 0.01f);
        await Shut();
        wall.QueueFree();
        await Frames(10);
    }

    private async Task Draws()
    {
        await Open("Journal");
        var page = (JournalPage)Reader.Leaf;
        Vector2 from = Seen(page.Drawing.On[1].Position + new Vector2(200f, 200f)), to = Seen(page.Drawing.On[1].Position + new Vector2(500f, 300f));
        await Mouse(from);
        await Mouse(from, MouseButton.Left, true, MouseButtonMask.Left);
        for (int i = 1; i <= 10; i++) await Mouse(from.Lerp(to, i / 10f), held: MouseButtonMask.Left);
        await Mouse(to, MouseButton.Left, false);
        bool Inked(SketchPage sheet) => Enumerable.Range(0, SketchPage.Wide / 4).Any(x => Enumerable.Range(0, SketchPage.High / 4).Any(y => sheet.InkAt(x * 4, y * 4) > 0));
        Check("Charcoal marks the page under the mouse", page.Drawing.Journal.Page == 1 && Inked(page.Drawing.Journal.Sheet), $"page {page.Drawing.Journal.Page + 1}");
        await Pad(JoyButton.DpadRight);
        await Until(() => Reader.Settled);
        Check("The D-pad turns the page", page.Spread == 1);
        await Shut();
        Check("What is drawn is kept", FileAccess.FileExists("user://journal/page_02.png") && !FileAccess.FileExists("user://journal/page_01.png"));
    }

    private async Task Goes()
    {
        await Open("Map");
        int to = Array.FindIndex(TestStations.All, s => s.Title == "Ledges");
        Reader.Leaf.Go(to + 1);
        await Pad(JoyButton.A);
        await Until(() => !Reader.IsOpen);
        await Frames(10);
        Check("A on the map goes there", _player.GlobalPosition.DistanceTo(TestStations.All[to].Position) < 1f, $"{_player.GlobalPosition}");
        await Open("Tasks");
        Check("The station's task is in the tasks", Reader.Leaf.Picked?.Text == "Ledges", Reader.Leaf.Picked?.Text);
        await Shut();
    }

    private async Task Story()
    {
        Check("The story is not known before it is met", !_menu.Seen.Known.Contains("Places/The market street"));
        Chapter1.Open(_player);
        await Frames(90);
        await Open("Tasks");
        Check("The first task is the Dealmaker", Reader.Leaf.Picked?.Text == "Find the Dealmaker" && QuestLog.Of(_player) is [{ Steps: [{ Done: false }] }], string.Join(" | ", QuestLog.Of(_player).Select(q => $"{q.Title} {q.Steps.Length}")));
        Reader.TurnTo(Reader.Leaves.ToList().FindIndex(l => l is MapPage));
        await Until(() => Reader.Settled);
        Check("There is no survey of the story's places", Reader.Leaf is MapPage { Surveyed: false });
        await Shut();
        await Until(() => _menu.Seen.Known.Contains("Places/The market street"), 120);
        Check("The market street is written down", _menu.Seen.Known.Contains("Places/The market street") && _menu.Seen.Fresh.Contains("Places/The market street"));
        var again = new CodexWatch { Player = _player };
        AddChild(again);
        Check("And remembered", again.Known.Contains("Places/The market street"));
        again.QueueFree();
    }
}

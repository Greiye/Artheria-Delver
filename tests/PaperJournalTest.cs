using System.Linq;
using System.Threading.Tasks;
using Godot;
using PaperJournal;
using ParkourClasses;
using ParkourMovement;

// The journal takes what is drawn, gives it back after a restart, and does nothing else.
public partial class PaperJournalTest : OpenWorldProbe
{
    private const string Folder = "user://journal_test";
    private int _ink;
    private int Ink(SketchPage page) { int sum = 0; for (int y = 0; y < SketchPage.High; y += 2) for (int x = 0; x < SketchPage.Wide; x += 2) if (page.InkAt(x, y) > 60) sum++; return sum; }

    private static void Clean()
    {
        if (!DirAccess.DirExistsAbsolute(Folder)) return;
        foreach (string file in DirAccess.GetFilesAt(Folder)) DirAccess.RemoveAbsolute(Folder.PathJoin(file));
        DirAccess.RemoveAbsolute(Folder);
    }

    protected override async Task Run()
    {
        Clean();
        var journal = World.Journal;
        journal.Folder = Folder;
        var clash = ButtonMap.Of(OpenWorld.JournalAction, true).Concat(ButtonMap.Of(OpenWorld.JournalAction, false)).ToArray();
        Check("it has a button and a key", clash.Length == 2);
        await Frames(20);
        await Tap(OpenWorld.JournalAction);
        Check("the button opens it", journal.IsOpen && Player.Reading && Player.WipClip == "read_book");
        await Frames(5);
        Check("the first page is blank", Ink(journal.Sheet) == 0);

        // A line, over several frames, by the mouse's own way in
        journal.MoveTo(new(200, 200), false, false);
        for (int i = 0; i <= 20; i++) { journal.MoveTo(new(200 + i * 20, 200 + i * 10), true, false); await Frames(1); }
        journal.MoveTo(new(600, 400), false, false);
        int line = Ink(journal.Sheet);
        Check("charcoal leaves a line", line > 100 && journal.Sheet.InkAt(400, 300) + journal.Sheet.InkAt(401, 300) + journal.Sheet.InkAt(400, 301) > 80, $"{line}");
        journal.MoveTo(new(400, 300), true, true);
        journal.MoveTo(new(400, 300), false, false);
        journal.MoveTo(new(400, 300), false, true); for (int i = 0; i < 8; i++) journal.MoveTo(new(396 + i, 300), false, true);
        journal.MoveTo(new(400, 300), false, false);
        Check("the eraser takes it off there and not elsewhere", journal.Sheet.InkAt(400, 300) < 30 && Ink(journal.Sheet) > line / 2, $"{journal.Sheet.InkAt(400, 300)}, {Ink(journal.Sheet)}");
        journal.Undo(); journal.Undo();
        Check("undo gives it back", Ink(journal.Sheet) == line, $"{Ink(journal.Sheet)}");
        journal.Undo();
        Check("and undoes the line", Ink(journal.Sheet) == 0);
        journal.MoveTo(new(100, 100), true, false); journal.MoveTo(new(500, 100), true, false); journal.MoveTo(new(500, 100), false, false);
        line = Ink(journal.Sheet);

        // The world goes on, the player doesn't
        Vector3 at = Player.GlobalPosition;
        var ferry = World.Ferry;
        float along = ferry.Along;
        Input.ActionPress(ButtonMap.Id("forward"));
        await Frames(60 * 8);
        Input.ActionRelease(ButtonMap.Id("forward"));
        Check("the player stands still and the world goes on", Player.GlobalPosition.DistanceTo(at) < 0.05f && ferry.Along != along && !GetTree().Paused);

        journal.Turn(1);
        Check("the next page is blank", journal.Page == 1 && Ink(journal.Sheet) == 0);
        journal.MoveTo(new(300, 500), true, false); journal.MoveTo(new(700, 500), true, false); journal.MoveTo(new(700, 500), false, false);
        journal.Turn(-5);
        Check("there is nothing before the first", journal.Page == 0 && Ink(journal.Sheet) == line);
        for (int i = 0; i < 20; i++) journal.Turn(1);
        Check("there are 12", journal.Page == Journal.Pages - 1 && Journal.Pages == 12);
        journal.Close();
        await Frames(5);
        Check("closing gives the player back", !Player.Reading && Player.WipClip == null && Player.WipClip == null);
        await GoBy([Me + new Vector3(0f, 0f, -3f)], false, 0.8f, 5f);
        Check("who walks on", Player.GlobalPosition.DistanceTo(at) > 1.5f);

        // Everything away and opened anew, as after quitting
        World.QueueFree();
        await Frames(10);
        World = OpenWorld.Open(Player);
        await Frames(20);
        World.Journal.Folder = Folder;
        World.OpenJournal();
        Check("the drawing is there after quitting", Ink(World.Journal.Sheet) == line, $"{Ink(World.Journal.Sheet)} of {line}");
        World.Journal.Turn(1);
        Check("on the second page too", Ink(World.Journal.Sheet) > 100);

        // Hurt or fighting
        World.Journal.Close();
        await Frames(5);
        World.Journal.Open(); Player.Reading = true;
        Player.Motor.StartRagdoll(Vector3.Zero);
        await Frames(5);
        Check("falling over closes it", !World.Journal.IsOpen && !Player.Reading);
        Clean();
    }
}

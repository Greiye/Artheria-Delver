using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;
using ParkourClasses;

// Tents: from the stall into the pack, where one may be pitched, the bed, sleeping until morning, packing up, and that the camp is kept.
// Run: godot --headless --fixed-fps 60 --path . res://tests/camping_test.tscn
public partial class CampingTest : OpenWorldProbe
{
    private Camp Camp => World.Camp;

    // Most checks are about what stands afterwards, so they skip the work
    private bool Pitch() { Camp.Pitch(); Camp.Work?.Skip(); return Camp.Standing != null; }
    private bool PackUp() { bool did = Camp.PackUp(); Camp.Work?.Skip(); return did; }

    private async Task Put(float x, float z, float yaw = 0f, float y = 0.1f)
    {
        Player.GoTo(World.At(x, y, z), yaw, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(20);
    }

    // Beside something to use, facing it
    private async Task By(Node3D use, Vector3 aside)
    {
        Vector3 at = use.GlobalPosition + aside;
        Player.GoTo(at with { Y = use.GlobalPosition.Y + 0.1f }, Mathf.Atan2(aside.X, aside.Z), 8);
        await Frames(15);
    }

    protected override async Task Run()
    {
        await Stall();
        await Places();
        await Bed();
        await Furnishing();
        await Kept();
        await Packing();
        await ByHand();
        await Wagon();
        await Fight();
    }

    private async Task Stall()
    {
        var small = Camp.GetNode<Interactable>("CampStall/tent_small");
        await By(small, Vector3.Left * 1.2f);
        Check("the stall offers the small tent", Player.InReach == small, Player.InteractPrompt);
        await Tap("interact");
        Check("which goes into the pack, on 4 squares", Player.Has("tent_small") && Player.Pack.Find("tent_small").Value.Size == new Vector2I(2, 2));
        await Tap("interact");
        Check("and back", !Player.Has("tent_small"));
        Player.Pocket(PackKind.Named("tent_small"));
        Player.Pocket(PackKind.Named("backpack"));      // the traveller's tent needs the backpack on
        Player.Pocket(PackKind.Named("tent_traveller"));
        Check("the traveller's tent takes 12", Player.Pack.Find("tent_traveller") is { } t && t.Size.X * t.Size.Y == 12);
    }

    private async Task Places()
    {
        Camp.Begin(TentKind.Small);
        await Frames(3);
        Check("not in town", Camp.Trouble == "too close to town", Camp.Trouble);
        Pitch();
        Check("so pressing there does nothing", Camp.Standing == null && Player.Has("tent_small"));

        await Put(121f, 200f, -Mathf.Pi / 2f);
        for (int i = 0; i < 40 && Camp.Trouble != "the ground is wet" && Camp.Trouble != "the ground is not flat"; i++) { Player.GlobalPosition += Vector3.Right * 0.25f; await Frames(1); }
        Check("not at the river's edge", Camp.Trouble is "the ground is wet" or "the ground is not flat" or "something is in the way", $"{Camp.Trouble} at {Me}");

        Input.ParseInputEvent(new InputEventAction { Action = "ui_cancel", Pressed = true });
        await Frames(3);
        Input.ParseInputEvent(new InputEventAction { Action = "ui_cancel", Pressed = false });
        Check("the cancel button puts it away, and the game goes on", Camp.Pitching == null && !GetTree().Paused);

        await Field(TentKind.Small);
        Check("open grass will do", Camp.Trouble == "", $"{Camp.Trouble} at {Me}");
        Check("the button says so, before anything else", Player.InteractPrompt.Contains("Pitch the small tent here"), Player.InteractPrompt);
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("out="))?[4..] is { } folder)
        {
            await Frames(90);
            GetViewport().GetTexture().GetImage().SavePng(folder + "/pitching.png");
            var screen = PackScreen.Open(Player);
            for (int i = 0; i < 12; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GetViewport().GetTexture().GetImage().SavePng(folder + "/pack.png");
            screen.Free();
        }
        // Something put there is in the way
        var crate = new StaticBody3D { Position = Camp.ToLocal(Player.GlobalPosition) + -Player.GlobalBasis.Z * 3f + Vector3.Up * 0.8f };
        crate.AddChild(new CollisionShape3D { Shape = new BoxShape3D() });
        Camp.AddChild(crate);
        await Frames(4);
        Check("but not on top of something", Camp.Trouble == "something is in the way", Camp.Trouble);
        crate.QueueFree();
        await Frames(4);
        await Tap("interact");
        Check("the player sets it up by hand", Camp.Busy && Player.ProcessMode == ProcessModeEnum.Disabled);
        await Frames(30);
        Press("interact");
        await Frames(3);
        Check("the button skips it", !Camp.Busy && Camp.Tent.Raised == 1f && Player.ProcessMode == ProcessModeEnum.Inherit && Player.Camera.Camera.Current);
        Check("the tent stands, and is out of the pack", Camp.Standing == TentKind.Small && !Player.Has("tent_small") && Camp.Pitching == null, $"{Camp.Standing?.Id} {Camp.Trouble}");
        Check("a second one is refused", Camp.Begin(TentKind.Traveller) != null && Camp.Pitching == null);
    }

    // South of the town, wherever there is room
    private async Task Field(TentKind kind)
    {
        foreach (var (x, z) in new[] { (110f, 200f), (110f, 215f), (80f, 205f), (60f, 215f), (165f, 180f), (170f, 200f) })
        {
            await Put(x, z);
            Camp.Begin(kind);
            await Frames(3);
            if (Camp.Trouble == "") return;
            GD.Print($"      {x}, {z}: {Camp.Trouble}");
        }
    }

    private async Task Bed()
    {
        // In by the door, on foot
        Vector3 door = Local(Camp.Tent.ToGlobal(new(0.3f, 0f, 2.6f))), back = Local(Camp.Tent.ToGlobal(new(0.35f, 0f, -0.2f)));
        await Put(door.X, door.Z, Camp.Tent.Rotation.Y, door.Y + 0.1f);
        bool walked = await GoBy([back], false, 0.35f, 6f);
        await Frames(20);
        Check("one walks in by the door", walked && StandsFree(out _), $"{Camp.Tent.ToLocal(Player.GlobalPosition)}");
        Check("the canvas is see-through from inside", Camp.Tent.GetNode<MeshInstance3D>("Canvas0").MaterialOverride is StandardMaterial3D { Transparency: BaseMaterial3D.TransparencyEnum.Alpha });
        Check("the walls hold", !await GoBy([Local(Camp.Tent.ToGlobal(new(3f, 0f, -0.2f)))], false, 0.5f, 2f) && Camp.Tent.ToLocal(Player.GlobalPosition).X < 1f);

        var use = Camp.Tent.GetNode<Interactable>("BedUse");
        await By(use, Camp.Tent.GlobalBasis * new Vector3(0.9f, 0f, 0f));
        Check("without a bed there is no sleep", !Camp.Sleep() && Player.InteractPrompt.Contains("Lay out the bedroll"), Player.InteractPrompt);
        await Tap("interact");
        Check("the bed is laid by hand, which takes its time", Camp.Busy && !Camp.Sleep());
        await Until(() => !Camp.Busy, 15f);
        await Frames(10);
        Check("the bedroll is laid out", Camp.HasBed && Player.InteractPrompt.Contains("Sleep until morning"), Player.InteractPrompt);

        World.Segment = Segment.Dusk;
        var self = Player.Classes.Self;
        (self.Health, self.Stamina) = (30f, 5f);
        await Tap("interact");
        Check("asleep, the game waits", Camp.Sleeping && GetTree().Paused);
        await Until(() => !Camp.Sleeping, 6f);
        Check("it is morning, and one is healed", World.Segment == Segment.Morning && self.Health == self.MaxHealth && self.Stamina >= self.FullStamina - 1f && !GetTree().Paused, $"{World.Segment}, {self.Health}, {self.Stamina}");
        Check("sleeping by day also ends in the morning", Camp.Sleep());
        await Until(() => !Camp.Sleeping, 6f);
    }

    private CharacterStats Stats => Player.Classes.Self.Stats;
    private async Task Night() { Camp.Sleep(); await Until(() => !Camp.Sleeping, 6f); }

    // In the small tent, which has its bed by now: one place for a prop with a stat, two for others
    private async Task Furnishing()
    {
        Vector3 in_ = Local(Camp.Tent.ToGlobal(new(0.2f, 0f, 0.9f)));
        await Put(in_.X, in_.Z, Camp.Tent.Rotation.Y, in_.Y + 0.1f);
        Check("inside the door one can furnish it", Player.InteractPrompt.Contains("Furnish the tent"), Player.InteractPrompt);
        await Tap("interact");
        var screen = Camp.Decorating;
        Check("which shows the list", screen != null && Player.ProcessMode == ProcessModeEnum.Disabled);
        if (screen == null) return;
        await Frames(5);
        screen.Pick(DecorKind.Named("fire"));
        Check("the small tent takes nothing big", screen.Holding == null);
        // By its buttons: meat is the first of the list
        await Press2("ui_accept");
        Check("picked, it is where it fits", screen.Holding?.Id == "meat" && screen.Trouble == "", $"{screen.Holding?.Id} {screen.Trouble}");
        var was = screen.At;
        Input.ActionPress("ui_down"); await Frames(4); Input.ActionRelease("ui_down"); await Frames(4);
        Check("the stick moves it a step", Mathf.IsEqualApprox(screen.At.DistanceTo(was), TentDecor.Grid), $"{was} {screen.At}");
        screen.Shift(new Vector2(Camp.Tent.Kind.BedAt.X, Camp.Tent.Kind.BedAt.Z) - screen.At);
        Check("not on the bed", screen.Trouble == "the bed is there" && !screen.PutDown(), screen.Trouble);
        screen.Shift(new Vector2(0.75f, -1f) - screen.At);
        await Press2("ui_accept");
        Check("put down", screen.Holding == null && Camp.Decor.All.Count == 1 && Camp.Decor.StatsUsed == 1);
        screen.Pick(DecorKind.Named("candles"));
        Check("and its one place for stats is taken", screen.Holding == null);
        screen.Pick(DecorKind.Named("table"));
        bool crowded = false;
        foreach (float x in new[] { 0f, 0.25f, 0.5f }) { screen.Shift(new Vector2(x, 0.7f) - screen.At); crowded |= screen.Trouble == "no way to the bed"; }
        Check("the way to the bed stays open", crowded, screen.Trouble);
        screen.PutAway();
        screen.Pick(DecorKind.Named("stool"));
        screen.Shift(new Vector2(0.75f, 0.2f) - screen.At);
        Check("a stool beside it is fine", screen.PutDown(), screen.Trouble);
        Input.ActionPress("ui_cancel"); ParseCancel(true); await Frames(3); Input.ActionRelease("ui_cancel"); ParseCancel(false);
        await Frames(20);
        string why = "";
        Check("back to the game", Camp.Decorating == null && Player.ProcessMode == ProcessModeEnum.Inherit && StandsFree(out why), $"{Camp.Decorating} {Player.ProcessMode} {why}");

        int strength = Stats.Strength, other = Stats.Wisdom;
        await Night();
        Check("the night beside it makes one stronger for the day", Stats.Strength == strength + 1 && Stats.Wisdom == other && Camp.HasNode("MorningCard"), $"{strength} {Stats.Strength}");
        GameMode.Debug = true; GameMode.Debug = false;
        World.Segment = Segment.Dusk;
        Check("all day", Stats.Strength == strength + 1, $"{Stats.Strength}");
        World.Segment = Segment.Morning;
        Check("until the next morning", Stats.Strength == strength, $"{Stats.Strength}");
        await Night();

        // The rules, without the screen
        Worth("two of a kind count once", "rug rug", "Endurance +1");
        Worth("a small and a big one add up to three", "meat rack basin", "Strength +3, Charisma +1");
        var big = new TentDecor { Tent = TentKind.Great };
        int placed = 0, no = 0;
        foreach (var kind in DecorKind.All) { if (big.FreePlace(kind, Vector2.Zero) is { } at) { big.Add(kind, at.At, at.Turn); placed++; } else no++; }
        Check("the pavilion takes 5 with a stat and 9 others, and still has a way in", big.StatsUsed == 5 && big.OthersUsed == 9 && big.Free(big.ByTheDoor), $"{big.StatsUsed} {big.OthersUsed}, {no} left out");
        string text = big.Text;
        var again = new TentDecor { Tent = TentKind.Great };
        again.Read(text);
        Check("and is read back the same", again.Text == text && text.Length > 0);
        big.Free(); again.Free();
    }

    private void Worth(string name, string ids, string told)
        => Check(name, Camp.Told(DecorKind.Worth(ids.Split(' ').Select(DecorKind.Named))) == told, Camp.Told(DecorKind.Worth(ids.Split(' ').Select(DecorKind.Named))));
    private static void ParseCancel(bool down) => Input.ParseInputEvent(new InputEventAction { Action = "ui_cancel", Pressed = down });
    private async Task Press2(string action)
    {
        foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = down }); await Frames(3); }
    }

    private async Task Kept()
    {
        var was = Camp.Tent.Transform;
        string decor = Camp.Decor.Text;
        int strong = Stats.Strength;
        World.QueueFree();
        await Frames(10);
        Check("what a night gave counts only out here", Stats.Strength == strong - 1, $"{strong} {Stats.Strength}");
        World = OpenWorld.Open(Player);
        await Frames(20);
        Check("the camp is there after quitting, with its bed", Camp.Standing == TentKind.Small && Camp.HasBed && Camp.Tent.Transform.IsEqualApprox(was));
        Check("furnished as it was, and the night still counts", Camp.Decor.Text == decor && decor != "" && Stats.Strength == strong, $"{decor} / {Camp.Decor.Text}, {Stats.Strength}");
        Check("and the tent is not in the pack as well", !Player.Has("tent_small"));
    }

    private async Task Packing()
    {
        var use = Camp.Tent.GetNode<Interactable>("PackUp");
        Player.GoTo(use.GlobalPosition, 0f, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await By(use, Camp.Tent.GlobalBasis * new Vector3(0.3f, 0f, 1f));
        Check("it is packed up from outside", Player.InReach == use, Player.InteractPrompt);
        while (Player.Pack.Lay("full" + Player.Pack.All.Count, Vector2I.One)) { }
        await Tap("interact");
        Check("not with a full pack", Camp.Standing == TentKind.Small);
        foreach (var bit in Player.Pack.All.Where(l => l.Id.StartsWith("full")).ToArray()) Player.Pack.Lift(bit.Id);
        await Tap("interact");
        Camp.Work?.Skip();
        Check("back into the pack", Camp.Standing == null && Player.Has("tent_small"));

        await Field(TentKind.Traveller);
        Pitch();
        Check("the traveller's tent comes without a bed the first time", Camp.Standing == TentKind.Traveller && !Camp.HasBed, Camp.Trouble);
        PackUp();
        await Field(TentKind.Small);
        Pitch();
        Check("the small one remembers its bed", Camp.Standing == TentKind.Small && Camp.HasBed, Camp.Trouble);
        PackUp();
    }

    private static void Press(string action)
    {
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventAction { Action = ButtonMap.Id(action), Pressed = down });
    }

    // Every part of the tent and the player, as text
    private string Pose() => string.Join(" ", Camp.Tent.GetChildren().OfType<Node3D>().Select(n => $"{n.Visible}{n.Transform.Origin:0.00}{n.Transform.Basis.Scale:0.00}")) + $" {Player.GlobalPosition:0.0}";

    // All of it once without skipping, and the same seen from its end when it is skipped
    private async Task ByHand()
    {
        await Field(TentKind.Small);
        Pitch();
        await Frames(2);
        string skipped = Pose();
        PackUp();
        await Field(TentKind.Small);
        Camp.Pitch();
        var seen = new System.Collections.Generic.List<string>();
        float off = 0f;
        string worst = "";
        void Look()
        {
            if (Camp.Work is not { } work) return;
            if (seen.LastOrDefault() != work.Step) seen.Add(work.Step);
            if (work.Step is "walk" or "" || !work.Reached || work.HandsOff <= off) return;
            (off, worst) = (work.HandsOff, $"{work.Step} at {work.Done:0.00}");
        }
        async Task Through() { seen.Clear(); off = 0f; for (int i = 0; i < 60 * 80 && Camp.Busy; i++) { Look(); await Frames(1); } }
        await Through();
        await Frames(2);
        string[] steps = ["canvas", "pole", "pole", "pole", "raise", "peg", "peg", "peg", "peg", "bed", "things"];
        Check("canvas, poles, raising, pegs and bed, one after the other", seen.Where(s => s is not ("walk" or "")).SequenceEqual(steps), string.Join(" ", seen));
        Check("with the hands on them", off < 0.2f, $"{off:0.00} m off, {worst}");
        Check("it ends as it does when skipped", Pose() == skipped, string.Join(" | ", Pose().Split(" True").Zip(skipped.Split(" True")).Where(p => p.First != p.Second)));
        Check("and the player can walk", await GoBy([Me + Vector3.Back * 2f], false, 0.5f, 4f), $"{Me}");
        Camp.PackUp();
        await Through();
        Check("packing is the same backward", seen.Where(s => s is not ("walk" or "")).SequenceEqual(steps.Reverse()) && off < 0.2f, $"{string.Join(" ", seen)}, {off:0.00} m off, {worst}");
        Check("and the tent is in the pack", Camp.Standing == null && Player.Has("tent_small"));
    }

    // The guard of the camp on the cliff
    private async Task Fight()
    {
        await Put(230f, 230f, 0f, OpenWorld.CliffTop + 0.3f);
        await Frames(30);
        if (!KeptFoe.Here.Any(f => f.Foe != null)) { Check("there is a foe on the cliff", false, string.Join(", ", KeptFoe.Here.Select(f => Local(f.GlobalPosition)))); return; }
        var foe = KeptFoe.Here.First(f => f.Foe != null);
        Player.Classes.Self.Invulnerable = 99f;
        Player.GoTo(foe.Foe.GlobalPosition + Vector3.Back * 3f, 0f, 8);
        bool fights = await Until(() => foe.Fighting, 15f);
        Player.Pocket(PackKind.Named("tent_small"));
        Camp.Begin(TentKind.Small);
        await Frames(3);
        Check("nothing is pitched in a fight", fights && Camp.Trouble == "a fight is near", $"{fights}, {Camp.Trouble}");
        Camp.Cancel();
    }

    private async Task Wagon()
    {
        await Field(TentKind.Great);
        Check("the pavilion needs the wagon", Camp.Trouble == "too far from the wagon", Camp.Trouble);
        Camp.Cancel();
        bool stood = false;
        foreach (var (x, z) in new[] { (110f, 200f), (110f, 215f), (80f, 205f), (60f, 215f), (170f, 200f) })
        {
            await Put(x, z);
            World.Wagon.GlobalPosition = Player.GlobalPosition + new Vector3(5.5f, 0.3f, -3f);
            World.Wagon.LinearVelocity = Vector3.Zero;
            await Frames(30);
            Camp.Begin(TentKind.Great);
            await Frames(3);
            if (stood = Camp.Trouble == "") break;
            GD.Print($"      {x}, {z}: {Camp.Trouble}");
        }
        Pitch();
        Check("beside it, it goes up", stood && Camp.Standing == TentKind.Great, Camp.Trouble);
        World.Wagon.GlobalPosition += Vector3.Right * 30f;
        Check("and can't be packed up without it", !PackUp() && Camp.Standing == TentKind.Great);
        World.Wagon.GlobalPosition -= Vector3.Right * 30f;
        Check("only with it", PackUp() && Camp.Standing == null);
    }
}

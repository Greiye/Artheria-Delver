using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourWeapons;
using WeaponCrafting;
using Made = WeaponCrafting.Weapon;
using Slot = ParkourWeapons.Weapon;

// Starts every module from the start menu and comes back, then makes a weapon at the bench and fights with it
public partial class MenuTest : Node
{
    private int _bad;
    private void Check(string what, bool ok, string saw = "") { if (!ok) _bad++; GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : "  (" + saw + ")")}"); }
    private async Task Wait(int frames) { for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private T Now<T>() where T : Node => GetTree().CurrentScene as T;

    // How high the menu's column has to be, to stay on a window of the usual 648 under the margin of 40
    private float High() => ((Control)Now<StartMenu>().FindChild("Heading", true, false).GetParent()).GetCombinedMinimumSize().Y;
    private static void Send(InputEvent e) => Input.ParseInputEvent(e);
    private async Task Pad(JoyButton b, int held = 2)
    {
        Send(new InputEventJoypadButton { ButtonIndex = b, Pressed = true }); await Wait(held);
        Send(new InputEventJoypadButton { ButtonIndex = b, Pressed = false }); await Wait(2);
    }

    private async Task<bool> Until(Func<bool> done, int frames = 240) { for (int i = 0; i < frames && !done(); i++) await Wait(1); return done(); }

    public override async void _Ready()
    {
        PauseMenu.OpensBook = false;    // this is about the menu the book keeps its options in
        // Without a window the view is 64 pixels across. Give it the game's own size
        GetWindow().ContentScaleSize = new(1152, 648); GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        CraftedWeapons.Folder = "user://test_crafted";
        Clear();
        try { await Play(); } catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        Clear();
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private static void Clear() { foreach (var ending in new[] { WeaponBench.Ending, WeaponBench.BowEnding }) foreach (var f in WeaponBench.Newest(CraftedWeapons.Folder, 99, ending)) DirAccess.RemoveAbsolute(f); }

    // Works In Progress, Tutorials, Weapons, and the first class's lesson, all on the pad
    private async Task Lesson()
    {
        async Task Down(string to) { for (int i = 0; i < 12 && Now<StartMenu>().GetViewport().GuiGetFocusOwner()?.Name != to; i++) await Pad(JoyButton.DpadDown); await Pad(JoyButton.A); await Wait(2); }
        await Down("WorksInProgress"); await Down("Tutorials");
        Check("The lessons have a page", Now<StartMenu>().Page == StartMenu.LessonsPage, Now<StartMenu>().Page);
        Check("The long list has room, without the symbol", High() <= 608f, $"{High()} of 608");
        await Down("Tutorials-Weapons"); await Down("tutorial-Fighter");
        await Until(() => GetTree().CurrentScene?.GetNodeOrNull<Tutorial>("Tutorial") != null);
        await Wait(20);
        Check("A class's lesson opens with the pad", GetTree().CurrentScene?.GetNodeOrNull<Tutorial>("Tutorial") is { Teaches: "Fighter", Step: 0 });
        StartMenu.Back(GetTree());
        await Until(() => Now<StartMenu>() != null);
        await Wait(3);
    }

    private async Task Play()
    {
        var tree = GetTree();
        await Wait(1);
        // Outlives the scenes it opens
        tree.CurrentScene = null;
        Check("The game starts on the menu", ProjectSettings.GetSetting("application/run/main_scene").AsString() == StartMenu.Scene);
        tree.ChangeSceneToFile(StartMenu.Scene);
        await Until(() => Now<StartMenu>() != null);

        string[] Texts() => Now<StartMenu>().FindChildren("*", "Button", true, false).Cast<Button>().Where(b => b.IsVisibleInTree() && b is not OptionButton).Select(b => b.Text.Replace("  ›", "")).ToArray();
        string Lit() => Now<StartMenu>().GetViewport().GuiGetFocusOwner()?.Name;
        await Wait(3);
        Check("The first screen is six entries", Texts().SequenceEqual(["Campaign", "Works In Progress", "Systems", "Version changes", "Credits", "Quit"]), string.Join(", ", Texts()));
        await Pad(JoyButton.A); await Pad(JoyButton.A);
        Check("Campaign, Chapter 1, and its four parts", Texts().SequenceEqual([.. Chapter1.PartTitles.Skip(1), "Back"]), string.Join(", ", Texts()));
        await Pad(JoyButton.B);
        Check("B goes up one", Now<StartMenu>().Page == "Campaign" && Lit() == "Chapter1", $"{Now<StartMenu>().Page} {Lit()}");
        Send(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true }); await Wait(2);
        Send(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false }); await Wait(2);
        Check("So does Esc", Now<StartMenu>().Page == "Main menu" && Lit() == "Campaign", $"{Now<StartMenu>().Page} {Lit()}");
        Check("The symbol is over the title, and there is room for all of it", Now<StartMenu>().FindChild("Symbol", true, false) is TextureRect { Visible: true } && High() <= 608f, $"{High()} of 608");
        foreach (var button in Now<StartMenu>().FindChildren("*", "Button", true, false).Cast<Button>().Where(b => b.Text == "Credits")) button.EmitSignal(BaseButton.SignalName.Pressed);
        await Wait(2);
        Check("For the credits too", High() <= 608f, $"{High()} of 608");
        Check("The version is the newest merged pull request", BuildHistory.LatestPr > 0 && BuildHistory.Changes.Contains("#" + BuildHistory.LatestPr)
            && Now<StartMenu>().GetNode<Label>("VersionLabel").Text.EndsWith("PR #" + BuildHistory.LatestPr), $"{BuildHistory.LatestPr}");

        string[] bare = [.. Now<StartMenu>().FindChildren("*", "Button", true, false).Select(b => (string)b.Name).Where(n => (StartMenu.Modules.Any(m => m.Id == n) || StartMenu.Lessons.Any(l => l.Id == n) || n is "Campaign" or "Chapter1" or "WorksInProgress" || n.StartsWith("Tutorials")) && StartMenu.PictureOf(n) == null)];
        Check("Every place has its picture", bare.Length == 0, string.Join(", ", bare));
        await Lesson();

        foreach (var module in StartMenu.Modules)
        {
            var menu = Now<StartMenu>();
            await Wait(3);
            bool campaign = module.Id.StartsWith("chapter1");
            if (!campaign) await Pad(JoyButton.DpadDown);
            await Pad(JoyButton.A);
            if (campaign) await Pad(JoyButton.A);
            var page = menu.FindChild(menu.Page.Replace(" ", "") + "Page", true, false).GetChildren().Select(c => (string)c.Name).ToList();
            int n = page.IndexOf(module.Id);
            for (int i = 0; i < n; i++) await Pad(JoyButton.DpadDown);
            await Until(() => menu.GetViewport().GuiGetFocusOwner()?.Name == module.Id, 60);   // focus can land a frame late under load
            var lit = menu.GetViewport().GuiGetFocusOwner();
            Check($"{module.Title}: {n} down on the pad", lit?.Name == module.Id, lit?.Name);
            await Pad(JoyButton.A);
            if (campaign && n > 0)
            {
                Check($"{module.Title}: asks for a weapon first", menu.Page == "Choose your weapon" && Lit() == "Ware_longsword", $"{menu.Page} {Lit()}");
                for (int i = 0; i < n; i++) await Pad(JoyButton.DpadDown);
                await Pad(JoyButton.A);
            }
            Check($"{module.Title}: opens", await Until(() => tree.CurrentScene?.SceneFilePath == module.Scene), tree.CurrentScene?.SceneFilePath);
            await Wait(40);
            if (module.Scene == StartMenu.Bench) { await Pad(JoyButton.Start); }
            else
            {
                var player = tree.CurrentScene.GetNode<DemoPlayer>("Player");
                var stations = tree.CurrentScene.GetNode<TestStations>("Stations");
                string title = TestStations.All[stations.Current].Title;
                bool there = module.Id == "random" ? player.Task.StartsWith("Procedural Generation Course")
                    : module.Id == "open-world" ? OpenWorld.Now != null && player.GlobalPosition.DistanceTo(OpenWorld.Site + OpenWorld.Start) < 2f
                    : module.Id == "sunken-temple" ? SunkenTemple.Now != null && player.GlobalPosition.DistanceTo(SunkenTemple.Site + SunkenTemple.Start) < 2f
                    : module.Id.StartsWith("chapter1") ? tree.CurrentScene.GetNodeOrNull<Chapter1>("Chapter1") != null
                    : player.GlobalPosition.DistanceTo(TestStations.All[stations.Current].Position) < 2f;
                Check($"{module.Title}: stands there", there, $"{title}, {player.GlobalPosition}");
                if (campaign && n > 0) Check($"{module.Title}: with the weapon picked", player.Classes.Kit?.Definition.Name == DelveIntro.Wares[n].Class && !player.Bare, player.Classes.Kit?.Definition.Name);
                if (campaign && n == 0) Check("Part 1 starts with empty hands", player.Bare && player.Classes.Kit == null);
                if (module.Id == StartMenu.Training) Check("As the Default Fighter", player.Classes.Kit?.Definition.Name == "Fighter", player.Classes.Kit?.Definition.Name);
                var pause = tree.CurrentScene.GetNode<PauseMenu>("PauseMenu");
                await Pad(JoyButton.Start);
                Check($"{module.Title}: pauses", pause.Visible && tree.Paused);
                pause.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == "Main menu").EmitSignal(BaseButton.SignalName.Pressed);
            }
            Check($"{module.Title}: back to the menu", await Until(() => Now<StartMenu>() != null) && !tree.Paused && Engine.TimeScale == 1.0);
        }

        // What had entries of its own before: the same words after --module= still lead there
        foreach (var door in StartMenu.Doors)
        {
            StartMenu.Go(tree, door.Id);
            await Until(() => tree.CurrentScene?.SceneFilePath == StartMenu.Map && tree.CurrentScene.GetNodeOrNull("CraftedWeapons") != null);
            await Wait(20);
            var stations = tree.CurrentScene.GetNode<TestStations>("Stations");
            var at = TestStations.All[stations.Current];
            Check($"{door.Title}: still a door to it", (stations.Current > 0 || door.Id == "parkour") && tree.CurrentScene.GetNode<DemoPlayer>("Player").GlobalPosition.DistanceTo(at.Position) < 2f, at.Title);
            tree.Paused = false;
            StartMenu.Back(tree);
            await Until(() => Now<StartMenu>() != null);
        }

        // Make a knife with the gamepad's cursor on the bench
        StartMenu.Go(tree, "crafting");
        await Until(() => Now<Workshop>() != null);
        var bench = Now<Workshop>().Bench;
        var handle = Recipes.Handle("ash", 11, 0.12, 0.0135); var blade = Recipes.Blade(12);
        bench.Add(handle); bench.Add(blade); bench.Pick(handle); bench.Pick(blade);
        await Pad(JoyButton.DpadRight);
        Check("D-pad goes from the mat to binding", bench.At == Station.Bind, bench.At.ToString());
        Vector2 cursor = Vector2.Zero;
        Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = 0.6f }); await Wait(20);
        Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = 0f });
        Check("The help line names the pad's buttons", bench.Pad != null);
        Send(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true });
        await Until(() => bench.Charge > 0.88);
        Send(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = false }); await Wait(3);
        Check("Held and let go, it is tied", bench.Weapons.Count == 1, bench.Message);
        var made = bench.Held;
        Check("And kept", WeaponBench.Newest(CraftedWeapons.Folder, 9).Count() == 1);
        // A club and a hammer beside it
        bench.Handle = Recipes.Handle("hickory", 21, 0.56, 0.0150); bench.Head = Recipes.ClubHead("hickory", 22); var club = bench.Bind(0.9);
        bench.Handle = Recipes.Handle("hickory", 31, 0.42, 0.0155); bench.Head = Recipes.HammerHead(32); var hammer = bench.Bind(0.9);
        Check("A club and a hammer too", club != null && hammer != null, bench.Message);
        // A blank pulled long with the pad and finished as it is
        bench.Go(Station.Bench); await Wait(2);
        bench.Take(Blank.Billet, "ash"); await Wait(2);
        for (int i = 0; i < 24; i++) await Pad(JoyButton.RightShoulder, 1);
        Check("The pad pulls a blank long", bench.PullLength > 1.7, $"{bench.PullLength:F2} m");
        Recipes.Round(bench.Current, 0.016, bench.Current.Ends.lo, bench.Current.Ends.hi);
        await Pad(JoyButton.Y);
        var staff = bench.Held;
        Check("And finishes it as a staff", staff is { Head: null } && staff.Form.Name == "staff", $"{staff?.Name}, {bench.Message}");
        Check("Each weapon has its own file", WeaponBench.Newest(CraftedWeapons.Folder, 9).Count() == 4);
        // A bow, shot on the range beside the bench
        await Pad(JoyButton.DpadRight);
        await Until(() => bench.At == Station.Bow, 60);
        Check("D-pad goes on to the bow", bench.At == Station.Bow, bench.At.ToString());
        for (int i = 0; i < 4; i++) await Pad(JoyButton.LeftShoulder, 1);
        double limbs = bench.Bow.Length;
        Now<Workshop>().Fight(); await Wait(2);
        Check("A bow stays here for now", Now<Workshop>() != null, bench.Message);
        await Pad(JoyButton.DpadRight); await Wait(4);
        Check("Then to the range", bench.At == Station.Range, bench.At.ToString());
        float yaw = bench.Range.Yaw;
        Send(new InputEventJoypadMotion { Axis = JoyAxis.RightX, AxisValue = 0.7f }); await Wait(10); Send(new InputEventJoypadMotion { Axis = JoyAxis.RightX, AxisValue = 0f }); await Wait(2);
        Check("The right stick looks", bench.Range.Yaw < yaw - 0.02f, $"{yaw:F2} to {bench.Range.Yaw:F2}"); bench.Range.Yaw = yaw;
        Vector3 feet = bench.Range.Feet;
        Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = -0.9f }); await Wait(20); Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 0f }); await Wait(4);
        Vector3 stood = bench.Range.Feet; await Wait(6);
        Check("The left stick walks, and stops", stood.Z < feet.Z - 0.2f && bench.Range.Feet == stood, $"{feet.Z:F2} to {stood.Z:F2}");
        await Pad(JoyButton.A, 60); await Wait(30);
        Check("Held and let go, it shoots", bench.Range.Quiver["broadhead"] == 11 && bench.Bow.Shots == 1, bench.Message);
        await Pad(JoyButton.Start); await Wait(2);
        Check("Pause leaves the range first", Now<Workshop>() != null && bench.At == Station.Bow);
        Check("The bow is kept", WeaponBench.Newest(CraftedWeapons.Folder, 9, WeaponBench.BowEnding).Count() == 1);
        bench.Hold(made);

        Now<Workshop>().Fight();
        await Until(() => tree.CurrentScene?.SceneFilePath == StartMenu.Map);
        await Wait(30);
        var hero = tree.CurrentScene.GetNode<DemoPlayer>("Player");
        var weapons = hero.Weapons;
        var crafted = tree.CurrentScene.GetNode<CraftedWeapons>("CraftedWeapons");
        Check("The knife is in hand on the range", weapons.Item?.Made != null && weapons.Item.Id == "knife#" + made.Id && weapons.Current == Slot.Knife, weapons.Item?.Name);
        Check("All four are carried", weapons.Items.Count(i => i.Made != null) == 4, string.Join(", ", weapons.Items.Select(i => i.Name)));
        foreach (var (w, i) in crafted.Carried)
        {
            var s = w.Measure();
            GD.Print($"      {i.Name}: {s.Mass:F2} kg, head at {s.Speed:F1} m/s, swing {i.Made.Swing:F0}, reach {i.Made.Reach:F2} m, pace {i.Made.Pace:F2}, {((ArrayMesh)i.Made.Mesh).SurfaceGetArrayLen(0) / 3} triangles");
            Check($"{i.Name}: has its real weight", Mathf.Abs(hero.Familiarity.WeightOf(i.Id) - (float)s.Mass) < 0.001f);
            Aabb box = i.Made.Mesh.GetAabb();
            Check($"{i.Name}: held by the grip, pointing forward", box.Position.Z < -0.1f && box.End.Z is > 0.02f and < 0.12f, $"{box.Position.Z:F2} to {box.End.Z:F2}");
        }

        // Someone to hit, just ahead
        var foe = new Dummy(); tree.CurrentScene.AddChild(foe);
        async Task<float> Blows(WeaponItem item, int count)
        {
            weapons.Draw(item);
            float before = foe.Taken;
            for (int i = 0; i < count; i++)
            {
                foe.GlobalPosition = hero.GlobalPosition - hero.Camera.Camera.GlobalBasis.Z with { Y = 0 } * 1.0f;
                await Wait(6);
                Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true }); await Wait(2);
                Send(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false });
                await Until(() => weapons.IsRaised, 5); await Until(() => !weapons.IsRaised, 120);
            }
            return foe.Taken - before;
        }
        hero.UseFamiliarity = false;
        var mine = crafted.Carried.First(c => c.Key.Id == made.Id);
        float slash = mine.Value.Made.Swing, dealt = await Blows(mine.Value, 1);
        Check("One slash does what its edge is worth", Mathf.Abs(dealt - slash) < 0.5f, $"{dealt:F1} of {slash:F1}");
        double keen = mine.Key.Measure().Sharpness; int hits = mine.Key.Hits;
        await Blows(mine.Value, 11);
        Check("Fighting dulls it", mine.Key.Hits == hits + 11 && mine.Key.Measure().Sharpness < keen && mine.Value.Made.Swing < slash, $"{keen:F2} to {mine.Key.Measure().Sharpness:F2}, slash {slash:F0} to {mine.Value.Made.Swing:F0}");
        var stone = crafted.Carried.First(c => c.Key.Id == hammer.Id);
        float swing = stone.Value.Made.Swing; dealt = await Blows(stone.Value, 1);
        Check("The hammer hits with its own weight", weapons.Current == Slot.Hammer && Mathf.Abs(dealt - swing) < 0.5f, $"{dealt:F1} of {swing:F1}");

        var pole = crafted.Carried.First(c => c.Key.Id == staff.Id);
        swing = pole.Value.Made.Swing; dealt = await Blows(pole.Value, 1);
        Check("The staff hits, and reaches further than the hammer", Mathf.Abs(dealt - swing) < 0.5f && pole.Value.Made.Reach > stone.Value.Made.Reach + 0.5f, $"{dealt:F1} of {swing:F1}, {pole.Value.Made.Reach:F2} m against {stone.Value.Made.Reach:F2} m");

        // Thrown, it is the same knife in the air, and there is only one of it
        GameMode.Debug = false;        // or there is always another
        hero.Weapons.Draw(mine.Value);
        weapons.TryThrow(); await Wait(40);
        Check("Thrown, it is gone from the hand", mine.Value.Count == 0, $"{mine.Value.Count}");
        hero.GoTo(hero.GlobalPosition, hero.Rotation.Y, 14); await Wait(3);
        Check("Starting over brings it back", mine.Value.Count == 1);

        // A handle that gives way
        stone.Key.Handle.Crack = 0.9999;
        for (int i = 0; i < 40 && !stone.Key.Snapped && !stone.Key.HeadOff; i++) await Blows(stone.Value, 1);
        Check("A weak hammer breaks in the fight", stone.Key.Snapped || stone.Key.HeadOff, $"{(stone.Key.Snapped ? "snapped" : "head off")}, swing now {stone.Value.Made.Swing:F0}");
        Check("And is worth less", stone.Value.Made.Swing < swing * 0.6f);
        int worn = mine.Key.Hits;

        hero.UseFamiliarity = true; hero.Familiarity.SetLevel(mine.Value.Id, 0.6f);
        StartMenu.Back(tree);
        await Until(() => Now<StartMenu>() != null);
        StartMenu.Go(tree, "crafting");
        await Until(() => Now<Workshop>() != null); await Wait(2);
        bench = Now<Workshop>().Bench;
        var again = bench.Weapons.Find(w => w.Id == made.Id);
        Check("Back at the bench it is as worn as the fight left it", again?.Hits == worn && bench.Weapons.Find(w => w.Id == hammer.Id) is { } h && (h.Snapped || h.HeadOff), $"{again?.Hits} blows");
        Check("The bow is back too", bench.Bow != null && bench.Bow.Length == limbs && bench.Bow.Shots == 1 && bench.At == Station.Bench, $"{bench.Bow?.Length:F2} m");
        Check("Bench and fight share one familiarity", Mathf.Abs(bench.Practice.Level(made.Id) - StartMenu.Practice.Level("knife#" + made.Id)) < 1e-6 && bench.Practice.Level(made.Id) > 0.5, $"{bench.Practice.Level(made.Id):F2}");
        // A new handle keeps the knife, but the hands notice
        bench.Hold(again); bench.TakeApart(); bench.Handle = Recipes.Handle("hickory", 41, 0.12, 0.0135); bench.Bind(0.9);
        Check("With a new handle it is still that knife", bench.Held.Id == made.Id, bench.Message);
        Now<Workshop>().Fight();
        await Until(() => tree.CurrentScene?.SceneFilePath == StartMenu.Map); await Wait(5);
        hero = tree.CurrentScene.GetNode<DemoPlayer>("Player");
        float level = hero.Familiarity.Level(hero.Weapons.Item.Id);
        Check("What the hands learned stays, less a little for the new handle", level is > 0.45f and < 0.58f, $"{level:F2} after 0.60");
        StartMenu.Back(tree); await Until(() => Now<StartMenu>() != null); await Wait(5);
        Check("Nothing is left behind", Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount) < 5, $"{Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount)} loose nodes");
    }

    private partial class Dummy : CharacterBody3D, IDamageable
    {
        public float Taken;
        public override void _Ready() { CollisionLayer = 2; CollisionMask = 0; AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(0.7f, 2.2f, 0.4f) }, Position = new(0, 1.1f, 0) }); }
        public float TakeHit(float damage, Vector3 point, Vector3 direction) { Taken += damage; return damage; }
    }
}

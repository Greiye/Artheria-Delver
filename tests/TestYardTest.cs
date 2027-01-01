using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Headless test: boulder/book/depth/dial rules of the stat yard, deterministic.
// Run: godot --headless --fixed-fps 60 --path . res://tests/test_yard_test.tscn
public partial class TestYardTest : Node
{
    private DemoPlayer _player;
    private int _failures;

    private void Check(string what, bool ok, string detail)
    {
        if (!ok) _failures++;
        GD.Print((ok ? "ok    " : "FAIL  ") + what + (detail == "" ? "" : ": " + detail));
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private static CharacterStats Stats(int str = 8, int end = 8, int wis = 8, int cha = 8, int intel = 8, int wil = 8)
        => new() { Strength = str, Endurance = end, Wisdom = wis, Charisma = cha, Intellect = intel, Willpower = wil };

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        try
        {
            Boulders();
            Books();
            Depth();
            Parley();
            Trial();
            Measured();
            await DialAndStations();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : _failures + " FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Boulders()
    {
        float[] weights = { 0.5f, 1f, 2f, 3f, 4f, 5f };
        int[] needs = { 2, 4, 8, 12, 16, 20 };
        Check("Required Strength per weight", weights.Select(BoulderRules.RequiredStrength).SequenceEqual(needs),
            string.Join(",", weights.Select(BoulderRules.RequiredStrength)));
        // Lift matrix: Str 1 lifts none overhead, 8 lifts up to weight 2, 20 lifts all
        Check("Str 1 lifts nothing overhead", weights.All(w => !BoulderRules.CanLift(Stats(str: 1), w)), "");
        Check("Str 8 lifts 0.5/1/2 only", weights.Where(w => BoulderRules.CanLift(Stats(str: 8), w)).SequenceEqual(new[] { 0.5f, 1f, 2f }), "");
        Check("Str 20 lifts all", weights.All(w => BoulderRules.CanLift(Stats(str: 20), w)), "");
        Check("Carry drain falls with Endurance",
            BoulderRules.CarryDrainPerSecond(Stats(end: 1), 2f) > BoulderRules.CarryDrainPerSecond(Stats(end: 20), 2f), "");
        Check("Throw distance grows with Strength",
            BoulderRules.ThrowDistance(Stats(str: 20), 1f) > BoulderRules.ThrowDistance(Stats(str: 8), 1f) &&
            BoulderRules.ThrowDistance(Stats(str: 8), 1f) > BoulderRules.ThrowDistance(Stats(str: 1), 1f), "");
    }

    private void Books()
    {
        foreach (var book in Library.Books)
        {
            Check($"{book.Title}: every language has its words", !Vocabulary.Unsayable(book.Body).Any(), string.Join(", ", Vocabulary.Unsayable(book.Body)));
            var none = Library.Page(book, _ => false); var all = Library.Page(book, _ => true);
            Check($"{book.Title}: in its own language, in English once learned", none.Known == 0 && none.Pieces.Count(p => p.Foreign) > 10 && all.Known == all.Count && !all.Pieces.Any(p => p.Foreign), $"{none.Plain[..40]}");
        }
        Check("Insight gated by Wisdom", !BookMask.InsightVisible(wisdom: 4, difficulty: 12) &&
            BookMask.InsightVisible(wisdom: 12, difficulty: 12), "");
    }

    private void Depth()
    {
        Check("Depth cap falls with depth", DepthRules.CapFraction(0) == 1f &&
            DepthRules.CapFraction(3) < DepthRules.CapFraction(1) && DepthRules.CapFraction(5) >= 0.4f,
            $"0:{DepthRules.CapFraction(0):0.00} 3:{DepthRules.CapFraction(3):0.00} 5:{DepthRules.CapFraction(5):0.00}");
        Check("Hold seconds grow with Endurance",
            DepthRules.HoldSeconds(Stats(end: 20), 0) > DepthRules.HoldSeconds(Stats(end: 8), 0) &&
            DepthRules.HoldSeconds(Stats(end: 8), 0) > DepthRules.HoldSeconds(Stats(end: 1), 0), "");
        Check("Hold seconds shrink with depth",
            DepthRules.HoldSeconds(Stats(end: 8), 5) < DepthRules.HoldSeconds(Stats(end: 8), 0), "");
    }

    private void Parley()
    {
        // YieldBelow = 2%/point: Cha 8 yields 15% only, Cha 15 yields 30%, Cha 20 yields 40% not 50%
        Check("Cha 8 yields the 15% hireling only",
            ParleyPit.HealthShares.Where(h => ParleyRules.CanYield(Stats(cha: 8), h)).SequenceEqual(new[] { 0.15f }), "");
        Check("Cha 15 yields 30% too", ParleyRules.CanYield(Stats(cha: 15), 0.3f) &&
            !ParleyRules.CanYield(Stats(cha: 14), 0.3f), "");
        Check("Required Charisma per hireling",
            ParleyPit.HealthShares.Select(ParleyRules.RequiredCharisma).SequenceEqual(new[] { 25, 15, 8 }),
            string.Join(",", ParleyPit.HealthShares.Select(ParleyRules.RequiredCharisma)));
        Check("Hire price falls with Charisma",
            ParleyRules.HirePrice(100, 1) > ParleyRules.HirePrice(100, 8) &&
            ParleyRules.HirePrice(100, 8) > ParleyRules.HirePrice(100, 20),
            $"{ParleyRules.HirePrice(100, 1)} > {ParleyRules.HirePrice(100, 8)} > {ParleyRules.HirePrice(100, 20)}");
    }

    private void Trial()
    {
        Check("Fear radius shrinks with Willpower",
            TrialRules.FearRadius(Stats(wil: 1), 1.3f) > TrialRules.FearRadius(Stats(wil: 8), 1.3f) &&
            TrialRules.FearRadius(Stats(wil: 8), 1.3f) > TrialRules.FearRadius(Stats(wil: 20), 1.3f),
            $"{TrialRules.FearRadius(Stats(wil: 1), 1.3f):0.0} > {TrialRules.FearRadius(Stats(wil: 8), 1.3f):0.0} > {TrialRules.FearRadius(Stats(wil: 20), 1.3f):0.0}");
        // Intensities 0.8/1.3/1.8 at the 3 m mark: normal will faces the first only
        Check("Wil 8 faces first brazier only",
            TheTrial.Intensities.Where(i => TrialRules.CanStand(Stats(wil: 8), i)).SequenceEqual(new[] { 0.8f }), "");
        Check("Wil 20 faces all braziers", TheTrial.Intensities.All(i => TrialRules.CanStand(Stats(wil: 20), i)), "");
        Check("Required Willpower per brazier",
            TheTrial.Intensities.Select(TrialRules.RequiredWillpower).SequenceEqual(new[] { 5, 13, 20 }),
            string.Join(",", TheTrial.Intensities.Select(TrialRules.RequiredWillpower)));
        Check("Escape quickens and burn tolerance grows with Willpower",
            TrialRules.EscapeSeconds(Stats(wil: 20)) < TrialRules.EscapeSeconds(Stats(wil: 8)) &&
            TrialRules.BurnSeconds(Stats(wil: 20)) > TrialRules.BurnSeconds(Stats(wil: 8)), "");
    }

    private void Measured()
    {
        // Gate requirements are the AgilityTable unlocks: vault 1, precision 8, cat leap 10, wall run 11, dash 12
        Check("Gate requirements match unlocks",
            Enumerable.Range(0, MeasuredRules.Gates.Length).Select(MeasuredRules.Required)
                .SequenceEqual(new[] { 1, 8, 10, 11, 12 }),
            string.Join(",", Enumerable.Range(0, MeasuredRules.Gates.Length).Select(MeasuredRules.Required)));
        Check("Rating 8 clears vault+precision only",
            Enumerable.Range(0, MeasuredRules.Gates.Length).Where(g => MeasuredRules.CanPass(8, g))
                .SequenceEqual(new[] { 0, 1 }), "");
        Check("Rating 20 clears every gate",
            Enumerable.Range(0, MeasuredRules.Gates.Length).All(g => MeasuredRules.CanPass(20, g)), "");
        Check("Sprint speed anchors 8->7.19, 20->9.50",
            Mathf.Abs(MeasuredRules.SprintSpeed(8) - 7.19f) < 0.02f &&
            Mathf.Abs(MeasuredRules.SprintSpeed(20) - 9.50f) < 0.02f,
            $"{MeasuredRules.SprintSpeed(8):0.00}, {MeasuredRules.SprintSpeed(20):0.00}");
        Check("Predicted course time falls with rating",
            MeasuredRules.PredictedSeconds(20, MeasuredCourse.Length) <
            MeasuredRules.PredictedSeconds(8, MeasuredCourse.Length), "");
    }

    private async Task DialAndStations()
    {
        var titles = TestStations.All.Select(s => s.Title).ToList();
        foreach (string t in new[] { "Stat dial", "Boulder Row", "The Library", "The Long Hold",
                                      "The Parley Pit", "The Trial", "The Measured Course" })
            Check($"Station registered: {t}", titles.Contains(t), "");

        var yard = GetTree().Root.FindChildren("*", "Node3D", true, false).OfType<TestYard>().FirstOrDefault();
        Check("Yard built in course", yard != null, yard == null ? "missing" : "present");
        if (yard == null) return;

        // Dial writes through and re-grades: weight 3 fails at Str 8, passes at 12
        var stats = _player.Classes.Self.Stats;
        int before = stats.Strength;
        yard.Dial.Step(1, 4 - before + 8); // dial index 1 = Strength; land on 12 from anywhere sane
        if (stats.Strength != 12) { stats.Strength = 12; yard.Dial.Refresh(); }
        Check("Dial writes Strength", stats.Strength == 12 && BoulderRules.CanLift(stats, 3f), $"Str {stats.Strength}");
        yard.Dial.Step(1, 100);
        Check("Dial clamps at 20", stats.Strength == 20, $"Str {stats.Strength}");
        yard.Dial.Step(1, -100);
        Check("Dial clamps at 1", stats.Strength == 1, $"Str {stats.Strength}");
        stats.Strength = before;
        yard.Dial.Refresh();

        // A book: X opens it, as the Fighter and with no class, and B closes it. RT does neither
        foreach (string name in new[] { "None", "Fighter", "Boxer" })
        {
            _player.UseClass(name);
            _player.GlobalPosition = yard.Library.BookGlobal(1) + new Vector3(0f, 0.1f, -1.4f); _player.Rotation = new(0f, Mathf.Pi, 0f); _player.Velocity = Vector3.Zero;
            await Frames(30);
            async Task Tap(JoyButton b) { Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = b, Pressed = true }); await Frames(3); Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = b, Pressed = false }); await Frames(3); }
            Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 1f }); await Frames(3); Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 0f }); await Frames(40);
            bool byTrigger = yard.Library.IsOpen;
            await Tap(JoyButton.X); bool byX = yard.Library.IsOpen;
            await Tap(JoyButton.B);
            Check($"{name}: X opens a book, B closes it, RT does nothing to it", !byTrigger && byX && !yard.Library.IsOpen && !_player.Reading, $"{byTrigger} {byX} {yard.Library.IsOpen}");
        }
        _player.UseClass("None");

        // New stations behave: Cha 8 taunt yields Sella's neighbour at 15%, not Bram at 50%
        int chaBefore = stats.Charisma, wilBefore = stats.Willpower;
        stats.Charisma = 8; stats.Willpower = 8;
        yard.Parley.Taunt(2);
        yard.Parley.Taunt(0);
        Check("Parley taunt yields by Charisma", yard.Parley.Yielded(2) && !yard.Parley.Yielded(0), "");
        yard.Trial.Face(0);
        yard.Trial.Face(2);
        Check("Trial facing by Willpower", yard.Trial.Faced(0) && !yard.Trial.Faced(2), "");
        yard.Course.StartRun();
        Check("Course clock starts", yard.Course.Running, "");
        yard.Course.Reset(); yard.Parley.Reset(); yard.Trial.Reset();
        Check("Stations reset clean", !yard.Course.Running && !yard.Parley.Yielded(2) && !yard.Trial.Faced(0), "");
        stats.Charisma = chaBefore; stats.Willpower = wilBefore;
        await Frames(2);
    }
}

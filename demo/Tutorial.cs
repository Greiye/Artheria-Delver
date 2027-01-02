using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Short lessons in the training grounds, a handful of steps each. A step waits until the player has done it, then the next begins. The buttons in the texts are
// whatever they are set to now, and a class's lesson is made from the class itself, so a new class has one without a line here.
public partial class Tutorial : CanvasLayer
{
    // Id: what follows "tutorial-" in the menu, and for a class its name
    public sealed record Course(string Id, string Title, string Blurb);

    public static readonly Course[] Courses =
    [
        new("moving", "Moving", "Walk, sprint, jump, duck, the charged jump and the views."),
        new("parkour", "Parkour", "Vaults, modes, slides, wall-runs and the timed landing roll, as the Parkour class."),
        new("climbing", "Climbing", "Ledges, bars, limb by limb, the Grapple Line and the Climbing Gloves."),
        new("weapons", "Weapons and items", "The racks, steering a blade, throwables, the pack and the pistol."),
    ];
    // By the branches of the skill tree
    public static readonly (string Type, Course[] Classes)[] ClassCourses = [.. SkillBook.Types.Take(5).Select(t => (t.Type,
        t.Classes.Select(c => new Course(c, ClassDefinition.LabelOf(c), $"How the {ClassDefinition.LabelOf(c)} fights, against a practice enemy.")).ToArray()))];
    public static IEnumerable<Course> All => Courses.Concat(ClassCourses.SelectMany(t => t.Classes));

    public DemoPlayer Player { get; init; }
    public string Teaches { get; init; } = "moving";

    // Parts: what there is to do, each ticked off as it is done. Null Station: stay where you are
    private sealed record Lesson(string Text, string Station, string Class, (string Name, string Key)[] Parts, LocomotionMode? Mode = null);

    public int Step { get; private set; }
    public int Count => _lessons.Length;
    public bool Finished => Step >= _lessons.Length;
    public string Text => _text.Text;
    public string[] Texts => [.. _lessons.Select(Say)];
    // A step that goes another way on the keyboard has that after a bar
    private string Say(Lesson lesson) => MoveList.Fill(lesson.Text.Split('|')[Player.UsingPad ? 0 : ^1], Player.UsingPad);

    private Lesson[] _lessons;
    private Label _text;
    private Vector3 _from;
    private float _turned, _yaw, _praise, _health, _calls;
    private int _items;
    private CameraView _view;
    private bool _over, _foes;
    private readonly HashSet<string> _done = new();

    public override void _Ready()
    {
        Layer = 40;
        ProcessMode = ProcessModeEnum.Always;       // the pack is open while the game waits
        AddChild(_text = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _text.AnchorLeft = 0.2f; _text.AnchorRight = 0.8f; _text.OffsetTop = 70f;
        _text.AddThemeFontSizeOverride("font_size", 24);
        _text.AddThemeConstantOverride("outline_size", 8);
        _text.AddThemeColorOverride("font_outline_color", Colors.Black);

        var motor = Player.Motor;
        motor.VaultStarted += OnVault; motor.MantleStarted += OnClimb; motor.LedgeGrabbed += OnClimb; motor.SlideStarted += OnSlide; motor.RollJudged += OnRoll;
        Player.Jumped += OnJump;
        Player.Classes.Sword.Swung += OnSwing;
        Player.Classes.LimbStruck += OnLimb;
        Player.Classes.SkillUsed += OnSkill;
        _lessons = Teaches switch { "moving" => Moving(), "parkour" => Parkour(), "climbing" => Climbing(), "weapons" => WeaponLessons(), _ => ForClass(Teaches) };
        if (Teaches == "weapons" && Player.InYard) Player.EmptyHands();
        Begin(0);
    }

    public override void _ExitTree()
    {
        if (!IsInstanceValid(Player)) return;
        var motor = Player.Motor;
        motor.VaultStarted -= OnVault; motor.MantleStarted -= OnClimb; motor.LedgeGrabbed -= OnClimb; motor.SlideStarted -= OnSlide; motor.RollJudged -= OnRoll;
        Player.Jumped -= OnJump;
        if (!IsInstanceValid(Player.Classes)) return;
        Player.Classes.Sword.Swung -= OnSwing;
        Player.Classes.LimbStruck -= OnLimb;
        Player.Classes.SkillUsed -= OnSkill;
        if (_foes) Player.Enemies = false;
    }

    // ---------- the lessons ----------

    private const string Start = "Walk, run, sprint", Arena = "Class arena";

    private static Lesson[] Moving() =>
    [
        new("Move with the left stick and look round with the right", Start, DemoPlayer.FirstClass, [("walk", "walk"), ("look", "look")]),
        new("{sprint} while you run is a sprint", null, null, [("sprint", "sprint")]),
        new("{jump} jumps", null, null, [("jump", "jump")]),
        new("Standing still, tap {class_rb} to duck|Tap {slide} to crouch", null, null, [("duck", "duck")]),
        new("Standing still, hold {class_rb} to charge a jump, and let go|{shared_lock} draws your weapons. Then, standing still, hold {class_rb} to charge a jump, and let go", null, null, [("charged jump", "charged")]),
        new("Hold {pause} a moment for the next view. Held longer, it is the other shoulder|{camera_view} is the next view", null, null, [("view", "view")]),
    ];

    private static Lesson[] Parkour() =>
    [
        new("Run at the low walls and press {jump} just before each: you go over without stopping. {prime_stance} held into one does it too|Run at the low walls and press {jump} just before each: you go over without stopping", "Vault", "Parkour", [("vault", "vault")], LocomotionMode.Parkour),
        new("{freerun} goes through Default, Parkour and Free-running. Hold it for a wheel of them", Start, "Parkour", [("Parkour", "mode-parkour"), ("Free-running", "mode-freerun")], LocomotionMode.Default),
        new("In Parkour mode every move is yours to make. {jump} at a box climbs it. At a sprint {slide} slides", "Mantle", "Parkour", [("climb", "climb"), ("slide", "slide")], LocomotionMode.Parkour),
        new("Run along the wall and jump ({jump}) beside it to run on it. {jump} again leaps off", "Wall-run and leap", "Parkour", [("wall-run", "wallrun")], LocomotionMode.Parkour),
        new("Run off the edge. A ring closes as you fall: press {roll} when it turns white, just before you land. The last moment is perfect", "Landing roll", "Parkour", [("timed roll", "roll")], LocomotionMode.Parkour),
    ];

    private static Lesson[] Climbing() =>
    [
        new("Jump ({jump}) at the ledge to grab it. The stick shimmies, {jump} climbs up", "Ledges", "Parkour", [("grab", "climb")], LocomotionMode.Parkour),
        new("Run and jump ({jump}) at the bar. Push with the swing, and {jump} at the front lets go", "Swinging bars", "Parkour", [("swing", "bar")], LocomotionMode.Parkour),
        new("Jump ({jump}) at the wall and push to climb it. Hold {limb_left_hand}, {limb_right_hand}, {limb_left_leg} or {limb_right_leg} and steer to place one limb yourself. Green holds are good", "Limb climbing", "Parkour", [("hold on", "limbs"), ("place a limb", "limb")], LocomotionMode.Parkour),
        new("Climbing Gloves hold any plain wall: jump ({jump}) at it and climb", "Rope course: plain wall", "Parkour", [("climb", "gloves")], LocomotionMode.Parkour),
        new("The Grapple Line: run off the roof and hold {rope_swing} in the air. Let go on the way up", "Rope course: swing", "Parkour", [("swing", "swing")], LocomotionMode.Parkour),
        new("Look at the top of a tower until the ring shows, then {rope_pull} pulls you there", "Rope course: pull", "Parkour", [("pull", "pull")], LocomotionMode.Parkour),
    ];

    private static Lesson[] WeaponLessons() =>
    [
        new("You start with empty hands. Walk up to the racks and take a sword with {interact}", "Weapon racks", "Fighter", [("a sword from the racks", "sword")]),
        new("{shared_lock} locks on to the practice enemy and draws your weapon", Arena, null, [("weapon out", "out")]),
        new("Hold {sword_steer} and push the right stick to where the cut should start: {sword_strike} swings from there. Keep it down for a slower, harder one. With the stick in the middle it thrusts", null, null, [("swing", "blow"), ("power swing", "strong"), ("thrust", "thrust")]),
        new("Hold {sword_steer}, then hold {class_lb}: the right stick aims, letting go throws. {shared_item} changes what you throw", null, null, [("throw", "item")]),
        new("{pack} opens the pack. Carry what fits, turn it, tidy it", null, null, [("pack", "pack")]),
        new("Parkour and Gymnast draw the pistol, knives and hammer: here, press {pistol} until the pistol is out. Hold {aim}, {attack} shoots, {reload} reloads", "Pistol", "Parkour", [("shoot", "shot"), ("reload", "reload")]),
    ];

    private Lesson[] ForClass(string name)
    {
        var kit = DemoPlayer.KitNamed(name);
        var sheet = ClassController.Sheet(kit);
        bool trigger = kit.OwnTrigger, body = kit.SteersBody != null;
        string tool = DemoPlayer.ToolOf(kit)?.Name ?? (kit.SteersWith is { } own && PackKind.Named(own) is { } kind ? kind.Name : null);
        kit.Discard();
        string with = body || tool == null ? "nothing but your body" : $"{tool.ToLowerInvariant()}, which is on the racks here and lent to you now";
        var lessons = new List<Lesson> { new($"The {ClassDefinition.LabelOf(name)} fights with {with}. {{shared_lock}} locks on to the practice enemy", Arena, name, [("locked on", "out")]) };
        string pull = trigger ? sheet[0].TextOf(PadSlot.RT) ?? "" : "", lt = trigger ? Lower(sheet[0].TextOf(PadSlot.LT).Split(". With a weapon")[0]) : "";
        bool spells = trigger && pull == "";        // all it has to hit with is on the skills' wheel
        if (spells) lessons.Add(new($"{{class_lt}}: {lt}. Your spells are your skills: hold {{class_lb}}, the right stick picks one and letting go casts it. A tap casts the last one again. {Skills(sheet)}. Hit the enemy", null, null, [("a spell", "skill"), ("hit", "hit")]));
        else if (trigger) lessons.Add(new($"{{class_lt}}: {lt}. {{class_rt}}: {Lower(pull)}. Hit the enemy", null, null, [("hit", "hit")]));
        else
        {
            string free = name == "Boxer" ? " Locked on, a fist flies without {class_lt} too: quicker, but with your guard down." : "";
            lessons.Add(new($"Hold {{class_lt}} and push the right stick. {sheet[1].Lines.First(l => l.Part == PadPart.RightStick).Text}. {{class_rt}}: {Lower(sheet[1].TextOf(PadSlot.RT))}.{free} Hit the enemy", null, null, [("hit", "hit"), ("a strong one", "strong")]));
        }
        if (!spells && ClassController.SkillsOf(name).Any()) lessons.Add(new($"Hold {{class_lb}} for your skills: the right stick picks, letting go does it. A tap does the last one again. {Skills(sheet)}", null, null, [("a skill", "skill")]));
        lessons.Add(new("{class_rb} with the left stick sidesteps, held it is a roll. Standing still it ducks", null, null, [("sidestep or roll", "dodge")]));
        return [.. lessons];
    }
    private static string Skills(PadLayer[] sheet) => (sheet[0].TextOf(PadSlot.LB) ?? "").Split("again. ")[^1];
    private static string Lower(string text) => text == "" ? text : char.ToLower(text[0]) + text[1..];

    // ---------- what has been done ----------

    private void OnVault() => _done.Add("vault");
    private void OnClimb() => _done.Add("climb");
    private void OnSlide() => _done.Add("slide");
    private void OnJump() => _done.Add("jump");
    private void OnSkill(FightMove move) => _done.Add("skill");
    private void OnRoll(ParkourMotor.RollPress press) { if (press is ParkourMotor.RollPress.Good or ParkourMotor.RollPress.Perfect) _done.Add("roll"); }
    private void OnSwing(bool thrust) => _done.Add(thrust ? "thrust" : Player.Classes.Sword.Work.Strong ? "strong" : "blow");
    private void OnLimb(string strike) { if (Player.Classes.Limb.Work.Strong || Player.Classes.OffLimb.Work.Strong) _done.Add("strong"); }

    private void Watch(float dt)
    {
        var (motor, classes, weapons) = (Player.Motor, Player.Classes, Player.Weapons);
        void When(bool so, string what) { if (so) _done.Add(what); }
        _turned += Mathf.Abs(Mathf.AngleDifference(_yaw, Player.Rotation.Y));
        _yaw = Player.Rotation.Y;
        When(Player.GlobalPosition.DistanceTo(_from) > 3f, "walk");
        When(_turned > 0.8f, "look");
        When(Player.IsSprinting && Player.Velocity.Length() > 4f, "sprint");
        When(classes.Avoiding == Avoid.Duck || classes.Self.Avoiding == Avoid.Duck, "duck");
        When(!Player.UsingPad && motor.IsCrouching, "duck");
        When(classes.HopCharge > 0.1f, "charging");
        When(_done.Contains("charging") && !Player.IsOnFloor() && Player.Velocity.Y > 1f, "charged");
        When(Player.Camera.View != _view, "view");
        When(Player.Camera.OverLeft != _over, "shoulder");
        When(motor.Mode == LocomotionMode.Parkour, "mode-parkour");
        When(motor.Mode == LocomotionMode.Freerun, "mode-freerun");
        When(motor.IsWallRunning, "wallrun");
        When(motor.IsOnBar, "bar");
        When(motor.IsLimbClimbing, Player.WearsGloves ? "gloves" : "limbs");
        When(motor.IsLimbClimbing && new[] { "limb_left_hand", "limb_right_hand", "limb_left_leg", "limb_right_leg" }.Any(a => Input.IsActionPressed(ButtonMap.Id(a))), "limb");
        When(motor.IsRopeSwinging, "swing");
        When(motor.IsRopePulling, "pull");
        When(Player.Pack?.All.Any(l => PackKind.Named(l.Id) is { IsWeapon: true }) == true, "sword");
        When(classes.InCombat, "out");
        When(classes.Avoiding != Avoid.None || classes.Self.Avoiding != Avoid.None || classes.InCombat && (motor.IsDashing || motor.IsRolling), "dodge");
        int items = classes.Items?.Left.Sum() ?? 0;
        When(items < _items, "item");
        _items = items;
        When(GetTree().Root.GetNodeOrNull("PackScreen") != null, "pack");
        When(weapons.IsReloading, "reload");
        When(weapons.Current == Weapon.Pistol && weapons.Ammo < weapons.MagazineSize, "shot");
        // Whoever is hurt by it, and however
        if (!_foes) return;
        float health = 0f; bool any = false;
        foreach (var foe in Combatant.All) if (foe != classes.Self && foe.IsAlive && foe.Team != classes.Self.Team) { health += foe.Health; any = true; }
        When(health < _health - 0.5f, "hit");
        _health = health;
        if (any || (_calls -= dt) > 0f) return;
        _calls = 2f;
        Player.Enemies = false; Player.Enemies = true;      // beaten before the lesson was over: others come
    }

    // Test hook: mark current lesson's actions done (full-completion test).
    public void SkipPraiseForTest() => _praise = 0.01f;
    public void MarkDoneForTest() { if (!Finished) foreach (var (_, key) in _lessons[Step].Parts) _done.Add(key); }

    public void Begin(int step)
    {
        Step = step;
        _turned = 0f;
        if (Finished) { _text.Text = "That is all of it. The pause menu has the map, every move and every button"; _praise = 5f; return; }
        var lesson = _lessons[step];
        if (lesson.Class is { } name)
        {
            Player.UseClass(name);
            if (Teaches == name) Lend(name);
        }
        if (lesson.Station is { } station)
        {
            GetParent().GetNode<TestStations>("Stations").Go(Math.Max(0, Array.FindIndex(TestStations.All, s => s.Title.StartsWith(station))));
            Player.Task = "";
            if (station == Arena != _foes) Player.Enemies = _foes = station == Arena;
        }
        if (lesson.Mode is { } mode) Player.Motor.Mode = mode;
        _done.Clear();
        (_from, _yaw, _view, _over) = (Player.GlobalPosition, Player.Rotation.Y, Player.Camera.View, Player.Camera.OverLeft);
        (_health, _items) = (0f, Player.Classes.Items?.Left.Sum() ?? 0);
    }

    private void Lend(string name)
    {
        if (!Player.InYard) return;
        var kit = Player.Classes.Kit;
        var tool = DemoPlayer.ToolOf(kit) ?? (kit.SteersWith is { } own ? PackKind.Named(own) : null);
        if (tool != null && Player.Pack.Find(tool.Id) == null && !Player.Shoulder(tool))
        {
            Player.EmptyHands();        // no room left: the racks have the others
            Player.Shoulder(tool);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_praise > 0f)
        {
            if ((_praise -= (float)delta) > 0f) return;
            if (Finished) { QueueFree(); return; }
            Begin(Step + 1);
            return;
        }
        if (Finished) return;
        Watch((float)delta);
        var parts = _lessons[Step].Parts;
        string list = parts.Length == 1 ? "" : "\n" + string.Join("  ", parts.Select(p => $"[{(_done.Contains(p.Key) ? "x" : " ")}] {p.Name}"));
        _text.Text = $"{Step + 1} of {Count}: {Say(_lessons[Step])}{list}";
        if (!parts.All(p => _done.Contains(p.Key))) return;
        _text.Text = "Good";
        _praise = 1.2f;
    }
}

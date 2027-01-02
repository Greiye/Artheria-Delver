using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The training grounds as the game has them (DemoPlayer.YardRules): a class from the start, empty hands, weapons from the racks, and nobody to fight
// until they are called. Run: godot --headless --fixed-fps 60 --path . res://tests/yard_test.tscn (-- --only=weapons,foes,buttons,start,moves,landing,areas,course)
public partial class YardTest : Node
{
    private static readonly string[] Only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--only="))?[7..].Split(',');
    private DemoPlayer _player;
    private int _failures;
    private ClassController Classes => _player.Classes;

    public override async void _Ready()
    {
        PauseMenu.OpensBook = false;    // this is about the menu the book keeps its options in
        ClassController.SharedControls = DemoPlayer.YardRules = true;
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(6);
        try
        {
            if (Wants("weapons")) await Weapons_();
            if (Wants("foes")) await Foes();
            if (Wants("buttons")) await Buttons_();
            if (Wants("start")) await Start();
            if (Wants("moves")) await Moves();
            if (Wants("landing")) await Landing();
            if (Wants("areas")) await Areas();
            if (Wants("course")) await Course();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        foreach (string action in new[] { "a" }) Release();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static bool Wants(string part) => Only == null || Only.Contains(part);

    private async Task Buttons_()
    {
        foreach (bool pad in new[] { true, false })
        {
            var doubles = ButtonMap.Doubles(pad).ToArray();
            Check($"{(pad ? "Pad" : "Keys and mouse")}: no button does two things at once", doubles.Length == 0, string.Join(", ", doubles.Select(d => $"{d.Button}: {d.A} + {d.B}")));
            Input.ParseInputEvent(pad ? new InputEventJoypadButton { ButtonIndex = JoyButton.Paddle1, Pressed = true } : new InputEventKey { PhysicalKeycode = Key.F12, Pressed = true });
            await Frames(2);
            string[] unsaid = [.. TestStations.All.Select(s => MoveList.Fill(s.Hint, pad)).Append(_player.Help()).Where(t => t.Contains("not bound"))];
            Check($"{(pad ? "Pad" : "Keys and mouse")}: the help names no button that isn't there", unsaid.Length == 0, string.Join(" / ", unsaid));
        }
    }

    private async Task Press(JoyButton button, int frames, int after = 4)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true }); await Frames(frames);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false }); await Frames(after);
    }

    private async Task Start()
    {
        var menu = _player.GetParent().GetNode<PauseMenu>("PauseMenu");
        var view = _player.Camera.View;
        ProcessMode = ProcessModeEnum.Always;
        await Press(JoyButton.Start, 8);
        bool opened = menu.Visible;
        await Press(JoyButton.Start, 8);
        Check("Start tapped opens the menu, and again closes it", opened && !menu.Visible && _player.Camera.View == view);
        await Press(JoyButton.Start, 32);
        Check("Held it is the next view", !menu.Visible && _player.Camera.View != view && !_player.Camera.OverLeft, $"{view} to {_player.Camera.View}");
        view = _player.Camera.View;
        await Press(JoyButton.Start, 62, 40);
        Check("Held longer, the other shoulder, and no view or menu besides", !menu.Visible && _player.Camera.View == view && _player.Camera.OverLeft && _player.Camera.Arm.Position.X < -0.2f, $"{_player.Camera.View}, {_player.Camera.Arm.Position.X:0.00} m");
        await Press(JoyButton.Start, 62);
        await Press(JoyButton.Back, 4);
        var pack = GetTree().Root.FindChild("PackScreen", true, false) ?? _player.GetTree().GetNodesInGroup("none").FirstOrDefault();
        Check("Back opens the pack", GetTree().Paused, $"{pack?.Name}");
        await Press(JoyButton.B, 4, 8);
        Check("And B leaves it", !GetTree().Paused);
    }

    // What had an entry of its own in the menu is an area of the one map, and the pause menu's map goes there
    private async Task Areas()
    {
        var stations = _player.GetParent().GetNode<TestStations>("Stations");
        var menu = _player.GetParent().GetNode<PauseMenu>("PauseMenu");
        async Task<int> Go(string title)
        {
            int at = Array.FindIndex(TestStations.All, s => s.Title.StartsWith(title));
            menu.Map.Chosen(at);
            await Frames(12);
            return at;
        }
        bool There(int i) => _player.GlobalPosition.DistanceTo(TestStations.All[i].Position) < 2f;
        string Kit() => Classes.Kit?.Definition.Name;
        _player.UseClass("Boxer");
        int at = await Go("Vault");
        Check("Parkour course: run as the Parkour class", There(at) && Kit() == "Parkour" && _player.Motor.Allows(Maneuver.Vault), Kit());
        await Go("Clumsy running");
        int clumsy = _player.Motor.Agility.Rating;
        await Go("Wall kicks");
        Check("At the agility each is made for", clumsy == 1 && _player.Motor.Agility.Rating == 18, $"{clumsy}, {_player.Motor.Agility.Rating}");
        at = await Go("Class arena");
        Check("Class arena: the class from before is back", There(at) && Kit() == "Boxer", Kit());
        await Go("Vault"); _player.UseClass("Monk"); await Go("Class arena");
        Check("But not over one picked meanwhile", Kit() == "Monk", Kit());
        at = await Go("Limb climbing");
        bool on = _player.Motor.LimbClimbing;
        await Go("Vault");
        Check("Climbing wall: limb by limb there, and only there", on && !_player.Motor.LimbClimbing);
        ProcessMode = ProcessModeEnum.Always;
        at = await Go(TestStations.ClimbsTitle);
        var picker = _player.GetParent().GetNodeOrNull<ClimbPicker>("ClimbPicker");
        bool listed = picker != null && GetTree().Paused;
        await Press(JoyButton.B, 4, 8);
        Check("Landmark climbs: the list, and B closes it", listed && !GetTree().Paused && !IsInstanceValid(picker) && There(at));
        foreach (var (title, weapon) in new[] { ("Pistol", Weapon.Pistol), ("Knife", Weapon.Knife) })
        {
            await Go(title);
            int tries = 0, used = 0;
            void Fired() => used++;
            _player.Weapons.Fired += Fired;
            for (; tries < 4 && _player.Weapons.Current != weapon; tries++) await Press(JoyButton.RightStick, 4, 30);
            bool drawn = _player.Weapons.Current == weapon;
            int knives = _player.Weapons.Knives;
            Axis(JoyAxis.TriggerLeft, 1f); await Frames(30);
            Axis(JoyAxis.TriggerRight, 1f); await Frames(8); Axis(JoyAxis.TriggerRight, 0f); await Frames(30);
            Axis(JoyAxis.TriggerLeft, 0f); await Frames(8);
            _player.Weapons.Fired -= Fired;
            Check($"Weapons range: {title} lent, drawn with R3, aimed with LT and used with RT", drawn && Kit() == "Parkour" && (used == 1 || _player.Weapons.Knives < knives) && !_player.Motor.IsPlyoCharging, $"{_player.Weapons.Current} as {Kit()} after {tries}, {used} shots, {knives} to {_player.Weapons.Knives} knives");
            _player.Weapons.Draw(Weapon.None);
        }
        at = await Go("Building yard");
        Check("Building yard", There(at) && Kit() == "Parkour");
        at = await Go("Rope course: swing");
        on = _player.WearsLine && _player.WearsGloves;
        at = await Go(TestStations.RingTitle);
        Check("Rope course: the gear is lent there, and taken back", on && !_player.WearsLine && !_player.WearsGloves);
        var ring = SpeakersRing.Now;
        Check("Speakers' ring: it is there to talk to", ring != null && There(at) && ring.People.Count == 7 && Kit() == "Monk", $"{ring?.People.Count} as {Kit()}");
        await Go("Vault"); await Go(TestStations.RingTitle);
        Check("And only once", SpeakersRing.Now == ring && _player.GetParent().GetChildren().OfType<SpeakersRing>().Count() == 1);
        var trial = Trial.Begin(_player, 0);
        await Frames(20);
        Check("Timed trials count as the Parkour class", trial.Counts && Kit() == "Parkour" && _player.Motor.Agility.Rating == trial.Run.Rating, $"{Kit()} {_player.Motor.Agility.Rating}");
        trial.QueueFree();
        await Frames(3);
        // Classes side by side, from the pause menu
        await Press(JoyButton.Start, 8);
        var screen = menu.GetNode<ClassSelectScreen>("ClassSelect");
        ((Button)menu.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == "Compare classes")).EmitSignal(BaseButton.SignalName.Pressed);
        await Press(JoyButton.B, 4);
        Check("The class screen opens over the menu, and B goes back to it", !screen.Visible && menu.Visible);
        screen.Open("Fighter");
        await Press(JoyButton.DpadDown, 4); await Press(JoyButton.DpadDown, 4); await Press(JoyButton.A, 4);
        Check("And picks a class", !screen.Visible && menu.Visible && Kit() == "Rogue", Kit());
        await Press(JoyButton.Start, 8);
    }

    // The obstacles that are built for the procedural course alone: each can be done with what is lent there, and is taken back after it
    private async Task Course()
    {
        var course = _player.GetParent().GetNode<RandomCourse>("RandomCourse");
        var motor = _player.Motor;
        course.Go(1);
        await Frames(20);
        Check("Run as the Parkour class, with nothing lent yet", Classes.Kit?.Definition.Name == "Parkour" && !_player.WearsLine && !_player.WearsGloves && !motor.LimbClimbing);
        async Task<Node3D> At(string title)
        {
            foreach (string a in new[] { "rope_swing", "rope_pull", "forward", "sprint", "jump" }) Input.ActionRelease(a);
            var spot = course.Placed[course.Order.ToList().IndexOf(title)];
            motor.CancelAll();
            (_player.GlobalPosition, _player.Rotation, _player.Velocity) = (spot.GlobalPosition + Vector3.Up * 0.05f, new(0f, -Mathf.Pi / 2f, 0f), Vector3.Zero);
            _player.Camera.ResetPitch();
            await Frames(20);
            return spot;
        }
        float Along(Node3D spot) => _player.GlobalPosition.X - spot.GlobalPosition.X;
        async Task<bool> Until(Func<bool> done, int most) { for (int i = 0; i < most && !done(); i++) await Frames(1); return done(); }

        var spot = await At("Rope swing");
        bool lent = _player.WearsLine && !_player.WearsGloves;
        (_player.GlobalPosition, _player.Velocity) = (spot.GlobalPosition + new Vector3(6f, 4.6f, 0f), Vector3.Zero);
        await Frames(10);
        Input.ActionPress("forward"); Input.ActionPress("sprint");
        await Until(() => !_player.IsOnFloor(), 120);
        Input.ActionPress("rope_swing");
        int lines = 0; bool swung = false;
        float far = 0f;
        for (int i = 0; i < 500 && Along(spot) < 44f; i++) { await Frames(1); if (motor.IsRopeSwinging && !swung) lines++; swung = motor.IsRopeSwinging; far = Along(spot); if (_player.IsOnFloor()) break; }
        Check("Rope swing: down the street on the line", lent && lines >= 1 && far > 30f, $"{lines} lines, {far:0.0} m");

        spot = await At("Grapple pull");
        _player.Camera.AddPitch(0.2f);
        await Until(() => motor.PullTarget != null, 30);
        for (float up = 0f; up < 0.5f && motor.PullTarget == null; up += 0.04f) { _player.Camera.AddPitch(0.04f); await Frames(3); }
        bool ring = motor.PullTarget != null;
        Input.ActionPress("rope_pull"); await Frames(3); Input.ActionRelease("rope_pull");
        await Until(() => !motor.IsRopePulling && _player.IsOnFloor(), 200);
        await Frames(20);
        Check("Grapple pull: up onto the tower", ring && _player.GlobalPosition.Y > 4.8f, $"ring {ring}, {_player.GlobalPosition.Y:0.0} m up");

        spot = await At("Plain wall");
        lent = _player.WearsGloves && !_player.WearsLine;
        Input.ActionPress("forward");
        await Frames(40); Input.ActionPress("jump"); await Frames(3); Input.ActionRelease("jump");
        bool over = await Until(() => _player.IsOnFloor() && _player.GlobalPosition.Y > 4.8f, 900);
        Check("Plain wall: over it with the gloves", lent && over, $"{_player.GlobalPosition.Y:0.0} m up");

        spot = await At("Limb climbing");
        lent = motor.LimbClimbing && !_player.WearsGloves;
        _player.GlobalPosition += Vector3.Forward * 2.6f;      // the easy side: straight up the middle is a bare panel
        Input.ActionPress("forward");
        await Frames(30); Input.ActionPress("jump"); await Frames(3); Input.ActionRelease("jump");
        bool held = await Until(() => motor.IsLimbClimbing, 60);
        for (int i = 0; i < 1500 && !(over = _player.IsOnFloor() && _player.GlobalPosition.Y > 4.3f); i++)
        {
            if (i % 30 == 5 && motor.IsOnLedge) { Input.ActionPress("jump"); await Frames(3); Input.ActionRelease("jump"); }     // the top is a ledge: jump climbs it
            await Frames(1);
        }
        Input.ActionRelease("forward");
        Check("Limb climbing: up the holds", lent && held && over, $"held {held}, {_player.GlobalPosition.Y:0.0} m up");
        _player.GetParent().GetNode<TestStations>("Stations").Go(0);
        await Frames(6);
        Check("All of it is taken back off the course", !_player.WearsLine && !_player.WearsGloves && !motor.LimbClimbing);
    }

    // Only Parkour and the Gymnast have parkour. Everybody still dodges in a fight
    private async Task Moves()
    {
        var wrong = new List<string>();
        foreach (string name in DemoPlayer.PickNames)
        {
            _player.UseClass(name);
            await Frames(3);
            bool has = new[] { Maneuver.Vault, Maneuver.WallRun, Maneuver.Slide, Maneuver.Dash, Maneuver.Mantle, Maneuver.Backflip }.Any(_player.Motor.Allows);
            if (has != name is "Parkour" or "Gymnast") wrong.Add($"{name} {(has ? "has" : "lacks")} parkour");
            if (Classes.Kit.NonCombat) continue;
            Classes.Engage(null);
            (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (new(20f, 0.05f, 28f), Vector3.Zero, Vector3.Zero);
            await Frames(40);
            foreach (bool held in new[] { false, true })
            {
                Vector3 from = _player.GlobalPosition;
                Axis(JoyAxis.LeftX, held ? 1f : -1f);
                await Frames(2);
                bool rolled = false;
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.RightShoulder, Pressed = true });
                for (int i = 0; i < 40; i++)
                {
                    if (i == (held ? 30 : 13)) Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.RightShoulder, Pressed = false });
                    if (i == 4) Axis(JoyAxis.LeftX, 0f);
                    await Frames(1);
                    rolled |= _player.Motor.IsRolling;
                }
                if (rolled != held || _player.GlobalPosition.DistanceTo(from) < 0.4f) wrong.Add($"{name}: RB for {(held ? 0.5f : 0.22f)} s {(rolled ? "rolled" : "stepped")} {_player.GlobalPosition.DistanceTo(from):0.00} m");
                await Frames(40);
            }
            Classes.StandDown();
        }
        Check("Parkour is for Parkour and the Gymnast, and everybody steps on 0.22 s of RB and rolls on 0.5 s", wrong.Count == 0, string.Join("; ", wrong));
    }

    private async Task Landing()
    {
        foreach (string name in new[] { "Parkour", "Gymnast", "Fighter" })
            foreach (float early in new[] { 0.05f, 0.18f, 0.4f, -1f })
            {
                _player.UseClass(name);
                Classes.Self.Restore();
                (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (new(20f, 6f, 28f), new(0f, 0f, -4f), Vector3.Zero);
                _player.Motor.CancelAll();
                float health = Classes.Self.Health, seen = 0f, speed = 0f;
                bool rolled = false, pressed = false;
                int after = 0;
                for (int i = 0; i < 120 && after < 25; i++)
                {
                    float vy = -_player.Velocity.Y, left = (-vy + Mathf.Sqrt(vy * vy + 19.6f * Mathf.Max(_player.GlobalPosition.Y - 0.02f, 0f))) / 9.8f;
                    if (early > 0f && !pressed && left <= early && vy > 1f) { pressed = true; Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = true }); }
                    Axis(JoyAxis.LeftY, -1f);
                    await Frames(1);
                    seen = Mathf.Max(seen, _player.Motor.LandingCue);
                    rolled |= _player.Motor.IsRolling;
                    if (_player.IsOnFloor() && i > 5) { after++; if (after == 12) speed = (_player.Velocity with { Y = 0f }).Length(); }
                }
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.B, Pressed = false });
                Axis(JoyAxis.LeftY, 0f);
                await Frames(30);
                float lost = health - Classes.Self.Health;
                string what = $"{lost:0} lost, {(rolled ? "rolled" : "no roll")}, {speed:0.0} m/s after, cue {seen:0.00}";
                bool trained = name != "Fighter";
                if (!trained) { Check($"{name}, {(early < 0f ? "no press" : $"B {early} s before")}: no roll and no ring", !rolled && seen == 0f && lost > 3f, what); continue; }
                Check($"{name}, {(early < 0f ? "no press" : $"B {early} s before landing")}", early switch { 0.05f => rolled && lost == 0f && speed > 3.9f, 0.18f => rolled && lost is > 0f and < 8f, _ => !rolled && lost > 8f } && seen > 0f, what);
            }
    }

    private async Task Weapons_()
    {
        Check("The Default Fighter is there from the start", Classes.Kit is FighterKit, $"{Classes.Kit?.Definition.Name}");
        Check("No Class is on no list", !DemoPlayer.PickNames.Contains("None") && DemoPlayer.PickNames.Contains("Gymnast") && _player.GetParent().GetNode<PauseMenu>("PauseMenu").ClassPicker.ItemCount == DemoPlayer.PickNames.Length, "");
        Check("Empty hands at the start", Classes.Carried.Count == 0 && _player.Weapons.Items.Count == 0 && _player.Bags.Count > 0, $"carried {Classes.Carried.Count}, {_player.Weapons.Items.Count}");

        var wrong = new List<string>();
        foreach (string name in DemoPlayer.FighterNames)
        {
            _player.UseClass(name);
            await Frames(3);
            var tool = DemoPlayer.ToolOf(Classes.Kit);
            string own = tool?.Id ?? Classes.Kit.SteersWith;
            Classes.TakeUp();
            await Frames(25);
            bool empty = !Classes.Sword.Drawn && _player.Weapons.Current == Weapon.None && Classes.Carried.Count == 0;
            if (!empty) wrong.Add($"{name} has a weapon from nowhere");
            if (tool != null && (Classes.Lacks == null || Classes.CanAct)) wrong.Add($"{name} can use its {tool.Name} without it");
            Axis(JoyAxis.TriggerLeft, 1f);
            await Frames(20);
            bool fists = Classes.BladeHeld && !Classes.Sword.Drawn;
            Axis(JoyAxis.TriggerLeft, 0f);
            await Frames(5);
            if (!fists && Classes.Kit is not (SorcererKit or TinkererKit { })) wrong.Add($"{name}: LT steers nothing with empty hands");
            Classes.StandDown();
            if (own == null) continue;
            // From the rack
            var spot = _player.GetParent().FindChild(own, true, false)?.GetNodeOrNull<Interactable>("Use");
            if (spot == null) { wrong.Add($"no {own} on a rack"); continue; }
            spot.Act();
            await Frames(4);
            if (!_player.Has(own) || Classes.Lacks != null) wrong.Add($"{name} took the {own} and still lacks {Classes.Lacks}");
            Classes.TakeUp();
            await Frames(30);
            if (tool != null && !Classes.CanAct) wrong.Add($"{name} can't act with the {own}");
            Classes.StandDown();
            spot.Act();
            await Frames(3);
            if (_player.Has(own)) wrong.Add($"the {own} doesn't go back");
            _player.Discard("light_pack");
        }
        Check("Every class starts with nothing and is whole again with its weapon from the rack", wrong.Count == 0, string.Join("; ", wrong));
        _player.UseClass("Fighter");
    }

    private async Task Foes()
    {
        int There() => _player.GetParent().FindChildren("*", "CharacterBody3D", true, false).OfType<CombatDummy>().Count(d => !d.IsQueuedForDeletion());
        Check("Nobody to fight at the start", There() == 0, $"{There()}");
        var stations = _player.GetParent().GetNode<TestStations>("Stations");
        foreach (var at in new[] { DemoPlayer.Arena, DemoPlayer.FoeArena, DemoPlayer.AllyArena, DemoPlayer.SwordYard }) { stations.Go(Array.FindIndex(TestStations.All, s => s.Position == at)); await Frames(4); }
        Check("Nor after going to where they fight", There() == 0, $"{There()}");
        var posts = _player.GetParent().FindChildren("*", "", true, false).OfType<SummonPost>().ToArray();
        foreach (var post in posts)
        {
            var use = post.GetNode<Interactable>("Use");
            use.Act();
            await Frames(4);
            int came = There();
            bool there = post.There();
            use.Act();
            await Frames(4);
            Check($"The button calls {post.What}, and sends them away", came > 0 && there && There() == 0, $"{came}, then {There()}");
        }
        posts[0].GetNode<Interactable>("Use").Act();
        await Frames(4);
        var one = _player.Dummies[0];
        one.Combatant.Suffer(9999f, null, true);
        await Frames(60);
        bool fell = !one.Combatant.IsAlive;
        await Frames(60 * 4);
        Check("Killed, they stay down and fade away", fell && (!IsInstanceValid(one) || one.IsQueuedForDeletion()), $"fell {fell}");
        _player.Enemies = false;
    }

    private void Axis(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });
    private void Release() { foreach (var axis in new[] { JoyAxis.TriggerLeft, JoyAxis.TriggerRight, JoyAxis.LeftX, JoyAxis.LeftY, JoyAxis.RightX, JoyAxis.RightY }) Axis(axis, 0f); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool good, string detail = "")
    {
        GD.Print($"{(good ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $": {detail}")}");
        if (!good) _failures++;
    }
}

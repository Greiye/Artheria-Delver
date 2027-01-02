using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Stills of the open-world area, and with --write-movie a clip of it. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/open_world_shots.tscn -- out=/tmp/world [only=market,ferry] [film=horse|motorcycle|wagon|dealer|winch|boat|ferry|lift|town|journal|garage|coffee|wood|edge]
public partial class OpenWorldShots : OpenWorldProbe
{
    private string _dir, _only;
    private readonly System.Collections.Generic.List<(Vector2 At, bool Down)> _strokes = new();

    private static string Arg(string key) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];

    protected override async Task Run()
    {
        (_dir, _only) = (Arg("out") ?? "/tmp/world", Arg("only"));
        string film = Arg("film");
        DirAccess.MakeDirRecursiveAbsolute(_dir);
        GetViewport().Disable3D = film == null;
        if (film != null) GetViewport().Scaling3DScale = 0.5f;
        foreach (var layer in Map.FindChildren("*", "CanvasLayer", true, false).Cast<CanvasLayer>()) if (film == null || layer.Name != "Journal") layer.Visible = false;
        World.Journal.Folder = $"user://journal_shots_{Time.GetTicksUsec()}";
        if (film != null) await Film(film); else await Stills();
    }

    private bool Wants(string name) => _only == null || _only.Split(',').Any(name.Contains);

    private async Task Shot(string name, Vector3? from = null, Vector3? to = null)
    {
        if (!Wants(name)) return;
        Camera3D camera = null, was = GetViewport().GetCamera3D();
        if (from is { } eye)
        {
            AddChild(camera = new Camera3D { Far = Player.Camera.Camera.Far, Fov = 65f });
            camera.LookAtFromPosition(World.At(eye), World.At(to.Value));       // above the ground, both
            camera.MakeCurrent();
            if (name == "map") camera.Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.LightBlue, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.6f };
            if (name == "map") camera.Far = 1000f;
        }
        GetViewport().Disable3D = false;
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
        GD.Print($"{name}: {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} triangles");
        GetViewport().Disable3D = true;
        if (camera != null) { was.MakeCurrent(); camera.QueueFree(); }
    }

    private async Task Put(float x, float z, float yaw, float y = 0.1f, int frames = 90)
    {
        Player.GoTo(World.At(x, y, z), yaw, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(frames);
    }

    private async Task Stills()
    {
        if (Wants("map")) { await Put(96f, 122f, 0f); foreach (var c in World.Cells.Cells) World.Cells.Settle(World.At(c.X * 64 + 32, 0, c.Y * 64 + 32)); await Shot("map", new(128f, 135f, 215f), new(128f, 0f, 110f)); }
        if (Wants("1_start")) { await Put(96f, 122f, 0f); await Shot("1_start"); }
        if (Wants("h_")) { await Put(96f, 122f, 0f); await Shot("h_street", new(97.6f, 2.5f, 128f), new(94f, 12f, 60f)); await Put(215f, 110f, 1.2f); await Shot("h_lookout", new(218f, 2.6f, 111f), new(150f, 2f, 84f)); }
        if (Wants("h_")) { await Put(40f, 92f, 0f); await Shot("h_farm", new(22f, 3f, 133f), new(64f, 8f, 70f)); await Put(92f, 8f, 0f); await Shot("h_ledges", new(98f, 2f, 16f), new(91f, 14f, -4f)); await Put(92f, -20f, Mathf.Pi); await Shot("h_castle", new(98f, 3f, -24f), new(112f, -8f, 90f)); await Shot("h_keep", new(60f, 14f, -4f), new(92f, 8f, -52f)); }
        if (Wants("2_market")) { await Put(96f, 101f, 0.3f); await Shot("2_market", new(99.5f, 2.6f, 101f), new(88f, 1f, 84f)); }
        if (Wants("2_stalls")) { await Put(96f, 101f, 0.3f); await Shot("2_stalls", new(86.5f, 1.8f, 89f), new(83f, 1.1f, 82f)); }
        // The corner of the market with the coffee shop, and its rooms
        if (Wants("c_corner")) { await Put(96f, 101f, 0.9f); await Shot("c_corner", new(88.5f, 2.3f, 96.3f), new(73f, 4.2f, 87.5f)); }
        if (Wants("c_square")) { await Put(96f, 101f, 0.9f); await Shot("c_square", new(97f, 3f, 99f), new(75f, 4f, 87f)); }
        if (Wants("c_lane")) { await Put(66f, 96f, -1.5f); await Shot("c_lane", new(63f, 1.9f, 97f), new(75f, 2.6f, 92.5f)); }
        if (Wants("c_room")) { await Put(74f, 89.3f, 1.5f); await Shot("c_room_down", new(75.6f, 1.75f, 89f), new(68.5f, 1.1f, 90.4f)); await Shot("c_room_up", new(75f, 4.75f, 88.2f), new(68f, 3.8f, 90.5f)); }
        if (Wants("2_sit")) { await Put(96f, 101f, 0.3f); await Shot("2_sit", new(87f, 1.6f, 102.4f), new(84.3f, 0.7f, 105f)); await Shot("2_sittalk", new(94.5f, 1.8f, 94.4f), new(92.6f, 1f, 90f)); }
        if (Wants("3_horse"))
        {
            await Put(96f, 180f, 0f);
            World.Horse.GlobalPosition = World.At(96f, 0.05f, 190f); World.Horse.Rotation = Vector3.Zero;
            Player.GetOn(World.Horse);
            for (int i = 0; i < 150; i++) { Steer(new(96f, 0f, 20f), true); await Frames(1); }
            Loose();
            Vector3 h = Local(World.Horse.GlobalPosition);
            await Shot("3_horse_behind"); await Shot("3_horse_side", h + new Vector3(4.2f, 1.6f, -1f), h + new Vector3(0f, 1.2f, 0f));
            Player.ThrowOff();
        }
        if (Wants("3_motorcycle"))
        {
            var bike = World.Motorcycle;
            async Task Around(string name) { if (name == "lean") Engine.TimeScale = 0.001; Vector3 b = Local(bike.GlobalPosition); foreach (var (from, side) in new[] { ("left", new Vector3(-1.9f, 1.2f, -1.1f)), ("right", new(2.1f, 1f, 0.2f)), ("front", new(-0.7f, 1.2f, -2.8f)) }) await Shot($"3_motorcycle_{name}_{from}", b + side.Rotated(Vector3.Up, bike.Rotation.Y), b + new Vector3(0f, 0.8f, 0f)); Engine.TimeScale = 1.0; }
            await Put(96f, 180f, 0f);
            bike.GlobalPosition = World.At(96f, 0.05f, 190f); bike.Rotation = Vector3.Zero;
            await Frames(20); await Around("stand");
            Player.GetOn(bike);
            await Frames(40); GetViewport().Disable3D = false; await Frames(40); await Around("on");
            for (int i = 0; i < 150; i++) { Steer(new(96f, 0f, 20f), true); await Frames(1); }
            for (int i = 0; i < 26; i++) { Steer(Me + new Vector3(-10f, 0f, 0f), true); await Frames(1); }
            await Around("lean"); await Shot("3_motorcycle_behind");
            Loose(); Player.ThrowOff();
        }
        if (Wants("g_garage"))
        {
            await Put(105.2f, 157.25f, Mathf.Pi * 0.5f);
            World.Journal.Visible = false;
            var (yard, state) = (World.Yard, World.Yard.Condition);
            await Shot("g_garage_bench");
            foreach (var (id, now) in new[] { ("tubes", 0.55f), ("piston_l", 0.35f), ("brake_fl", 0.15f), ("wheel_rr", 0.6f), ("chimney", 0.7f) }) state.Set(id, now);
            yard.WorkOn(); await Frames(60); await Shot("g_garage_1_normal");
            yard.Garage.Look(SteamGarage.WagonXray.Mode.Body); await Frames(80); await Shot("g_garage_2_xray");
            yard.Garage.Look(SteamGarage.WagonXray.Mode.Deep); yard.Garage.TurnOver(); await Frames(80); await Shot("g_garage_3_deep");
            yard.Garage.Select("tubes"); await Frames(60); await Shot("g_garage_4_tubes");
            yard.Garage.Select("piston_l"); await Frames(60); await Shot("g_garage_5_piston");
            yard.Garage.Look(SteamGarage.WagonXray.Mode.Off);
            yard.Garage.TakeOff("tubes"); await Frames(100); await Shot("g_garage_6_bolts");
            await Until(() => !yard.Garage.IsWorking, 20f); await Frames(30); await Shot("g_garage_7_off");
            yard.Garage.TakeOff("brake_fl"); await Until(() => !yard.Garage.IsWorking, 20f); yard.Garage.Select("brake_fl"); await Frames(60); await Shot("g_garage_8_brake");
            state.Make("chimney", 1); state.Make("boiler", 1); state.Make("smokebox", 2); state.Make("engine", 2); state.Make("wheel_fl", 2);
            yard.Garage.Choose(2); await Frames(5); await Shot("g_garage_9_tiers");
            foreach (string id in state.FittingPlan()) state.Fit(id);
            yard.Garage.Close(true);
            await Shot("g_garage_tiers_on_it", WagonYard.Stand + new Vector3(-4.2f, 2.2f, -5f), WagonYard.Stand + new Vector3(0f, 1.2f, -0.6f));
        }
        if (Wants("v_road")) { await Put(92f, 200f, -0.9f); await Shot("v_road", new(92f, 3f, 203f), new(107f, 2f, 185f)); }
        if (Wants("v_shop"))
        {
            await Put(103f, 181.7f, -Mathf.Pi * 0.5f);
            await Shot("v_shop_front", new(94f, 2.2f, 184f), new(107f, 2.6f, 186f));
            await Shot("v_shop_dealer", new(102.3f, 1.7f, 179.6f), new(105.3f, 1.3f, 182f));
            World.Workshop.Bring("jeep");
            await Until(() => World.Workshop.DoorOpen > 0.45f, 9f); await Frames(1); GetViewport().Disable3D = false; await Shot("v_shop_door", new(99f, 1.5f, 187.5f), new(108f, 1.8f, 185.8f));
            World.Workshop.Skip(); await Frames(5);
            await Shot("v_jeep_front", new(96.8f, 1.9f, 205.2f), new(100.5f, 1.1f, 199.5f));
            await Shot("v_jeep_side", new(95f, 1.5f, 199.5f), new(100.5f, 1.2f, 199.5f));
            await Shot("v_jeep_back", new(104f, 2.3f, 194.6f), new(100.5f, 1.2f, 199.5f));
            Player.GetOn(World.Jeep); await Frames(30); GetViewport().Disable3D = false; await Frames(20);
            Vector3 j = Local(World.Jeep.GlobalPosition);
            await Shot("v_jeep_driver", j + new Vector3(3.2f, 2f, 2.6f), j + new Vector3(0.3f, 1.5f, -0.2f));
            Player.GetOff();
        }
        if (Wants("v_garage"))
        {
            World.Wagon.PutAt(World.At(96f, 0.1f, 236f), 0f);
            World.Jeep.PutAt(World.At(WagonYard.Stand.X, 0.05f, WagonYard.Stand.Z), 0f);
            await Put(105.2f, 157.25f, Mathf.Pi * 0.5f);
            var (yard, state) = (World.Yard, World.Yard.JeepCondition);
            foreach (var (id, now) in new[] { ("tubes", 0.55f), ("piston_l", 0.35f), ("brake_fl", 0.15f), ("gears", 0.6f) }) state.Set(id, now);
            yard.WorkOn(World.Jeep); await Frames(60); await Shot("v_garage_1_normal");
            yard.Garage.Look(SteamGarage.WagonXray.Mode.Body); await Frames(80); await Shot("v_garage_2_xray");
            yard.Garage.Look(SteamGarage.WagonXray.Mode.Deep); await Frames(80); await Shot("v_garage_3_deep");
            yard.Garage.Look(SteamGarage.WagonXray.Mode.Off);
            yard.Garage.TakeOff("hood"); await Until(() => !yard.Garage.IsWorking, 20f); yard.Garage.TakeOff("piston_l"); await Until(() => !yard.Garage.IsWorking, 20f); await Frames(30); await Shot("v_garage_4_hood");
            yard.Garage.Close(true);
        }
        if (Wants("w_wagon"))
        {
            var wagon = World.Wagon;
            Vector3 w = WagonYard.Stand;
            await Put(98f, 160f, 0f);
            await Shot("w_wagon_yard", w + new Vector3(-5.5f, 2.6f, -5.5f), w + new Vector3(0f, 1.2f, -0.2f));
            await Shot("w_wagon_back", w + new Vector3(5f, 3.4f, 6.5f), w + new Vector3(0f, 1.1f, 0f));
            Player.GetOn(wagon);
            Player.Rotation = Vector3.Zero;
            await Frames(20);
            await Shot("w_wagon_cab", w + new Vector3(-1.9f, 2.5f, 1.3f), w + new Vector3(0.2f, 1.4f, -0.3f));
            await Shot("w_wagon_wheel", w + new Vector3(2.2f, 2.1f, 0.2f), w + new Vector3(0.2f, 1.6f, 0.1f));
            Input.ActionPress(ButtonMap.Id("forward")); Input.ActionPress(ButtonMap.Id("sprint"));
            await Frames(200);
            w = Local(wagon.GlobalPosition);
            await Shot("w_wagon_side", w + new Vector3(-7f, 2f, -2.5f), w + new Vector3(0f, 1.3f, 0f));
            await Shot("w_wagon_view");
            Loose();
            Player.ThrowOff();
        }
        if (Wants("4_boat")) { await Put(153f, 157f, 1.5f); Player.GetOn(World.Boat); for (int i = 0; i < 150; i++) { Steer(new(140f, 0f, 120f), false); await Frames(1); } Loose(); Vector3 b = Local(World.Boat.GlobalPosition); await Shot("4_boat", b + new Vector3(-3.4f, 2.2f, -2.6f), b + new Vector3(0f, 0.5f, 0f)); Player.ThrowOff(); }
        if (Wants("5_ferry")) { await Put(121f, 96f, -1.5f); await Until(() => World.Ferry.At == null, 30f); await Frames(150); Vector3 f = Local(World.Ferry.GlobalPosition); Player.GlobalPosition = World.At(f.X + 0.5f, 0.1f, f.Z - 1f); await Frames(20); await Shot("5_ferry", new(134f, 4.5f, 108f), Local(World.Ferry.GlobalPosition) + Vector3.Up * 0.5f); }
        if (Wants("6_lift")) { await Put(200f, 150f, -1.5f); await Until(() => World.Lift.Along is > 5f and < 7f, 60f); await Shot("6_lift", new(190f, 4f, 162f), new(207f, 7f, 150f)); }
        if (Wants("7_view")) { await Put(211.5f, 110f, 1.4f, 14.2f); await Shot("7_view"); }
        if (Wants("8_camp")) { await Put(214f, 226f, -1.6f); await Shot("8_camp", new(210f, 3f, 220f), new(232f, 1f, 232f)); }
        if (Wants("9_far")) { await Put(200f, 34f, 1.6f); await Shot("9_farm", new(24f, 5f, 98f), new(44f, 2f, 84f)); }
        foreach (var segment in new[] { Segment.Dusk, Segment.Market, Segment.Morning, Segment.Night })
        {
            string name = $"f_{segment.ToString().ToLower()}";
            if (!Wants(name)) continue;
            await Put(53f, 15f, 1.2f, 0.1f, 5);
            World.Segment = segment; await Frames(200);
            await Shot(name, new(50f, 1.7f, 14f), new(26f, 4.6f, 34f));
            await Shot(name + "_play");
            await Shot(name + "_lookout", new(33f, 1.9f, 31f), new(27.5f, 3f, 34f));
        }
        // Night outside the town's lamps, at the camp
        if (Wants("t_night_out")) { await Put(214f, 226f, -1.6f); World.Segment = Segment.Night; await Frames(260); Vector3 p = Local(Player.GlobalPosition); await Shot("t_night_out", p + new Vector3(-2.4f, 1.6f, -2.6f), p + new Vector3(0f, 1.1f, 0f)); World.Segment = Segment.Market; }
        foreach (var segment in new[] { Segment.Dusk, Segment.Night, Segment.Morning })
        {
            if (!Wants("s_" + segment.ToString().ToLower())) continue;
            await Put(96f, 122f, 0f, 0.1f, 5);
            World.Segment = segment; await Frames(200);
            await Shot("s_" + segment.ToString().ToLower(), new(97f, 3f, 128f), new(92f, 1.5f, 100f));
        }
        if (Wants("j_"))
        {
            await Put(211.5f, 110f, 1.4f, 14.2f);
            World.OpenJournal(); World.Journal.Visible = true;
            Draw();
            await Frames(5);
            await Shot("j_journal");
            Vector3 p = Me;
            World.Journal.Visible = false;
            await Shot("j_hands", p + new Vector3(-1.9f, 1.7f, 0.8f), p + new Vector3(0f, 1.1f, 0f));
        }
    }

    // A hand's map of the river, the town and the way up
    private void Draw()
    {
        var journal = World.Journal;
        void To(Vector2 at, bool down) { journal.MoveTo(at, down, false); _strokes.Add((at, down)); }
        void Line(params Vector2[] at) { To(at[0], false); foreach (var p in at) for (int i = 1; i <= 6; i++) To(journal.Hand.Lerp(p, i / 6f) + new Vector2(Mathf.Sin(p.X + i * 2f), Mathf.Cos(p.Y + i)) * 1.6f, true); To(at[^1], false); }
        Line(new(520, 40), new(500, 160), new(530, 300), new(505, 440), new(540, 680)); Line(new(585, 40), new(562, 160), new(592, 300), new(570, 440), new(602, 680));
        foreach (var (x, y) in new[] { (300, 220), (380, 240), (290, 330), (400, 350), (340, 430) }) { Line(new(x, y), new(x + 46, y), new(x + 46, y + 34), new(x, y + 34), new(x, y)); Line(new(x - 6, y), new(x + 23, y - 28), new(x + 52, y)); }
        Line(new(430, 300), new(505, 300)); Line(new(592, 300), new(700, 305), new(740, 380)); for (int i = 0; i < 12; i++) Line(new(740 + i * 14, 180 + i % 3 * 6), new(730 + i * 14, 215));
        Line(new(745, 380), new(752, 230)); Line(new(740, 250), new(752, 228), new(766, 250)); Line(new(800, 110), new(860, 170)); Line(new(860, 110), new(800, 170));
    }

    private Camera3D _eye;

    // A camera of our own, fixed or going along. Null gives the player's back
    private void See(Vector3? from, Vector3 to)
    {
        if (from is not { } eye) { Player.Camera.Camera.MakeCurrent(); return; }
        if (_eye == null) AddChild(_eye = new Camera3D { Far = 160f, Fov = 60f });
        _eye.LookAtFromPosition(World.At(eye), World.At(to));
        _eye.MakeCurrent();
    }

    private async Task Roll(float seconds, Action each = null) { for (int i = 0; i < seconds * 60f; i++) { each?.Invoke(); await Frames(1); } }

    // One part to a run: horse, wagon, boat, ferry, lift, town, journal
    private async Task Film(string which)
    {
        World.Journal.Visible = false;
        int from = Engine.GetFramesDrawn();
        await FilmOf(which);
        GD.Print($"FILM {from} {Engine.GetFramesDrawn()}");       // for tools/film.sh
    }

    private async Task FilmOf(string which)
    {
        switch (which)
        {
            case "garage":
                await Put(105.2f, 157.25f, Mathf.Pi * 0.5f);
                var (yard, state) = (World.Yard, World.Yard.Condition);
                foreach (var (id, now) in new[] { ("tubes", 0.45f), ("piston_l", 0.35f), ("brake_fl", 0.15f), ("wheel_rr", 0.6f), ("chimney", 0.7f) }) state.Set(id, now);
                yard.WorkOn();
                var garage = yard.Garage;
                void Round() => garage.Orbit(new(-0.006f, 0f));
                await Roll(1.5f, Round);
                garage.Look(SteamGarage.WagonXray.Mode.Body); await Roll(2.5f, Round);
                garage.Look(SteamGarage.WagonXray.Mode.Deep); garage.TurnOver(); await Roll(4f, Round);
                garage.TurnOver(); garage.Look(SteamGarage.WagonXray.Mode.Off);
                garage.Select("tubes"); await Roll(1f); garage.TakeOff("tubes");
                for (int i = 0; i < 900 && garage.IsWorking; i++) await Frames(1);
                await Roll(0.6f); garage.Mend("tubes"); await Roll(1f);
                garage.Select("brake_fl"); garage.TakeOff("brake_fl");
                for (int i = 0; i < 900 && garage.IsWorking; i++) await Frames(1);
                garage.MakeNew("brake_fl"); await Roll(0.8f); garage.PutAllOn();
                for (int i = 0; i < 1500 && garage.IsWorking; i++) await Frames(1);
                garage.Select(null); await Roll(1f); garage.Close();
                await Roll(1f);
                break;
            case "wood":
                await Put(53f, 15f, 1.2f, 0.1f, 5);
                World.Segment = Segment.Dusk; await Roll(3.5f, () => See(new(50f, 1.7f, 14f), new(26f, 4.6f, 34f)));
                See(null, default);
                int step = 0;
                Vector3[] way = [new(42f, 0f, 24f), new(33f, 0f, 30f)];
                await Roll(6f, () => { if (step < 1 && Me.DistanceTo(way[0]) < 2f) step++; Steer(way[step], false); });
                Loose();
                await Roll(1f);
                break;
            case "dealer":
                await Put(102.9f, 180.9f, -Mathf.Pi * 0.5f, 0.1f, 20);
                await Roll(1f);
                var shop = World.Workshop;
                Input.ActionPress(ButtonMap.Id("interact")); await Roll(0.1f); Input.ActionRelease(ButtonMap.Id("interact"));
                int press = 0;
                void Next()
                {
                    int beat = ++press % 130;
                    if (beat is 0 or 4) Input.ParseInputEvent(new InputEventAction { Action = "ui_accept", Pressed = beat == 0, Strength = beat == 0 ? 1f : 0f });
                }
                for (int i = 0; i < 20 && shop.Bringing == null; i++) await Roll(0.5f, Next);
                for (int i = 0; i < 60 && shop.Bringing != null; i++) await Roll(0.5f);
                await Roll(0.8f);
                Player.GetOn(World.Jeep);
                Player.Rotation = new(0f, Mathf.Pi, 0f);
                Input.ActionPress(ButtonMap.Id("forward"));
                await Roll(2f);
                await Roll(3f, () => { Vector3 w = Local(World.Jeep.GlobalPosition); See(w + new Vector3(-5f, 1.4f, 3.6f), w + new Vector3(0f, 1.1f, 0f)); });
                See(null, default);
                Input.ActionPress(ButtonMap.Id("right")); await Roll(1.6f);
                Loose();
                await Roll(0.6f);
                break;
            case "winch":
                World.Jeep.PutAt(World.At(95f, 0.1f, 190.3f), -Mathf.Pi * 0.5f);
                await Put(98.6f, 190.6f, Mathf.Pi * 0.5f, 0.1f, 40);
                void Nose() { Vector3 w = Local(World.Jeep.GlobalPosition); See(w + new Vector3(4.6f, 1.5f, 4.4f), w + new Vector3(2f, 1f, 0f)); }
                await Roll(0.6f, Nose);
                World.Jeep.Hook(); await Roll(1f, Nose);
                Player.GetOn(World.Jeep); Input.ActionPress(ButtonMap.Id("forward")); await Roll(5f, Nose); Loose(); await Roll(0.5f, Nose);
                break;
            case "wagon":
                var wagon = World.Wagon;
                await Put(97.8f, 160f, -0.6f, 0.1f, 20);
                await Roll(1.2f, () => See(WagonYard.Stand + new Vector3(-5f, 2.2f, -5f), WagonYard.Stand + Vector3.Up * 1.2f));
                Player.GetOn(wagon);
                Player.Rotation = Vector3.Zero;
                Input.ActionPress(ButtonMap.Id("jump")); await Roll(0.8f); Input.ActionRelease(ButtonMap.Id("jump"));
                Input.ActionPress(ButtonMap.Id("forward")); Input.ActionPress(ButtonMap.Id("sprint"));
                await Roll(3.5f, () => { Vector3 w = Local(wagon.GlobalPosition); See(w + new Vector3(-6f, 1.6f, -4f), w + new Vector3(0f, 1.2f, -0.3f)); });
                See(null, default);
                await Roll(3.5f);
                Loose();
                await Roll(1f);
                break;
            case "motorcycle":
                var bike = World.Motorcycle;
                bike.GlobalPosition = World.At(96f, 0.05f, 186f);
                bike.Rotation = Vector3.Zero;
                await Put(97.4f, 187f, 0.3f, 0.1f, 20);
                Player.GetOn(bike);
                void Beside(float x, float up, float z) { Vector3 b = Local(bike.GlobalPosition); See(b + new Vector3(x, up, z), b + new Vector3(0f, 0.8f, 0f)); }
                await Roll(1.2f, () => Beside(-2.6f, 1.1f, -1.6f));
                await Roll(3.4f, () => { Steer(new(96f, 0f, 20f), true); Beside(-3.4f, 1.2f, -2.2f); });
                See(null, default);
                int weave = 0;
                await Roll(3f, () => Steer(Me + new Vector3(Mathf.Sin(weave++ * 0.07f) * 6f, 0f, -10f), false));
                // And into a wall
                var wall = new StaticBody3D { Position = Local(bike.GlobalPosition) + new Vector3(0f, 0.6f, -14f) };
                wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(9f, 1.2f, 0.6f) } });
                wall.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(9f, 1.2f, 0.6f), Material = GD.Load<Material>(OpenWorld.Folder + "/textures/planks.tres") } });
                World.AddChild(wall);
                Vector3 there = wall.Position;
                await Roll(3.6f, () => { if (Player.Ride != null) Steer(there, true); else Loose(); See(there + new Vector3(-7f, 2.2f, 3f), there + new Vector3(0f, 0.8f, 1f)); });
                break;
            case "horse":
                World.Horse.GlobalPosition = World.At(96f, 0.05f, 176f);
                World.Horse.Rotation = Vector3.Zero;
                await Put(97.6f, 178f, 0.3f, 0.1f, 20);
                await Roll(1f);
                Player.GetOn(World.Horse);
                await Roll(1f);
                await GoBy([new(96f, 0f, 150f), new(96f, 0f, 100f), new(96f, 0f, 70f)], true, 3f);
                await Roll(3f, () => { Steer(new(96f, 0f, 14f), true); Vector3 h = Local(World.Horse.GlobalPosition); See(h + new Vector3(5.5f, 1.7f, -2f), h + new Vector3(0f, 1.2f, -0.8f)); });
                break;
            case "boat":
                await Put(152.5f, 157f, 1.2f, 0.1f, 20);
                World.Boat.GlobalPosition = World.At(144f, -0.6f, 154f);
                Player.GetOn(World.Boat);
                Player.Rotation = Vector3.Zero;
                await Roll(9f, () => { Steer(Me + Vector3.Forward * 5f, false); Vector3 b = Local(World.Boat.GlobalPosition); See(b + new Vector3(-4.2f, 2.1f, -3f), b + new Vector3(0f, 0.5f, 0f)); });
                break;
            case "ferry":
                await Put(121f, 96f, -Mathf.Pi * 0.5f, 0.1f, 10);
                await Until(() => World.Ferry.At == World.Ferry.Stops[0], 60f);
                Player.GlobalPosition = World.At(124f, 0.1f, 96f);
                await GoBy([new(130.6f, 0f, 96f)], false, 0.5f, 8f);
                await Until(() => World.Ferry.At == null, 10f);
                Vector3[] deck = [new(-1.8f, 0f, -2f), new(1.8f, 0f, -2f), new(1.8f, 0f, 1.4f), new(-1.8f, 0f, 1.4f)];
                int leg = 0;
                await Roll(9f, () =>
                {
                    Vector3 f = Local(World.Ferry.GlobalPosition), to = f + deck[leg % 4];
                    if (((Me - to) with { Y = 0f }).Length() < 0.5f) leg++;
                    Steer(to, false, 0.6f);
                    See(new(140f, 5f, 111f), f + Vector3.Up * 0.6f);
                });
                break;
            case "lift":
                await Put(202f, 150f, -Mathf.Pi * 0.5f, 0.1f, 10);
                await Until(() => World.Lift.At == World.Lift.Stops[0], 60f);
                await GoBy([new(206.4f, 0f, 150f)], false, 0.5f, 6f);
                await Until(() => World.Lift.At == null, 8f);
                await Roll(4.5f, () => See(new(192f, 5f, 164f), Me + Vector3.Up));
                See(null, default);
                Player.Rotation = new(0f, 1.2f, 0f);
                await Until(() => World.Lift.At != null, 20f);
                await Roll(1f);
                break;
            // Across the terrace, in, a coffee, a chair; then the same house at dusk and at night
            case "coffee":
                var cafe = World.Coffee;
                Vector3 In(float x, float z) => Local(cafe.ToGlobal(new(x, 0f, z)));
                await Put(84.5f, 88.9f, Mathf.Pi * 0.5f, 0.1f, 90);
                ulong first = Engine.GetProcessFrames();
                foreach (var to in new[] { In(0.3f, 7f), In(0.1f, 3f), In(0.1f, 0.5f) })
                    for (int i = 0; i < 500 && ((Me - to) with { Y = 0f }).Length() > 0.45f; i++)
                    {
                        Vector3 path = to - Me;
                        Player.Rotation = new(0f, Mathf.LerpAngle(Player.Rotation.Y, Mathf.Atan2(-path.X, -path.Z), 0.06f), 0f);
                        Steer(to, false, 0.6f);
                        await Frames(1);
                    }
                Loose();
                await Roll(0.6f);
                await Tap(DemoPlayer.InteractAction);
                for (int i = 0, pick = 1; i < 2400 && cafe.GetNodeOrNull<Conversation>("Conversation") is { } talk; i++)
                {
                    await Frames(1);
                    if (!IsInstanceValid(talk) || talk.Balloon is not { Typing: false } balloon) continue;
                    await Roll(1.2f);
                    if (!IsInstanceValid(talk)) break;
                    if (balloon.ResponseCount > 0) { balloon.ChooseResponse(pick); pick = 0; } else balloon.Advance();
                }
                await Roll(0.8f);
                cafe.Sit(Enumerable.Range(10, 5).First(i => cafe.Seats[i].GetChildren().OfType<Interactable>().First().Enabled()));
                await Roll(5f);
                cafe.Sitting.StandUp();
                See(new(88.5f, 2.3f, 96.3f), new(73f, 4.2f, 87.5f));
                await Roll(2f);
                World.Segment = Segment.Dusk;
                await Roll(4f);
                World.Segment = Segment.Night;
                await Roll(4f);
                GD.Print($"FILM {first} {Engine.GetProcessFrames()}");
                break;
            // Into town with the sword out and somebody after the player
            case "edge":
                Player.UseClass("Fighter");
                await Put(96f, 163f, 0f, 0.1f, 60);
                await Tap(ClassController.SwordAction);
                await Roll(1f);
                var after = Player.MakeFoe("Brawler", World.At(96f, 0.1f, 169f), new EnemySquad(Player.FoeTuning) { Spares = Player.OffLimits }, 0f);
                await Until(() => after.Brain?.Fighting ?? false, 5f);
                ulong start = Engine.GetProcessFrames();
                void Along() => See(Me + new Vector3(-4.5f, 2.1f, -4.5f), Me + new Vector3(0f, 1f, 1.5f));
                await Roll(3.5f, () => { Steer(new(96f, 0f, 120f), false); Along(); });
                Loose();
                await Roll(2.5f, Along);
                GD.Print($"FILM {start} {Engine.GetProcessFrames()}");
                break;
            case "town":
                await Put(96f, 121f, 0f, 0.1f, 60);
                See(new(97.5f, 4.2f, 118f), new(93f, 1f, 98f));
                await Roll(3f);
                World.Segment = Segment.Dusk;
                await Roll(7f);
                World.Segment = Segment.Night;
                await Roll(9f);
                break;
            default:
                await Put(211.5f, 110f, 1.4f, 14.2f, 30);
                World.OpenJournal();
                Vector3 p = Me;
                World.Journal.Visible = false;
                await Roll(2.5f, () => See(p + new Vector3(-2f, 1.8f, 0.9f), p + new Vector3(0f, 1.1f, 0f)));
                See(null, default);
                World.Journal.Visible = true;
                _strokes.Clear();
                Draw();
                World.Journal.Turn(1);          // drawn again on a clean page, stroke by stroke
                for (int i = 0; i < _strokes.Count; i++) { World.Journal.MoveTo(_strokes[i].At, _strokes[i].Down, false); if (i % 2 == 0) await Frames(1); }
                await Roll(1.5f);
                World.Journal.Close();
                break;
        }
        Loose();
    }
}

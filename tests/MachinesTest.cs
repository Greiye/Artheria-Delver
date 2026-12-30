using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BuildingModule;
using Godot;
using ParkourClasses;

// Headless test of machines in buildings: visits those made in Architect with the demo player, works their levers and
// walks into their traps.
// Run: godot --headless --fixed-fps 60 --path . res://tests/machines_test.tscn
public partial class MachinesTest : Node
{
    private DemoPlayer _player;
    private BuildingYard _yard;
    private int _failures;

    private Combatant Self => _player.Classes.Self;
    private BuildingMachines Machines => _yard.Visitor.Machines;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        _yard = scene.GetNode<BuildingYard>("BuildingYard");
        if (_player.HitSounds != null) _player.HitSounds.Played += (name, _) => _heard.Add(name);
        await Frames(2);
        try
        {
            await Stands();
            await TrapHall();
            await MachineHall();
            await Vault();
            await Castle();
            await WaterMill();
            await Bakery();
            await EngineHouse();
            await CraneYard();
            Blows();
            Carried();
            Faces();
            Wire();
            await Walls();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Stands()
    {
        Check("A building without machines has none", _yard.GetNode<Building>("Yard").Machines == null, "the parkour yard");
        var station = TestStations.All.First(s => s.Title == "Building yard: Machines and traps");
        _player.GlobalPosition = station.Position;
        await Frames(20);
        Check("Room to stand before the stands", _player.IsOnFloor() && _player.GlobalPosition.DistanceTo(station.Position) < 0.3f, $"{_player.GlobalPosition}");
        var stand = Interactable.All.First(i => i.Prompt() == "Go to the vault");
        stand.Act();
        await Frames(30);
        Check("A stand leads to its building", _yard.Visitor.Data.Name == "Vault" && _player.IsOnFloor(), _yard.Visitor.Data.Name);
    }

    private readonly HashSet<string> _heard = new();

    private void Heard(string what, params string[] names) => Check(what, names.All(_heard.Contains), string.Join(' ', _heard));
    private IEnumerable<AudioStreamPlayer3D> Noises() => Machines.FindChildren("*", "AudioStreamPlayer3D", true, false).Cast<AudioStreamPlayer3D>().Where(n => !n.IsQueuedForDeletion());
    private bool Humming(string loop) => Noises().Any(n => n.Stream == TrapSounds.Loop(loop));
    private string Loops() => string.Join(' ', Noises().Select(n => n.Stream.ResourcePath.GetFile()).Distinct());

    private async Task TrapHall()
    {
        await Visit("trap-hall");
        Input.ActionPress("forward");
        bool inside = await Until(() => Local().X > -8f && Local().Y > 2.4f, 300);
        Input.ActionRelease("forward");
        Check("One walks up the steps and in", inside, $"{Local()}");
        var gate = One("mech_portcullis");
        Check("The gate stands open", Machines.Openness(gate.Id) == 1f, "a gate that shuts on a signal");
        var foe = new CombatDummy();
        _yard.Visitor.AddChild(foe);
        var plates = All("logic_hidden_plate");
        foe.GlobalPosition = World(All("trap_spikes")[0].At);
        await Stand(plates[1].At);
        await Until(() => Self.Health < 100f, 60);
        float after = Self.Health;
        Check("The plate itself is safe, the spikes hurt an enemy too", after == 100f && foe.Combatant.Health < foe.Combatant.MaxHealth, $"{after}, enemy {foe.Combatant.Health}");
        await Heal();
        await Stand(plates[1].At);
        await Frames(6);
        await Stand(All("trap_spikes")[1].At);
        bool struck = await Until(() => Self.Health < 100f, 60);
        Check("Spikes do their 35, once a strike", struck && await Settled(20) && Lost(35f), $"{Self.Health}");

        await Heal();
        await Stand(plates[0].At);
        Check("The first plate shuts the gate behind you", await Until(() => Machines.Openness(gate.Id) == 0f, 400), $"{Machines.Openness(gate.Id)}");
        Check("Shut, it is solid", Blocked(gate.At), "a ray through it");
        var lever = One("logic_lever");
        var use = Spot("lever");
        _player.GlobalPosition = World(lever.At with { Y = Floor(lever.At) }) + _yard.Visitor.GlobalBasis * new Vector3(0f, 0f, 1f);
        _player.LookAt(World(lever.At) with { Y = _player.GlobalPosition.Y });
        await Frames(5);
        string prompt = _player.InteractPrompt;
        Input.ActionPress(ParkourMovement.ButtonMap.Id(DemoPlayer.InteractAction));
        await Frames(2);
        Input.ActionRelease(ParkourMovement.ButtonMap.Id(DemoPlayer.InteractAction));
        await Frames(20);
        Check("The context button pulls the lever", prompt.EndsWith("Use lever") && Machines.IsOn(lever.Id), prompt);
        Check("The lever opens the gate again", await Until(() => Machines.Openness(gate.Id) == 1f, 300), $"{Machines.Openness(gate.Id)}");
        Machines.Use(lever.Id);

        await Heal();
        Machines.Use(One("logic_chest").Id);
        await Stand(One("trap_flame").At with { Y = Floor(One("logic_chest").At) });
        bool burnt = await Until(() => Self.Health < 80f, 150);
        Check("Flames hurt for as long as one stands in them, and set one alight", burnt && Self.Burning > 0f, $"{Self.Health}, burning {Self.Burning}");

        await Heal();
        foe.Combatant.Health = foe.Combatant.MaxHealth;
        foe.GlobalPosition = World(plates[2].At);       // holds it down
        await Stand(All("trap_trapdoor")[0].At);
        float top = _player.GlobalPosition.Y;
        Heard("The hall is heard", "trap_click", "trap_spikes", "trap_flame", "lever", "gate_chain", "gate_shut");
        Check("The trapdoor drops you", await Until(() => _player.GlobalPosition.Y < top - 1.2f, 120), $"{_player.GlobalPosition.Y - top:0.0} m");
        foe.QueueFree();
    }

    private async Task MachineHall()
    {
        await Visit("machine-hall");
        await Heal();
        await Stand(All("mech_saw")[1].At with { Y = Floor(One("mech_crusher").At with { Y = 0f }) });
        Check("Saws hurt", await Until(() => Self.Health < 90f, 90), $"{Self.Health}");
        await Heal();
        await Stand(One("mech_crusher").At with { Y = 0f });
        Check("The crusher comes down for 60 and floors one", await Until(() => Self.Health <= 40f, 600) && Self.Floored > 0f, $"{Self.Health}, down {Self.Floored}");

        await Heal();
        var plates = All("logic_hidden_plate");
        await Stand(plates[1].At);
        await Frames(10);
        var ram = One("mech_ram");
        await Stand(ram.At with { Y = 0f, X = ram.At.X - 0.8f });
        Self.Endless = true;
        float x = Local().X;
        await Frames(60);
        Check("Saws and the closing wall make a noise for as long as they move", Humming("saw_loop") && Humming("grind_loop"), Loops());
        await Frames(240);
        Check("The closing wall pushes", Local().X < x - 0.2f, $"{Local().X - x:0.0} m");
        Self.Endless = false;
    }

    private async Task Vault()
    {
        await Visit("vault");
        await Heal();
        var plate = All("trap_shock")[0];
        await Stand(plate.At);
        Check("The shock floor hurts and slows", await Until(() => Self.Health < 90f, 90) && Self.Slowed > 0f, $"{Self.Health}");
        await Heal();
        var gun = All("trap_turret")[0];
        await Stand(gun.At with { X = gun.At.X - 3f, Y = 0f });
        Check("A turret shoots", await Until(() => Self.Health <= 90f, 240), $"{Self.Health}");
        Check("Shock floors buzz", Humming("shock_loop"), Loops());
        Heard("The turret is heard", "shot");
        var lever = One("logic_lever");
        Machines.Use(lever.Id);
        await Frames(60);
        await Heal();
        Check("Without power nothing hurts", await Same(200), $"{Self.Health}");
        Check("Nor buzzes", !Humming("shock_loop"), Loops());
    }

    private async Task Castle()
    {
        await Visit("castle");
        await Heal();
        var gate = One("mech_portcullis");
        var bridge = One("mech_bridge");
        Check("The winch raises the gate by day", await Until(() => Machines.Openness(gate.Id) == 1f, 1500), $"{Machines.Openness(gate.Id)}");
        await Frames(400);
        await Stand(bridge.At with { Y = bridge.At.Y + 0.3f, Z = bridge.At.Z + 2f });
        await Frames(40);
        Check("The bridge bears you", _player.IsOnFloor() && Local().Y > bridge.At.Y - 0.1f, $"{Local().Y} at {bridge.At.Y}");

        var lift = One("mech_lift");
        var levers = All("logic_lever");
        await Frames(600);
        bool up = await Ride(lift.At, levers, 7f), down = await Ride(lift.At, levers, 0f);
        Check("The lift takes you up and down", up && down, $"up {up}, down {down}");

        Machines.SetNight(true);
        Check("At night the gate comes down", await Until(() => Machines.Openness(gate.Id) == 0f, 1500), $"{Machines.Openness(gate.Id)}");
    }

    private GodotObject Works => Machines.GetChild(0);
    private float Speed(MachinePart part) => Mathf.Abs((float)Works.Get("turning").AsGodotObject().Call("speed_of", part.Id));

    private async Task WaterMill()
    {
        await Visit("water-mill");
        await Frames(60);
        var turning = new[] { "mech_large_water_wheel", "mech_water_wheel", "mech_hub", "mech_millstone", "mech_saw" }.ToDictionary(type => type, type => All(type).Min(Speed));
        Check("Water wheels and sails turn, and what hangs on them", turning.Values.All(rpm => rpm > 0f), string.Join(", ", turning));
    }

    private async Task Bakery()
    {
        await Visit("bakery");
        await Until(() => Dough() > 0.05f, 6000);
        Check("Grain goes by belt to the millstone, water by pipe to the mixer, and dough comes out", Dough() > 0.05f, $"{Dough() * 1000f:0} l");
    }

    private float Dough() => All("flow_cask").Select(cask => Works.Get("flow").AsGodotObject().Call("cask", cask.Id).AsGodotObject()).Where(cask => (string)cask.Get("kind") == "dough").Sum(cask => (float)cask.Get("volume"));

    private async Task EngineHouse()
    {
        await Visit("engine-house");
        var steam = Works.Get("steam").AsGodotObject();
        var boilers = ((Godot.Collections.Array)steam.Get("boilers")).Select(b => b.AsGodotObject()).ToArray();
        float Water() => boilers.Sum(b => (float)b.Get("water").AsGodotObject().Get("volume"));
        await Frames(60);
        var engines = All("mech_engine");
        float saw = Speed(One("mech_sawmill")), before = Water();
        Check("Steam turns three engines, over fire and over lava, and the saw bench", engines.Length == 3 && engines.All(e => Speed(e) > 0f) && saw > 0f, $"{string.Join(", ", engines.Select(Speed))} rpm, saw {saw}");
        var lever = One("logic_lever");
        Machines.Use(lever.Id);
        await Frames(60);
        Check("Its lever stops the saw's engine, not the others", Speed(One("mech_sawmill")) == 0f && engines.Count(e => Speed(e) > 0f) == 2, string.Join(", ", engines.Select(Speed)));
        Machines.Use(lever.Id);
        await Frames(600);
        Check("No boiler loses water, so none bursts", before > 0f && Water() >= before - 1e-4f && engines.All(e => Speed(e) > 0f), $"{before * 1000f:0} l, then {Water() * 1000f:0} l");
    }

    private async Task CraneYard()
    {
        await Visit("crane-yard");
        var levers = All("logic_lever").OrderBy(l => l.Id).ToArray();
        var crane = ((Godot.Collections.Array)Works.Get("cranes").AsGodotObject().Get("cranes"))[0].AsGodotObject();
        GodotObject Load() => crane.Get("load").AsGodotObject();
        // A lever sets one worker to it: two for the rope, two for the boom
        async Task Work(int lever, Func<bool> done, int most) { Machines.Use(levers[lever].Id); await Until(done, most); Machines.Use(levers[lever].Id); await Frames(10); }
        float drop = (float)crane.Get("drop");
        await Work(0, () => (float)crane.Get("drop") > drop + 0.2f || Load() != null, 240);
        int down = (float)crane.Get("drop") > drop ? 0 : 1;
        await Work(down, () => Load() != null, 1500);
        Check("A worker winds the rope down and the tongs take the crate", Load() != null, $"rope {(float)crane.Get("drop"):0.0} m, lever {down}");
        if (Load() == null) return;
        await Work(1 - down, () => ((Vector3)Load().Get("pos")).Y > 0.8f, 1500);
        Check("The other winds it up", ((Vector3)Load().Get("pos")).Y > 0.8f, $"{Load().Get("pos")}, {crane.Get("why")}");
        await Stand((Vector3)Load().Get("pos") + new Vector3(0.2f, 1f, 0.1f));
        await Frames(10);
        Vector3 on = Local() - (Vector3)Load().Get("pos"), from = Local();
        await Work(2, () => Local().DistanceTo(from) > 1.5f, 900);
        Vector3 off = Local() - (Vector3)Load().Get("pos");
        Check("Another swings the boom, and whoever stands on the crate rides along", _player.IsOnFloor() && Local().DistanceTo(from) > 1.4f && Mathf.Abs(off.Y - on.Y) < 0.1f && Mathf.Abs(off.Length() - on.Length()) < 0.12f, $"{Local().DistanceTo(from):0.00} m, stood at {on}, now at {off}");
    }

    // What is attached to a bearing in Architect is part of the building here, and must not be there twice
    private void Carried()
    {
        var file = System.Text.Json.Nodes.JsonNode.Parse(FileAccess.GetFileAsString("res://demo/buildings/castle.building.json"));
        var part = file["machines"]["parts"].AsArray().First(p => (string)p["type"] == "mech_shaft");
        part["type"] = "mech_bearing";
        part["carry"] = System.Text.Json.Nodes.JsonNode.Parse("[[0,3,0,1,1,1,\"#888888\"]]");
        int Loads(Building house) => house.Machines.GetChild(0).Get("site").AsGodotObject().Get("loads").AsGodotDictionary().Count;
        var direct = (Node3D)GD.Load<GDScript>("res://addons/machines/machine_works.gd").New().AsGodotObject();
        direct.Call("load_table", file["machines"].ToJsonString());
        int there = direct.Get("site").AsGodotObject().Get("loads").AsGodotDictionary().Count;
        direct.Free();
        var house = new Building { Position = new Vector3(0f, 0f, 400f), MakeBody = BuildingWall.Of };
        _yard.AddChild(house);
        house.Show(BuildingFile.Parse(file.ToJsonString()));
        Check("What a bearing carries stays part of the building", there == 1 && Loads(house) == 0, $"{there} in the file, {Loads(house)} moving");
        house.QueueFree();
    }

    // Wherever the lift is, get on it and pull a lever until it has gone to this height
    private async Task<bool> Ride(Vector3 axle, MachinePart[] levers, float height)
    {
        for (int tries = 0; tries < 3; tries++)
        {
            float now = PlatformHeight(axle);
            _player.GlobalPosition = World(new(axle.X, now + 0.05f, axle.Z + 1.25f));
            _player.Velocity = Vector3.Zero;
            await Frames(10);
            if (Mathf.Abs(Local().Y - height) < 0.15f && _player.IsOnFloor()) return true;
            Machines.Use(levers[0].Id);
            await Frames(1500);
            if (Mathf.Abs(Local().Y - height) < 0.15f && _player.IsOnFloor()) return true;
        }
        GD.Print($"  lift: at {Local()}, wanted {height}");
        return false;
    }

    private float PlatformHeight(Vector3 axle)
    {
        Vector3 at = World(new(axle.X, 12f, axle.Z + 1.25f));
        var query = PhysicsRayQueryParameters3D.Create(at, at + Vector3.Down * 14f, 1);
        query.Exclude = [_player.GetRid()];
        var hit = _player.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 ? 0f : (Machines.GlobalTransform.AffineInverse() * (Vector3)hit["position"]).Y;
    }

    // Machines and walls that break
    private async Task Walls()
    {
        // The machine hall with a stone wall across the boulder's way. Its shaft lets go when the plate throws the clutch
        var json = System.Text.Json.Nodes.JsonNode.Parse(FileAccess.GetFileAsString("res://demo/buildings/machine-hall.building.json"));
        for (int y = 0; y < 5; y++) for (int z = -4; z < 5; z++) json["world"]["cells"].AsArray().Add(new System.Text.Json.Nodes.JsonArray(-11, y, z, 2));
        json["machines"]["parts"].AsArray().First(p => (string)p["type"] == "mech_boulder")["reach"] = 1.98f;
        var house = new Building { Position = new Vector3(0f, 0f, 400f), MakeBody = BuildingWall.Of };
        _yard.AddChild(house);
        house.Show(BuildingFile.Parse(json.ToJsonString()));
        TrapHarm.Wire(house, _player);
        int rams = 0;
        Vector3 met = default;
        house.Machines.Rammed += (_, at) => (rams, met) = (rams + 1, at);
        var plate = house.Machines.Parts.Values.First(p => p.Type == "logic_hidden_plate");
        for (int i = 0; i < 6 && house.Broken == 0; i++)
        {
            int before = rams;
            await Frames(400);
            _player.GlobalPosition = house.Machines.GlobalTransform * plate.At + Vector3.Up * 0.05f;
            _player.Velocity = Vector3.Zero;
            await Until(() => rams > before, 400);
            _player.GlobalPosition += Vector3.Up * 12f + Vector3.Right * 30f;
        }
        Check("A boulder breaks through the wall in its way after a few rolls", rams is > 1 and < 6 && house.Broken > 0 && house.Machines.Parts.Count == 73, $"{rams} rolls, {house.Broken} blocks at {house.Machines.GlobalTransform.AffineInverse() * met}");
        house.QueueFree();
        int parts;

        await Visit("trap-hall");
        house = _yard.Visitor;
        parts = Machines.Parts.Count;
        var gate = One("mech_portcullis");
        var lever = One("logic_lever");
        var chest = One("logic_chest");
        Machines.Use(chest.Id);
        await Frames(5);
        bool lit = Machines.IsOn(chest.Id);
        var fell = new System.Collections.Generic.List<string>();
        Machines.Fell += part => fell.Add(part.Type);
        house.Damage(World(lever.At), 100000f, 0.7f);
        await Frames(3);
        Check("A lever goes with its wall, and its prompt too", fell.Contains("logic_lever") && !Machines.Parts.ContainsKey(lever.Id) && Interactable.All.All(i => i.Prompt() != "Use lever"), string.Join(", ", fell));
        Check("The other machines go on as they were", Machines.Parts.Count == parts - fell.Count && fell.Count < 5 && lit && Machines.IsOn(chest.Id) && Machines.Openness(gate.Id) == 1f, $"{Machines.Parts.Count} of {parts}, chest {lit} {Machines.IsOn(chest.Id)}, gate {Machines.Openness(gate.Id)}");
        house.Repair();
        await Frames(3);
        await Heal();
        await Stand(All("logic_hidden_plate")[1].At);
        await Frames(6);
        await Stand(All("trap_spikes")[1].At);
        Check("Repaired, the lever is back and the traps still hurt", Machines.Parts.Count == parts && Interactable.All.Any(i => i.Prompt() == "Use lever") && await Until(() => Self.Health < 100f, 60), $"{Machines.Parts.Count} parts, health {Self.Health}");
    }

    // What a hit is made of, without the game around it
    /// A part that Architect put on a floor, wall or ceiling stands here the same way.
    private void Faces()
    {
        const string table = """
            {"version": 1, "links": [], "parts": [
                {"id": 1, "type": "trap_flame", "pos": {"x": 0, "y": 2.75, "z": 0}, "yaw": 0, "face": "ceiling", "reach": 3,
                 "bounds": {"minx": -0.15, "maxx": 0.15, "minz": -0.15, "maxz": 0.15, "top": 3}},
                {"id": 2, "type": "trap_flame", "pos": {"x": 4, "y": 1, "z": 0}, "yaw": 0, "reach": 3,
                 "bounds": {"minx": 3.85, "maxx": 4.15, "minz": -0.125, "maxz": 0.125, "top": 1.3}}]}
            """;
        var works = (Node3D)GD.Load<GDScript>("res://addons/machines/machine_works.gd").New().AsGodotObject();
        bool loaded = works.Call("load_table", table).AsBool();
        var nodes = works.Get("_nodes").AsGodotDictionary();
        var hung = ((Node3D)nodes[1]).Basis.Z;
        var plain = ((Node3D)nodes[2]).Basis.Z;
        Check("A jet on a ceiling points down, one without a face as before", loaded && hung.IsEqualApprox(Vector3.Down) && plain.IsEqualApprox(Vector3.Back), $"{hung} {plain}");
        works.Free();
    }

    // A battery, tiles of wire and a shock floor, as Architect saves them. With a tile gone the floor is dead
    private void Wire()
    {
        var catalog = GD.Load<GDScript>("res://addons/machines/machine_catalog.gd");
        var wires = GD.Load<GDScript>("res://addons/machines/wires.gd");
        bool Live(int without)
        {
            var parts = new Godot.Collections.Array { catalog.Call("part_json", "elec_battery", new Vector3(0.25f, 0f, 0.25f), 0f, false), catalog.Call("part_json", "trap_shock", new Vector3(4f, 0f, 0.5f), 0f, false) };
            for (int x = 1; x < 7; x++) if (x != without) parts.Add(wires.Call("entry", new Vector3(x * 0.5f + 0.25f, 0f, 0.25f), Vector3.Up));
            for (int i = 0; i < parts.Count; i++) parts[i].AsGodotDictionary()["id"] = i + 1;
            var works = (Node3D)GD.Load<GDScript>("res://addons/machines/machine_works.gd").New().AsGodotObject();
            works.Call("load_table", new Godot.Collections.Dictionary { ["version"] = 1, ["parts"] = parts, ["links"] = new Godot.Collections.Array() });
            bool live = works.Get("power").AsGodotObject().Call("live", 2).AsBool();
            works.Free();
            return live;
        }
        Check("Wire carries power by touch, and a gap stops it", Live(0) && !Live(3), "");
    }

    private void Blows()
    {
        MachineHit Hit(string type, string harm, bool lasting = false) => new(null, new(1, type, "", default, false, lasting), harm, 10f, Vector3.Right);
        var dart = TrapHarm.Blow(Hit("trap_darts", "pierce"), 10f);
        var spikes = TrapHarm.Blow(Hit("trap_spikes", "pierce"), 35f);
        var press = TrapHarm.Blow(Hit("mech_crusher", "crush"), 60f);
        Check("A guard stops darts, not spikes or a press", !dart.Unblockable && dart.Ranged && spikes.Unblockable && press.Unblockable && press.Floor > 0f, "");
        var saw = TrapHarm.Blow(Hit("mech_saw", "slash", true), 6f);
        Check("Lasting harm cuts without knocking about", saw.Cuts && saw.Knockback == 0f && saw.Stun == 0f, "");
    }

    private async Task Visit(string file)
    {
        bool open = _yard.Visit($"res://demo/buildings/{file}.building.json");
        await Frames(30);
        Check($"{file}: opens with its machines", open && Machines is { Parts.Count: > 5 } && _player.IsOnFloor() && Self.Health == Self.MaxHealth, $"{Machines?.Parts.Count} parts, player at {Local()}");
    }

    private MachinePart One(string type) => Machines.Parts.Values.First(p => p.Type == type);
    private MachinePart[] All(string type) => Machines.Parts.Values.Where(p => p.Type == type).ToArray();
    private Vector3 World(Vector3 at) => Machines.GlobalTransform * at;
    private Vector3 Local() => Machines.GlobalTransform.AffineInverse() * _player.GlobalPosition;
    private Interactable Spot(string name) => Interactable.All.First(i => i.Prompt() == "Use " + name);
    private bool Lost(float health) => Mathf.Abs(Self.MaxHealth - Self.Health - health) < 1.5f;     // and a little for the bleeding

    // The floor below a point
    private float Floor(Vector3 at)
    {
        var query = PhysicsRayQueryParameters3D.Create(World(at), World(at) + Vector3.Down * 6f, 1);
        query.Exclude = [_player.GetRid()];
        var hit = _player.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 ? at.Y : (Machines.GlobalTransform.AffineInverse() * (Vector3)hit["position"]).Y;
    }

    private bool Blocked(Vector3 at)
    {
        Vector3 across = Machines.GlobalBasis.X;
        return _player.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(World(at) + across, World(at) - across, 1)).Count > 0;
    }

    private async Task Stand(Vector3 at)
    {
        _player.GlobalPosition = World(at) + Vector3.Up * 0.05f;
        _player.Velocity = Vector3.Zero;
        _player.Motor.CancelAll();
        await Frames(2);
    }

    // Out of the way of everything, as good as new
    private async Task Heal()
    {
        _player.Respawn();
        await Frames(130);
        Self.Restore();
        await Frames(1);
    }

    private async Task<bool> Settled(int frames)
    {
        float before = Self.Health;
        await Frames(frames);
        return Mathf.Abs(Self.Health - before) < 2f;
    }

    private async Task<bool> Same(int frames)
    {
        float before = Self.Health;
        await Frames(frames);
        return Mathf.Abs(Self.Health - before) < 0.01f;
    }

    private async Task<bool> Until(Func<bool> done, int frames)
    {
        for (int i = 0; i < frames && !done(); i++) await Frames(1);
        return done();
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string what, bool ok, string detail)
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what} ({detail})");
    }
}

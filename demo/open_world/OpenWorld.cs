using System;
using System.Collections.Generic;
using System.Linq;
using AreaSound;
using Godot;
using PaperJournal;
using ParkourClasses;
using ParkourMovement;
using Rideables;
using SteamMotorcycles;
using SceneTuning;
using WorldStream;

// The open-world test area: 256 m each way and a castle hill north of it, in 20 streamed cells, all of them placed by hand. A town by a river, a farm, a cliff with a
// rope lift and a camp. A horse, a steam wagon, a steam jeep and somebody who brings them round, a rowboat, a ferry, people by the segment of the story, and a journal to draw in. Not part of the campaign.
public partial class OpenWorld : Node3D
{
    public static readonly Vector3 Site = new(1400f, 0f, 0f);
    public static readonly Vector3 Start = new(96f, 0.1f, 122f);            // looks up the road at the market
    public const string Folder = "res://demo/open_world";
    public const float WaterAt = -0.6f, RiverFrom = 128f, RiverTo = 152f, CliffTop = 26f, CliffFoot = 9f;     // as in tools/open_world/heights.py
    public const string JournalAction = "journal";
    private const int ClearsEvery = 15;                                      // physics frames
    private const float Sight = 900f, Turns = 2.5f;                          // where the fog is closed, m. How long the light takes to change, s

    public static OpenWorld Now { get; private set; }

    public DemoPlayer Player { get; init; }
    public CellStreamer Cells { get; private set; }
    public TownLife Town { get; private set; }
    public CoffeeShop Coffee { get; private set; }
    public Horse Horse { get; private set; }
    public Rowboat Boat { get; private set; }
    public SteamMotorcycle Motorcycle { get; private set; }
    public SteamWagon.Wagon Wagon { get; private set; }
    public SteamJeep.Jeep Jeep { get; private set; }
    public WagonYard Yard { get; private set; }
    public VehicleWorkshop Workshop { get; private set; }
    public PathTransit Ferry { get; private set; }
    public PathTransit Lift { get; private set; }
    public Bench FerryBench { get; private set; }
    public Journal Journal { get; private set; }
    public Camp Camp { get; private set; }

    private Segment _segment;
    private WorldEnvironment _world;
    private DirectionalLight3D _sun;
    private Godot.Environment _was, _air;
    private Transform3D _sunWas;
    private (float Energy, Color Color, float Far) _lightWas;
    private Tween _turning;
    private Forest _forest;
    private IRideable _last;
    private readonly List<OmniLight3D> _lamps = new();
    private readonly StandardMaterial3D _lampGlass = new() { AlbedoColor = new(0.3f, 0.26f, 0.2f), EmissionEnabled = true, Emission = new(1f, 0.72f, 0.36f), EmissionEnergyMultiplier = 0f };
    private Node3D _book;
    private bool _bookWas;
    private int _occluded;

    public static OpenWorld Open(DemoPlayer player)
    {
        player.LeaveYard();
        var world = new OpenWorld { Name = "OpenWorld", Player = player, Position = Site };
        player.GetParent().AddChild(world);
        return world;
    }

    // So many metres above the ground there; over the river, above its banks
    public Vector3 At(float x, float y, float z) => Site + new Vector3(x, Land.Level(x, z) + y, z);
    public Vector3 At(Vector3 at) => At(at.X, at.Y, at.Z);
    public float Floor(Vector3 at) => GlobalPosition.Y + Land.Level(at.X - GlobalPosition.X, at.Z - GlobalPosition.Z);       // global, both
    private static Vector3 On(float x, float y, float z) => new(x, Land.Level(x, z) + y, z);

    // Set by the story and by nothing else. Everything that differs by segment hangs on this
    public Segment Segment
    {
        get => _segment;
        set
        {
            if (_segment == value) return;
            for (var at = _segment; at != value; at = Next(at)) { Player.Familiarity.PassSegment(); Player.PassSegment(); }
            _segment = value;
            Town.Set(value);
            Coffee.Set(value, false);
            Light(false);
            if (value == Segment.Morning) Camp?.NewDay();
        }
    }

    // The night slept through: morning at once, without the light turning slowly
    public void WakeTo(Segment segment)
    {
        Segment = segment;
        Light(true);
    }

    public override void _Ready()
    {
        Now = this;
        Swimming.Waters.Add(River);
        WaterWatch.Ensure(this);
        AddChild(GD.Load<PackedScene>(Folder + "/surround.tscn").Instantiate());
        AddChild(Cells = new CellStreamer { Name = "Cells", Folder = Folder + "/cells", FarFolder = Folder + "/far", Follow = () => Player.GlobalPosition, Hold = Held });
        ReadJoined();
        Cells.Entered += Tune;
        Cells.Leaving += (_, _) => CallDeferred(MethodName.KeepCulling);
        Transit();
        Mounts();
        var map = GD.Load<PackedScene>(Folder + "/town.tscn").Instantiate<Node3D>();
        AddChild(map);
        foreach (var mark in map.FindChildren("*", "Marker3D", true, false).Cast<Marker3D>()) mark.Position = On(mark.Position.X, mark.Position.Y, mark.Position.Z);      // they are put down on a flat map
        foreach (var post in map.FindChildren("Lamp*", "Marker3D", true, false).Cast<Marker3D>()) Lamp(post);
        AddChild(Town = new TownLife { Name = "TownLife", Map = map, Floor = Floor, Around = () => Player.GlobalPosition, Movers = Movers, Fights = Fights, Shunned = () => Player.Filthy });
        AddChild(new TownArea { Name = "TownArea", Position = new(99f, 0f, 81f), Size = new(58f, 38f, 142f) });      // from the church to the tavern, west side to dock
        AddChild(Coffee = new CoffeeShop { Name = "CoffeeShop", World = this });
        AddChild(new SoundArea { Name = "CountrySound", Position = new(128f, 0f, 64f), Size = new(340f, 90f, 468f), Below = 20f, Sounds = () => SoundPlaces.Country(_segment) });
        AddChild(new SoundArea { Name = "TownSound", Position = new(99f, 0f, 81f), Size = new(58f, 38f, 142f), Sounds = () => SoundPlaces.Town(_segment) });
        AddChild(new SoundArea { Name = "CoffeeSound", Position = Coffee.Position, Size = new(7.5f, 7f, 7.5f), Sounds = () => SoundPlaces.CoffeeShop(_segment) });
        AddChild(new SoundSpot { Name = "RiverSound", Noise = SoundPlaces.Water, Loud = -6f, Reach = 34f, Muffles = false, Nearest = ear => { ear -= GlobalPosition; return At(Mathf.Clamp(ear.X, RiverFrom + 2f, RiverTo - 2f), WaterAt, Mathf.Clamp(ear.Z, -40f, 300f)); } });
        Bell(map.GetNode<Marker3D>("Bell"));
        MakeJournal();
        AddChild(Camp = new Camp { Name = "Camp", World = this });
        AddChild(_forest = new Forest { Name = "Forest", Player = Player });
        OnlyHuman(true);

        _world = GetParent().GetNodeOrNull<WorldEnvironment>("WorldEnvironment");
        _sun = GetParent().GetNodeOrNull<DirectionalLight3D>("Sun");
        if (_world != null && _sun != null)
        {
            (_was, _sunWas, _lightWas) = (_world.Environment, _sun.Transform, (_sun.LightEnergy, _sun.LightColor, Player.Camera.Camera.Far));
            _world.Environment = _air = (Godot.Environment)_was.Duplicate();
            (_air.BackgroundMode, _air.AmbientLightSource) = (Godot.Environment.BGMode.Sky, Godot.Environment.AmbientSource.Color);
            (_air.Sky, _air.FogAerialPerspective, _air.FogSunScatter) = (_forest.Sky, 0f, 0.25f);       // warm toward the sun
            (_air.FogEnabled, _air.FogMode, _air.FogDepthBegin, _air.FogDepthEnd, _air.FogDepthCurve, _air.FogDensity, _air.FogSkyAffect) = (true, Godot.Environment.FogModeEnum.Depth, 60f, Sight, 0.9f, 0.9f, 0f);
            Player.Camera.Camera.Far = Sight + 10f;
        }
        Player.GoTo(At(Start), 0f, Player.Motor.Row.Rating);
        Player.Checkpoint(At(Start), 0f);
        Cells.Settle(Player.GlobalPosition);
        _segment = Segment.Market;
        Town.Set(_segment, true);
        Coffee.Set(_segment, true);
        Light(true);
        GC.Collect();           // what loading left, while the screen is still black
        Player.Task = "Open World Test: ask the vehicle dealer south of the smithy for the steam jeep, the steam wagon or the steam motorcycle, or ride the horse, take the ferry east and the rope lift up the cliff. Ring the market bell for the next part of the day";
    }

    // Riding, rowing, sitting and reading are poses of the human body, so that is the one shown here
    private void OnlyHuman(bool on)
    {
        Player.HumanOnly = on;
        Player.Dress();
    }

    // What is small and fixed in a cell is drawn as two meshes of one material, made beforehand (tools/open_world/join_cells.gd).
    // The nodes stay for their bodies and are only hidden
    private readonly Dictionary<string, Mesh> _joined = new();
    private void ReadJoined()
    {
        foreach (string file in ResourceLoader.ListDirectory(Folder + "/joined")) if (file.GetExtension() == "res") _joined[file.GetBaseName()] = GD.Load<Mesh>($"{Folder}/joined/{file}");
    }
    private void Join(Vector2I at, Node3D cell)
    {
        if (!SceneTuner.Enabled || !_joined.TryGetValue($"ground_{at.X}_{at.Y}", out var ground)) return;
        foreach (string path in ground.GetMeta("joins").AsStringArray()) cell.GetNode<Node3D>(path).Visible = false;
        if (ground.GetSurfaceCount() > 0) cell.AddChild(new MeshInstance3D { Name = "JoinedGround", Mesh = ground, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        if (_joined.TryGetValue($"things_{at.X}_{at.Y}", out var things)) cell.AddChild(new MeshInstance3D { Name = "JoinedThings", Mesh = things });
    }

    private void Tune(Vector2I at, Node3D cell)
    {
        Join(at, cell);
        _occluded += SceneTuner.Occlude(cell);
        SceneTuner.HideSmall(cell);
        for (int part = 0; part < 4; part++)
            if ($"{Folder}/shadows/shadow_{at.X}_{at.Y}_{part}.res" is var shadows && ResourceLoader.Exists(shadows))
            {
                SceneTuner.JoinShadows(cell, GD.Load<Mesh>(shadows));
                if (cell.GetNodeOrNull<MeshInstance3D>("JoinedThings") is { } things) things.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;      // theirs are in there too
            }
    }

    // Each cell's occluders switch it off as they go
    private void KeepCulling() { if (IsInsideTree() && _occluded > 0) GetViewport().UseOcclusionCulling = true; }

    // ---------- who and what mustn't lose the ground ----------
    private IEnumerable<Vector3> Held()
    {
        yield return Player.GlobalPosition;
        if (_last is Node3D mount && IsInstanceValid(mount)) yield return mount.GlobalPosition;
        foreach (var home in KeptFoe.Here) if (home.Fighting) { yield return home.GlobalPosition; yield return home.Foe.GlobalPosition; }
        foreach (var other in Combatant.All) if (other != Player.Classes.Self && other.IsAlive && other.Team == Player.Classes.Self.Team && other.Body is { } body && Mine(body.GlobalPosition)) yield return body.GlobalPosition;
    }

    private bool Mine(Vector3 global) { Vector3 at = global - GlobalPosition; return at.X is > -40f and < 300f && at.Z is > -140f and < 300f; }

    private IEnumerable<(Vector3, Vector3, float)> Movers()
    {
        if (Player.Ride is SteamWagon.Wagon car) yield return (car.GlobalPosition, car.Going, (car.Engine.Sounding ? 3.2f : 1.4f) + car.Tuning.Width * 0.5f);      // the whistle clears the road
        else if (Player.Ride == Motorcycle) yield return (Motorcycle.GlobalPosition, Motorcycle.Going, Motorcycle.Engine.Sounding ? 3f : 0.9f);
        else if (Player.Ride is Mount) yield return (Player.GlobalPosition, Player.Ride.Going, 0.75f);
        else if (Player.Ride == null) yield return (Player.GlobalPosition, Player.Velocity, 0.45f);
        if (Workshop?.Bringing is { } brought) yield return (((Node3D)brought).GlobalPosition, brought.Going, 2.4f);
        if (!Horse.Occupied && Horse.Speed > 0.5f) yield return (Horse.GlobalPosition, Horse.Going, 0.75f);
        if (!Motorcycle.Occupied && Motorcycle.Speed > 0.5f) yield return (Motorcycle.GlobalPosition, Motorcycle.Going, 0.75f);
    }

    public IEnumerable<Vector3> Fights()
    {
        foreach (var other in Combatant.All) if (other.Body is ClassEnemy { Brain.Fighting: true } foe && other.IsAlive && Mine(foe.GlobalPosition)) yield return foe.GlobalPosition;
    }

    // ---------- the rides ----------
    private void Mounts()
    {
        AddChild(Horse = new Horse { Name = "Horse", Model = HorseModel.Make(), Shuns = at => { at -= GlobalPosition; return at.Y < WaterAt - 0.5f && at.X is > RiverFrom and < RiverTo; }, Position = On(103f, 0.05f, 146f), Rotation = new(0f, Mathf.Pi * 0.5f, 0f) });
        Horse.CollisionMask |= Combatant.FighterLayer;      // people about town
        AddChild(Boat = new Rowboat { Name = "Rowboat", WaterLevel = WaterAt, Position = new(145.2f, WaterAt, 152f) });
        AddChild(Motorcycle = new SteamMotorcycle { Name = "Motorcycle", Grip = GripAt, Sinks = at => { at -= GlobalPosition; return at.Y < WaterAt - 0.5f && at.X is > RiverFrom and < RiverTo; }, Position = On(92.2f, 0.05f, 117f), Rotation = new(0f, -0.4f, 0f) });
        Motorcycle.CollisionMask |= Combatant.FighterLayer;
        var steel = new MotorcycleModel { Name = "Model", Bike = Motorcycle, Dress = ParkourWeapons.WeaponModels.MadeOf, Trails = () => Player.Smoother.Enabled };
        Motorcycle.Body.AddChild(steel);
        Motorcycle.Threw += Player.FlungOff;
        Motorcycle.Fell += hard => { Player.HitSounds.Play("gate_chain", Motorcycle.GlobalPosition, Mathf.Min(hard - 12f, 2f), 1.3f); if (hard > 3f) Player.Camera.Knock(1f); };
        Player.Mounted += ride => steel.Lit |= ride == Motorcycle;
        Player.Dismounted += ride => steel.Lit &= ride != Motorcycle;
        Offer(Motorcycle, "Steam motorcycle", "Ride", 1f, 2.4f);
        Motorcycle.AddChild(new Interactable { Prompt = () => "Pick up", Act = () => Motorcycle.PickUp(), Enabled = () => Player.Ride == null && Motorcycle.Down && Motorcycle.Speed == 0f, AnchorHeight = 0.7f, Range = 2.6f });
        AddChild(Wagon = new SteamWagon.Wagon { Name = "SteamWagon", Shuns = Horse.Shuns, Position = On(WagonYard.Stand.X, WagonYard.Stand.Y, WagonYard.Stand.Z), Rotation = Vector3.Zero });
        Wagon.People = Combatant.FighterLayer;
        AddChild(Jeep = new SteamJeep.Jeep { Name = "SteamJeep", Shuns = Horse.Shuns, Position = On(VehicleWorkshop.Bay.X, VehicleWorkshop.Bay.Y, VehicleWorkshop.Bay.Z), Rotation = new(0f, Mathf.Pi * 0.5f, 0f) });
        Jeep.People = Combatant.FighterLayer;
        AddChild(Yard = new WagonYard { Name = "WagonYard", Position = new(0f, Land.Level(WagonYard.Stand.X, WagonYard.Stand.Z), 0f), Wagon = Wagon, Jeep = Jeep, Motorcycle = Motorcycle, Player = Player });
        Offer(Wagon, "Steam wagon", "Drive", 1f, 3f);
        Offer(Jeep, "Steam jeep", "Drive", 1.1f, 3f);
        AddChild(Workshop = new VehicleWorkshop { Name = "VehicleWorkshop", World = this });
        Offer(Horse, "Horse", "Ride", 1.6f, 2.6f);
        Offer(Boat, "Rowboat", "Row", 0.7f, 3.2f);
        var takes = new AudioStreamRandomizer { RandomPitch = 1.1f };
        for (int i = 1; i <= 5; i++) takes.AddStream(-1, GD.Load<AudioStream>($"res://addons/parkour_movement/sounds/footsteps/grass_dirt/sprint_grass_dirt_{i:00}.wav"));
        var hoof = new AudioStreamPlayer3D { Stream = takes, PitchScale = 0.62f, UnitSize = 6f, MaxDistance = 45f, MaxPolyphony = 4 };
        Horse.AddChild(hoof);
        Horse.Stepped += gait => { hoof.VolumeDb = gait == "walk" ? -9f : gait == "trot" ? -4f : 0f; hoof.Play(); };
        Player.Mounted += Took;
        Player.Dismounted += _ => Player.Camera.Over = Vector2.Zero;
    }

    private float GripAt(Vector3 at) => Land.Paved(at.X - GlobalPosition.X, at.Z - GlobalPosition.Z) ? 1f : 0.75f;

    private void Took(IRideable ride)
    {
        Player.Camera.Over = (ride as SteamWagon.Wagon)?.ViewOver ?? Vector2.Zero;
        if (ride is Mount or SteamWagon.Wagon) _last = ride;
    }

    private void Offer(IRideable ride, string called, string says, float height, float range)
        => ((Node3D)ride).AddChild(new Interactable { Called = called, Prompt = () => says, Act = () => Player.GetOn(ride), Enabled = () => Player.Ride == null && ride.CanEnter(Player), AnchorHeight = height, Range = range });

    private Path3D Way(string name, params Vector3[] points)
    {
        var way = new Path3D { Name = name, Curve = new Curve3D() };
        foreach (var at in points) way.Curve.AddPoint(at);
        AddChild(way);
        return way;
    }

    private void Transit()
    {
        var wood = GD.Load<Material>(Folder + "/textures/planks.tres");
        var dark = GD.Load<Material>(Folder + "/textures/beam.tres");
        var river = Way("FerryWay", new(131.15f, 0.03f, 96f), new(140f, 0.03f, 96f), new(148.85f, 0.03f, 96f));
        AddChild(Ferry = new PathTransit { Name = "Ferry", Way = river, Stops = [new("West dock", 0f, 7f), new("East dock", 17.7f, 7f)], Deck = new(6f, 0.4f, 7f), Clear = new(6f, 2.2f, 7f), Speed = 1.6f, Eases = 0.6f });
        Ferry.Fit(new(0f, -0.2f, 0f), new(6f, 0.4f, 7f), wood, false);
        foreach (float side in new[] { -1f, 1f })
        {
            Ferry.Fit(new(0f, 0.95f, side * 3.4f), new(6f, 0.1f, 0.1f), dark);
            Ferry.Fit(new(0f, 0.5f, side * 3.4f), new(6f, 0.08f, 0.06f), dark);
            foreach (float along in new[] { -2.9f, 0f, 2.9f }) Ferry.Fit(new(along, 0.5f, side * 3.4f), new(0.14f, 1f, 0.14f), dark);
        }
        Ferry.Fit(new(0f, -0.55f, 0f), new(5f, 0.3f, 6f), dark, false);
        Ferry.AddChild(FerryBench = new Bench { Name = "Bench", Position = new(0f, 0f, 2.7f) });
        Ferry.Fit(new(0f, 0.24f, 2.8f), new(1.8f, 0.48f, 0.5f), wood);
        Offer(FerryBench, "Bench", "Sit", 0.8f, 1.7f);
        // The rope it is drawn along
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(25f, 0.05f, 0.05f), Material = dark }, Position = new(140f, 1.25f, 92.45f) });
        foreach (float x in new[] { 127.4f, 152.6f }) AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.3f, 1.6f, 0.3f), Material = dark }, Position = new(x, 0.8f, 92.45f) });

        var cliff = Way("LiftWay", new(206.4f, CliffFoot + 0.12f, 150f), new(206.4f, CliffTop, 150f));
        AddChild(Lift = new PathTransit { Name = "Lift", Way = cliff, Stops = [new("Foot of the cliff", 0f, 5f), new("Cliff top", CliffTop - CliffFoot - 0.12f, 5f)], Deck = new(3f, 0.12f, 3f), Clear = new(2.9f, 2f, 2.9f), Speed = 1.5f, Eases = 0.8f, Room = 0.35f });
        Lift.Fit(new(0f, -0.06f, 0f), new(3f, 0.12f, 3f), wood, false);
        foreach (float side in new[] { -1f, 1f })
        {
            Lift.Fit(new(0f, 1f, side * 1.42f), new(3f, 0.09f, 0.09f), dark);
            foreach (float along in new[] { -1.42f, 1.42f }) Lift.Fit(new(along, 1.35f, side * 1.42f), new(0.1f, 2.7f, 0.1f), dark);
            Lift.Fit(new(0f, 2.7f, side * 1.42f), new(3f, 0.1f, 0.1f), dark, false);
        }
        Lift.Fit(new(0f, 2.7f, 0f), new(0.12f, 0.12f, 2.9f), dark, false);
        // Boards from the lift to the edge
        var landing = new StaticBody3D { Name = "Landing", Position = new(209.6f, CliffTop - 0.07f, 150f) };
        AddChild(landing);
        landing.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(3.2f, 0.16f, 3.4f) } });
        landing.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(3.2f, 0.16f, 3.4f), Material = wood } });
        // The rope over a beam that stands out from the top
        var rope = new MeshInstance3D { Mesh = new BoxMesh { Material = dark }, Name = "Rope" };
        Lift.AddChild(rope);
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(5.5f, 0.3f, 0.3f), Material = dark }, Position = new(207.6f, CliffTop + 4.4f, 150f) });
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.35f, 4.4f, 0.35f), Material = dark }, Position = new(210.1f, CliffTop + 2.2f, 148.2f) });
        _hoist = () => { float up = CliffTop + 4.3f - (Lift.GlobalPosition.Y + 2.7f - GlobalPosition.Y); (rope.Position, ((BoxMesh)rope.Mesh).Size) = (new(0f, 2.7f + up * 0.5f, 0f), new(0.05f, up, 0.05f)); };
        foreach (var ride in new[] { Ferry, Lift }) ride.Left += _ => Player.HitSounds.Play("gate_chain", ride.GlobalPosition, -10f, 0.8f);
    }
    private Action _hoist;

    // ---------- the segment ----------
    private void Bell(Marker3D at)
    {
        at.AddChild(new Interactable { Called = "Market bell", Prompt = () => $"Ring the bell: {Next(Segment).ToString().ToLower()}", Act = () => { Player.HitSounds.Play("ring", at.GlobalPosition, 0f, 0.45f); Segment = Next(Segment); }, AnchorHeight = 1.4f });
    }
    public static Segment Next(Segment now) => (Segment)(((int)now + 1) % 4);

    private void Lamp(Marker3D at)
    {
        var light = new OmniLight3D { OmniRange = 11f, LightColor = new(1f, 0.72f, 0.4f), LightEnergy = 0f, Position = Vector3.Up * 2.9f, ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 60f };
        at.AddChild(light);
        at.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.26f, 0.34f, 0.26f), Material = _lampGlass }, Position = Vector3.Up * 2.9f });
        at.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.12f, 2.75f, 0.12f), Material = GD.Load<Material>(Folder + "/textures/beam.tres") }, Position = Vector3.Up * 1.37f });
        _lamps.Add(light);
    }

    public const float NightAmbient = 0.18f, Moonlight = 0.1f;      // were 0.5 and 0.18: bright enough to do without a torch

    private void Light(bool atOnce)
    {
        if (_air == null) return;
        // The colour of the sky and the far fog, the light all round, the sun and where it stands
        var (sky, around, ambient, sun, energy, height, side, lamps) = _segment switch
        {
            Segment.Morning => (new Color(0.78f, 0.79f, 0.78f), new Color(0.66f, 0.72f, 0.8f), 0.6f, new Color(1f, 0.88f, 0.7f), 0.95f, -26f, 95f, 0f),
            Segment.Market => (new Color(0.66f, 0.79f, 0.92f), new Color(0.72f, 0.78f, 0.86f), 0.65f, new Color(1f, 0.96f, 0.88f), 1.25f, -56f, 35f, 0f),
            Segment.Dusk => (new Color(0.8f, 0.62f, 0.56f), new Color(0.5f, 0.5f, 0.66f), 0.5f, new Color(1f, 0.62f, 0.36f), 0.9f, -14f, -75f, 1.3f),
            _ => (new Color(0.03f, 0.04f, 0.08f), new Color(0.32f, 0.4f, 0.62f), NightAmbient, new Color(0.6f, 0.7f, 1f), Moonlight, -48f, -30f, 2.4f),
        };
        _turning?.Kill();
        float takes = atOnce ? 0.001f : Turns;
        foreach (var car in new[] { Wagon, Jeep }) if (car != null) car.Model.Lamps = lamps;
        Workshop?.Lit(lamps);
        _turning = CreateTween().SetParallel();
        _forest.Light(_segment, sky, sun, -Basis.FromEuler(new(Mathf.DegToRad(height), Mathf.DegToRad(side), 0f)).Z, _turning, takes);
        _turning.TweenProperty(_air, "fog_light_color", sky, takes);
        _turning.TweenProperty(_air, "ambient_light_color", around, takes);
        _turning.TweenProperty(_air, "ambient_light_energy", ambient, takes);
        _turning.TweenProperty(_sun, "light_color", sun, takes);
        _turning.TweenProperty(_sun, "light_energy", energy, takes);
        _turning.TweenProperty(_sun, "quaternion", Quaternion.FromEuler(new(Mathf.DegToRad(height), Mathf.DegToRad(side), 0f)), takes);
        _turning.TweenProperty(_lampGlass, "emission_energy_multiplier", lamps, takes);
        foreach (var lamp in _lamps) _turning.TweenProperty(lamp, "light_energy", lamps, takes);
    }

    // ---------- the journal ----------
    private void MakeJournal()
    {
        PadLayout.Register(JournalAction, JoyButton.LeftShoulder, key: Key.U, use: ButtonUse.Plain);
        AddChild(Journal = new Journal { Name = "Journal" });
        Journal.Opened += () => Player.HitSounds.Play("card_hand", Player.GlobalPosition + Vector3.Up, -8f, 1f);
        Journal.Turned += () => Player.HitSounds.Play("card_hand", Player.GlobalPosition + Vector3.Up, -8f, 1.1f);
        Journal.Closed += () => { Player.Reading = _book.Visible = false; };
        // In the hands, open at the middle
        Player.AddChild(_book = new Node3D { Name = "JournalInHand", Visible = false, Position = new(0.02f, 1.13f, -0.36f), RotationDegrees = new(-38f, 0f, 0f) });
        void Leaf(float x, float tilt, Vector3 size, Color color, float up) => _book.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.9f } }, Position = new(x, up, 0f), Rotation = new(0f, 0f, tilt) });
        foreach (float side in new[] { -1f, 1f }) { Leaf(side * 0.095f, side * 0.14f, new(0.2f, 0.012f, 0.27f), new(0.22f, 0.13f, 0.08f), 0f); Leaf(side * 0.092f, side * 0.14f, new(0.18f, 0.016f, 0.25f), new(0.87f, 0.81f, 0.67f), 0.013f); }
    }

    public bool OpenJournal()
    {
        if (Journal.IsOpen || GetTree().Paused) return false;
        Player.Reading = true;
        if (!Player.Reading) { Player.Flash("Not while moving or fighting"); return false; }
        Journal.Open();
        _book.Visible = true;
        return true;
    }

    // Also with a page in front of the eyes one gets wet, hurt or thrown off
    public override void _PhysicsProcess(double delta)
    {
        _hoist?.Invoke();
        // Shut before whatever the graphics page's view distance cuts off
        float closes = SceneTuning.GraphicsSettings.Within(Sight);
        if (_air != null && !Mathf.IsEqualApprox(_air.FogDepthEnd, closes)) (_air.FogDepthBegin, _air.FogDepthEnd, _air.FogDensity) = (Mathf.Min(60f, closes * 0.3f), closes, closes < Sight ? 1f : 0.9f);
        // Night is dark outside the town's lamps: a torch, or the walls
        if (IsInstanceValid(Player)) Player.Darkness = _segment == Segment.Night && !TownArea.Holds(Player.GlobalPosition) ? 1f : 0f;
        // Left to itself .NET clears up about once a minute and stops the game for a quarter to half a second. Little and often is not seen
        if (Engine.GetPhysicsFrames() % ClearsEvery == 0) GC.Collect(0);
        if (Journal.IsOpen && !Player.Reading) Journal.Close();
        bool ask = Input.IsActionPressed(ButtonMap.Id(JournalAction));
        if (ask && !_bookWas && !(Player.InTown && Input.IsActionPressed(ButtonMap.Id(DemoPlayer.TownTool)))) { if (Journal.IsOpen) { if (Input.IsPhysicalKeyPressed(Key.U)) Journal.Close(); } else OpenJournal(); }
        _bookWas = ask;
        Vector3 at = Player.GlobalPosition - GlobalPosition;
        if (at.Y < -12f && Mine(Player.GlobalPosition)) Player.Respawn();
    }

    private Swimming.WaterSample? River(Vector3 point)
    {
        Vector3 at = point - GlobalPosition;
        if (at.X is <= RiverFrom or >= RiverTo || at.Y > WaterAt - 0.1f || !Mine(point)) return null;
        return new(GlobalPosition.Y + WaterAt, Mathf.Lerp(0.9f, 0.55f, Mathf.Min((WaterAt - at.Y) / BuildingModule.BuildingLiquids.Wade, 1f)), Vector3.Zero);
    }

    public override void _ExitTree()
    {
        if (Now == this) Now = null;
        Swimming.Waters.Remove(River);
        if (_world != null && IsInstanceValid(_world) && _was != null)
        {
            _world.Environment = _was;
            (_sun.Transform, _sun.LightEnergy, _sun.LightColor) = (_sunWas, _lightWas.Energy, _lightWas.Color);
        }
        if (!IsInstanceValid(Player)) return;
        OnlyHuman(false);
        Player.Darkness = 0f;
        Player.Mounted -= Took;
        Player.Camera.Over = Vector2.Zero;
        _book?.QueueFree();
        Player.ThrowOff();
        Player.Camera.Camera.Far = _lightWas.Far > 0f ? _lightWas.Far : Player.Camera.Camera.Far;
        if (Player.Task.StartsWith("Open World Test")) Player.Task = "";
    }
}

using System.Collections.Generic;
using System.Linq;
using Godot;
using SteamGarage;

// Where the steam wagon stands by the smithy: a heap of coal, a butt of water, a bench to work on it at, and a post to have it brought back
// from wherever it was left. The jeep and the motorcycle are served here too. Getting one of them here is the dealer's work: VehicleWorkshop.
public partial class WagonYard : Node3D
{
    public static readonly Vector3 Stand = new(100.2f, 0.05f, 157f);
    private const float CoalRate = 8f, WaterRate = 30f, Reach = 8f;      // kg/s, and how near the wagon must be

    public SteamWagon.Wagon Wagon { get; init; }
    public SteamJeep.Jeep Jeep { get; init; }
    public SteamMotorcycles.SteamMotorcycle Motorcycle { get; init; }
    public DemoPlayer Player { get; init; }
    public Garage Garage { get; private set; }
    public WagonCondition Condition { get; private set; }
    public SteamJeep.JeepCondition JeepCondition { get; private set; }

    private IEnumerable<(SteamWagon.Wagon Car, WagonCondition Parts, string Name)> Cars => [(Wagon, Condition, "wagon"), (Jeep, JeepCondition, "jeep")];
    private static bool Near(Node3D car, Node3D to) => car.GlobalPosition.DistanceTo(to.GlobalPosition) < Reach;
    private (SteamWagon.Wagon Car, WagonCondition Parts, string Name) OnBench(Node3D bench)
        => Cars.Where(c => !c.Car.Occupied && !c.Car.Fallen && c.Car.Parked && Near(c.Car, bench)).OrderBy(c => c.Car.GlobalPosition.DistanceSquaredTo(bench.GlobalPosition)).FirstOrDefault();

    // Whatever stands near and has room for more: the emptiest of them
    private SteamPower.Boiler Wants(Node3D at, System.Func<SteamPower.Boiler, float> full)
    {
        if (Garage.IsOpen) return null;
        SteamPower.Boiler wants = null;
        void Ask(bool free, Node3D who, SteamPower.Boiler boiler) { if (free && Near(who, at) && (wants == null || full(boiler) < full(wants))) wants = boiler; }
        Ask(!Wagon.Occupied, Wagon, Wagon.Boiler);
        Ask(!Jeep.Occupied, Jeep, Jeep.Boiler);
        Ask(!Motorcycle.Occupied, Motorcycle, Motorcycle.Engine.Boiler);
        return wants != null && full(wants) < 0.995f ? wants : null;
    }

    public override void _Ready()
    {
        var beam = GD.Load<Material>(OpenWorld.Folder + "/textures/beam.tres");
        var coal = new StandardMaterial3D { AlbedoColor = new(0.05f, 0.05f, 0.06f), Roughness = 0.7f };
        var water = new StandardMaterial3D { AlbedoColor = new(0.16f, 0.3f, 0.36f), Roughness = 0.1f };

        var heap = Solid(new(103.6f, 0f, 159.6f), new Vector3(1.6f, 0.7f, 1.6f));
        Show(heap, new CylinderMesh { TopRadius = 0.25f, BottomRadius = 1f, Height = 0.75f, RadialSegments = 7, Rings = 1, Material = coal }, Vector3.Up * 0.37f);
        foreach (float side in new[] { -1f, 1f }) Show(heap, new BoxMesh { Size = new(0.12f, 0.6f, 2f), Material = beam }, new(side * 1f, 0.3f, 0f));
        Load(heap, "Hold: load coal", (boiler, dt) => boiler.TakeCoal(CoalRate * dt), boiler => boiler.BunkerLevel);

        var butt = Solid(new(103.6f, 0f, 155.4f), new Vector3(1.1f, 1f, 1.1f));
        Show(butt, new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.52f, Height = 1f, RadialSegments = 12, Material = beam }, Vector3.Up * 0.5f);
        Show(butt, new CylinderMesh { TopRadius = 0.54f, BottomRadius = 0.54f, Height = 0.02f, RadialSegments = 12, Material = water }, Vector3.Up * 1.0f);
        Load(butt, "Hold: fill the tank", (boiler, dt) => boiler.TakeWater(WaterRate * dt), boiler => boiler.TankLevel);

        var bench = Solid(new(103.6f, 0f, 157.25f), new Vector3(0.7f, 0.85f, 1.3f));
        Show(bench, new BoxMesh { Size = new(0.75f, 0.1f, 1.4f), Material = beam }, Vector3.Up * 0.8f);
        foreach (float x in new[] { -0.28f, 0.28f }) foreach (float z in new[] { -0.55f, 0.55f }) Show(bench, new BoxMesh { Size = new(0.1f, 0.76f, 0.1f), Material = beam }, new(x, 0.38f, z));
        var iron = new StandardMaterial3D { AlbedoColor = new(0.3f, 0.31f, 0.33f), Roughness = 0.5f };
        Show(bench, new BoxMesh { Size = new(0.05f, 0.025f, 0.42f), Material = iron }, new(-0.1f, 0.865f, 0.2f));
        Show(bench, new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.05f, RadialSegments = 10, Material = iron }, new(0.12f, 0.875f, -0.3f));
        bench.AddChild(new Interactable { Prompt = () => $"Work on the {OnBench(bench).Name}", Act = () => WorkOn(OnBench(bench).Car), Range = 2.6f, Enabled = () => !Garage.IsOpen && OnBench(bench).Car != null });
        Wagon.AddChild(Condition = new WagonCondition { Name = "Condition" });
        Jeep.AddChild(JeepCondition = new SteamJeep.JeepCondition { Name = "Condition" });
        foreach (var (car, parts, _) in Cars) parts.Broke += id => { if (Player.Ride == car) Player.Flash($"Broken: {parts.Names([id])}"); };
        AddChild(Garage = new Garage { Name = "Garage" });
        Garage.Closed += () => { Player.Reading = false; Player.Rotation = _faced; };
        Garage.Bolted += () => Player.HitSounds.Play("clang", Garage.Wagon.GlobalPosition, -24f, 1.9f);
        Garage.Worked += (_, on) => Player.HitSounds.Play("clang", Garage.Wagon.GlobalPosition, -14f, on ? 1f : 0.8f);
        Player.Mounted += Boarded;

        var post = Solid(new(103.6f, 0f, 152.6f), new Vector3(0.2f, 1.6f, 0.2f));
        Show(post, new BoxMesh { Size = new(0.14f, 1.7f, 0.14f), Material = beam }, Vector3.Up * 0.85f);
        Show(post, new BoxMesh { Size = new(0.9f, 0.34f, 0.06f), Material = beam }, new(0f, 1.5f, 0.1f));
        post.AddChild(new Interactable { Prompt = () => "Fetch the wagon", Act = Fetch, Enabled = () => !Wagon.Occupied && !Near(Wagon, post) });

        // On the vehicles themselves. The wagon's fire is in its nose, the jeep's in its back
        foreach (var (car, _, _) in Cars)
        {
            car.AddChild(new Interactable { Prompt = () => "Light the fire", Act = () => Light(car.Boiler), Enabled = () => !car.Occupied && !car.Fallen && !car.Boiler.Lit, AnchorHeight = 1.2f, Range = 3f, Position = new(0f, 0f, car == Jeep ? 2.2f : -2.6f) });
            car.AddChild(new Interactable { Prompt = () => "Heave it upright", Act = car.SetUpright, Enabled = () => !car.Occupied && car.Fallen && car.LinearVelocity.Length() < 1f, AnchorHeight = 0f, Range = 4.5f });
            car.Bumped += (lost, at) => Player.HitSounds.Play("clang", car.ToGlobal(at), Mathf.Min(-14f + lost * 3f, 2f), car == Jeep ? 0.75f : 0.55f);
        }
        Jeep.AddChild(new Interactable { Prompt = () => Jeep.Hooked ? "Unhook the winch" : "Hook the winch ahead", Act = Winch, Enabled = () => !Jeep.Occupied && !Jeep.Fallen && Jeep.Winds > 0.02f && Mathf.Abs(Jeep.RoadSpeed) < 0.3f, AnchorHeight = 0.9f, Range = 1.9f, Position = new(0f, 0f, -2.9f) });
        Jeep.Hooks += on => Player.HitSounds.Play("gate_chain", Jeep.ToGlobal(SteamJeep.Jeep.WinchAt), -12f, on ? 1.4f : 1.1f);
        Motorcycle.AddChild(new Interactable { Prompt = () => "Light the fire", Act = () => Light(Motorcycle.Engine.Boiler), Enabled = () => !Motorcycle.Occupied && !Motorcycle.Down && !Motorcycle.Engine.Boiler.Lit, AnchorHeight = 0.5f, Range = 2.4f, Position = new(0f, 0f, -0.9f) });
    }

    private Vector3 _faced;
    public bool WorkOn(SteamWagon.Wagon car = null)
    {
        _faced = Player.Rotation;
        Player.Reading = true;
        if (Player.Reading && Garage.Open(car ?? Wagon)) return true;
        Player.Flash("Not while moving or fighting");
        Player.Reading = false;
        return false;
    }

    // Hurt, thrown or carried off: the work is dropped
    public override void _PhysicsProcess(double delta) { if (Garage.IsOpen && !Player.Reading) Garage.Close(true); }
    public override void _ExitTree() => Player.Mounted -= Boarded;

    private void Boarded(Rideables.IRideable ride) { foreach (var (car, parts, _) in Cars) if (ride == car && parts.WhyNoSteam is { Count: > 0 } why) Player.Flash($"It won't go. See to: {parts.Names(why)}"); }

    private void Winch()
    {
        if (Jeep.Hooked) Jeep.Unhook();
        else Player.Flash(Jeep.Hook() ? "Hooked. Get in and drive forward: it winds itself in" : $"Nothing ahead within {Jeep.RopeLong:0} m to hook it to");
    }

    private void Fetch() => Wagon.PutAt(GlobalPosition + Stand, 0f);

    private void Light(SteamPower.Boiler boiler) { var parts = Cars.FirstOrDefault(c => c.Car.Boiler == boiler).Parts; if (parts is { HoldsFire: false }) Player.Flash($"It can't be lit. See to: {parts.Names(parts.WhyNoSteam)}"); else if (!boiler.Light()) Player.Flash(boiler.Bunker <= 0f ? "No coal: load some first" : "No water: fill the tank first"); }

    private StaticBody3D Solid(Vector3 at, Vector3 size)
    {
        var body = new StaticBody3D { Position = at };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = Vector3.Up * size.Y * 0.5f });
        AddChild(body);
        return body;
    }

    private static void Show(Node3D under, Mesh mesh, Vector3 at) => under.AddChild(new MeshInstance3D { Mesh = mesh, Position = at });

    private void Load(Node3D at, string says, System.Action<SteamPower.Boiler, float> gives, System.Func<SteamPower.Boiler, float> full) => at.AddChild(new Interactable
    {
        Prompt = () => says, Held = dt => { if (Wants(at, full) is { } boiler) gives(boiler, dt); }, Range = 2.6f, Enabled = () => Wants(at, full) != null, StateText = () => Wants(at, full) is { } boiler ? $"{full(boiler) * 100f:0}%" : "",
    });
}

using Godot;
using SteamGarage;

// Where the steam wagon stands by the smithy: a heap of coal, a butt of water, a bench to work on it at, and a post to have it brought back
// from wherever it was left.
public partial class WagonYard : Node3D
{
    public static readonly Vector3 Stand = new(100.2f, 0.05f, 157f);
    private const float CoalRate = 8f, WaterRate = 30f, Reach = 8f;      // kg/s, and how near the wagon must be

    public SteamWagon.Wagon Wagon { get; init; }
    public SteamMotorcycles.SteamMotorcycle Motorcycle { get; init; }
    public DemoPlayer Player { get; init; }
    public Garage Garage { get; private set; }
    public WagonCondition Condition { get; private set; }

    private bool Near(Node3D to) => Wagon.GlobalPosition.DistanceTo(to.GlobalPosition) < Reach;

    // Whatever stands near and has room for more: the emptier of the two
    private SteamPower.Boiler Wants(Node3D at, System.Func<SteamPower.Boiler, float> full)
    {
        if (Garage.IsOpen) return null;
        SteamPower.Boiler wants = !Wagon.Occupied && Near(at) ? Wagon.Boiler : null;
        if (!Motorcycle.Occupied && Motorcycle.GlobalPosition.DistanceTo(at.GlobalPosition) < Reach && (wants == null || full(Motorcycle.Engine.Boiler) < full(wants))) wants = Motorcycle.Engine.Boiler;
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
        bench.AddChild(new Interactable { Prompt = () => "Work on the wagon", Act = () => WorkOn(), Range = 2.6f, Enabled = () => !Garage.IsOpen && !Wagon.Occupied && !Wagon.Fallen && Wagon.Parked && Near(bench) });
        Wagon.AddChild(Condition = new WagonCondition { Name = "Condition" });
        Condition.Broke += id => { if (Player.Ride == Wagon) Player.Flash($"Broken: {Garage.Names([id])}"); };
        AddChild(Garage = new Garage { Name = "Garage" });
        Garage.Closed += () => { Player.Reading = false; Player.Rotation = _faced; };
        Garage.Bolted += () => Player.HitSounds.Play("clang", Wagon.GlobalPosition, -24f, 1.9f);
        Garage.Worked += (_, on) => Player.HitSounds.Play("clang", Wagon.GlobalPosition, -14f, on ? 1f : 0.8f);
        Player.Mounted += Boarded;

        var post = Solid(new(103.6f, 0f, 152.6f), new Vector3(0.2f, 1.6f, 0.2f));
        Show(post, new BoxMesh { Size = new(0.14f, 1.7f, 0.14f), Material = beam }, Vector3.Up * 0.85f);
        Show(post, new BoxMesh { Size = new(0.9f, 0.34f, 0.06f), Material = beam }, new(0f, 1.5f, 0.1f));
        post.AddChild(new Interactable { Prompt = () => "Fetch the wagon", Act = Fetch, Enabled = () => !Wagon.Occupied && !Near(post) });

        // On the wagon itself
        Wagon.AddChild(new Interactable { Prompt = () => "Light the fire", Act = () => Light(Wagon.Boiler), Enabled = () => !Wagon.Occupied && !Wagon.Fallen && !Wagon.Boiler.Lit, AnchorHeight = 1.2f, Range = 3f, Position = new(0f, 0f, -2.6f) });
        Wagon.AddChild(new Interactable { Prompt = () => "Heave it upright", Act = Wagon.SetUpright, Enabled = () => !Wagon.Occupied && Wagon.Fallen && Wagon.LinearVelocity.Length() < 1f, AnchorHeight = 0f, Range = 4.5f });
        Motorcycle.AddChild(new Interactable { Prompt = () => "Light the fire", Act = () => Light(Motorcycle.Engine.Boiler), Enabled = () => !Motorcycle.Occupied && !Motorcycle.Down && !Motorcycle.Engine.Boiler.Lit, AnchorHeight = 0.5f, Range = 2.4f, Position = new(0f, 0f, -0.9f) });
        Wagon.Bumped += (lost, at) => Player.HitSounds.Play("clang", Wagon.ToGlobal(at), Mathf.Min(-14f + lost * 3f, 2f), 0.55f);
    }

    private Vector3 _faced;
    public bool WorkOn()
    {
        _faced = Player.Rotation;
        Player.Reading = true;
        if (Player.Reading && Garage.Open(Wagon)) return true;
        Player.Flash("Not while moving or fighting");
        Player.Reading = false;
        return false;
    }

    // Hurt, thrown or carried off: the work is dropped
    public override void _PhysicsProcess(double delta) { if (Garage.IsOpen && !Player.Reading) Garage.Close(true); }
    public override void _ExitTree() => Player.Mounted -= Boarded;

    private void Boarded(Rideables.IRideable ride) { if (ride == Wagon && Condition.WhyNoSteam is { Count: > 0 } why) Player.Flash($"It won't go. See to: {Garage.Names(why)}"); }

    private void Fetch() => Wagon.PutAt(GlobalPosition + Stand, 0f);

    private void Light(SteamPower.Boiler boiler) { if (boiler == Wagon.Boiler && !Condition.HoldsFire) Player.Flash($"It can't be lit. See to: {Garage.Names(Condition.WhyNoSteam)}"); else if (!boiler.Light()) Player.Flash(boiler.Bunker <= 0f ? "No coal: load some first" : "No water: fill the tank first"); }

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

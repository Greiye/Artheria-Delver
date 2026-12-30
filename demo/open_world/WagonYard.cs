using Godot;

// Where the steam wagon stands by the smithy: a heap of coal, a butt of water, and a post to have it brought back from wherever it was left.
public partial class WagonYard : Node3D
{
    public static readonly Vector3 Stand = new(100.2f, 0.05f, 157f);
    private const float CoalRate = 8f, WaterRate = 30f, Reach = 8f;      // kg/s, and how near the wagon must be

    public SteamWagon.Wagon Wagon { get; init; }
    public DemoPlayer Player { get; init; }

    private bool Near(Node3D to) => Wagon.GlobalPosition.DistanceTo(to.GlobalPosition) < Reach;

    public override void _Ready()
    {
        var beam = GD.Load<Material>(OpenWorld.Folder + "/textures/beam.tres");
        var coal = new StandardMaterial3D { AlbedoColor = new(0.05f, 0.05f, 0.06f), Roughness = 0.7f };
        var water = new StandardMaterial3D { AlbedoColor = new(0.16f, 0.3f, 0.36f), Roughness = 0.1f };

        var heap = Solid(new(103.6f, 0f, 159.6f), new Vector3(1.6f, 0.7f, 1.6f));
        Show(heap, new CylinderMesh { TopRadius = 0.25f, BottomRadius = 1f, Height = 0.75f, RadialSegments = 7, Rings = 1, Material = coal }, Vector3.Up * 0.37f);
        foreach (float side in new[] { -1f, 1f }) Show(heap, new BoxMesh { Size = new(0.12f, 0.6f, 2f), Material = beam }, new(side * 1f, 0.3f, 0f));
        Load(heap, "Hold: load coal", dt => Wagon.Boiler.TakeCoal(CoalRate * dt), () => Wagon.Boiler.BunkerLevel);

        var butt = Solid(new(103.6f, 0f, 155.4f), new Vector3(1.1f, 1f, 1.1f));
        Show(butt, new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.52f, Height = 1f, RadialSegments = 12, Material = beam }, Vector3.Up * 0.5f);
        Show(butt, new CylinderMesh { TopRadius = 0.54f, BottomRadius = 0.54f, Height = 0.02f, RadialSegments = 12, Material = water }, Vector3.Up * 1.0f);
        Load(butt, "Hold: fill the tank", dt => Wagon.Boiler.TakeWater(WaterRate * dt), () => Wagon.Boiler.TankLevel);

        var post = Solid(new(103.6f, 0f, 152.6f), new Vector3(0.2f, 1.6f, 0.2f));
        Show(post, new BoxMesh { Size = new(0.14f, 1.7f, 0.14f), Material = beam }, Vector3.Up * 0.85f);
        Show(post, new BoxMesh { Size = new(0.9f, 0.34f, 0.06f), Material = beam }, new(0f, 1.5f, 0.1f));
        post.AddChild(new Interactable { Prompt = () => "Fetch the wagon", Act = Fetch, Enabled = () => !Wagon.Occupied && !Near(post) });

        // On the wagon itself
        Wagon.AddChild(new Interactable { Prompt = () => "Light the fire", Act = Light, Enabled = () => !Wagon.Occupied && !Wagon.Fallen && !Wagon.Boiler.Lit, AnchorHeight = 1.2f, Range = 3f, Position = new(0f, 0f, -2.6f) });
        Wagon.AddChild(new Interactable { Prompt = () => "Heave it upright", Act = Wagon.SetUpright, Enabled = () => !Wagon.Occupied && Wagon.Fallen && Wagon.LinearVelocity.Length() < 1f, AnchorHeight = 0f, Range = 4.5f });
        Wagon.Bumped += (lost, at) => Player.HitSounds.Play("clang", Wagon.ToGlobal(at), Mathf.Min(-14f + lost * 3f, 2f), 0.55f);
    }

    private void Fetch() => Wagon.PutAt(GlobalPosition + Stand, 0f);

    private void Light() { if (!Wagon.Boiler.Light()) Player.Flash(Wagon.Boiler.Bunker <= 0f ? "No coal: load some first" : "No water: fill the tank first"); }

    private StaticBody3D Solid(Vector3 at, Vector3 size)
    {
        var body = new StaticBody3D { Position = at };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = Vector3.Up * size.Y * 0.5f });
        AddChild(body);
        return body;
    }

    private static void Show(Node3D under, Mesh mesh, Vector3 at) => under.AddChild(new MeshInstance3D { Mesh = mesh, Position = at });

    private void Load(Node3D at, string says, System.Action<float> gives, System.Func<float> full) => at.AddChild(new Interactable
    {
        Prompt = () => says, Held = gives, Range = 2.6f, Enabled = () => !Wagon.Occupied && Near(at) && full() < 0.995f, StateText = () => Near(at) && full() < 0.995f ? $"{full() * 100f:0}%" : "",
    });
}

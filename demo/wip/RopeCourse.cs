using Godot;

// Where the Grapple Line and the Climbing Gloves are tried: a street between tall buildings with a side street to turn into, a square
// of towers to be pulled up, and a plain wall with nothing on it to hold. Greybox, work in progress.
public partial class RopeCourse : Node3D
{
    // South of the WIP bay, whose slab ends at z = 96
    public static readonly Vector3 Origin = new(-24f, 0f, 130f);
    public const float Street = 14f, CrossAt = 50f, CrossWide = 12f, StartHigh = 9f, End = 124f;
    public static readonly Vector3 SwingStation = Origin + new Vector3(0f, StartHigh + 0.1f, -4f);
    public static readonly Vector3 PullStation = Origin + new Vector3(0f, 0.1f, End - 28f);
    public static readonly Vector3 WallStation = Origin + new Vector3(-Street * 0.5f + 1.2f, 0.1f, 20f);

    private static readonly Color Stone = new(0.55f, 0.53f, 0.5f), Brick = new(0.5f, 0.33f, 0.28f), Slate = new(0.33f, 0.37f, 0.44f), Ground = new(0.24f, 0.25f, 0.27f), Edge = new(0.85f, 0.7f, 0.3f);

    public static TestStations.Station[] Stations() =>
    [
        new("Rope course: swing", "Run off the roof, then hold {rope_swing} in the air. Let go on the way up: early to go far, late to go high. Hold on and it goes from line to line. " +
            "At the side street push hard to one side to whip round the corner", 12, SwingStation, Mathf.Pi),
        new("Rope course: pull", "Look at the top of a tower: a ring shows where you would land. {rope_pull} pulls you there. {jump} just as you land launches you off it", 12, PullStation, Mathf.Pi),
        new("Rope course: plain wall", "Climbing Gloves on: {jump} at the wall, or jump into it, then climb any way you like, corners too. {slide} lets go", 12, WallStation, Mathf.Pi / 2f),
    ];

    public static bool Has(Vector3 station) => station == SwingStation || station == PullStation || station == WallStation;

    public override void _Ready()
    {
        Position = Origin;
        float half = Street * 0.5f;
        Box(new(0f, -0.5f, 55f), new(110f, 1f, 150f), Ground);
        Box(new(0f, StartHigh * 0.5f, -6f), new(Street, StartHigh, 12f), Stone);
        // Both sides of the street, in blocks of different height, with the side street through them
        float[] west = { 24f, 19f }, east = { 20f, 26f };
        for (int i = 0; i < 2; i++)
        {
            float from = i == 0 ? -12f : CrossAt + CrossWide, to = i == 0 ? CrossAt : End - 34f, long_ = to - from, middle = (from + to) * 0.5f;
            Box(new(-half - 9f, west[i] * 0.5f, middle), new(18f, west[i], long_), i == 0 ? Brick : Slate);
            Box(new(half + 9f, east[i] * 0.5f, middle), new(18f, east[i], long_), i == 0 ? Slate : Brick);
        }
        // The side street goes on past the first blocks
        foreach (float side in new[] { -1f, 1f })
        {
            Box(new(side * (half + 32f), 11f, CrossAt - 12f), new(24f, 22f, 24f), Stone);
            Box(new(side * (half + 32f), 11f, CrossAt + CrossWide + 12f), new(24f, 22f, 24f), Brick);
        }
        // The square: towers to be pulled up, each with a pale rim
        foreach (var (x, z, high) in new[] { (-9f, 104f, 4f), (3f, 111f, 7f), (-6f, 121f, 11f), (14f, 119f, 15f) })
        {
            Box(new(x, high * 0.5f, z), new(5f, high, 5f), Stone);
            Box(new(x, high - 0.1f, z), new(5.1f, 0.22f, 5.1f), Edge);
        }
    }

    private void Box(Vector3 at, Vector3 size, Color color)
    {
        var body = new StaticBody3D { Position = at };
        body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = DeltaTextures.Paint(color) } });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
    }
}

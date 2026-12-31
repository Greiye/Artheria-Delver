using System.Linq;
using Godot;

// A tent to travel with. Floor is width and depth in metres, the door is on the +Z side. Gable tents have a ridge from door to back,
// the pavilion a point in the middle.
public sealed record TentKind(string Id, string Name, Vector2 Floor, float Wall, float Top, float Door, bool Pavilion, Color Canvas, Color Trim)
{
    public string BedName { get; init; } = "bed";
    public Vector3 BedAt { get; init; }                     // the middle of the bed on the floor, its head toward the back
    public Vector2 BedSize { get; init; } = new(1.32f, 1.54f);

    public static readonly TentKind Small = new("tent_small", "Small tent", new(2f, 2.5f), 1.35f, 2.3f, 0.95f, false, new(1.15f, 1.02f, 0.78f), new(0.62f, 0.4f, 0.26f))
        { BedName = "bedroll", BedAt = new(-0.6f, 0f, -0.3f), BedSize = new(0.7f, 1.8f) };
    public static readonly TentKind Traveller = new("tent_traveller", "Traveller's tent", new(3f, 4f), 1.6f, 2.8f, 1.2f, false, new(0.62f, 0.75f, 0.5f), new(1f, 0.85f, 0.5f))
        { BedAt = new(-0.75f, 0f, -1.1f) };
    public static readonly TentKind Great = new("tent_pavilion", "Pavilion", new(5f, 6f), 2.2f, 4.2f, 1.7f, true, new(1.25f, 1.15f, 0.95f), new(1.2f, 0.36f, 0.3f))
        { BedAt = new(-1.5f, 0f, -2f) };

    public static readonly TentKind[] All = [Small, Traveller, Great];
    public static TentKind Named(string id) => All.FirstOrDefault(t => t.Id == id);

    // How high the canvas of the front and back stands, this far from the middle
    public float HeightAt(float x) => Pavilion ? Wall : Wall + (Top - Wall) * (1f - Mathf.Min(Mathf.Abs(x) / (Floor.X * 0.5f), 1f));
}

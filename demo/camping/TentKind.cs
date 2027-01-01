using System.Linq;
using Godot;

// The three looks: an A-frame of worn cloth that goes down to the ground, a striped one with a ridge, and a white bell round one pole.
public enum TentLook { Worn, Striped, Bell }

// A tent to travel with. Floor is the width and depth in metres that can be furnished, the door is on the +Z side. Out is half of what stands
// on the ground, a little more than the floor because the cloth is round or sloping; Bevel is what its corners lose.
public sealed record TentKind(string Id, string Name, TentLook Look, Vector2 Floor, Vector2 Out, float Bevel, float Wall, float Top, float Door, Color Canvas, Color Trim)
{
    public string BedName { get; init; } = "bed";
    public Vector3 BedAt { get; init; }                     // the middle of the bed on the floor, its head toward the back
    public Vector2 BedSize { get; init; } = new(1.32f, 1.54f);
    public float Worn { get; init; } = 0.25f;               // how stained the cloth is, 0 to 1

    public static readonly TentKind Small = new("tent_small", "Small tent", TentLook.Worn, new(2f, 2.5f), new(1.75f, 1.45f), 0f, 1.35f, 2.7f, 0.95f, new(0.6f, 0.52f, 0.42f), new(0.42f, 0.34f, 0.26f))
        { BedName = "bedroll", BedAt = new(-0.6f, 0f, -0.3f), BedSize = new(0.7f, 1.8f), Worn = 0.85f };
    public static readonly TentKind Traveller = new("tent_traveller", "Traveller's tent", TentLook.Striped, new(3f, 4f), new(1.9f, 2.4f), 0.75f, 1.95f, 3.15f, 1.2f, new(0.94f, 0.92f, 0.87f), new(0.56f, 0.56f, 0.56f))
        { BedAt = new(-0.75f, 0f, -1.1f), Worn = 0.35f };
    public static readonly TentKind Great = new("tent_pavilion", "Pavilion", TentLook.Bell, new(5f, 6f), new(3.2f, 3.7f), 1.4f, 2.2f, 4.3f, 1.7f, new(0.97f, 0.95f, 0.91f), new(0.86f, 0.83f, 0.77f))
        { BedAt = new(-1.5f, 0f, -2f) };

    public static readonly TentKind[] All = [Small, Traveller, Great];
    public static TentKind Named(string id) => All.FirstOrDefault(t => t.Id == id);

    public bool Pavilion => Look == TentLook.Bell;
    public float Ridge => Look switch { TentLook.Worn => Out.Y, TentLook.Striped => Out.Y - 0.65f, _ => 0f };     // half its length

    // From under the ridge (0) to where the roof ends (1), on the floor. Over 1 is outside
    public float Aside(Vector2 at)
    {
        if (Look == TentLook.Worn) return Mathf.Abs(at.Y) > Out.Y ? 2f : Mathf.Abs(at.X) / Out.X;
        float from = Mathf.Clamp(at.Y, -Ridge, Ridge);
        Vector2 off = new Vector2(at.X, at.Y - from).Abs();
        float end = Out.Y - Mathf.Abs(from);
        return Mathf.Max(Mathf.Max(off.X / Out.X, off.Y / end), (off.X + off.Y) / (Out.X + end - Bevel));
    }
    public bool Covers(Vector2 at) => Aside(at) < 1f;
    public float RoofAt(Vector2 at) => Mathf.Lerp(Top, Look == TentLook.Worn ? 0f : Wall, Mathf.Min(Aside(at), 1f));

    // Half of how far along a wall something can hang flat on it
    public float Straight(bool back) => Look == TentLook.Worn ? 0.78f : back ? Out.X - Bevel : Out.Y - Bevel;
}

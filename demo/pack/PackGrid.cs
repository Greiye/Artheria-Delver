using System.Collections.Generic;
using System.Linq;
using Godot;

// Things of so many squares by so many, laid in a grid without overlapping. X runs right, Y down, and a place is a thing's top left square.
// Knows sizes and ids only: what the things are is up to the host.
public sealed class PackGrid(int wide, int high)
{
    public readonly record struct Laid(string Id, Vector2I At, Vector2I Size, bool Turned)
    {
        public Vector2I Covers => Turned ? new(Size.Y, Size.X) : Size;
        public Rect2I Area => new(At, Covers);
    }

    public Vector2I Size { get; } = new(wide, high);
    public List<Laid> All { get; } = [];

    public Laid? Find(string id) => All.Where(l => l.Id == id).Select(l => (Laid?)l).FirstOrDefault();
    public Laid? On(Vector2I square) => All.Where(l => l.Area.HasPoint(square)).Select(l => (Laid?)l).FirstOrDefault();

    // Whether it can lie there. Its own old place, if it has one, counts as empty
    public bool Fits(Laid what) => new Rect2I(Vector2I.Zero, Size).Encloses(what.Area) && All.All(l => l.Id == what.Id || !l.Area.Intersects(what.Area));

    // Puts it there, or moves it. False, and nothing changes, when it doesn't fit
    public bool Lay(Laid what)
    {
        if (!Fits(what)) return false;
        Lift(what.Id);
        All.Add(what);
        return true;
    }

    // Wherever there is room: upright before turned, and from the top left
    public bool Lay(string id, Vector2I size)
    {
        foreach (bool turned in size.X == size.Y ? new[] { false } : [false, true])
            for (int y = 0; y < Size.Y; y++)
                for (int x = 0; x < Size.X; x++)
                    if (Lay(new Laid(id, new(x, y), size, turned))) return true;
        return false;
    }

    public bool Lift(string id) => All.RemoveAll(l => l.Id == id) > 0;
}

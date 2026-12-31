using Godot;

// One part of what is carried, as a region of the pack's board: a grid of squares, or a slot on the outside that takes one thing and shows it
// on the body. Takes is the largest thing that goes in, short side by long; none for a backpack's inside, which takes anything.
public sealed record PackPlace(string Id, string Name, Rect2I At, Vector2I? Takes = null, bool Slot = false)
{
    public bool Quick => Id != "pack";      // to hand without opening the pack: the wheels offer it

    public bool Allows(PackKind kind) => Takes is not { } most || (kind.Armor == null && Mathf.Min(kind.Size.X, kind.Size.Y) <= most.X && Mathf.Max(kind.Size.X, kind.Size.Y) <= most.Y);

    private static PackPlace Loop(string id, string name, int x, int y, Vector2I size, Vector2I takes) => new(id, name, new(new Vector2I(x, y), size), takes, true);

    public static readonly PackPlace Pockets = new("pockets", "Pockets", new(0, 6, 4, 2), new Vector2I(2, 2));
    public static readonly PackPlace Thigh = new("thigh", "Thigh pouch", new(5, 6, 2, 3), new Vector2I(2, 2));
    public static readonly PackPlace LeftHip = Loop("hipL", "Left hip", 8, 6, new(1, 3), new(1, 3));
    public static readonly PackPlace RightHip = Loop("hipR", "Right hip", 10, 6, new(2, 2), new(2, 2));
    public static readonly PackPlace Back = Loop("back", "Across the back", 7, 0, new(2, 5), new(2, 5));
    public static readonly PackPlace LeftSide = Loop("sideL", "Left side", 10, 0, new(2, 2), new(2, 2));
    public static readonly PackPlace RightSide = Loop("sideR", "Right side", 10, 3, new(2, 2), new(2, 2));
    public static readonly PackPlace Inside = new("pack", "Backpack", new(0, 0, 6, 5));
    public static readonly PackPlace LightInside = new("pack", "Light pack", new(0, 0, 4, 3));

    public static readonly Vector2I Board = new(12, 9);
}

// Something worn that gives places to put things. One of each On at a time
public sealed record PackBag(string On, PackPlace[] Places);

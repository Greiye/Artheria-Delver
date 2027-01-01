using Godot;

namespace ParkourMovement;

// Sitting on a horse, in a boat, on a bench and at a steering wheel, and standing with a book open. Hips stay where the seat is; the host puts them there.
public static partial class PoseClips
{
    private static readonly Arm Reins = A(0.22f, -0.8f, 0.42f, -0.3f, 0.08f, 0.95f), Lap = A(0.22f, -0.85f, 0.35f, -0.25f, -0.25f, 0.9f), Holds = A(0.2f, -0.85f, 0.4f, -0.35f, 0.45f, 0.8f);

    private static Pose OnHorse(float at, float dip, float bend) => new(at, new(62, 34, 78, 8), new(62, 34, 78, 8), Reins, Reins) { Bend = bend, Nod = -bend * 0.5f, Hips = new(0f, dip, 0f) };

    // Up and down with the horse's step, twice a stride
    private static readonly Pose[] RideHorse = [OnHorse(0f, 0f, 6f), OnHorse(0.25f, 0.035f, 9f), OnHorse(0.5f, 0f, 6f), OnHorse(0.75f, 0.035f, 9f), OnHorse(1f, 0f, 6f)];

    // Leaning on the bars, knees against the tank. It leans further with the speed: how far through the clip is up to the host
    private static Pose OnMotorcycle(float at, float bend) => new(at, new(74, 12, 88, 4), new(74, 12, 88, 4), Bars, Bars) { Bend = bend, Nod = -bend * 0.7f };
    private static readonly Arm Bars = A(0.15f, -0.075f, 0.15f, 0.02f, -0.056f, 0.242f);
    private static readonly Pose[] RideMotorcycle = [OnMotorcycle(0f, 34f), OnMotorcycle(1f, 38f)];

    // Facing the bow, the oars pushed away for the stroke, the first half of the clip, and drawn back over the water
    private static Pose Rowing(float at, float bend, float reach) => new(at, new(72, 9, 52), new(72, 9, 52),
        Pulls(reach), Pulls(reach)) { Bend = bend, Nod = -bend * 0.6f };
    private static Arm Pulls(float reach) => A(0.3f, Mathf.Lerp(-0.8f, -0.6f, reach), Mathf.Lerp(-0.25f, 0.75f, reach), -0.12f, Mathf.Lerp(0.05f, -0.15f, reach), 1f);
    private static readonly Pose[] RowBoat = [Rowing(0f, -6f, 0f), Rowing(0.25f, 8f, 0.5f), Rowing(0.5f, 24f, 1f), Rowing(0.75f, 10f, 0.45f), Rowing(1f, -6f, 0f)];

    private static readonly Pose[] SitBench = [new(0f, new(84, 7, 86), new(84, 7, 86), Lap, Lap) { Bend = 4 }, new(1f, new(84, 7, 86), new(84, 7, 86), Lap, Lap) { Bend = 4 }];

    // At a steering wheel, from full left to full right: the hands go round with it
    private static Pose AtWheel(float at, float turn) => new(at, new(80, 7, 74), new(80, 7, 74), Holding(turn), Holding(-turn)) { Bend = 9, Nod = -4f, Side = turn * 5f };
    private static Arm Holding(float up) => A(0.16f, -0.62f + up * 0.22f, 0.72f, -0.2f, 0.04f + up * 0.45f, 1f);
    private static readonly Pose[] DriveWagon = [AtWheel(0f, -1f), AtWheel(0.5f, 0f), AtWheel(1f, 1f)];

    private static Pose Book(float at, float nod) => new(at, new(4, 6, 6), new(-3, 6, 6), Holds, Holds) { Nod = nod, Bend = 3 };
    private static readonly Pose[] ReadBook = [Book(0f, 20f), Book(1f, 26f)];

    private static readonly (string Name, Pose[] Poses, bool Loop)[] Riding =
        [("ride_horse", RideHorse, true), ("ride_motorcycle", RideMotorcycle, false), ("row_boat", RowBoat, true), ("sit_bench", SitBench, true), ("read_book", ReadBook, false), ("drive_wagon", DriveWagon, false)];

    // For bystanders: talking with the hands, and looking over a counter. Slow: a fifth of the speed or so
    private static Pose Chat(float at, Arm left, Arm right, float nod, float side) => new(at, new(3, 5, 5), new(-2, 6, 4), left, right) { Nod = nod, Side = side };
    private static readonly Arm Says = A(0.25f, -0.85f, 0.35f, 0.1f, 0.25f, 0.95f), Opens = A(0.35f, -0.8f, 0.3f, 0.55f, 0.1f, 0.8f);
    private static readonly Pose[] Chats = [Chat(0f, Down, Down, 2f, 0f), Chat(0.2f, Down, Says, -3f, 2f), Chat(0.35f, Says, Opens, 5f, 0f), Chat(0.5f, Down, Says, 0f, -2f), Chat(0.7f, Down, Down, 8f, 0f), Chat(0.85f, Says, Down, -2f, 1f), Chat(1f, Down, Down, 2f, 0f)];

    private static Pose Look(float at, Arm right, float turn, float bend) => new(at, new(6, 5, 8), new(-4, 5, 4), A(0.2f, -0.8f, 0.55f, 0f, -0.35f, 1f), right) { Bend = bend, Nod = 18f, Turn = turn };
    private static readonly Pose[] Looks = [Look(0f, Down, 14f, 8f), Look(0.3f, Fore, -6f, 14f), Look(0.55f, Reach, -12f, 16f), Look(0.8f, Fore, 4f, 10f), Look(1f, Down, 14f, 8f)];

    // One of them by itself, for somebody who needs no more
    public static Animation AboutTown(string name, Skeleton3D skeleton, string path) => Build(skeleton, path, name switch { "chat" => Chats, "browse" => Looks, "drive_wagon" => DriveWagon, "ride_motorcycle" => RideMotorcycle, _ => SitBench }, true);
}

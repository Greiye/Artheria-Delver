using Godot;

namespace ParkourMovement;

// What a giant does that people don't: heavier and slower, made to be climbed on. Only added to whoever asks for them.
public static partial class PoseClips
{
    private static readonly Arm GiantArm = A(0.42f, -1f, 0.05f, 0.18f, -0.9f, 0.35f), GiantHigh = A(0.35f, 0.9f, 0.35f, -0.1f, 1f, 0.3f), GiantDown = A(0.05f, -0.55f, 1f, -0.1f, -0.9f, 0.7f),
        HandOnKnee = A(0.3f, -0.7f, 0.7f, -0.35f, -0.35f, 0.8f), OnGround = A(0.3f, -1f, 0.4f, 0.05f, -1f, 0.15f), FlungOut = A(1f, 0.1f, 0.2f, 0.8f, 0.5f, 0.4f), Swatting = A(0.6f, 0.4f, 0.5f, -0.8f, 0.6f, -0.2f);

    private static readonly Pose GiantStands = new(0f, new(10, 9, 18), new(4, 9, 14), GiantArm, GiantArm) { Bend = 8, Nod = 6 };
    // The left knee on the ground and the right foot in front of it, so that whoever is on the right calf can stay there
    private static readonly Pose GiantKnees = new(0f, new(2, 8, 88, 35), new(78, 12, 84, -4), OnGround, HandOnKnee) { Bend = 22, Nod = 22, Hips = new(0f, -0.44f, 0f) };
    // Both knees and the head down, the back still steep enough to climb down
    private static readonly Pose GiantBows = new(0f, new(48, 14, 128, 30), new(48, 14, 128, 30), OnGround, OnGround) { Pitch = 8, Bend = 26, Nod = 34, Hips = new(0f, -0.56f, 0f) };

    private static readonly Pose[] GiantIdle = Standing(GiantStands, GiantStands with { At = 0.5f, Bend = 11, Twist = 3 }, GiantStands with { At = 1f });
    // Both fists up behind the head, held there long enough to be seen, and down on the ground in front
    private static readonly Pose[] GiantSlam = Standing(
        GiantStands,
        new(0.3f, new(4, 12, 14), new(0, 12, 12), GiantHigh, GiantHigh) { Bend = -10, Nod = -4 },
        new(0.5f, new(4, 12, 14), new(0, 12, 12), GiantHigh, GiantHigh) { Bend = -13, Nod = -4 },
        new(0.58f, new(62, 14, 92), new(40, 14, 80), GiantDown, GiantDown) { Bend = 42, Nod = 4 },
        new(0.76f, new(62, 14, 94), new(40, 14, 82), GiantDown, GiantDown) { Bend = 44, Nod = 4 },
        GiantStands with { At = 1f });
    // Twice from side to side, an arm after whatever is on its back
    private static readonly Pose[] GiantShake = Standing(
        GiantStands,
        new(0.15f, new(22, 14, 36), new(16, 14, 34), FlungOut, Swatting) { Bend = 16, Twist = 24, Side = 9, Turn = 20 },
        new(0.38f, new(18, 14, 34), new(22, 14, 36), Swatting, FlungOut) { Bend = 12, Twist = -24, Side = -9, Turn = -20 },
        new(0.62f, new(22, 14, 36), new(16, 14, 34), FlungOut, Swatting) { Bend = 16, Twist = 24, Side = 9, Turn = 20 },
        new(0.85f, new(18, 14, 34), new(22, 14, 36), Swatting, FlungOut) { Bend = 12, Twist = -24, Side = -9, Turn = -20 },
        GiantStands with { At = 1f });
    private static readonly Pose[] GiantKneel = [GiantKnees, GiantKnees with { At = 0.5f, Bend = 26 }, GiantKnees with { At = 1f }];
    private static readonly Pose[] GiantBow = [GiantBows, GiantBows with { At = 1f }];

    public static void AddGiant(AnimationPlayer player, Skeleton3D skeleton)
    {
        var library = player.GetAnimationLibrary("");
        string path = player.GetNode(player.RootNode).GetPathTo(skeleton);
        foreach (var (name, poses, loop) in new[] { ("giant_idle", GiantIdle, true), ("giant_slam", GiantSlam, false), ("giant_shake", GiantShake, false), ("giant_kneel", GiantKneel, true), ("giant_bow", GiantBow, false) })
            if (!library.HasAnimation(name)) library.AddAnimation(name, Build(skeleton, path, poses, loop));
    }
}

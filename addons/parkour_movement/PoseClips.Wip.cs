using Godot;

namespace ParkourMovement;

// WIP-bay Professions (Sword-rider / Literal Trickster): procedural key poses
// in the same system as every other move — no imported animation assets, so
// nothing to license. The bay controllers scrub these clips by phase (deploy
// transition, trick airtime, butterfly spin), so each pose lands on the frame
// the mechanic does. Michael adds mocap for the butterfly kick later; it
// replaces this clip, not the controller.
public static partial class PoseClips
{
    // Riding stance: pelvis side-on to travel (Yaw), chest twisted back toward
    // it, feet staggered along the blade, knees bent, arms wide for balance.
    private static readonly Arm BalanceLead = A(1f, 0.4f, 0.3f, 0.85f, 0.8f, 0.25f),
        BalanceTrail = A(1f, -0.1f, -0.4f, 0.9f, 0.35f, -0.25f),
        OverShoulder = A(0.55f, 0.9f, -0.4f, -0.6f, 0.5f, -0.8f),   // hand behind the head, on the hilt
        DrawHigh = A(0.35f, 1f, 0.15f, -0.15f, 1f, 0.25f),          // sword drawn up and over
        TossLow = A(0.3f, -0.45f, 0.85f, 0f, -0.95f, 0.55f),        // blade tossed flat, hand following through
        CatchLow = A(0.4f, -0.7f, -0.55f, 0.1f, -0.95f, -0.3f);     // hilt kicked up into the hand behind

    private static Pose RidePose(float at, float bob, float sway) => new(at,
        new(28, 10, 52), new(-14, 12, 40), BalanceLead, BalanceTrail)
        { Yaw = 68, Twist = -38, Bend = 14 + sway * 4, Side = sway * 7, Roll = sway * 6, Turn = 30, Hips = new(0f, -0.26f + bob, 0f) };

    // Draw from the back slot, toss the blade flat, step on into the stance
    private static readonly Pose[] SwordDeploy =
    [
        new(0f, new(14, 7, 22), new(-8, 7, 16), Loose, A(0.5f, 0.3f, -0.5f, -0.2f, 0.6f, -0.7f)) { Bend = 6, Twist = -14, Turn = -20, Hips = new(0f, -0.04f, 0f) },
        new(0.28f, new(18, 8, 30), new(-12, 8, 22), Loose, OverShoulder) { Bend = 10, Twist = -26, Turn = -34, Hips = new(0f, -0.1f, 0f) },
        new(0.48f, new(24, 9, 40), new(-16, 9, 30), Wide, DrawHigh) { Bend = 4, Twist = -18, Nod = -18, Hips = new(0f, -0.14f, 0f) },
        new(0.68f, new(52, 10, 70), new(-10, 9, 26), Wide, TossLow) { Bend = 22, Twist = -8, Nod = 14, Hips = new(0f, -0.2f, 0.06f) },
        new(0.86f, new(64, 10, 78), new(6, 11, 44), BalanceLead, BalanceTrail) { Yaw = 42, Twist = -24, Bend = 18, Turn = 18, Hips = new(0f, -0.34f, 0f) },
        RidePose(1f, 0f, 0f),
    ];

    // Step off, kick the hilt up into the hand, sheathe to the back slot
    private static readonly Pose[] SwordDismiss =
    [
        RidePose(0f, 0f, 0f),
        new(0.2f, new(30, 10, 48), new(-34, 12, 30, 28), BalanceLead, A(0.8f, -0.3f, -0.5f, 0.6f, -0.6f, -0.5f)) { Yaw = 40, Twist = -22, Bend = 16, Turn = 16, Hips = new(0f, -0.26f, 0f) },
        new(0.42f, new(20, 8, 34), new(-42, 10, 18, 34), Wide, CatchLow) { Yaw = 14, Twist = -16, Bend = 12, Turn = -12, Hips = new(0f, -0.16f, 0f) },
        new(0.64f, new(18, 8, 30), new(-12, 8, 22), Loose, DrawHigh) { Bend = 6, Twist = -20, Nod = -14, Hips = new(0f, -0.12f, 0f) },
        new(0.84f, new(16, 8, 26), new(-10, 8, 20), Loose, OverShoulder) { Bend = 10, Twist = -26, Turn = -30, Hips = new(0f, -0.1f, 0f) },
        new(1f, new(14, 7, 22), new(-8, 7, 16), Loose, Loose) { Bend = 6, Hips = new(0f, -0.04f, 0f) },
    ];

    // Cruising: knees pumping gently, arms seesawing against the sway
    private static readonly Pose[] SwordRide =
    [
        RidePose(0f, 0f, 0f),
        RidePose(0.25f, -0.045f, 1f),
        RidePose(0.5f, 0.01f, 0f),
        RidePose(0.75f, -0.045f, -1f),
        RidePose(1f, 0f, 0f),
    ];

    // Carving: whole body leans into the turn, low arm reaching for the ground,
    // high arm thrown up — mirrored pair, scrubbed with the ride bob
    private static Pose[] Carve(float lean) =>
    [
        new(0f, new(36, 12, 64), new(-20, 14, 50), A(1f, 0.75f, 0.3f, 0.8f, 1f, 0.2f), A(1f, -0.55f, -0.3f, 0.85f, -0.5f, -0.2f))
            { Yaw = 68, Twist = -38, Bend = 20, Side = lean * 20, Roll = lean * 24, Turn = 30, Hips = new(lean * 0.1f, -0.38f, 0f) },
        new(0.5f, new(40, 12, 70), new(-24, 14, 54), A(1f, 0.9f, 0.35f, 0.75f, 1f, 0.25f), A(1f, -0.7f, -0.35f, 0.8f, -0.65f, -0.25f))
            { Yaw = 68, Twist = -40, Bend = 24, Side = lean * 24, Roll = lean * 28, Turn = 30, Hips = new(lean * 0.12f, -0.42f, 0f) },
        new(1f, new(36, 12, 64), new(-20, 14, 50), A(1f, 0.75f, 0.3f, 0.8f, 1f, 0.2f), A(1f, -0.55f, -0.3f, 0.85f, -0.5f, -0.2f))
            { Yaw = 68, Twist = -38, Bend = 20, Side = lean * 20, Roll = lean * 24, Turn = 30, Hips = new(lean * 0.1f, -0.38f, 0f) },
    ];

    // Mana-pulse: sink into a deep crouch, then drive up and lean into the surge
    private static readonly Pose[] SwordPulse =
    [
        new(0f, new(48, 12, 84), new(-26, 14, 68), A(0.7f, -0.7f, -0.5f, 0.5f, -0.8f, -0.4f), A(0.7f, -0.8f, -0.6f, 0.5f, -0.9f, -0.5f))
            { Yaw = 68, Twist = -38, Bend = 30, Turn = 30, Hips = new(0f, -0.46f, 0f) },
        new(0.45f, new(30, 10, 44), new(-16, 12, 34, 18), BalanceLead, A(0.9f, -0.5f, -0.7f, 0.7f, -0.4f, -0.6f))
            { Yaw = 68, Twist = -40, Bend = 26, Pitch = 8, Turn = 30, Hips = new(0f, -0.2f, 0.05f) },
        new(1f, new(48, 12, 84), new(-26, 14, 68), A(0.7f, -0.7f, -0.5f, 0.5f, -0.8f, -0.4f), A(0.7f, -0.8f, -0.6f, 0.5f, -0.9f, -0.5f))
            { Yaw = 68, Twist = -38, Bend = 30, Turn = 30, Hips = new(0f, -0.46f, 0f) },
    ];

    // Crouch, pop off the tail, knees tucked over the blade, extend, absorb
    private static readonly Pose[] SwordOllie =
    [
        RidePose(0f, 0f, 0f),
        new(0.14f, new(52, 12, 90), new(-28, 14, 76), A(0.8f, -0.8f, 0.2f, 0.6f, -0.9f, 0.3f), A(0.8f, -0.9f, -0.3f, 0.6f, -1f, -0.2f))
            { Yaw = 68, Twist = -38, Bend = 34, Turn = 30, Hips = new(0f, -0.5f, 0f) },
        new(0.3f, new(28, 10, 40, 30), new(-28, 12, 26, 38), Up, Wide) { Yaw = 62, Twist = -34, Bend = 6, Nod = -16, Turn = 28, Hips = new(0f, -0.08f, 0f) },
        new(0.52f, new(96, 14, 118), new(72, 16, 112), Wide, Wide) { Yaw = 58, Twist = -30, Bend = 30, Nod = 16, Turn = 26, Hips = new(0f, -0.3f, 0f) },
        new(0.74f, new(52, 12, 72), new(8, 14, 58), BalanceLead, BalanceTrail) { Yaw = 64, Twist = -36, Bend = 20, Turn = 30, Hips = new(0f, -0.28f, 0f) },
        new(0.9f, new(50, 12, 86), new(-26, 14, 72), A(0.9f, 0.1f, 0.4f, 0.7f, 0.5f, 0.3f), A(0.9f, -0.4f, -0.4f, 0.7f, -0.2f, -0.3f))
            { Yaw = 68, Twist = -38, Bend = 32, Turn = 30, Hips = new(0f, -0.46f, 0f) },
        RidePose(1f, 0f, 0f),
    ];

    // Crouch, front foot flicks the blade over, knees high while it spins,
    // feet spread to catch it flat, absorb
    private static readonly Pose[] SwordKickflip =
    [
        RidePose(0f, 0f, 0f),
        new(0.14f, new(52, 12, 90), new(-28, 14, 76), A(0.8f, -0.8f, 0.2f, 0.6f, -0.9f, 0.3f), A(0.8f, -0.9f, -0.3f, 0.6f, -1f, -0.2f))
            { Yaw = 68, Twist = -38, Bend = 34, Turn = 30, Hips = new(0f, -0.5f, 0f) },
        new(0.3f, new(78, 38, 30, 36), new(-24, 12, 30, 34), Up, A(0.9f, -0.6f, -0.5f, 0.7f, -0.8f, -0.4f))
            { Yaw = 60, Twist = -46, Bend = 16, Side = -12, Turn = 34, Hips = new(0f, -0.16f, 0f) },
        new(0.52f, new(104, 20, 124), new(84, 22, 118), Wide, A(0.6f, 0.9f, -0.3f, 0.4f, 1f, -0.2f))
            { Yaw = 56, Twist = -28, Bend = 34, Side = 8, Nod = 18, Turn = 26, Hips = new(0f, -0.32f, 0f) },
        new(0.72f, new(58, 24, 66), new(20, 26, 60), BalanceLead, BalanceTrail)
            { Yaw = 64, Twist = -36, Bend = 24, Turn = 30, Hips = new(0f, -0.3f, 0f) },
        new(0.9f, new(50, 12, 86), new(-26, 14, 72), A(0.9f, 0.1f, 0.4f, 0.7f, 0.5f, 0.3f), A(0.9f, -0.4f, -0.4f, 0.7f, -0.2f, -0.3f))
            { Yaw = 68, Twist = -38, Bend = 32, Turn = 30, Hips = new(0f, -0.46f, 0f) },
        RidePose(1f, 0f, 0f),
    ];

    // Bail: flail, tuck through the tumble, sprawl, hands down and get up.
    // The host rotates the whole model; this is what the limbs do inside it.
    private static readonly Pose[] WipBail =
    [
        RidePose(0f, 0f, 0f),
        new(0.2f, new(70, 30, 40, 20), new(-48, 34, 30, 24), Up, A(0.9f, 0.7f, -0.5f, 0.7f, 1f, -0.4f))
            { Yaw = 40, Twist = -20, Bend = -10, Side = 16, Nod = -24, Hips = new(0f, -0.18f, 0f) },
        new(0.45f, new(118, 14, 128), new(110, 14, 124), Shins, Shins) { Bend = 46, Nod = 30, Hips = new(0f, -0.5f, 0f) },
        new(0.7f, new(56, 36, 60), new(-30, 38, 44), Wide, Wide) { Bend = 18, Side = -14, Nod = 10, Hips = new(0f, -0.62f, 0f) },
        new(0.88f, new(84, 12, 104), new(40, 12, 96), A(0.4f, -0.9f, 0.7f, 0f, -1f, 0.6f), A(0.4f, -0.9f, 0.7f, 0f, -1f, 0.6f))
            { Bend = 42, Nod = 20, Hips = new(0f, -0.52f, 0.08f) },
        new(1f, new(30, 9, 52), new(-14, 9, 34), Fore, Fore) { Bend = 22, Hips = new(0f, -0.24f, 0f) },
    ];

    // Butterfly kick limbs: windup step and arm swing, takeoff leg thrown up,
    // legs scissoring wide through the flat spin (the host pitches the whole
    // body horizontal and spins it), arms sweeping opposite, absorb into a run
    private static readonly Pose[] ButterflyKick =
    [
        new(0f, new(44, 8, 58), new(-26, 8, 30, 18), A(0.3f, -0.5f, 0.9f, -0.5f, 0.2f, 0.8f), A(0.5f, -0.7f, -0.7f, 0.3f, -0.6f, -0.8f))
            { Bend = 18, Twist = 34, Turn = -24, Hips = new(0f, -0.2f, 0f) },
        new(0.14f, new(-14, 10, 24, 30), new(88, 16, 40, 24), A(0.9f, 0.5f, 0.4f, 0.8f, 0.9f, 0.3f), A(0.7f, -0.6f, -0.6f, 0.5f, -0.8f, -0.5f))
            { Bend = 8, Twist = -20, Side = 14, Nod = -14, Hips = new(0f, -0.04f, 0f) },
        new(0.32f, new(64, 40, 18, 28), new(-52, 38, 14, 30), Wide, A(0.8f, 0.6f, -0.5f, 0.7f, 0.9f, -0.4f))
            { Bend = 22, Twist = -30, Side = 18, Nod = 12, Hips = new(0f, 0.02f, 0f) },
        new(0.5f, new(-48, 42, 16, 30), new(70, 36, 22, 26), A(0.8f, 0.7f, 0.4f, 0.7f, 1f, 0.3f), Wide)
            { Bend = 26, Twist = 26, Side = -16, Nod = 16, Hips = new(0f, 0.04f, 0f) },
        new(0.68f, new(58, 38, 24, 24), new(-44, 36, 20, 28), Wide, A(0.8f, 0.5f, -0.5f, 0.7f, 0.8f, -0.4f))
            { Bend = 24, Twist = -24, Side = 14, Nod = 14, Hips = new(0f, 0.02f, 0f) },
        new(0.84f, new(38, 16, 52), new(-20, 14, 36, 16), BalanceLead, BalanceTrail)
            { Bend = 20, Twist = -10, Nod = 8, Hips = new(0f, -0.18f, 0f) },
        new(1f, new(52, 9, 72), new(-30, 9, 44, 14), Fore, Back) { Bend = 26, Hips = new(0f, -0.3f, 0.06f) },
    ];

    private static readonly (string Name, Pose[] Poses, bool Sides, bool Loop)[] Wip =
    [
        ("sword_deploy", SwordDeploy, false, false), ("sword_dismiss", SwordDismiss, false, false),
        ("sword_ride", SwordRide, false, true), ("sword_carve_left", Carve(1f), false, true),
        ("sword_carve_right", Carve(-1f), false, true), ("sword_pulse", SwordPulse, false, true),
        ("sword_ollie", SwordOllie, false, false), ("sword_kickflip", SwordKickflip, false, false),
        ("wip_bail", WipBail, false, false), ("butterfly_kick", ButterflyKick, false, false),
    ];
}

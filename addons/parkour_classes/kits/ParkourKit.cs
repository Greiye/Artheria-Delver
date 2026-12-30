using Godot;
using ParkourMovement;

namespace ParkourClasses;

public sealed class ParkourKit : ClassKit
{
    public override ClassDefinition Definition { get; } =
        new("Parkour", 16, 1f, MoveSet.All, [], 100f) { Shirt = new(0.25f, 0.85f, 0.15f) };

    public override KitAction[] Actions { get; } = [];
    public override string Label(PadSlot slot) => "";
    public override bool NonCombat => true;
    public override string Status => "Movement-focused";

    public override PadLayer[] Sheet { get; } =
    [
        new("", "Movement-focused class; the parkour stance and recovery controls stay available.",
        [
            (PadPart.RT, "Hold into an obstacle: vault. Hold longer for power, aim with the left stick, let go to jump"),
            (PadPart.FaceRight, "B: recovery roll; with RT at a drop: dive roll"),
            (PadPart.RB, "Hold in the air: the right stick turns the body, not the camera. With B: 360 dive roll"),
            (PadPart.RightStick, "Look. In the air with RB held: turn. A tucks to go faster, let go to open up"),
            (PadPart.Down, "Hold with right stick up or down to adjust camera distance"),
        ]),
    ];

    public override void Tick(float dt, Vector3 wishDir) { }
}

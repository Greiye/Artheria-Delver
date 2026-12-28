using Godot;
using ParkourMovement;

namespace ParkourClasses;

public sealed class ParkourKit : ClassKit
{
    public override ClassDefinition Definition { get; } =
        new("Parkour", 8, 1f, MoveSet.All, [], 100f) { Shirt = new(0.25f, 0.85f, 0.15f) };

    public override KitAction[] Actions { get; } = [];
    public override string Label(PadSlot slot) => "";
    public override string Status => "Movement-focused";

    public override PadLayer[] Sheet { get; } =
    [
        new("", "Movement-focused class; the parkour stance and recovery controls stay available.",
        [
            (PadPart.RT, "Prime a vault; hold longer to charge a plyo jump"),
            (PadPart.FaceRight, "B: recovery roll; with RT at a drop: dive roll"),
            (PadPart.LB, "Flow; hold LB+RB and release to recenter"),
            (PadPart.RB, "Air-spin modifier"),
            (PadPart.RightStick, "Air rotation and tuck"),
            (PadPart.Down, "Hold with right stick up or down to adjust camera distance"),
        ]),
    ];

    public override void Tick(float dt, Vector3 wishDir) { }
}

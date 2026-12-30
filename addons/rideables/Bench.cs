using Godot;

namespace Rideables;

// A place to sit on something that goes by itself. Its feet are at its origin, whoever sits looks along -Z.
public partial class Bench : Node3D, IRideable
{
    [Export] public float SeatHeight { get; set; } = 0.48f;
    [Export(PropertyHint.Layers3DPhysics)] public uint World { get; set; } = 1;

    public Node3D Seat { get; private set; }
    public string Pose => "sit_bench";
    public float PoseAt => 0f;
    public bool Occupied => _rider != null;
    public Vector3 Going { get; private set; }

    private Node3D _rider;
    private Vector3 _was;

    public override void _Ready() => AddChild(Seat = new Node3D { Position = Vector3.Up * SeatHeight });
    public bool CanEnter(Node3D rider) => !Occupied;
    public void Enter(Node3D rider) => (_rider, _was) = (rider, GlobalPosition);
    public void Drive(DriveInput input, float delta) => (Going, _was) = ((GlobalPosition - _was) / delta, GlobalPosition);

    public bool TryExit(out Vector3 spot)
    {
        spot = default;
        if (_rider == null) return false;
        var ignore = new Godot.Collections.Array<Rid>();
        if (_rider is CollisionObject3D body) ignore.Add(body.GetRid());
        if (!StandingRoom.Find(this, [new(0f, 0f, -0.75f), new(-0.8f, 0f, -0.6f), new(0.8f, 0f, -0.6f), new(-1.1f, 0f, 0f), new(1.1f, 0f, 0f), new(0f, 0f, 0.9f)], GlobalPosition.Y, World, ignore, out spot)) return false;
        Leave();
        return true;
    }

    public void Leave() => _rider = null;
}

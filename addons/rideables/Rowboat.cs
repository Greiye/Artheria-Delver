using System;
using Godot;

namespace Rideables;

// Rowed: forward and back on the stick pull the oars, left and right turn it, slowly. It floats at WaterLevel and won't leave the water:
// where the bed is less than Draught under the surface it stops. Built of boards here, no model needed.
public partial class Rowboat : Mount
{
    [Export] public float Top { get; set; } = 2.6f;             // m/s
    [Export] public float Pull { get; set; } = 1.1f;            // m/s² on a stroke
    [Export] public float Drag { get; set; } = 0.35f;           // share of the speed lost a second
    [Export] public float Turn { get; set; } = 0.55f;           // radians a second
    [Export] public float Draught { get; set; } = 0.3f;

    public float WaterLevel { get; init; }                      // global
    public override string Pose => "row_boat";
    protected override Vector3[] Sides => StandingRoom.Round(1.4f, 2.3f);
    protected override float FeetAt => WaterLevel + 0.5f;       // the bank, or a jetty
    public event Action Stroke;

    private readonly Node3D[] _oars = new Node3D[2];
    private float _turning, _stroke, _bob;

    public override void _Ready()
    {
        MotionMode = MotionModeEnum.Floating;
        var wood = new StandardMaterial3D { AlbedoColor = new(0.36f, 0.24f, 0.15f), Roughness = 0.9f };
        var light = new StandardMaterial3D { AlbedoColor = new(0.55f, 0.4f, 0.25f), Roughness = 0.9f };
        void Board(Vector3 at, Vector3 size, float yaw = 0f, Material of = null) => AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = of ?? wood }, Position = at, Rotation = new(0f, yaw, 0f) });
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(1.3f, 0.7f, 3.2f) }, Position = Vector3.Up * 0.1f });
        Board(new(0f, -0.12f, 0.1f), new(1.05f, 0.08f, 2.7f), 0f, light);
        foreach (float side in new[] { -1f, 1f })
        {
            Board(new(side * 0.6f, 0.12f, 0.35f), new(0.07f, 0.5f, 2.3f));
            Board(new(side * 0.33f, 0.14f, -1.27f), new(0.07f, 0.52f, 1.12f), -side * 0.52f);
            Board(new(side * 0.63f, 0.39f, 0.3f), new(0.12f, 0.05f, 2.4f), 0f, light);
            var oar = _oars[side < 0f ? 0 : 1] = new Node3D { Position = new(side * 0.64f, 0.44f, -0.12f) };
            AddChild(oar);
            oar.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 2.3f, RadialSegments = 6, Material = light }, Position = Vector3.Right * side * 0.62f, Rotation = new(0f, 0f, Mathf.Pi * 0.5f) });
            oar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.55f, 0.16f, 0.03f), Material = light }, Position = Vector3.Right * side * 1.85f });
        }
        Board(new(0f, 0.12f, 1.5f), new(1.2f, 0.5f, 0.07f));
        Board(new(0f, 0.16f, 0.25f), new(1.15f, 0.06f, 0.3f), 0f, light);
        Board(new(0f, 0.16f, -0.85f), new(0.8f, 0.06f, 0.26f), 0f, light);
        AddChild(Seat = new Node3D { Position = new(0f, 0.2f, 0.25f) });
        Oars(0f, 0f);
    }

    public override void Drive(DriveInput input, float delta)
    {
        float pull = -input.Stick.Y;
        if (Mathf.Abs(pull) < 0.15f) pull = 0f;
        Speed = Mathf.Clamp(Speed + pull * Pull * (pull < 0f ? 0.6f : 1f) * delta, -Top * 0.4f, Top);
        _turning = Mathf.MoveToward(_turning, -input.Stick.X * Turn, 0.7f * delta);
        bool rows = pull != 0f || Mathf.Abs(input.Stick.X) > 0.15f;
        float before = _stroke;
        if (rows) _stroke = (_stroke + delta * 0.55f * (pull < 0f ? -1f : 1f) + 1f) % 1f;
        if (rows && before < 0.25f != _stroke < 0.25f) Stroke?.Invoke();
        PoseAt = _stroke;
        Oars(_stroke, rows ? 1f : 0f);
        Float(delta);
    }

    public override void _PhysicsProcess(double delta)
    {
        _bob += (float)delta;
        if (!Occupied && (Mathf.Abs(Speed) > 0.02f || Mathf.Abs(_turning) > 0.01f)) { _turning = Mathf.MoveToward(_turning, 0f, 0.7f * (float)delta); Float((float)delta); }
        Rotation = new(Mathf.Sin(_bob * 1.1f) * 0.012f, Rotation.Y, Mathf.Sin(_bob * 0.8f) * 0.018f);
    }

    private void Float(float delta)
    {
        Speed *= Mathf.Exp(-Drag * delta);
        Vector3 nose = Nose.Normalized();
        if (Speed != 0f && !Deep(nose * Mathf.Sign(Speed) * 1.75f)) Speed = 0f;
        float turn = _turning * delta;
        if (turn != 0f && Deep(nose.Rotated(Vector3.Up, turn) * 1.75f) && Deep(-nose.Rotated(Vector3.Up, turn) * 1.75f)) Rotation = Rotation with { Y = Rotation.Y + turn };
        Vector3 from = GlobalPosition;
        Velocity = nose * Speed;
        MoveAndSlide();
        GlobalPosition = GlobalPosition with { Y = WaterLevel };
        if (GetSlideCollisionCount() > 0) Speed = Mathf.Clamp((GlobalPosition - from).Dot(nose) / delta, Mathf.Min(Speed, 0f), Mathf.Max(Speed, 0f));
    }

    // Water enough under there
    private bool Deep(Vector3 off)
    {
        Vector3 at = (GlobalPosition + off) with { Y = WaterLevel };
        return Ray(at + Vector3.Up * 2f, at + Vector3.Down * Draught).Count == 0;
    }

    private void Oars(float at, float rowing)
    {
        // Dipped for the first half and drawn back, lifted and swung forward for the second
        float swing = Mathf.Cos(at * Mathf.Tau) * 0.55f, dip = at < 0.5f ? 0.3f : 0.02f;
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            _oars[i].Rotation = new(0f, side * swing * rowing, -side * Mathf.Lerp(0.12f, dip, rowing));
        }
    }
}

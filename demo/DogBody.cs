using Godot;

// Shows the player as a dog. The human rig still runs underneath, hidden, so movement, combat and hit zones are unchanged.
public partial class DogBody : Node3D
{
    public DemoPlayer Player { get; init; }
    private Node3D _lean;       // tipped about the hips for drinking and jumps
    private AnimationPlayer _anim;
    private float _yaw, _pitch;
    public string Clip { get; private set; } = "idle";    // kept here: asking the player makes a new string each time

    public override void _Ready()
    {
        TopLevel = false;
        AddChild(_lean = new Node3D());
        var model = GD.Load<PackedScene>("res://demo/chapter1/company/dog.glb").Instantiate<Node3D>();
        (model.RotationDegrees, model.Scale) = (new(0f, 180f, 0f), Vector3.One * 0.5f);
        _lean.AddChild(model);
        Pet.SwingTail(model);
        _anim = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (var name in new[] { "idle", "walk", "trot", "run", "sit" }) _anim.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;
        _anim.Play("idle");
        _yaw = Player.GlobalRotation.Y;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Player.Visual.Visible = false;
        Vector3 v = Player.Velocity with { Y = 0f };
        bool drinks = Player.Idling.Doing == IdleBrain.State.Acting;
        Vector3 face = drinks ? (Player.Idling.Spot - Player.GlobalPosition) with { Y = 0f } : v;
        if (face.LengthSquared() > 0.04f) _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(-face.X, -face.Z), 1f - Mathf.Exp(-12f * dt));
        GlobalRotation = new(0f, _yaw, 0f);

        float speed = v.Length();
        // Nose down to the water, or along the arc of a jump
        float tip = drinks ? -0.4f : Player.IsOnFloor() ? 0f : Mathf.Clamp(Player.Velocity.Y * 0.08f, -0.5f, 0.5f);
        _pitch = Mathf.Lerp(_pitch, tip, 1f - Mathf.Exp(-8f * dt));
        _lean.Rotation = new(_pitch, 0f, 0f);

        string clip = speed > 4f || !Player.IsOnFloor() ? "run" : speed > 2f ? "trot" : speed > 0.2f ? "walk" : "idle";
        if (Clip != clip) _anim.Play(Clip = clip, 0.2f);
    }
}

using Godot;

// Physics punching bag: a heavy RigidBody3D hung from a fixed anchor by a
// 6DOF joint pinned at the bag's top (pendulum), with a chain visual that
// stretches anchor->bag-top each frame. Punches call Strike(): impulse at
// the contact point, scaled by punch type and captured wrist speed, so the
// bag swings, twists and settles like a real heavy bag instead of standing
// as a static prop. Angular damping + joint limits keep it from spinning
// or flipping; linear damping gives the slow heavy decay.
public partial class PhysicsBag : RigidBody3D
{
    // Real heavy-bag proportions vs the 1.8 m character: 1.75 m body hung
    // high (top ~2.20 m, above head height; bottom ~0.45 m), anchor/mount
    // raised so the chain reads. Fist height (~1.55 m) lands upper-middle
    // of the bag, not on the top cap.
    public Vector3 AnchorPoint = new(0.50f, 2.95f, 0.38f);
    public float BagRadius = 0.24f, BagHeight = 1.75f;
    public float TopY => GlobalPosition.Y + BagHeight / 2f;
    public float BottomY => GlobalPosition.Y - BagHeight / 2f;
    public float MaxSwing;          // largest centre displacement seen (tests/capture)
    public int Strikes;
    private Vector3 _rest;
    private MeshInstance3D _chain;

    public override void _Ready()
    {
        Mass = 35f;                                  // heavy bag, kg
        LinearDamp = 0.35f;
        AngularDamp = 0.9f;
        ContinuousCd = true;
        _rest = GlobalPosition;

        var mesh = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = BagRadius, BottomRadius = BagRadius, Height = BagHeight,
                Material = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.12f, 0.12f) },
            },
        };
        AddChild(mesh);
        var cap = new MeshInstance3D
        {
            Mesh = new SphereMesh
            {
                Radius = BagRadius, Height = BagRadius * 2f,
                Material = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.09f, 0.09f) },
            },
            Position = new Vector3(0, BagHeight / 2f, 0),
        };
        AddChild(cap);
        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = BagRadius, Height = BagHeight + BagRadius },
        });
        // Siblings cannot be added while the parent is setting up children.
        CallDeferred(nameof(SetupRig));
    }

    private void SetupRig()
    {
        // Anchor body + pin joint at the top of the bag.
        var anchor = new StaticBody3D();
        GetParent().AddChild(anchor);
        anchor.GlobalPosition = AnchorPoint;
        var joint = new Generic6DofJoint3D();
        GetParent().AddChild(joint);
        joint.GlobalPosition = GlobalPosition + new Vector3(0, BagHeight / 2f + 0.12f, 0);
        joint.NodeA = joint.GetPathTo(anchor);
        joint.NodeB = joint.GetPathTo(this);
        foreach (string axis in new[] { "x", "y", "z" })
        {
            joint.Set($"linear_limit_{axis}/enabled", true);
            joint.Set($"linear_limit_{axis}/lower_distance", 0f);
            joint.Set($"linear_limit_{axis}/upper_distance", 0f);
            joint.Set($"angular_limit_{axis}/enabled", true);
            joint.Set($"angular_limit_{axis}/lower_angle", axis == "y" ? -1.2f : -0.85f);
            joint.Set($"angular_limit_{axis}/upper_angle", axis == "y" ? 1.2f : 0.85f);
        }

        _chain = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = 0.02f, BottomRadius = 0.02f, Height = 1f,
                Material = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.25f, 0.28f) },
            },
        };
        GetParent().AddChild(_chain);

        // Mount bar the anchor hangs from.
        var bar = new MeshInstance3D
        {
            Mesh = new BoxMesh
            {
                Size = new Vector3(0.06f, 0.06f, 1.1f),
                Material = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.2f, 0.24f) },
            },
        };
        GetParent().AddChild(bar);
        bar.GlobalPosition = AnchorPoint + new Vector3(0, 0.08f, -0.55f);
    }

    // Punch contact: impulse along `direction` at the bag surface point
    // facing the striker. Magnitude scales with captured wrist speed and a
    // per-type mass factor (cross/hook drive the bag, jab taps it).
    public void Strike(Vector3 direction, string punchType, float wristSpeed)
    {
        float typeFactor = punchType switch
        {
            "cross" => 1.25f, "hook" => 1.15f, "uppercut" => 1.0f, _ => 0.75f,
        };
        float impulse = Mass * 0.16f * typeFactor * Mathf.Clamp(wristSpeed, 0.6f, 3.2f);
        // Contact at fist height: upper-middle of the longer bag.
        Vector3 contact = GlobalPosition - direction.Normalized() * BagRadius
                          + Vector3.Up * 0.37f;
        ApplyImpulse(direction.Normalized() * impulse, contact - GlobalPosition);
        Strikes++;
    }

    public override void _PhysicsProcess(double delta)
    {
        MaxSwing = Mathf.Max(MaxSwing, (GlobalPosition - _rest).Length());
        if (_chain == null) return;
        Vector3 top = GlobalPosition + GlobalBasis.Y * (BagHeight / 2f + 0.1f);
        Vector3 mid = (AnchorPoint + top) / 2f;
        Vector3 span = AnchorPoint - top;
        _chain.GlobalPosition = mid;
        _chain.Scale = new Vector3(1f, span.Length(), 1f);
        if (span.Length() > 0.01f)
            _chain.GlobalBasis = Basis.LookingAt(span.Normalized(), Vector3.Right)
                                 * Basis.FromEuler(new Vector3(Mathf.Pi / 2f, 0, 0));
    }
}

using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// A burning torch of the player's own. In the left hand while that hand is free, which leaves the right to steer a one-handed weapon;
// on the belt, still alight, while both hands are needed; on the ground where it fell or was thrown, to be picked up again.
// In the dark its light shows the way and shows the one who carries it: see Seen.
public partial class HeldTorch : Node3D
{
    public enum Where { Away, Hand, Belt, Air, Ground }

    public DemoPlayer Player { get; init; }
    public Where Now { get; private set; }
    public bool Owned { get; set; } = true;         // a place can take it away: the dungeon lends one
    public float Burn { get; set; } = 1f;           // 1 fresh, 0 burnt out. A place where torches burn down sets it
    public bool Out => Now != Where.Away;
    public bool Carried => Now is Where.Hand or Where.Belt;
    public bool Lit => Out && Burn > 0f;
    public OmniLight3D Light { get; private set; }
    public Vector3 FlameAt => GlobalTransform * (Vector3.Up * Long);

    public const float Long = 0.62f;                                        // metres, grip to flame
    public const float Energy = 1.7f;                                       // of the light, fresh. Its reach is Chapter1Rules.TorchRadius
    public const float SeenLit = 1.5f, SeenDark = 0.5f, SeenDarkLow = 0.3f; // in the dark, how far off enemies see the player, against their usual sight
    public const float Dark = 0.5f;                                         // DemoPlayer.Darkness from which a torch is needed
    public const float SetsAlight = 4f, LightNear = 4f, TakesOut = 0.6f, PutsAway = 2f;    // seconds of fire on whoever a thrown one hits; metres its light still shows the player; seconds in the dark before it comes out, and in the light before it goes back

    private MeshInstance3D _flame;
    private GpuParticles3D _sparks;
    private Node3D _model;
    private int _chest = -1;
    private float _inHand, _time, _darkFor, _lightFor;
    private bool _byItself;         // the dark brought it out, so the light puts it away
    private bool _putAway;          // by the player, so the dark doesn't bring it out again
    private Vector3 _speed;

    public override void _Ready()
    {
        TopLevel = true;
        ProcessPriority = 60;       // after whatever else has the hands
        ProcessMode = ProcessModeEnum.Pausable;     // also while the player is held still for a scene
        var skeleton = Player.Weapons.Skeleton;
        for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith("Spine1")) _chest = i;
        AddChild(_model = new Node3D());
        var stick = new StandardMaterial3D { AlbedoColor = new(0.32f, 0.21f, 0.12f), Roughness = 0.9f };
        var wrap = new StandardMaterial3D { AlbedoColor = new(0.12f, 0.09f, 0.07f), Roughness = 1f };
        Part(new CylinderMesh { TopRadius = 0.019f, BottomRadius = 0.015f, Height = Long - 0.1f, RadialSegments = 8, Rings = 1 }, (Long - 0.1f) / 2f - 0.08f, stick);
        Part(new CylinderMesh { TopRadius = 0.036f, BottomRadius = 0.028f, Height = 0.14f, RadialSegments = 8, Rings = 1 }, Long - 0.12f, wrap);
        var fire = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new(1f, 0.62f, 0.22f), EmissionEnabled = true, Emission = new(1f, 0.55f, 0.18f),
            EmissionEnergyMultiplier = 3f, BillboardMode = BaseMaterial3D.BillboardModeEnum.Disabled,
        };
        _flame = Part(new SphereMesh { Radius = 0.05f, Height = 0.2f, RadialSegments = 8, Rings = 4 }, Long + 0.03f, fire);
        _model.AddChild(_sparks = new GpuParticles3D
        {
            Position = Vector3.Up * Long, Amount = 10, Lifetime = 0.7f, LocalCoords = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            DrawPass1 = new QuadMesh { Size = new(0.02f, 0.02f), Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new(1f, 0.7f, 0.3f), BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled } },
            ProcessMaterial = new ParticleProcessMaterial { Direction = Vector3.Up, Spread = 25f, InitialVelocityMin = 0.3f, InitialVelocityMax = 0.8f, Gravity = new(0f, 0.6f, 0f) },
        });
        // One light, its shadow from two sides only, not six. Torch and lamp shadows on the graphics page switches that off
        AddChild(Light = new OmniLight3D
        {
            Name = "TorchLight", LightColor = new(1f, 0.62f, 0.30f), ShadowEnabled = true, OmniShadowMode = OmniLight3D.ShadowMode.DualParaboloid,
            OmniAttenuation = 1.2f, ShadowBias = 0.08f, Position = Vector3.Up * (Long + 0.3f),
        });
        AddChild(new Interactable
        {
            Range = 2.2f, AnchorHeight = 0.4f, Called = "torch",
            Prompt = () => "Pick up the torch",
            Enabled = () => Now == Where.Ground,
            Act = () => { Now = Where.Belt; _inHand = 0f; _putAway = false; },
        });
        Visible = false;
    }

    private MeshInstance3D Part(Mesh mesh, float up, Material material)
    {
        var part = new MeshInstance3D { Mesh = mesh, Position = Vector3.Up * up, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _model.AddChild(part);
        return part;
    }

    // Out of the pack and alight. One lying somewhere is left there to burn out
    public void Raise()
    {
        if (!Owned || Carried) return;
        (Now, _inHand, _putAway, _byItself) = (Where.Belt, 0f, false, false);
    }

    public void PutAway(bool byPlayer = true)
    {
        if (!Carried) return;
        (Now, _putAway) = (Where.Away, byPlayer);
    }

    public void Drop()
    {
        if (!Carried) return;
        Vector3 from = Now == Where.Hand ? GlobalPosition : Player.GlobalPosition + Vector3.Up * 0.9f;
        (Now, _speed) = (Where.Air, Vector3.Zero);
        (GlobalPosition, GlobalBasis) = (from, Basis.Identity);
    }

    // For ClassController.ThrowOwn: it flies like anything else thrown, sets whoever it meets alight, and lies where it lands
    public void Throw(Vector3 from, Vector3 speed)
    {
        if (Now != Where.Hand) return;
        (Now, _speed) = (Where.Air, speed);
        (GlobalPosition, GlobalBasis) = (from, Basis.Identity);
    }

    // Why the left hand can't have it now
    public bool HandsFull
    {
        get
        {
            var (motor, classes) = (Player.Motor, Player.Classes);
            if (motor.IsHanging || motor.IsLimbClimbing || motor.IsRopeSwinging || motor.IsRopePulling || motor.IsOnBar || motor.IsOnPole || motor.IsOnZip || motor.IsOnPipe || motor.IsGripping) return true;
            if (Player.Kits.IsUsing || classes.HandTaken || Player.PropHands.Held != null || Player.Weapons.Current == Weapon.Hammer) return true;
            if (classes.SwordOut) return classes.Sword.Kind.Second > 0f || classes.Sword.Kind.Twin;
            return classes.BladeHeld;       // bare fists up: both are steered
        }
    }

    // How far off the player is seen, against an enemy's usual sight. 1 wherever it isn't dark
    public float Seen
    {
        get
        {
            if (Player.Darkness < Dark) return 1f;
            if (Lit && (Carried || FlameAt.DistanceTo(Player.GlobalPosition) < LightNear)) return SeenLit;
            return Player.Motor.IsCrouching ? SeenDarkLow : SeenDark;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var self = Player.Classes.Self;
        self.Shows = Seen;
        bool dark = Player.Darkness >= Dark;
        if (!Owned && Carried) Now = Where.Away;
        if (Carried && Player.IsSwimming) { PutAway(false); Player.Flash("The torch is out"); }
        if (Carried && (Player.Motor.IsRagdolling || !self.IsAlive)) Drop();
        // In the dark it comes out by itself, unless the player put it away
        _darkFor = dark && Now == Where.Away && Owned && !_putAway && !Player.IsSwimming && !Player.Motor.IsRagdolling && self.IsAlive ? _darkFor + dt : 0f;
        if (_darkFor > TakesOut) { Raise(); _byItself = true; }
        if (!dark && Now == Where.Away) _putAway = false;
        _lightFor = !dark && Carried && _byItself ? _lightFor + dt : 0f;
        if (_lightFor > PutsAway) PutAway(false);

        Visible = Out;
        if (!Out) return;
        _time += dt;
        float flicker = 0.9f + 0.1f * Mathf.Sin(_time * 23f) * Mathf.Sin(_time * 7.3f);
        Light.LightEnergy = Energy * Burn * flicker * (Now == Where.Belt && _inHand < 0.5f ? 0.8f : 1f);
        Light.OmniRange = Chapter1Rules.TorchRadius(Burn);
        _flame.Visible = _sparks.Emitting = Burn > 0f;
        _flame.Scale = new Vector3(1f, 0.85f + 0.3f * flicker, 1f) * Mathf.Lerp(0.5f, 1f, Burn);
        if (!Carried) return;

        Now = HandsFull ? Where.Belt : Where.Hand;
        _inHand = Mathf.MoveToward(_inHand, Now == Where.Hand ? 1f : 0f, dt * 4f);
        float weight = Mathf.SmoothStep(0f, 1f, _inHand);
        var skeleton = Player.Weapons.Skeleton;
        Vector3 ahead = self.Facing, side = ahead.Cross(Vector3.Up), chest = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(_chest).Origin;
        Vector3 hand = Player.Classes.Throwing ? Player.Classes.ThrowsFrom : chest + ahead * 0.3f - side * 0.36f + Vector3.Up * 0.1f;
        Vector3 belt = chest - ahead * 0.16f - side * 0.2f - Vector3.Up * 0.42f;
        if (weight > 0f) Player.Weapons.Ik.Left = new HandIK.Hand { Target = hand, Weight = weight, Joint = Vector3.Down - side * 0.6f };
        // Upright on the belt; in the hand it leans out and ahead, away from the face
        var lean = new Basis(side, Mathf.DegToRad(-14f) * weight) * new Basis(ahead, Mathf.DegToRad(-10f) * weight);
        GlobalBasis = lean * new Basis(Vector3.Up, Mathf.Atan2(ahead.X, ahead.Z));
        GlobalPosition = belt.Lerp(hand + (side * 0.05f + ahead * 0.02f) * weight, weight) - GlobalBasis.Y * 0.08f;      // in the palm, not at the wrist
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Now != Where.Air) return;
        float dt = (float)delta;
        var self = Player.Classes.Self;
        _speed += Vector3.Down * Throwables.Fall * dt;
        Vector3 from = GlobalPosition, to = from + _speed * dt;
        foreach (var foe in Area.Within(self, to + Vector3.Up * 0.1f, 0.9f))
        {
            if (Burn > 0f) foe.Ignite(SetsAlight);
            _speed = new(0f, Mathf.Min(_speed.Y, 0f), 0f);
        }
        var query = PhysicsRayQueryParameters3D.Create(from, to + _speed.Normalized() * 0.05f);
        query.Exclude = [Player.GetRid()];
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0) { GlobalPosition = to; RotateObjectLocal(Vector3.Right, dt * 9f); return; }
        Vector3 at = hit["position"].AsVector3(), normal = hit["normal"].AsVector3();
        if (normal.Y < 0.5f) { GlobalPosition = at + normal * 0.1f; _speed = new(0f, Mathf.Min(_speed.Y, 0f), 0f); return; }     // off a wall, and straight down
        // Lying on its side, the head a little up
        Now = Where.Ground;
        GlobalPosition = at + Vector3.Up * 0.03f;
        GlobalBasis = new Basis(Vector3.Up, GD.Randf() * Mathf.Tau) * new Basis(Vector3.Right, Mathf.DegToRad(80f));
    }
}

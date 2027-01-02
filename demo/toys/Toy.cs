using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

public enum ToyKind { None, Nailgun, Lasso, Flamethrower, Grease, Wand }

// Something daft to hold and use on people. RT uses it, LT does its other thing. What it leaves behind in the world looks after itself.
public abstract class Toy
{
    public DemoPlayer Player { get; init; }
    public Node3D Model { get; protected init; }        // the grip at the origin, pointing along -Z
    public abstract ToyKind Kind { get; }
    public abstract string Name { get; }
    public abstract string Use { get; }                 // what RT does now, and LT
    public abstract string Alt { get; }
    public Vector3 Muzzle { get; protected init; } = new(0f, 0.05f, -0.4f);

    protected Combatant Self => Player.Classes.Self;
    protected Node World => Player.GetParent();
    protected Vector3 Tip => Model.IsInsideTree() ? Model.ToGlobal(Muzzle) : Player.GlobalPosition + Vector3.Up * 1.3f;
    protected void Sound(string name, Vector3 at, float louder = 0f, float pitch = 1f) => Player.Weapons.Sounds?.Play(name, at, louder, pitch);

    public abstract void Tick(float dt, bool use, bool useNow, bool alt, bool altNow);      // held, and pressed this moment
    public virtual void PutAway() { }

    public readonly record struct Seen(Vector3 From, Vector3 Way, Vector3 At, Vector3 Normal, GodotObject What, CombatDummy Foe, RigidBody3D Part)
    {
        public bool Solid => What != null;
    }

    // What the middle of the screen is on, no further from the player than this. Wide: how far beside someone still counts
    protected Seen Look(float range, float wide = 0.12f, CombatDummy but = null)
    {
        var camera = Player.Camera.Camera;
        Vector3 eye = camera.GlobalPosition, way = -camera.GlobalBasis.Z;
        Vector3 from = eye + way * Mathf.Max(0f, (Player.GlobalPosition + Vector3.Up * 1.4f - eye).Dot(way));       // nothing between the camera and the player's back
        bool solid = Area.Ray(Self, from, from + way * range, out Vector3 at, out Vector3 normal, out var what, 3);
        var (foe, part, hit) = Someone(from, at, wide, but);
        return foe != null ? new(from, way, hit, -way, null, foe, part) : new(from, way, at, normal, solid ? what : null, null, null);
    }

    // The first person a line from here to there meets. Limp ones by the parts of their body
    public static (CombatDummy Foe, RigidBody3D Part, Vector3 At) Someone(Vector3 from, Vector3 to, float wide, CombatDummy but = null)
    {
        (CombatDummy, RigidBody3D, Vector3) found = default;
        float least = float.MaxValue;
        var all = Combatant.All;
        for (int i = 0; i < all.Count; i++)
        {
            var c = all[i];
            if (c.Team == 0 || c.Body is not CombatDummy dummy || dummy == but || !dummy.Visible || dummy.IsQueuedForDeletion()) continue;
            if (dummy.Doll is { } doll)
            {
                foreach (var body in doll.Bodies) Try(body.GlobalPosition, body.GlobalPosition, 0.14f, body);
                continue;
            }
            if (!c.IsAlive) continue;
            float low = c.Floored > 0f || c.Crawling ? 0.25f : c.Height - c.Radius;
            Try(dummy.GlobalPosition + Vector3.Up * 0.2f, dummy.GlobalPosition + Vector3.Up * low, c.Radius * 0.75f, null);

            void Try(Vector3 a, Vector3 b, float thick, RigidBody3D part)
            {
                var near = Geometry3D.GetClosestPointsBetweenSegments(from, to, a, b);
                if (near[0].DistanceTo(near[1]) > thick + wide || from.DistanceTo(near[0]) is var far && far >= least) return;
                (found, least) = ((dummy, part, near[0]), far);
            }
        }
        return found;
    }

    protected static MeshInstance3D Box(Vector3 at, Vector3 size, Color color, float metal = 0f) => CombatFx.Shape(new BoxMesh { Size = size }, CombatFx.Matt(color, metal), at);
    protected static MeshInstance3D Tube(Vector3 at, float radius, float length, Color color, float metal = 0f, Vector3? degrees = null)
        => CombatFx.Shape(new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = 8, Rings = 1 }, CombatFx.Matt(color, metal), at, degrees ?? new(90f, 0f, 0f));
    protected static Node3D Made(params Node3D[] parts) { var whole = new Node3D(); foreach (var part in parts) whole.AddChild(part); return whole; }

    public static readonly Color Iron = new(0.3f, 0.31f, 0.34f), Brass = new(0.72f, 0.56f, 0.25f), Wood = new(0.42f, 0.28f, 0.16f), Hemp = new(0.72f, 0.58f, 0.36f);

    public static Toy Make(ToyKind kind, DemoPlayer player) => kind switch
    {
        ToyKind.Nailgun => new Nailgun { Player = player }, ToyKind.Lasso => new Lasso { Player = player }, ToyKind.Flamethrower => new Flamethrower { Player = player },
        ToyKind.Grease => new GreaseFlask { Player = player }, ToyKind.Wand => new Wand { Player = player }, _ => null,
    };
}

// Holds the toy in the right hand, aims it where the camera looks and says what the two triggers do
public partial class ToyRig : Node3D
{
    public DemoPlayer Player { get; init; }
    public Toy Held { get; private set; }
    public ToyKind Kind => Held?.Kind ?? ToyKind.None;

    private Label _status;
    private ColorRect _mark;
    private int _chest = -1;
    private float _raised;
    private bool _used, _alted;

    public override void _Ready()
    {
        TopLevel = true;
        ProcessPriority = 60;       // after whatever else has the hands
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(_status = new Label { Visible = false, HorizontalAlignment = HorizontalAlignment.Center });
        _status.AddThemeConstantOverride("outline_size", 6);
        _status.AddThemeColorOverride("font_outline_color", Colors.Black);
        _status.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, Control.LayoutPresetMode.Minsize, 96);
        _status.GrowHorizontal = Control.GrowDirection.Both;
        layer.AddChild(_mark = new ColorRect { Visible = false, Color = new(1f, 1f, 1f, 0.85f), CustomMinimumSize = new(5f, 5f), MouseFilter = Control.MouseFilterEnum.Ignore });
        _mark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
        CombatDummy.Slammed += Slam;
    }

    public override void _ExitTree() => CombatDummy.Slammed -= Slam;

    private void Slam(CombatDummy who, float speed) => Player.Weapons.Sounds?.Play(speed > 11f ? "slam" : "body_fall", who.Doll?.Center ?? who.GlobalPosition, Mathf.Min(speed - 9f, 6f));

    public void Take(ToyKind kind)
    {
        if (kind == Kind) return;
        Held?.PutAway();
        Held?.Model.QueueFree();
        Held = Toy.Make(kind, Player);
        if (Held != null) AddChild(Held.Model);
        _status.Visible = _mark.Visible = Held != null;
        (_raised, _used, _alted) = (0f, true, true);        // a button that is down already has to be let go first
    }

    public void Tick(float dt, bool use, bool alt)
    {
        if (Held == null) return;
        Held.Tick(dt, use && !(_used && _raised == 0f), use && !_used, alt, alt && !_alted);
        (_used, _alted) = (use, alt);
        if (!use) _raised = Mathf.Max(_raised, 0.01f);
        _status.Text = MoveList.Fill($"{Held.Name}     {{{DemoPlayer.UseOrbAction}}}: {Held.Use}" + (Held.Alt == "-" ? "" : $"     {{{DemoPlayer.ToyAltAction}}}: {Held.Alt}"), Player.UsingPad);
    }

    public override void _Process(double delta)
    {
        Visible = Held != null && !Player.Motor.IsRagdolling;
        if (Held == null || Player.Weapons.Skeleton is not { } skeleton) return;
        if (_chest < 0) for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith("Spine1")) _chest = i;
        _raised = Mathf.Min(1f, _raised + (float)delta * 5f * (_raised > 0f ? 1f : 0f));
        var camera = Player.Camera.Camera;
        Vector3 ahead = Self.Facing, side = ahead.Cross(Vector3.Up), chest = skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(_chest).Origin;
        Vector3 wrist = chest + ahead * 0.4f + side * 0.2f + Vector3.Up * (0.14f + 0.25f * -camera.GlobalBasis.Z.Y);
        if (!Player.Motor.IsRagdolling) Player.Weapons.Ik.Right = new HandIK.Hand { Target = wrist, Weight = Mathf.SmoothStep(0f, 1f, Mathf.Max(_raised, 0.01f)), Joint = Vector3.Down + side * 0.5f };
        Vector3 at = camera.GlobalPosition - camera.GlobalBasis.Z * 14f, grip = wrist + ahead * 0.07f;
        LookAtFromPosition(grip, at, Vector3.Up);
    }

    private Combatant Self => Player.Classes.Self;
}

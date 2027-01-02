using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourDialogue;
using Rideables;
using SteamWagon;

// The workshop south of the smithy and the dealer at its door. Ask for a vehicle and it is brought round wherever it was left: the door goes
// up, a hand drives it out on its own wheels and steam, and leaves it in a free place by the road.
public partial class VehicleWorkshop : Node3D
{
    // All from the world's corner. The door looks west, at the road
    public static readonly Vector3 Lane = new(112.4f, 0.05f, 185.8f), Bay = new(112.4f, 0.05f, 189.9f), DealerAt = new(105f, 0f, 181.7f);
    private const float West = 106.6f, East = 118f, North = 180f, South = 192f, Eaves = 4.5f, Ridge = 7f;
    private const float DoorWide = 5.2f, DoorHigh = 3.7f, OpensIn = 2.4f, Ahead = 3f, ShowsFor = 1.9f, PatienceFor = 30f;

    // Where one can be left, and the way there. The first is best
    public static readonly (Vector3 At, bool North, Vector3[] Way)[] Places =
    [
        (new(100.5f, 0.05f, 199.5f), false, [new(106.5f, 0f, 185.8f), new(103.7f, 0f, 186.3f), new(101.5f, 0f, 187.9f), new(100.4f, 0f, 190.6f), new(100.3f, 0f, 194f), new(100.5f, 0f, 199.5f)]),
        (new(100.5f, 0.05f, 171f), true, [new(106.5f, 0f, 185.8f), new(103.7f, 0f, 185.3f), new(101.5f, 0f, 183.7f), new(100.4f, 0f, 181f), new(100.3f, 0f, 177f), new(100.5f, 0f, 171f)]),
        (new(100.5f, 0.05f, 215f), false, [new(103.5f, 0f, 185.8f), new(99.6f, 0f, 187f), new(97.2f, 0f, 190.2f), new(96.3f, 0f, 194f), new(96.3f, 0f, 202f), new(98.4f, 0f, 205.5f), new(100.4f, 0f, 209f), new(100.5f, 0f, 215f)]),
    ];

    public OpenWorld World { get; init; }
    public Townsfolk Dealer { get; private set; }
    public Townsfolk Hand { get; private set; }             // who drives them out
    public float DoorOpen { get; private set; }             // 0..1
    public IRideable Bringing { get; private set; }
    public CameraShot Shot { get; private set; }
    public int Place { get; private set; }
    public string Ended { get; private set; } = "";         // how the last one came: driven, skipped or put there
    public event Action<IRideable> Brought;

    private enum Step { None, Asked, Door, Drive, Stop }
    private Step _step;
    private float _for, _wants, _stuck;
    private Conversation _talk;
    private bool _met;
    private int _mark;
    private (Vector3 From, Vector3 Look) _seen;
    private uint _people;
    private readonly List<Node3D> _slats = new();
    private CollisionShape3D _shut;
    private OmniLight3D _lamp;

    private DemoPlayer Player => World.Player;
    private Vector3 Global(Vector3 at) => World.At(at);          // above the ground there
    public IRideable Named(string which) => which switch { "jeep" => World.Jeep, "wagon" => World.Wagon, _ => World.Motorcycle };

    public override void _Ready()
    {
        Position = new(0f, Land.Level(DealerAt.X, DealerAt.Z), 0f);       // it is level all round the door
        Build();
        AddChild(Dealer = new Townsfolk { Name = "Dealer", Town = true, Floor = World.Floor, Called = "Vehicle dealer", Shirt = new(0.5f, 0.3f, 0.14f), Pants = new(0.16f, 0.14f, 0.13f), Size = 1.02f });
        Dealer.Into(Global(DealerAt), Vector3.Left, "stand", 0f);
        Dealer.AddChild(new Interactable { Called = "Vehicle dealer", Prompt = () => "Talk", Act = Talk, Enabled = () => Player.Ride == null && Bringing == null && _talk == null && _step == Step.None });
        AddChild(Hand = new Townsfolk { Name = "Hand", Town = true, Floor = World.Floor, Called = "Workshop hand", Shirt = new(0.26f, 0.3f, 0.36f), Pants = new(0.2f, 0.16f, 0.12f) });
        Hand.Park();
    }

    private void Talk()
    {
        if (World.Fights().Any(at => at.DistanceTo(Player.GlobalPosition) < 30f)) { Player.Flash("Not while fighting"); return; }
        Dealer.Face(Player.GlobalPosition);
        var state = new DialogueState();
        _talk = Conversation.Start(this, Player, "res://dialogue/open_world/dealer.dialogue", _met ? "again" : "start", state, () =>
        {
            (_talk, _met) = (null, true);
            foreach (string which in new[] { "jeep", "wagon", "motorcycle" }) if (state.HasFlag(which)) { Bring(which); return; }
        }, ("dealer", Dealer));
    }

    // ---------- bringing one round ----------
    public bool Bring(string which)
    {
        var ride = Named(which);
        if (Bringing != null || ride.Occupied) return false;
        var body = (Node3D)ride;
        var others = new Node3D[] { World.Jeep, World.Wagon, World.Motorcycle, World.Horse }.Where(o => o != body).ToArray();
        // The next one free; if somebody has left things in all of them, whatever stands in the first is moved to the yard
        Place = Array.FindIndex(Places, p => others.All(o => o.GlobalPosition.DistanceTo(Global(p.At)) > 6.5f));
        if (Place < 0) Place = 0;
        foreach (var other in others)
            if (Local(other) is var at && at.X is > West and < East && at.Z is > North and < South && other != World.Jeep) Put(other, WagonYard.Stand, 0f);
            else if (other == World.Jeep && at.DistanceTo(Lane) < 4f) Put(other, Bay, Mathf.Pi * 0.5f);
        (Bringing, _step, _for, _mark, _stuck) = (ride, Step.Asked, 0f, 0, 0f);
        Serve(ride);
        Put(body, Lane, Mathf.Pi * 0.5f);
        ride.Enter(Hand);
        Hand.Seated(ride.Seat, ride.Pose, () => ride.PoseAt);
        if (ride is Wagon wagon) (_people, wagon.People) = (wagon.People, 0u);       // the lane is kept clear for it, and nobody waits behind a door for ever
        // Out of the way, on the far side of the dealer
        Player.GlobalPosition = Global(DealerAt + new Vector3(-0.1f, 0.05f, -1.7f));
        Dealer.Go([], Vector3.Right * 0.4f + Vector3.Back, "talk", 0f);
        Shot = CameraShot.Follow(Player, this, Film, () => { Shot = null; if (_step is not (Step.None or Step.Stop)) Skip("skipped"); });
        return true;
    }

    private Vector3 Local(Node3D who) { Vector3 at = who.GlobalPosition - World.GlobalPosition; return at with { Y = at.Y - Land.Level(at.X, at.Z) }; }

    // Filled, lit and in steam, and what was missing or broken put back in working order
    private void Serve(IRideable ride)
    {
        var boiler = ride is Wagon car ? car.Boiler : World.Motorcycle.Engine.Boiler;
        if (ride is Wagon wagon) SteamGarage.WagonCondition.Of(wagon)?.Patch();
        boiler.Load(new SteamPower.Boiler(boiler.Tuning).Save());
    }

    private void Put(Node3D who, Vector3 at, float yaw)
    {
        if (who is Wagon car) car.PutAt(Global(at), yaw);
        else if (who is SteamMotorcycles.SteamMotorcycle bike) bike.PutAt(Global(at), yaw);
        else who.GlobalTransform = new(new Basis(Vector3.Up, yaw), Global(at));
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _for += dt;
        bool busy = _step is Step.Door or Step.Drive or Step.Stop || Hand.Visible && _step != Step.Asked;
        _wants = busy || InDoorway() ? 1f : 0f;
        float was = DoorOpen;
        DoorOpen = Mathf.MoveToward(DoorOpen, _wants, dt / OpensIn);
        if (was != DoorOpen) Hang();
        if (was is 0f or 1f && was != DoorOpen) Player.HitSounds.Play("gate_chain", Global(new(West, 3f, Lane.Z)), -6f, was == 0f ? 0.8f : 0.7f);

        switch (_step)
        {
            case Step.Asked when _for > ShowsFor: Go(Step.Door); break;
            case Step.Door when DoorOpen >= 1f && _for > OpensIn + 0.3f:
                Whistle(true);
                Go(Step.Drive);
                break;
            case Step.Drive: Steer(dt); break;
            case Step.Stop when _for > 1.5f: Done(); break;
        }
        // Held where it is: the brake on till it stands
        if (_step is Step.Asked or Step.Door or Step.Stop) Bringing.Drive(new DriveInput(Bringing is Wagon { RoadSpeed: > 0.4f } ? Vector2.Down : Vector2.Zero, false, 0f), dt);
        // Back to work, and the door down behind them
        if (_step == Step.None && Hand.Visible && !Hand.Walking) Hand.Park();
    }

    private void Go(Step to) => (_step, _for) = (to, 0f);

    private void Whistle(bool on)
    {
        if (Bringing is Wagon car) car.Engine.Whistling = on; else World.Motorcycle.Engine.Whistling = on;
    }

    // The hands on the wheel: towards a point on the way a little ahead, slower for the bend, and stopped at its end
    private void Steer(float dt)
    {
        if (_for > 0.7f) Whistle(false);
        var body = (Node3D)Bringing;
        var way = Places[Place].Way;
        Vector3 at = Local(body) with { Y = 0f }, nose = (-body.GlobalBasis.Z with { Y = 0f }).Normalized();
        float speed = Bringing.Going.Length(), left = (way[^1] - at).Dot((way[^1] - way[^2]).Normalized());
        while (_mark < way.Length - 1 && at.DistanceTo(way[_mark]) < Ahead) _mark++;
        Vector3 to = way[_mark];
        if (_mark == way.Length - 1) to += (way[^1] - way[^2]).Normalized() * Ahead;      // straight at the last
        bool last = _mark == way.Length - 1;
        if (last && left < (Bringing is Wagon ? 0.3f : 0.6f)) { Go(Step.Stop); return; }
        float off = nose.SignedAngleTo((to - at).Normalized(), Vector3.Up);
        float want = last ? Mathf.Clamp(left * 0.8f, Bringing is Wagon ? 0.8f : 1.5f, 3.6f) : Mathf.Abs(off) > 0.35f ? 2.6f : 3.6f;
        if (Bringing is Wagon)
            Bringing.Drive(new DriveInput(new(Mathf.Clamp(-off * 2.2f, -1f, 1f), speed < want ? -Mathf.Clamp((want - speed) * 0.7f, 0.2f, 0.8f) : speed > want + 0.3f ? Mathf.Clamp(speed - want, 0.2f, 1f) : 0f), false, 0f), dt);
        else
        {
            Vector3 dir = (to - at).Normalized() * (want / World.Motorcycle.Cruise);
            Bringing.Drive(new DriveInput(new(dir.X, dir.Z), false, 0f), dt);
        }
        // Something in the way, or it can't get along: it is put there, rather than wait
        _stuck = speed < 0.2f && _for > 3f ? _stuck + dt : 0f;
        if (_stuck > 3f || _for > PatienceFor) Skip("put there");
    }

    // Straight to the end of it
    public void Skip(string how = "skipped")
    {
        if (Bringing == null) return;
        var (at, north, _) = Places[Place];
        Put((Node3D)Bringing, at, north ? 0f : Mathf.Pi);
        Whistle(false);
        Done(how);
    }

    private void Done(string how = "driven")
    {
        var (ride, place) = (Bringing, Places[Place]);
        if (ride is Wagon car) car.People = _people;
        ride.Leave();
        (_step, Bringing, Ended) = (Step.None, null, how);
        // Down on the left of it, and back in through the door
        Node3D body = (Node3D)ride;
        Vector3 off = body.GlobalPosition + body.GlobalBasis.X * (place.North ? 2.3f : -2.3f);
        Hand.Seated(null);
        Hand.Into(World.At(off.X - World.GlobalPosition.X, 0f, off.Z - World.GlobalPosition.Z), Vector3.Right, "stand", 0f);
        Hand.Go([Global(new(104.5f, 0f, place.North ? 183f : 188.5f)), Global(new(West, 0f, Lane.Z)), Global(new(West + 4.5f, 0f, Lane.Z))], Vector3.Right, "stand", 0f);
        Dealer.Go([], Vector3.Left, "stand", 0f);
        Vector3 to = body.GlobalPosition - Player.GlobalPosition;
        Player.Rotation = new(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
        var shot = Shot;
        Shot = null;
        shot?.End();
        Brought?.Invoke(ride);
    }

    // ---------- the camera ----------
    private (Vector3, Vector3) Film(float gone)
    {
        var body = (Node3D)Bringing;
        if (body == null) return _seen;
        Vector3 car = body.GlobalPosition + Vector3.Up * 1.2f, door = Global(new(West, 1.7f, Lane.Z));
        switch (_step)
        {
            case Step.Asked:        // the dealer, and the door beyond
                return _seen = (Global(DealerAt + new Vector3(-2.5f + _for * 0.12f, 1.62f, -1.3f)), Global(DealerAt + new Vector3(0.3f, 1.35f, 0.6f)));
            case Step.Door:         // low in front of it as it goes up
                return _seen = (Global(new(97.4f + _for * 0.35f, 1f, Lane.Z + 1.4f)), door + Vector3.Up * 0.2f);
            case Step.Drive or Step.Stop:
                // From beside the lane as it comes out, then from ahead of where it stops
                var (at, north, _) = Places[Place];
                float along = north ? -1f : 1f;
                if (_mark < 4) return _seen = (Global(new(98.2f, 1.5f, Lane.Z - along * 3.6f)), car);
                return _seen = (Global(at + new Vector3(-4.6f, 1.5f, along * 5.5f)), car);
            default: return _seen;
        }
    }

    // ---------- the door ----------
    private const int Slats = 5;
    private const float Slat = DoorHigh / Slats, Bend = 0.45f;

    private bool InDoorway()
    {
        foreach (var who in new Node3D[] { Player, World.Jeep, World.Wagon, World.Motorcycle, World.Horse })
            if (Local(who) is var at && Mathf.Abs(at.X - West) < (who is Wagon ? 3.4f : 1.6f) && Mathf.Abs(at.Z - Lane.Z) < DoorWide * 0.5f + 0.3f) return true;
        // Nobody is shut in: from inside it opens when one comes near
        return Local(Player) is var me && me.X is > West and < West + 4f && Mathf.Abs(me.Z - Lane.Z) < 3f;
    }

    // Each slat runs up its rails, round the bend and back under the roof
    private void Hang()
    {
        float gone = Mathf.SmoothStep(0f, 1f, DoorOpen) * (DoorHigh + 0.2f);
        for (int i = 0; i < _slats.Count; i++)
        {
            float along = (i + 0.5f) * Slat + gone, over = along - DoorHigh, arc = Bend * Mathf.Pi * 0.5f;
            Vector3 at;
            float lean;
            if (over <= 0f) (at, lean) = (new(0f, along, 0f), 0f);
            else if (over < arc) { lean = over / Bend; at = new(Bend * (1f - Mathf.Cos(lean)), DoorHigh + Bend * Mathf.Sin(lean), 0f); }
            else (at, lean) = (new(Bend + over - arc, DoorHigh + Bend, 0f), Mathf.Pi * 0.5f);
            _slats[i].Transform = new(new Basis(Vector3.Forward, lean), new Vector3(West + 0.16f, 0f, Lane.Z) + at);
        }
        _shut.Disabled = DoorOpen > 0.5f;
    }

    public void Lit(float lamps) { if (_lamp != null) _lamp.LightEnergy = 0.9f + lamps * 0.5f; }

    // ---------- the building ----------
    private void Build()
    {
        var planks = GD.Load<Material>(OpenWorld.Folder + "/textures/planks.tres");
        var beam = GD.Load<Material>(OpenWorld.Folder + "/textures/beam.tres");
        var cobble = GD.Load<Material>(OpenWorld.Folder + "/textures/cobble.tres");
        var rock = GD.Load<Material>(OpenWorld.Folder + "/textures/rock.tres");
        var iron = new StandardMaterial3D { AlbedoColor = new(0.24f, 0.25f, 0.27f), Roughness = 0.5f, Metallic = 0.4f };
        var brass = new StandardMaterial3D { AlbedoColor = new(0.72f, 0.52f, 0.24f), Roughness = 0.4f, Metallic = 0.5f };
        var sets = new Dictionary<Material, SurfaceTool>();
        void Add(Material of, Mesh mesh, Transform3D at)
        {
            if (!sets.TryGetValue(of, out var set)) { sets[of] = set = new SurfaceTool(); set.Begin(Mesh.PrimitiveType.Triangles); }
            set.AppendFrom(mesh, 0, at);
        }
        void Box(Material of, Vector3 at, Vector3 size, Basis? turned = null) => Add(of, new BoxMesh { Size = size }, new(turned ?? Basis.Identity, at));
        var body = new StaticBody3D { Name = "Walls" };
        AddChild(body);
        void Solid(Vector3 at, Vector3 size, Basis? turned = null) => body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Transform = new(turned ?? Basis.Identity, at) });
        void Wall(Vector3 at, Vector3 size) { Box(planks, at, size); Solid(at, size); }

        float midX = (West + East) * 0.5f, midZ = (North + South) * 0.5f, deep = East - West, wide = South - North;
        float doorN = Lane.Z - DoorWide * 0.5f, doorS = Lane.Z + DoorWide * 0.5f;
        Box(cobble, new(midX - 0.4f, -0.02f, midZ), new(deep + 1.2f, 0.1f, wide + 0.3f));
        Box(cobble, new(102.6f, -0.03f, Lane.Z), new(7.4f, 0.1f, 6.2f));                   // the apron out to the road
        // Stone to the knee, planks above it, posts at the corners and by the door
        foreach (float z in new[] { North, South }) { Wall(new(midX, Eaves * 0.5f, z), new(deep, Eaves, 0.24f)); Box(rock, new(midX, 0.4f, z), new(deep + 0.1f, 0.8f, 0.4f)); }
        Wall(new(East, Eaves * 0.5f, midZ), new(0.24f, Eaves, wide));
        Box(rock, new(East, 0.4f, midZ), new(0.4f, 0.8f, wide + 0.3f));
        foreach (var (from, to) in new[] { (North, doorN), (doorS, South) })
        {
            Wall(new(West, Eaves * 0.5f, (from + to) * 0.5f), new(0.24f, Eaves, to - from));
            Box(rock, new(West, 0.4f, (from + to) * 0.5f), new(0.4f, 0.8f, to - from));
        }
        Wall(new(West, (DoorHigh + Eaves) * 0.5f, Lane.Z), new(0.24f, Eaves - DoorHigh, DoorWide));
        foreach (float x in new[] { West, East }) foreach (float z in new[] { North, South }) Box(beam, new(x, Eaves * 0.5f, z), new(0.4f, Eaves, 0.4f));
        foreach (float z in new[] { doorN, doorS }) Box(beam, new(West, DoorHigh * 0.5f + 0.1f, z), new(0.42f, DoorHigh + 0.2f, 0.3f));
        Box(beam, new(West, DoorHigh + 0.1f, Lane.Z), new(0.44f, 0.34f, DoorWide + 0.6f));
        // Gables, in steps too fine to see under the roof's edge
        foreach (float x in new[] { West, East })
            for (int i = 0; i < 10; i++)
            {
                float up = (Ridge - Eaves) / 10f, narrow = wide * (1f - (i + 0.5f) / 10f);
                Box(planks, new(x, Eaves + (i + 0.5f) * up, midZ), new(0.24f, up, narrow));
            }
        // The roof, its beams and the rails for the door
        float slope = Mathf.Atan2(Ridge - Eaves, wide * 0.5f), length = new Vector2(Ridge - Eaves, wide * 0.5f).Length() + 0.7f;
        foreach (float side in new[] { -1f, 1f })
        {
            var turned = new Basis(Vector3.Right, side * slope);
            var at = new Vector3(midX, (Ridge + Eaves) * 0.5f + 0.02f, midZ + side * wide * 0.25f) + turned * new Vector3(0f, 0f, side * 0.3f);
            Box(beam, at, new(deep + 1.4f, 0.16f, length), turned);
            Solid(at, new(deep + 1.4f, 0.16f, length), turned);
            Box(iron, new(West + 2.3f, DoorHigh + Bend + 0.08f, Lane.Z + side * (DoorWide * 0.5f + 0.04f)), new(4.4f, 0.06f, 0.06f));
            Box(iron, new(West + 0.22f, DoorHigh * 0.5f, Lane.Z + side * (DoorWide * 0.5f + 0.04f)), new(0.06f, DoorHigh, 0.06f));
        }
        foreach (float x in new[] { West + 3.8f, West + 7.6f }) Box(beam, new(x, Eaves, midZ), new(0.24f, 0.28f, wide));
        // A bench along the back with a vice and tools over it, spare wheels, a stack of crates
        Box(beam, new(East - 0.6f, 0.9f, 184.5f), new(0.8f, 0.1f, 5f));
        foreach (float z in new[] { 182.2f, 184.5f, 186.8f }) Box(beam, new(East - 0.6f, 0.43f, z), new(0.7f, 0.86f, 0.12f));
        Solid(new(East - 0.6f, 0.47f, 184.5f), new(0.8f, 0.95f, 5f));
        Box(iron, new(East - 0.7f, 1.05f, 183.2f), new(0.24f, 0.2f, 0.16f));
        for (int i = 0; i < 6; i++) Box(iron, new(East - 0.16f, 1.9f, 182.8f + i * 0.55f), new(0.03f, 0.3f + 0.12f * (i % 3), 0.06f));
        for (int i = 0; i < 3; i++)
        {
            var lies = new Basis(Vector3.Right, Mathf.Pi * 0.5f + 0.14f);
            Add(beam, new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 0.14f, RadialSegments = 20, Rings = 1 }, new(lies, new(108.2f + i * 1.15f, 0.5f, North + 0.33f)));
            Add(brass, new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.2f, RadialSegments = 12, Rings = 1 }, new(lies, new(108.2f + i * 1.15f, 0.5f, North + 0.36f)));
        }
        foreach (var (at, size) in new[] { (new Vector3(113.4f, 0.45f, 181f), 0.9f), (new Vector3(114.4f, 0.4f, 181f), 0.8f), (new Vector3(113.8f, 1.22f, 181f), 0.64f) }) { Box(planks, at, Vector3.One * size); Solid(at, Vector3.One * size); }
        // Over the door, a board with a wheel on it
        Box(beam, new(West - 0.2f, 5.1f, Lane.Z), new(0.1f, 0.95f, 4f));
        foreach (float side in new[] { -1.5f, 1.5f })
        {
            Vector3 hub = new(West - 0.28f, 5.1f, Lane.Z + side);
            Add(brass, new TorusMesh { InnerRadius = 0.25f, OuterRadius = 0.33f, Rings = 24, RingSegments = 8 }, new(new Basis(Vector3.Back, Mathf.Pi * 0.5f), hub));
            for (int i = 0; i < 4; i++) Box(brass, hub, new(0.04f, 0.54f, 0.04f), new Basis(Vector3.Right, i * Mathf.Pi * 0.25f));
        }
        AddChild(new Label3D { Text = "VEHICLES", FontSize = 120, PixelSize = 0.0042f, Modulate = new(0.95f, 0.8f, 0.5f), OutlineSize = 0, DoubleSided = false, Position = new(West - 0.27f, 5.1f, Lane.Z), RotationDegrees = new(0f, -90f, 0f) });
        foreach (var (of, set) in sets)
        {
            set.Index();
            AddChild(new MeshInstance3D { Mesh = set.Commit(), MaterialOverride = of });
        }
        // The door, slat by slat, with an iron strap on each
        for (int i = 0; i < Slats; i++)
        {
            var slat = new Node3D { Name = $"Slat{i}" };
            AddChild(slat);
            slat.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.1f, Slat - 0.02f, DoorWide - 0.06f) }, MaterialOverride = planks });
            foreach (float z in new[] { -1.7f, 0f, 1.7f }) slat.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.13f, Slat - 0.06f, 0.1f) }, MaterialOverride = iron, Position = new(0f, 0f, z) });
            _slats.Add(slat);
        }
        var door = new AnimatableBody3D { Name = "Door" };       // one that moves: no winch hooks onto it
        AddChild(door);
        door.AddChild(_shut = new CollisionShape3D { Shape = new BoxShape3D { Size = new(0.24f, DoorHigh, DoorWide) }, Position = new(West + 0.1f, DoorHigh * 0.5f, Lane.Z) });
        Hang();
        AddChild(_lamp = new OmniLight3D { Position = new(West + 5f, 3.9f, Lane.Z), OmniRange = 11f, LightColor = new(1f, 0.76f, 0.45f), LightEnergy = 0.9f, ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 60f });
    }
}

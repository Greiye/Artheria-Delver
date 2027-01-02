using System;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourDialogue;

// The coffee shop on the corner of the market: its keeper, what is ordered at the counter or at the hatch on the lane, the chairs, the door and
// the lights. The house itself is in cell_1_1 and is made by tools/town/houses.gd. All places here are in its own axes: the front is +Z.
public partial class CoffeeShop : Node3D
{
    public static readonly Vector3 Stands = new(71f, 0.05f, 89.5f);
    public static readonly float Turned = Mathf.Pi * 0.5f;
    public const float SeatHigh = 0.49f, SipsFor = 3f;              // m; seconds in a chair before the coffee has done its work
    public const int Worth = 1;                                     // endurance, until the next part of the day
    private const float SwingsIn = 0.8f, WideOpen = 1.66f;          // s; radians
    private static readonly Vector3 KeeperAt = new(-1.95f, 0.02f, 0.1f), Counter = new(-0.75f, 0f, 0.1f), Hatch = new(-3.5f, 0f, 0f), Hinge = new(-0.51f, 0f, 4.93f);

    // x, z, the turn in degrees, and whether there is a table in front. The same as seats() and inside_seats() in houses.gd
    private static readonly (float X, float Z, float Turn, bool Table)[] Chairs =
    [
        (-2.3f, 8f, 0f, true), (-3.05f, 7.2f, -90f, true), (1.9f, 7.9f, 0f, true), (2.65f, 7.1f, 90f, true), (-0.5f, 9.7f, 0f, true),
        (-1.25f, 9f, -90f, true), (-2.9f, 10.3f, 0f, true), (-3.65f, 9.6f, -90f, true), (2.3f, 10.1f, 0f, true), (3.05f, 9.4f, 90f, true),
        (-1.75f, 2.6f, 180f, true), (1.75f, 4.05f, 0f, true), (2.4f, 3.35f, 90f, true), (1.05f, 1.5f, -90f, true), (2.45f, 1.55f, 90f, true), (-0.35f, -2.6f, 20f, false),
    ];

    public OpenWorld World { get; init; }
    public Townsfolk Keeper { get; private set; }
    public Node3D[] Seats { get; private set; }
    public CampSeat Sitting { get; private set; }
    public bool HasCup { get; private set; }
    public int Lift { get; private set; }                           // what the last cup still gives
    public bool IsOpen => World.Segment != Segment.Night;
    public float DoorOpen { get; private set; } = 1f;               // 0..1

    private DemoPlayer Player => World.Player;
    private readonly ShaderMaterial _look = GD.Load<ShaderMaterial>("res://demo/town/town.tres");
    private readonly OmniLight3D[] _lamps = new OmniLight3D[2];
    private AnimatableBody3D _door;
    private MeshInstance3D _cup;
    private Conversation _talk;
    private TownSpot _held;
    private Tween _turning;
    private bool _met, _someone;
    private float _check, _sips;
    private ulong _rose;
    private int _seat = -1, _hand = -1;

    public override void _Ready()
    {
        (Position, Rotation) = (Stands + Vector3.Up * Land.Level(Stands.X, Stands.Z), new(0f, Turned, 0f));
        AddChild(Keeper = new Townsfolk { Name = "Keeper", Town = true, Called = "Coffee maker", Shirt = new(0.16f, 0.26f, 0.42f), Pants = new(0.24f, 0.16f, 0.1f) });
        Behind();
        foreach (var (name, at) in new[] { ("Counter", Counter), ("Hatch", Hatch) })
            AddChild(new Interactable { Name = name, Called = "Coffee maker", Position = at, AnchorHeight = 1.25f, Range = 2f, Prompt = () => "Order", Act = () => Order(name == "Hatch"), Enabled = () => Free && Keeper.Visible });

        Seats = new Node3D[Chairs.Length];
        for (int i = 0; i < Chairs.Length; i++)
        {
            int n = i;
            var (x, z, turn, _) = Chairs[i];
            AddChild(Seats[i] = new Node3D { Name = $"Seat{i}", Position = new(x, 0f, z), RotationDegrees = new(0f, turn, 0f) });
            Seats[i].AddChild(new Interactable { Called = "Chair", AnchorHeight = 0.8f, Range = 1.3f, Prompt = () => HasCup ? "Sit down and drink" : "Sit down", Act = () => Sit(n), Enabled = () => Free && !Taken(n) });
        }

        AddChild(_door = new AnimatableBody3D { Name = "Door", Position = Hinge, SyncToPhysics = false });
        _door.AddChild(new MeshInstance3D { Mesh = GD.Load<Mesh>("res://demo/town/meshes/coffee_door.res"), VisibilityRangeEnd = 60f });
        _door.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(1.05f, 2.3f, 0.1f) }, Position = new(0.54f, 1.15f, 0f) });
        AddChild(new Interactable { Called = "Coffee shop door", Position = new(0f, 0f, 5.2f), Prompt = () => "Try the door", Act = () => Player.Flash("Closed until morning"), Enabled = () => Free && DoorOpen == 0f });
        Swing();

        AddChild(_cup = new MeshInstance3D { Name = "Cup", Mesh = GD.Load<Mesh>("res://demo/town/meshes/coffee_cup.res"), TopLevel = true, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        // Two lights for the rooms, without shadows, and out from afar
        for (int i = 0; i < 2; i++)
            AddChild(_lamps[i] = new OmniLight3D { Position = new(-0.2f, i == 0 ? 2.2f : 5f, 0.6f), OmniRange = 6.5f, LightColor = new(1f, 0.8f, 0.55f), ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 25f, DistanceFadeLength = 8f });
        Write("The Long Way Up\n\nCoffee\nCoffee with honey\nBread and cheese", new(-2.55f, 1.95f, 1.9f), new(0f, 90f, 0f), 30);
        Write("The Long\nWay Up\n\ncoffee\nmorning\nto dusk", new(1.05f, 0.56f, 6.55f), new(0f, 20f, 0f), 30, 0.19f, -14f);
        Write("READING ROOM\n\nBorrow one, leave one.\n\nFound: one left glove,\nstill warm. Ask below.\n\nBoots off the chairs.", new(1.9f, 4.55f, 4.4f), new(0f, 180f, 0f), 24);
    }

    private void Write(string words, Vector3 at, Vector3 turn, int size, float ahead = 0f, float lean = 0f)
    {
        var sign = new Label3D { Text = words, Position = at, RotationDegrees = turn, PixelSize = 0.0025f, FontSize = size, OutlineSize = 0, Modulate = new(0.94f, 0.89f, 0.78f), Shaded = true, AlphaCut = Label3D.AlphaCutMode.Discard, VisibilityRangeEnd = 12f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(sign);
        sign.TranslateObjectLocal(new(0f, 0f, ahead));
        sign.RotateObjectLocal(Vector3.Right, Mathf.DegToRad(lean));
    }

    private bool Free => Player.Ride == null && Sitting == null && _talk == null && Player.Classes.Self.IsAlive && Engine.GetPhysicsFrames() - _rose > 15;
    private bool Fight() => World.Fights().Any(at => at.DistanceTo(GlobalPosition) < 30f);
    private void Behind() => Keeper.Into(ToGlobal(KeeperAt), GlobalBasis.X, "stand", 0f);

    // ---------- the part of the day ----------
    public void Set(Segment now, bool atOnce)
    {
        WearOff();
        var (glow, lamps) = now switch
        {
            Segment.Dusk => (new Vector2(0.9f, 1.1f), 1.5f),
            Segment.Night => (new Vector2(0f, 1.1f), 0f),           // only the keeper is still up, at the top
            _ => (Vector2.Zero, 0.9f),
        };
        _turning?.Kill();
        _turning = CreateTween().SetParallel();
        float takes = atOnce ? 0.001f : 2.5f;
        _turning.TweenProperty(_look, "shader_parameter/glow", glow, takes);
        foreach (var lamp in _lamps) _turning.TweenProperty(lamp, "light_energy", lamps, takes);
    }

    private void WearOff()
    {
        var rested = Player.Classes.Self.Stats.Rested;
        if (Lift > 0) rested[Stat.Endurance] = Mathf.Max(0, rested[Stat.Endurance] - Lift);
        Lift = 0;
    }

    // ---------- coffee ----------
    private void Order(bool outside)
    {
        if (Fight()) { Player.Flash("Not while fighting"); return; }
        Keeper.Go([], (outside ? -1f : 1f) * GlobalBasis.X, "talk", 0f);
        Keeper.Face(Player.GlobalPosition);
        var state = new DialogueState();
        _talk = Conversation.Start(this, Player, "res://dialogue/open_world/coffeekeeper.dialogue", HasCup ? "holding" : _met ? "again" : "start", state, () =>
        {
            (_talk, _met, _rose) = (null, true, Engine.GetPhysicsFrames());
            Keeper.Go([], GlobalBasis.X, "stand", 0f);
            if (state.HasFlag("coffee")) Serve();
        }, ("coffeekeeper", Keeper));
    }

    public void Serve()
    {
        HasCup = true;
        Player.HitSounds.Play("bench_put", Player.GlobalPosition + Vector3.Up, -12f, 1.5f);
        Player.Flash("Coffee. Sit down with it");
    }

    private bool Taken(int seat)
    {
        Vector3 at = Seats[seat].GlobalPosition;
        return World.Town.About.Any(p => p.Body.Place.DistanceTo(at) < 0.7f || p.Spot is { } spot && spot.GlobalPosition.DistanceTo(at) < 0.5f);
    }

    public void Sit(int seat)
    {
        if (Fight()) { Player.Flash("Not now: a fight is near"); return; }
        // Nobody else comes to sit here meanwhile
        _held = World.Town.SpotAt(Seats[seat].GlobalPosition);
        if (_held != null) _held.Held = true;
        (_seat, _sips) = (seat, 0f);
        AddChild(Sitting = new CampSeat { Name = "Sitting", Player = Player, Seat = Seats[seat], High = SeatHigh, Backed = true, Hurry = Fight, Then = Rose });
    }

    private void Rose()
    {
        if (_held != null) _held.Held = false;
        if (_sips >= SipsFor) HasCup = false;
        (Sitting, _held, _seat, _rose) = (null, null, -1, Engine.GetPhysicsFrames());
    }

    private void Drink()
    {
        Player.Eat();
        if (Lift > 0) { Player.Flash("Good coffee"); return; }
        Lift = Worth;
        Player.Classes.Self.Stats.Rested[Stat.Endurance] += Worth;
        Player.Flash($"Coffee: Endurance +{Worth} until the next part of the day");
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Sitting != null && HasCup && _sips < SipsFor && (_sips += dt) >= SipsFor) Drink();
        if ((_check -= dt) < 0f)
        {
            _check = 0.25f;
            // Nobody comes or goes in sight
            if (IsOpen != Keeper.Visible && _talk == null && World.Town.Unseen(ToGlobal(KeeperAt))) { if (IsOpen) Behind(); else Keeper.Park(); }
            _someone = Inside(Player.GlobalPosition) || World.Town.About.Any(p => Inside(p.Body.Place) || p.Spot is { } spot && Inside(spot.GlobalPosition));
        }
        float to = IsOpen || _someone ? 1f : 0f, was = DoorOpen;
        if (was == to) return;
        DoorOpen = Mathf.MoveToward(was, to, dt / SwingsIn);
        if (was is 0f or 1f) Player.HitSounds.Play("door_swing", ToGlobal(Hinge), -8f, 1f);
        Swing();
    }

    private void Swing() => _door.Rotation = new(0f, WideOpen * Mathf.SmoothStep(0f, 1f, DoorOpen), 0f);

    // While the door stands open the doorstep counts too, so that it shuts on nobody
    private float Front => DoorOpen > 0f ? 6.2f : 4.7f;
    public bool Inside(Vector3 global)
    {
        Vector3 at = ToLocal(global);
        return Mathf.Abs(at.X) < 2.9f && at.Z > -5f && at.Z < Front && at.Y is > -0.5f and < 6f;
    }

    // In the hand, level however the arm swings; on the table for whoever sits at one
    public override void _Process(double delta)
    {
        _cup.Visible = HasCup;
        if (!HasCup) return;
        if (_seat >= 0 && Chairs[_seat].Table) { _cup.GlobalTransform = Seats[_seat].GlobalTransform.TranslatedLocal(new(0.12f, 0.765f, -0.5f)); return; }
        var skeleton = Player.Animator.Sounds?.Skeleton;
        if (skeleton != null && _hand < 0) for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith("RightHand")) _hand = i;
        Vector3 at = skeleton == null || _hand < 0 ? Player.GlobalPosition + Player.GlobalBasis * new Vector3(0.25f, 1f, -0.35f) : skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(_hand) * new Vector3(0f, 0.08f / skeleton.GlobalBasis.Scale.X, 0f);
        _cup.GlobalTransform = new(new Basis(Vector3.Up, Player.GlobalRotation.Y), at);
    }

    public override void _ExitTree()
    {
        _look.SetShaderParameter("glow", Vector2.Zero);
        if (IsInstanceValid(Player)) WearOff();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// Every obstacle of the test map once, in a random order, along one long track beside it.
// The same seed always gives the same order.
public partial class RandomCourse : Node3D
{
    [Export] public DemoPlayer Player { get; set; }
    [Export] public Vector3 Start { get; set; } = new(-60f, 0f, 90f);  // the track runs along +X from here
    [Export] public float Width { get; set; } = 44f;

    // Names: how the obstacle's nodes in the test map begin. From, Yaw: where the player comes to it from.
    // Make: one that is not on the map that way, built here instead: on the ground ahead of the player, who comes along -Z
    // Gear: what is lent for it, from its start to its end
    public readonly record struct Obstacle(string Title, string Names, Vector3 From = default, float Yaw = 0f, Func<Node3D[]> Make = null, Lent Gear = Lent.None);
    public enum Lent { None, Line, Gloves, Limbs }
    public const string Title = "Procedural Generation Course";

    private const float East = -Mathf.Pi / 2f;

    public static readonly Obstacle[] All =
    {
        new("Mantle", "Mantle_", new(0f, 0f, -4f), 0f),
        new("Wall kicks", "KickWall_", new(11.75f, 0f, -3f), 0f),
        new("Climb and drop", "Step_ DropTower", new(-16f, 0f, 1f), 0f),
        new("Gap", "Gap", new(0f, 0f, 6f), Mathf.Pi),
        new("Wall-runs", "RunWall_", new(31.2f, 0f, 23f), 0f),
        new("Slide", "SlideBar SlideTunnel", new(-28f, 0f, 12f), 0f),
        new("Ledges", "ClimbWall Ledge_ MagicLedge_", new(-2f, 0f, -20f), 0f),
        new("Vaults", "Vault_", new(-31f, 0f, 26f), East),
        new("Precision jumps", "Precision Post_", new(-39f, 0f, -34f), East),
        new("Beam", "Beam", new(-38f, 0f, -37.5f), East),
        new("Crouch and crawl", "CrouchGap CrawlGap", new(-35f, 0f, -28f), East),
        new("Swinging bars", "Swing Bar", new(-4.5f, 0f, -34f), East),
        new("Pole", "Pole", new(18f, 0f, -34f), East),
        new("Knife wall", "KnifeWall", new(29.5f, 0f, 36f), East),
        new("Targets", "Target_", new(17f, 0f, 36f), East),
        new("Moving targets", "Spinner Slider_", new(-32f, 0f, 36f), East),
        new("Steps", "StepUp_", new(8.8f, 0f, -28f), East),
        new("Log and sloped block", "Log SlopedBlock", new(15.8f, 0f, -28f), East),
        new("Round tower", "RoundTower", new(13f, 0f, -17.6f), 0f),
        new("Stairs", "Stair", new(16.5f, 0f, -22f), East),
        new("Cat leap", "Cat", new(34f, 0f, -34f), East),
        new("Tic-tac", "Tic", new(40f, 0f, -26f), East),
        new("Zip line", "Zip", new(32.5f, 0f, -18f), East),
        new("Pipe", "Pipe", new(37f, 0f, -10f), East),
        new("Corner", "Corner", new(39f, 0f, -3f), East),
        new("Squeeze", "Squeeze", new(41f, 0f, 8f), East),
        new("Window", "Window", new(39f, 0f, 14f), East),
        new("Falling", "Fall", new(-28f, 0f, 16f), -East),
        new("Rope swing", "", Make: () => [Block("SwingStep_1", 0f, 1.5f, -2.5f, 5f, 1.5f), Block("SwingStep_2", 0f, 3f, -4f, 5f, 1.5f), Block("SwingRoof", 0f, 4.5f, -7f, 5f, 4.5f),
            Block("SwingWall_L", -7.5f, 13f, -26f, 3f, 40f), Block("SwingWall_R", 7.5f, 13f, -26f, 3f, 40f)], Gear: Lent.Line),
        new("Grapple pull", "", Make: () => [Block("PullTower", 0f, 5f, -14f, 5f, 5f)], Gear: Lent.Line),
        new("Plain wall", "", Make: () => [Block("GloveWall", 0f, 5f, -3f, 9f, 2f)], Gear: Lent.Gloves),
        new("Limb climbing", "", Make: () => [new ClimbingWall { Name = "LimbWall", Size = new(8f, 4.5f), Position = new(0f, 0f, -2f) }], Gear: Lent.Limbs),
    };

    public ulong Seed { get; private set; }
    public IReadOnlyList<string> Order => _order;
    public IReadOnlyList<Node3D> Placed => _placed;
    public float Length { get; private set; }

    private readonly List<string> _order = new();
    private readonly List<Node3D> _placed = new();

    public void Build(ulong seed)
    {
        foreach (var child in GetChildren()) child.Free();
        _order.Clear();
        _placed.Clear();
        _lends.Clear();
        Seed = seed;
        var rng = new RandomNumberGenerator { Seed = seed };
        var left = new List<Obstacle>(All);
        // A fresh copy, so nothing that has happened on the map (scores, shots) comes along
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        var source = map.GetNode("Course");

        float at = 3f;
        while (left.Count > 0)
        {
            int pick = rng.RandiRange(0, left.Count - 1);
            var obstacle = left[pick];
            left.RemoveAt(pick);
            string[] names = obstacle.Names.Split(' ');
            var from = new Transform3D(new Basis(Vector3.Up, obstacle.Yaw), obstacle.From).AffineInverse();
            var group = new Node3D { Name = obstacle.Title.Replace(' ', '_') };
            Aabb? size = null;
            foreach (var made in obstacle.Make?.Invoke() ?? [])
            {
                var bounds = made.Transform * Bounds(made);
                size = size?.Merge(bounds) ?? bounds;
                group.AddChild(made);
            }
            if (obstacle.Names != "") foreach (var node in source.GetChildren().OfType<Node3D>().Where(n => names.Any(p => n.Name.ToString().StartsWith(p))).ToArray())
            {
                source.RemoveChild(node);
                node.Owner = null;
                node.Transform = from * node.Transform;
                var bounds = node.Transform * Bounds(node);
                size = size?.Merge(bounds) ?? bounds;
                group.AddChild(node);
            }
            Aabb box = size ?? default;
            at += Mathf.Max(0f, box.End.Z);
            group.Transform = new Transform3D(new Basis(Vector3.Up, East), Start + Vector3.Right * at);
            group.SetMeta("bounds", box);
            AddChild(group);
            _order.Add(obstacle.Title);
            _placed.Add(group);
            if (obstacle.Gear != Lent.None) _lends.Add((obstacle.Gear, Start.X + at - 2f, Start.X + at - box.Position.Z + 1f));
            group.AddChild(Sign($"{_order.Count} of {All.Length}: {obstacle.Title}", new Vector3(0f, 2.9f, 0f)));
            at += Mathf.Max(0f, -box.Position.Z) + 5f;
        }
        map.Free();

        Length = at + 5f;
        AddChild(new CsgBox3D { Name = "Track", Size = new Vector3(Length + 6f, 1f, Width), Position = Start + new Vector3(Length * 0.5f, -0.5f, 0f), UseCollision = true, Material = Warehouse.Concrete });
        AddChild(new Warehouse { Name = "Hall", Size = new Vector3(Length + 14f, 18f, Width + 4f), Position = Start + new Vector3(Length * 0.5f, -0.01f, 0f) });
        AddChild(Sign("Finish", Start + new Vector3(Length - 3f, 2.9f, 0f)));
    }

    // Builds a new layout and puts the player at its start, at the agility they have
    public void Go(ulong seed)
    {
        Build(seed);
        if (DemoPlayer.YardRules) Player.RunAs(Player.Motor.Row.Rating);
        Player.Task = $"{Title} {seed}: every obstacle once. The line, the gloves and limb climbing are lent where they are needed";
        Player.GoTo(Start + new Vector3(0.5f, 0.1f, 0f), East, Player.Motor.Row.Rating);
    }

    private readonly List<(Lent Gear, float From, float To)> _lends = new();
    private Lent _lent;
    public override void _PhysicsProcess(double delta)
    {
        if (_lends.Count == 0 && _lent == Lent.None) return;
        Vector3 at = Player.GlobalPosition;
        var gear = Lent.None;
        if (Mathf.Abs(at.Z - Start.Z) < Width * 0.5f) foreach (var (what, from, to) in _lends) if (at.X > from && at.X < to) gear = what;
        if (gear == _lent) return;
        Wear(_lent, false);
        Wear(_lent = gear, true);
    }

    private void Wear(Lent gear, bool on)
    {
        if (gear == Lent.Line) Player.WearsLine = on;
        else if (gear == Lent.Gloves) Player.WearsGloves = on;
        else if (gear == Lent.Limbs) Player.Motor.LimbClimbing = on;
    }

    // On the ground, by its middle
    private static CsgBox3D Block(string name, float x, float high, float z, float wide, float deep)
        => new() { Name = name, Size = new(wide, high, deep), Position = new(x, high * 0.5f, z), UseCollision = true, Material = YardModel.Block };

    private static Label3D Sign(string text, Vector3 at) => new()
    {
        Text = text, Position = at, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        PixelSize = 0.005f, FontSize = 40, OutlineSize = 12, VisibilityRangeBegin = 2f, VisibilityRangeEnd = 30f,
    };

    internal static Aabb Bounds(Node3D node)
    {
        static Aabb Centred(Vector3 size) => new(size * -0.5f, size);
        switch (node)
        {
            case CsgBox3D box: return Centred(box.Size);
            case CsgCylinder3D round: return Centred(new Vector3(round.Radius * 2f, round.Height, round.Radius * 2f));
            case CsgPolygon3D slab:
                float minX = slab.Polygon.Min(p => p.X), maxX = slab.Polygon.Max(p => p.X), maxY = slab.Polygon.Max(p => p.Y);
                return new Aabb(new Vector3(minX, 0f, -slab.Depth), new Vector3(maxX - minX, maxY, slab.Depth));
            case ClimbingWall wall: return new Aabb(new Vector3(wall.Size.X * -0.5f, 0f, -wall.Thickness), new Vector3(wall.Size.X, wall.Size.Y, wall.Thickness + 0.1f));
            case ParkourMovement.ZipLine line: return new Aabb(Vector3.Zero, Vector3.Zero).Expand(line.End);
        }
        foreach (var shape in node.GetChildren().OfType<CollisionShape3D>())
            if (shape.Shape is CylinderShape3D rod) return shape.Transform * Centred(new Vector3(rod.Radius * 2f, rod.Height, rod.Radius * 2f));
        float side = node is Target target ? 0.6f + target.Travel : 1.6f;
        return new Aabb(new Vector3(-side, 0f, -0.6f), new Vector3(side * 2f, 3f, 1.2f));
    }
}

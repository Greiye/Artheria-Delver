using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;
using Rideables;

// The open world's heights: the ground is where Land says, things stand on it, every road can be driven both ways by everything that drives,
// and the castle is reached by its road and by the ledges. With only=<part> after -- just that part.
public partial class HillTownTest : OpenWorldProbe
{
    // The roads' corners, as in tools/open_world/heights.py
    private static readonly (string Name, Vector2[] Way)[] Roads =
    [
        ("the street", [new(96, 236), new(96, 190), new(96, 130), new(96, 100), new(96, 60), new(96, 16)]),
        ("the castle road", [new(92, 11.6f), new(64, 9), new(48, -3.5f), new(34, -8), new(22, -42), new(36, -74), new(52, -93), new(80, -96), new(91, -84)]),
        ("the farm road", [new(74, 96), new(50, 96), new(30, 97), new(28, 104), new(28, 134), new(28, 170), new(28, 215), new(34, 225.3f), new(62, 222), new(86, 222.5f)]),
        ("the bridge road", [new(102, 224), new(122, 224), new(158, 224), new(194, 224), new(201, 219), new(202, 196), new(202, 160), new(202, 110)]),
        ("the cliff road", [new(160, 96), new(190, 96), new(200, 88), new(202, 60), new(202, 14)]),
    ];

    private static bool Only(string part) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("only=")) is not { } only || only[5..].Split(',').Contains(part);

    private static bool Trace => OS.GetCmdlineUserArgs().Contains("trace");

    protected override async Task Run()
    {
        Player.UseClass("Parkour");
        World.Town.ProcessMode = ProcessModeEnum.Disabled;
        foreach (var person in World.Town.People) person.Body.Park();
        if (Only("ground")) await Grounds();
        if (Only("stands")) await Stands();
        if (Only("climb")) await Climb();
        foreach (string ride in new[] { "motorcycle", "jeep", "wagon", "horse" }) if (Only(ride)) await Drive(ride);
    }

    // Everywhere, and close on both sides of each border
    private async Task Grounds()
    {
        var dice = new RandomNumberGenerator { Seed = 3 };
        float off = 0f, steepest = 0f;
        int missed = 0, asked = 0;
        foreach (var cell in World.Cells.Cells.ToArray())
        {
            Vector3 corner = new(cell.X * 64f, 0f, cell.Y * 64f);
            await Visit(cell);
            var body = World.Cells.Root(cell).GetNode<StaticBody3D>("Ground");
            for (int i = 0; i < 60; i++)
            {
                float x = i < 20 ? (i % 2 == 0 ? 0.01f : 63.99f) : dice.RandfRange(0f, 64f), z = i is >= 10 and < 30 ? (i % 2 == 0 ? 0.01f : 63.99f) : dice.RandfRange(0f, 64f);
                Vector3 at = corner + new Vector3(x, 0f, z);
                float high = Land.Height(at.X, at.Z);
                var ray = PhysicsRayQueryParameters3D.Create(World.GlobalPosition + at with { Y = high + 1f }, World.GlobalPosition + at with { Y = high - 1f }, 1);
                // Past whatever stands there
                var not = new Godot.Collections.Array<Rid>();
                Godot.Collections.Dictionary hit;
                while ((hit = body.GetWorld3D().DirectSpaceState.IntersectRay(ray)).Count > 0 && !((Node)hit["collider"].AsGodotObject()).IsInGroup("ground")) { not.Add(hit["rid"].AsRid()); ray.Exclude = not; }
                asked++;
                if (hit.Count == 0) { missed++; GD.Print($"      no ground at {at} {high:0.0}"); } else { float by = Mathf.Abs(hit["position"].AsVector3().Y - World.GlobalPosition.Y - high); if (by > 0.05f) GD.Print($"      {by:0.00} off at {at}, slope {Mathf.RadToDeg(Vector3.Up.AngleTo(hit["normal"].AsVector3())):0}"); off = Mathf.Max(off, by); }
            }
        }
        Check("the ground is whole, and where it is said to be", missed == 0 && off < 0.03f, $"{missed} of {asked} missed, {off:0.000} m off at most");
        (string Name, Vector2[] Way)[] middles =
        [
            ("the street", [new(96, 236), new(96, 14)]), ("the west road", [new(22, 96), new(124, 96)]), ("the farm road", [new(28, 100), new(28, 226), new(62, 222), new(96, 222.6f)]),
            ("the bridge road", [new(98, 224), new(222, 224)]), ("the east road", [new(154, 96), new(202, 96)]), ("the cliff road", [new(202, 222), new(202, 8)]), ("the ramp", [new(224, 10), new(224, 78)]), Roads[1],
        ];
        foreach (var (name, way) in middles)
            for (int i = 1; i < way.Length; i++)
                for (float t = 0f; t < 1f; t += 2f / way[i].DistanceTo(way[i - 1]))
                {
                    Vector2 a = way[i - 1].Lerp(way[i], t), b = a + (way[i] - way[i - 1]).Normalized() * 3f;
                    if (Mathf.Abs(a.X - 140f) > 16f && Mathf.Abs(b.X - 140f) > 16f) { float by = Mathf.RadToDeg(Mathf.Atan(Mathf.Abs(Land.Height(a.X, a.Y) - Land.Height(b.X, b.Y)) / 3f)); if (by > 13f) GD.Print($"      {by:0.0} degrees on {name} at {a}"); steepest = Mathf.Max(steepest, by); }
                }
        Check("no road is steeper than 13 degrees", steepest < 13f, $"{steepest:0.0}");
    }

    private async Task Visit(Vector2I cell)
    {
        Player.GlobalPosition = World.GlobalPosition + new Vector3(cell.X * 64f + 32f, 60f, cell.Y * 64f + 32f);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(2);
    }

    // What is within reach, for a message
    private string Near(Vector3 at, float reach)
    {
        var ask = new PhysicsShapeQueryParameters3D { Shape = new SphereShape3D { Radius = reach }, Transform = new(Basis.Identity, at + Vector3.Up), CollisionMask = 0xffffffff };
        return string.Join(", ", World.GetWorld3D().DirectSpaceState.IntersectShape(ask).Select(h => $"{((Node)h["collider"].AsGodotObject()).Name}"));
    }

    // Nothing hangs in the air or is buried
    private async Task Stands()
    {
        string hangs = "", sunk = "";
        int seen = 0;
        string[] own = ["Ground", "Water", "Dock", "Jetty", "Bridge", "Rail", "Post", "Castle", "Ledge", "Lily", "Pier"], onTop = ["Crate", "Goods", "Awning", "Bell", "Hut", "Sack", "Spyglass", "Bench"];
        foreach (var cell in World.Cells.Cells.ToArray())
        {
            await Visit(cell);
            foreach (var node in World.Cells.Root(cell).GetChildren().OfType<StaticBody3D>())
            {
                string name = node.Name.ToString();
                if (own.Any(name.StartsWith) || onTop.Any(name.StartsWith)) continue;
                var shape = node.GetChildren().OfType<CollisionShape3D>().First();
                Aabb box = shape.GlobalTransform * shape.Shape.GetDebugMesh().GetAabb();
                // By what is seen of it, where that is one thing
                if (node.GetNodeOrNull<MeshInstance3D>("Mesh") is { Mesh: not null } seen_) box = seen_.GlobalTransform * seen_.Mesh.GetAabb();
                Vector3 middle = box.GetCenter() - World.GlobalPosition;
                float ground = Land.Level(middle.X, middle.Z);
                seen++;
                float foot = box.Position.Y - World.GlobalPosition.Y;
                if (foot > ground + 0.35f) hangs += $" {cell.X},{cell.Y}/{name} {foot - ground:0.0}";
                if (foot < ground - Mathf.Max(1f, box.Size.Y * 0.5f)) sunk += $" {cell.X},{cell.Y}/{name} {ground - foot:0.0} of {box.Size.Y:0.0}";
            }
        }
        Check("nothing hangs in the air", hangs == "", $"{seen} looked at{hangs}");
        var far = SceneTuning.GraphicsSettings.Distance;
        int was = far.Now;
        SceneTuning.GraphicsSettings.Set(far, 0);
        await Frames(2);
        float shut = GetViewport().GetWorld3D().Environment.FogDepthEnd;
        SceneTuning.GraphicsSettings.Set(far, was);
        await Frames(2);
        Check("the fog shuts before a short view distance cuts the hills off", shut is > 0f and <= 120f && GetViewport().GetWorld3D().Environment.FogDepthEnd > shut, $"{shut:0} m");
        Check("and nothing is buried", sunk == "", sunk);
    }

    private async Task Climb()
    {
        Player.GoTo(World.At(93.2f, 0.1f, 7f), 0f, 8);
        World.Cells.Settle(Player.GlobalPosition);
        World.Cells.Settle(World.At(92f, 0f, -52f));
        await Frames(20);
        float best = 0f;
        for (int i = 0; i < 60 * 70 && best < 39.8f; i++)
        {
            Steer(new(92f, 0f, -30f), false);
            // One press for each jump, held
            if (Player.IsOnFloor() && i % 40 == 0) Input.ActionPress(ButtonMap.Id("jump")); else if (i % 40 == 30) Input.ActionRelease(ButtonMap.Id("jump"));
            await Frames(1);
            if (Trace && i % 60 == 0) GD.Print($"      {Me} {Player.GlobalPosition.Y - World.GlobalPosition.Y:0.0} floor {Player.IsOnFloor()} ledge {Player.Motor.IsOnLedge} mantle {Player.Motor.IsMantling}");
            if (Player.IsOnFloor()) best = Mathf.Max(best, Player.GlobalPosition.Y);
        }
        Loose();
        Input.ActionRelease(ButtonMap.Id("jump"));
        Check("up the ledges from the street to the castle", best > 39.8f && Me.Z < -18f, $"{best:0.0} m, {Me}");
    }

    private async Task Drive(string which)
    {
        IRideable ride = which switch { "horse" => World.Horse, "jeep" => World.Jeep, "wagon" => World.Wagon, _ => World.Motorcycle };
        var body = (Node3D)ride;
        foreach (var (name, way) in Roads.Where(r => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("road=")) is not { } road || r.Name.Contains(road[5..])))
            foreach (bool back in new[] { false, true })
            {
                var path = back ? way.Reverse().ToArray() : way;
                Vector2 first = path[0], next = path[1];
                float yaw = Mathf.Atan2(first.X - next.X, first.Y - next.Y);
                World.Cells.Settle(World.At(first.X, 0f, first.Y));
                if (ride is SteamWagon.Wagon car) car.PutAt(World.At(first.X, 0.1f, first.Y), yaw);
                else if (ride is SteamMotorcycles.SteamMotorcycle bike) bike.PutAt(World.At(first.X, 0.05f, first.Y), yaw);
                else (body.GlobalPosition, body.Rotation) = (World.At(first.X, 0.05f, first.Y), new(0f, yaw, 0f));
                // The ones that aren't driven are out of the way
                foreach (var other in new Node3D[] { World.Horse, World.Jeep, World.Wagon, World.Motorcycle }) if (other != body) Away(other);
                Player.GoTo(World.At(first.X, 0.1f, first.Y) + new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw)) * 2.6f, yaw, 8);
                await Frames(10);
                if (!Player.GetOn(ride)) { Check($"{which}: on for {name}", false, Player.RideNote); continue; }
                var boiler = ride is SteamWagon.Wagon steam ? steam.Boiler : ride is SteamMotorcycles.SteamMotorcycle two ? two.Engine.Boiler : null;
                boiler?.Load(new SteamPower.Boiler(boiler.Tuning).Save());
                int spent = 0;
                float upright = 1f, low = 0f;
                string stuck = "";
                for (int i = 1; i < path.Length && stuck == ""; i++)
                {
                    int left = 60 * 30;
                    while (new Vector2(Me.X, Me.Z).DistanceTo(path[i]) > (ride == World.Horse ? 3f : 4.5f) && left-- > 0 && Player.Ride == ride)
                    {
                        Vector3 to = new(path[i].X, 0f, path[i].Y);
                        if (ride is SteamWagon.Wagon) Wheel(ride, to); else Steer(to, false, ride == World.Horse ? 1f : 0.6f);
                        await Frames(1);
                        if (Trace && spent % 60 == 0) GD.Print($"      {Me} speed {ride.Going.Length():0.0} steam {boiler?.Pressure:0.00} nose {-body.GlobalBasis.Z} to {path[i]} forward {Input.GetActionStrength(ButtonMap.Id("forward")):0.0} {(ride is SteamWagon.Wagon w ? $"balked {w.Balked} brake {w.Braking:0.0} chest {w.Engine.Chest:0.0} touching {string.Join(',', w.GetCollidingBodies().Select(b => b.Name))} under {string.Join(' ', w.Wheels.Select(k => $"{k.Compression:0.00}/{k.SlipForward:0.0}"))}" : "")}");
                        spent++;
                        upright = Mathf.Min(upright, body.GlobalBasis.Y.Y);
                        low = Mathf.Min(low, Local(body.GlobalPosition).Y);
                    }
                    if (left <= 0 || Player.Ride != ride) stuck = $"stuck at {Me} before {path[i]}, going {ride.Going.Length():0.0}, near {Near(body.GlobalPosition, 2f)}";
                }
                Loose();
                Check($"{which}: {name}{(back ? ", back" : "")}", stuck == "" && low > -0.8f && upright > 0.8f, $"{spent / 60f:0} s, upright {upright:0.00}, lowest {low:0.0} {stuck}");
                Player.ThrowOff();
                await Frames(2);
            }
    }

    private void Away(Node3D other)
    {
        Vector3 at = World.At(other == World.Horse ? 60f : other == World.Jeep ? 66f : other == World.Wagon ? 72f : 78f, 0.1f, 205f);
        if (other is SteamWagon.Wagon car) car.PutAt(at, 0f); else if (other is SteamMotorcycles.SteamMotorcycle bike) bike.PutAt(at, 0f); else other.GlobalPosition = at;
    }

    // Hands on the wheel, slower for a bend
    private void Wheel(IRideable ride, Vector3 to)
    {
        var body = (Node3D)ride;
        Vector3 nose = (-body.GlobalBasis.Z with { Y = 0f }).Normalized(), way = ((to - Me) with { Y = 0f }).Normalized();
        float off = nose.SignedAngleTo(way, Vector3.Up), speed = ride.Going.Length(), want = Mathf.Abs(off) > 0.3f ? 3f : 6f;
        void Hold(string action, float much) { if (much > 0.01f) Input.ActionPress(ButtonMap.Id(action), Mathf.Min(much, 1f)); else Input.ActionRelease(ButtonMap.Id(action)); }
        Hold("left", off * 2f); Hold("right", -off * 2f);
        Hold("forward", speed < want ? (want - speed) * 0.8f : 0f); Hold("backward", speed > want + 1f ? (speed - want) * 0.3f : 0f);
    }
}

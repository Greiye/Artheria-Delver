using System;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using Rideables;
using SteamPower;

// The boiler and engine by themselves, the wagon on a bare floor, and then in the open world with somebody driving it.
public partial class SteamWagonTest : OpenWorldProbe
{
    private static void Wait(Boiler boiler, float seconds, float drawn = 0f, float blast = 0f) { for (int i = 0; i < seconds * 10f; i++) boiler.Step(0.1f, drawn * 0.1f, blast); }

    private void Steam()
    {
        var boiler = new Boiler();
        Check("starts in steam", Mathf.Abs(boiler.Pressure - 12f) < 0.1f && boiler.Lit, $"{boiler.Pressure:0.0} bar");
        Wait(boiler, 1200f);
        Check("left alone for 20 minutes it keeps its pressure", boiler.Pressure is > 11f and < 13.2f, $"{boiler.Pressure:0.0} bar, coal {boiler.BunkerLevel:0.00}");
        boiler = new();
        Wait(boiler, 60f, 0.25f, 1f);
        Check("worked hard the pressure falls", boiler.Pressure is > 2f and < 11f, $"{boiler.Pressure:0.0} bar after a minute at 0.25 kg/s");
        float low = boiler.Pressure;
        Wait(boiler, 90f);
        Check("and comes back with a rest", boiler.Pressure > low + 1f, $"{low:0.0} to {boiler.Pressure:0.0} bar");

        int blew = 0;
        boiler = new(new BoilerTuning { Working = 14f });
        boiler.Blew += on => { if (on) blew++; };
        boiler.Stokes = false;
        for (int i = 0; i < 6; i++) { while (boiler.Fire < boiler.Tuning.FireFull * 0.99f && boiler.Shovel()) { } Wait(boiler, 60f, 0f, 1f); }
        Check("the safety valve holds it down", blew > 0 && boiler.Pressure < 13.6f, $"lifted {blew} times, {boiler.Pressure:0.0} bar");

        int melted = 0;
        boiler = new();
        boiler.Melted += () => melted++;
        boiler.TakeWater(-1000f);
        Wait(boiler, 600f, 0.25f, 1f);
        Check("run dry, the plug melts and the fire goes out", melted == 1 && !boiler.Lit && boiler.PlugMelted);
        Check("and it won't light without water", !boiler.Light());
        boiler.TakeWater(1000f);
        Check("but does with it", boiler.Light() && boiler.Lit && !boiler.PlugMelted);
        Wait(boiler, 120f);
        Check("and has steam again within 2 minutes", boiler.Pressure > 3f, $"{boiler.Pressure:0.0} bar");

        boiler = new() { };
        boiler.TakeCoal(-1000f);
        Wait(boiler, 3000f, 0.05f, 0.5f);
        Check("without coal it dies down", boiler.Pressure < 2f, $"{boiler.Pressure:0.0} bar");
        var kept = boiler.Save();
        var other = new Boiler();
        other.Load(kept);
        Check("saved and loaded it is the same", other.Save() == kept);

        // A fifth of the size behaves the same
        var big = new Boiler(); var small = new Boiler(new BoilerTuning().Scaled(0.2f));
        Wait(big, 60f, 0.2f, 1f); Wait(small, 60f, 0.04f, 1f);
        Check("scaled down it keeps its pressure alike", Mathf.Abs(big.Pressure - small.Pressure) < 0.1f, $"{big.Pressure:0.00} and {small.Pressure:0.00} bar");

        float Torque(float regulator, float reverser, float spin) { var e = new SteamEngine(new Boiler()) { Regulator = regulator, Reverser = reverser }; return e.Turn(0.001f, spin); }
        Check("pulls hardest standing still", Torque(1f, 1f, 0f) > Torque(1f, 1f, 40f) && Torque(1f, 1f, 40f) > Torque(1f, 1f, 90f), $"{Torque(1f, 1f, 0f):0} {Torque(1f, 1f, 40f):0} {Torque(1f, 1f, 90f):0} Nm");
        Check("the reverser turns it round, and in the middle it does nothing", Mathf.IsEqualApprox(Torque(1f, -1f, 0f), -Torque(1f, 1f, 0f)) && Torque(1f, 0f, 0f) == 0f && Torque(0f, 1f, 0f) == 0f);
        var engine = new SteamEngine(new Boiler()) { Regulator = 1f, Reverser = 1f };
        int chuffs = 0;
        engine.Chuffed += _ => chuffs++;
        for (int i = 0; i < 1000; i++) engine.Turn(0.01f, Mathf.Tau);
        Check("two chuffs a turn", chuffs is 19 or 20 or 21, $"{chuffs} in ten turns");
    }

    private Node3D _floor;
    private SteamWagon.Wagon Fresh(Func<Vector3, bool> shuns = null)
    {
        _floor?.QueueFree();
        AddChild(_floor = new Node3D { Position = new(-3000f, 0f, 0f) });
        Slab(new(0f, -0.5f, 0f), new(800f, 1f, 800f));
        var wagon = new SteamWagon.Wagon { Position = new(0f, 0.02f, 0f), Shuns = shuns };
        _floor.AddChild(wagon);
        return wagon;
    }

    private StaticBody3D Slab(Vector3 at, Vector3 size, Vector3 turned = default)
    {
        var body = new StaticBody3D { Position = at, RotationDegrees = turned };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _floor.AddChild(body);
        return body;
    }

    private async Task<float> Drives(SteamWagon.Wagon wagon, float pull, bool fast, float seconds, float steer = 0f, Func<bool> until = null)
    {
        (wagon.Pull, wagon.Fast, wagon.Steer) = (pull, fast, steer);
        for (int i = 0; i < seconds * 60f; i++) { await Frames(1); if (until?.Invoke() ?? false) return i / 60f; }
        return seconds;
    }

    private async Task Driving()
    {
        var wagon = Fresh();
        await Frames(120);
        float sag = 0f;
        foreach (var wheel in wagon.Wheels) sag = Mathf.Max(sag, Mathf.Abs(wheel.Node.Position.Y - wheel.Rest.Y));
        Check("stands level on its springs and is fixed there", wagon.Parked && Mathf.Abs(wagon.Position.Y) < 0.03f && sag < 0.03f && wagon.GlobalBasis.Y.Y > 0.9995f, $"height {wagon.Position.Y:0.000}, sag {sag:0.000}");

        await Drives(wagon, 1f, false, 12f);
        Check("cruises at 6.5 m/s", wagon.RoadSpeed is > 5.4f and < 6.7f, $"{wagon.RoadSpeed:0.0} m/s");
        float most = 0f, took = await Drives(wagon, 1f, true, 25f, 0f, () => wagon.RoadSpeed > 10f);
        await Drives(wagon, 1f, true, 8f, 0f, () => { most = Mathf.Max(most, wagon.RoadSpeed); return false; });
        Check("tops out at about 40 km/h", most is > 10f and < 11.6f, $"{most * 3.6f:0} km/h, {took:0.0} s from a cruise to 36");
        Check("in a straight line", Mathf.Abs(wagon.Position.X) < 0.5f, $"{wagon.Position.X:0.00} m off");
        float from = wagon.Position.Z, speed = wagon.RoadSpeed;
        await Drives(wagon, -1f, false, 8f, 0f, () => wagon.RoadSpeed < 0.3f);
        Check("stops from there in under 20 m", from - wagon.Position.Z is > 5f and < 20f, $"{from - wagon.Position.Z:0.0} m from {speed:0.0} m/s");
        await Drives(wagon, -1f, false, 6f);
        Check("held back, it goes backwards", wagon.RoadSpeed is < -1.8f and > -3.3f, $"{wagon.RoadSpeed:0.0} m/s");

        // Turning
        wagon = Fresh();
        await Drives(wagon, 0.5f, false, 6f);
        Vector3 at = wagon.Position;
        float low = 1f, wide = 0f;
        await Drives(wagon, 0.5f, false, 22f, 1f, () => { low = Mathf.Min(low, wagon.GlobalBasis.Y.Y); wide = Mathf.Max(wide, wagon.Position.X - at.X); return false; });
        Check("turns right in under 20 m, on its wheels", wide is > 6f and < 20f && low > 0.97f, $"{wide:0.0} m across, up {low:0.000}");
        await Drives(wagon, 1f, true, 10f);
        low = 1f;
        await Drives(wagon, 1f, true, 6f, -1f, () => { low = Mathf.Min(low, wagon.GlobalBasis.Y.Y); return false; });
        await Drives(wagon, 1f, true, 3f, 1f, () => { low = Mathf.Min(low, wagon.GlobalBasis.Y.Y); return false; });
        Check("full lock at full speed doesn't turn it over", low > 0.94f, $"up {low:0.000}");

        // A hill
        wagon = Fresh();
        Slab(new(0f, 0f, -40f), new(12f, 1f, 60f), new(10f, 0f, 0f));
        await Drives(wagon, 1f, true, 30f, 0f, () => wagon.Position.Y > 4f);
        Check("climbs 1 in 6", wagon.Position.Y > 4f, $"{wagon.Position.Y:0.0} m up at {wagon.RoadSpeed:0.0} m/s");
        await Drives(wagon, 0f, false, 4f);
        Vector3 stood = wagon.Position;
        await Frames(180);
        Check("and stays where it is left on it", stood.DistanceTo(wagon.Position) < 0.05f, $"{stood.DistanceTo(wagon.Position):0.000} m");

        // Into a wall
        wagon = Fresh();
        Slab(new(0f, 2f, -60f), new(30f, 4f, 0.2f));
        float bump = 0f;
        wagon.Bumped += (lost, _) => bump = Mathf.Max(bump, lost);
        await Drives(wagon, 1f, true, 14f);
        Check("a thin wall stops it", wagon.Position.Z > -59f && bump > 3f && !wagon.Fallen, $"at {wagon.Position.Z:0.0}, lost {bump:0.0} m/s");

        // Weight on what it stands on
        wagon = Fresh();
        var plank = new RigidBody3D { Mass = 400f, Position = new(0f, 0.35f, -14f) };
        plank.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(4f, 0.12f, 7f) } });
        Slab(new(0f, 0.1f, -14f), new(4f, 0.3f, 0.3f));
        _floor.AddChild(plank);
        await Frames(60);
        plank.Sleeping = false;
        float before = plank.Rotation.X, tips = 0f;
        await Drives(wagon, 0.5f, false, 9f, 0f, () => { tips = Mathf.Max(tips, Mathf.Abs(plank.Rotation.X - before)); return wagon.Position.Z < -22f; });
        Check("a seesaw tips under it", tips > 0.04f && !wagon.Fallen, $"{Mathf.RadToDeg(tips):0.0}°, wagon at {wagon.Position.Z:0.0}");

        // On a ferry
        wagon = Fresh();
        var deck = new AnimatableBody3D { SyncToPhysics = true, Position = new(0f, -0.2f, 0f) };
        deck.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(8f, 0.5f, 10f) } });
        _floor.AddChild(deck);
        wagon.PutAt(_floor.GlobalPosition + Vector3.Up * 0.06f, 0f);
        await Frames(60);
        for (int i = 0; i < 480; i++) { deck.Position += Vector3.Right * Mathf.Min(i / 120f, 1f) * 1.6f / 60f; await Frames(1); }
        await Frames(60);
        Check("a ferry carries it along", deck.Position.X > 10f && Mathf.Abs(wagon.Position.X - deck.Position.X) < 0.5f, $"deck {deck.Position.X:0.0}, wagon {wagon.Position.X:0.0} m");

        // Over and up again
        wagon = Fresh();
        await Frames(10);
        wagon.GlobalTransform = new(new Basis(Vector3.Forward, 1.9f), wagon.GlobalPosition + Vector3.Up * 1.5f);
        await Frames(200);
        Check("on its side nobody can drive it", wagon.Fallen && !wagon.CanEnter(Player));
        wagon.SetUpright();
        await Frames(150);
        Check("heaved up it stands", !wagon.Fallen && wagon.GlobalBasis.Y.Y > 0.99f && Mathf.Abs(wagon.Position.Y) < 0.05f, $"up {wagon.GlobalBasis.Y.Y:0.000}, {wagon.Position.Y:0.00} m");

        // No water
        wagon = Fresh(p => p.Z < -40f);
        await Drives(wagon, 1f, true, 14f);
        Check("stops before ground it shuns", wagon.Position.Z > -38.5f && wagon.Balked && Mathf.Abs(wagon.RoadSpeed) < 0.1f, $"{wagon.Position.Z:0.0}");
        await Drives(wagon, -1f, false, 4f);
        Check("and backs away from it", wagon.Position.Z > -34f, $"{wagon.Position.Z:0.0}");

        // Somebody in the road, and somebody inside it
        wagon = Fresh();
        wagon.People = Combatant.FighterLayer;
        var one = new StaticBody3D { CollisionLayer = Combatant.FighterLayer, Position = new(0f, 0.9f, -40f) };
        one.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f } });
        _floor.AddChild(one);
        await Drives(wagon, 1f, true, 12f);
        Check("stops for somebody in the road", wagon.Position.Z is > -37.2f and < -30f && Mathf.Abs(wagon.RoadSpeed) < 0.1f, $"{wagon.Position.Z:0.0}");
        one.Position = new(30f, 0.9f, -60f);
        await Drives(wagon, 1f, true, 4f);
        one.Position = wagon.Position + new Vector3(0.5f, 0.9f, 1.8f);
        low = 1f; float high = 0f;
        await Drives(wagon, 0f, false, 3f, 0f, () => { low = Mathf.Min(low, wagon.GlobalBasis.Y.Y); high = Mathf.Max(high, wagon.Position.Y); return false; });
        Check("and nobody inside it throws it about", low > 0.99f && high < 0.05f, $"up {low:0.000}, {high:0.00} m");

        // Without steam
        wagon = Fresh();
        await Frames(30);
        wagon.Boiler.TakeWater(-1000f); wagon.Boiler.Load(wagon.Boiler.Save() with { Heat = 90f, Fire = 0f, Bunker = 0f });
        await Drives(wagon, 1f, true, 3f);
        Check("without steam it goes nowhere", Mathf.Abs(wagon.RoadSpeed) < 0.05f);
        _floor.QueueFree();
        _floor = null;
        await Frames(2);
    }

    protected override async Task Run()
    {
        Steam();
        await Driving();

        var wagon = World.Wagon;
        Player.UseClass("Fighter");
        Vector3 stand = WagonYard.Stand;
        Player.GoTo(World.At(stand.X - 1.9f, 0.1f, stand.Z), -Mathf.Pi * 0.5f, 8);
        await Frames(90);
        Vector3 parked = wagon.GlobalPosition;
        await Until(() => Player.InteractPrompt.Contains("Drive"), 3f);
        Check("the wagon is offered", Player.InteractPrompt.Contains("Drive"), Player.InteractPrompt);
        for (int i = 0; i < 90; i++) { Steer(new(stand.X + 4f, 0f, stand.Z), true); await Frames(1); }
        Loose();
        Check("nobody pushes it", parked.DistanceTo(wagon.GlobalPosition) < 0.01f && Me.X < stand.X, $"{parked.DistanceTo(wagon.GlobalPosition):0.000} m");
        await Until(() => Player.InteractPrompt.Contains("Drive"), 3f);
        await Tap("interact");
        Check("the same button gets on", Player.Ride == wagon && wagon.Occupied, Player.InteractPrompt);
        await Frames(20);
        Check("sits at the wheel", Player.WipClip == "drive_wagon" && (Player.GlobalPosition + Vector3.Up * 0.87f).DistanceTo(wagon.Seat.GlobalPosition) < 0.05f);
        Input.ActionPress(ButtonMap.Id("jump"));
        await Frames(5);
        Check("jump is the whistle", wagon.Engine.Sounding && Player.Ride == wagon);
        Input.ActionRelease(ButtonMap.Id("jump"));
        await Frames(5);
        Check("which stops when let go", !wagon.Engine.Sounding);

        // Up the road, with the stick
        Input.ActionPress(ButtonMap.Id("forward")); Input.ActionPress(ButtonMap.Id("sprint"));
        float off = 0f;
        for (int i = 0; i < 300; i++)
        {
            await Frames(1);
            if (i > 60) off = Mathf.Max(off, (wagon.GlobalTransform * new Vector3(0.3f, 1.3f, 0.42f)).DistanceTo(Player.GlobalPosition + Vector3.Up * 0.87f));
        }
        Check("drives up the road", wagon.RoadSpeed > 5f, $"{wagon.RoadSpeed:0.0} m/s, at {Local(wagon.GlobalPosition)}");
        Check("the driver keeps to the seat at speed", off < 0.05f, $"{off * 100f:0.0} cm");
        Loose();
        Input.ActionPress(ButtonMap.Id("backward"));
        await Until(() => wagon.RoadSpeed < 0.3f, 8f);
        Loose();
        Vector3 left = wagon.GlobalPosition;
        await Tap("interact");
        await Frames(20);
        Check("off again onto clear ground", Player.Ride == null && !wagon.Occupied && StandsFree(out _), $"{Me}");
        await Frames(150);
        Check("and it is parked where it was left", wagon.Parked && left.DistanceTo(wagon.GlobalPosition) < 0.3f, $"{left.DistanceTo(wagon.GlobalPosition):0.00} m off");

        // Toward the river
        wagon.PutAt(World.At(112f, 0.05f, 206f), -Mathf.Pi * 0.5f);
        World.Cells.Settle(World.At(112f, 0f, 206f));
        Player.GetOn(wagon);
        await Frames(10);
        Input.ActionPress(ButtonMap.Id("forward")); Input.ActionPress(ButtonMap.Id("sprint"));
        await Frames(600);
        Loose();
        Check("stops at the river bank at full steam", Local(wagon.GlobalPosition).Y > -0.4f && wagon.Balked && Mathf.Abs(wagon.RoadSpeed) < 0.1f && wagon.Boiler.Lit, $"{Local(wagon.GlobalPosition)}");
        Player.Cinematic(true); await Frames(20);
        bool free = StandsFree(out string why);
        Check("a cutscene puts one down safely", Player.Ride == null && !wagon.Occupied && free, why);
        Player.Cinematic(false);

        // Coal, water and the post
        wagon.PutAt(World.At(stand.X, stand.Y, stand.Z), 0f);
        wagon.Boiler.TakeCoal(-30f); wagon.Boiler.TakeWater(-100f);
        foreach (var (what, z, share) in new (string, float, Func<float>)[] { ("coal", 159.6f, () => wagon.Boiler.BunkerLevel), ("the tank", 155.4f, () => wagon.Boiler.TankLevel) })
        {
            float was = share();
            Player.GoTo(World.At(105.5f, 0.1f, z), Mathf.Pi * 0.5f, 8);
            await Frames(40);
            string offered = Player.InteractPrompt;
            Input.ActionPress(ButtonMap.Id("interact"));
            await Frames(330);
            Input.ActionRelease(ButtonMap.Id("interact"));
            Check($"loads {what}", offered.Contains(what) && share() > 0.95f && was < 0.6f, $"{offered}: {was:0.00} to {share():0.00}");
        }
        wagon.PutAt(World.At(96f, 0.05f, 200f), 0f);
        Player.GoTo(World.At(103.6f, 0.1f, 151f), Mathf.Pi, 8);
        await Frames(40);
        Check("away from the yard it can be fetched", Player.InteractPrompt.Contains("Fetch"), Player.InteractPrompt);
        await Tap("interact");
        await Frames(60);
        Check("and stands there again", Local(wagon.GlobalPosition).DistanceTo(stand) < 0.3f, $"{Local(wagon.GlobalPosition)}");
    }
}

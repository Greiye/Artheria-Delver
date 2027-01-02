using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using Rideables;

// The horse and the rowboat: on and off by the button, how they go, and what stops them.
public partial class RideablesTest : OpenWorldProbe
{
    private async Task Bring(Mount mount, Vector3 at, float yaw)
    {
        World.Cells.Settle(World.At(at.X, at.Y, at.Z));
        mount.GlobalPosition = World.At(at.X, at.Y, at.Z);
        mount.Rotation = new(0f, yaw, 0f);
        await Frames(2);
    }

    // On and off again at ten places
    private async Task TenTimes(string name, Mount mount, Vector3[] places)
    {
        int on = 0, free = 0;
        string wrong = "";
        for (int i = 0; i < places.Length; i++)
        {
            await Bring(mount, places[i], mount is Rowboat ? i % 2 * Mathf.Pi : i * 0.7f);
            if (Player.GetOn(mount)) on++; else wrong += $" [{i}] refused at {Local(mount.GlobalPosition)}, down {mount is SteamMotorcycles.SteamMotorcycle { Down: true }}";
            await Frames(12);
            await Tap("interact");
            if (Player.Ride != null) { wrong += $" [{i}] stayed on: {Player.RideNote}"; Player.ThrowOff(); continue; }
            await Frames(20);
            if (StandsFree(out string why) && Me.Y > places[i].Y - 0.5f) free++; else wrong += $" [{i}] {why}";
            if (Player.CollisionMask == 0) wrong += " no mask";
        }
        Check($"{name}: on at {places.Length} places", on == places.Length, $"{on}");
        Check($"{name}: off again onto clear ground at each", free == places.Length, $"{free}{wrong}");
    }

    protected override async Task Run()
    {
        var horse = World.Horse;
        var boat = World.Boat;
        Player.UseClass("Fighter");
        await Frames(5);
        Check("the human body is shown here, not the dog", Player.Dog is not { Visible: true } && Player.Visual.Visible);
        var mode = Player.Motor.Mode;

        // By the button
        Player.GoTo(World.At(103f, 0.1f, 143.8f), Mathf.Pi, 8);
        await Until(() => Player.InteractPrompt.Contains("Ride"), 3f);
        Check("the horse is offered", Player.InteractPrompt.Contains("Ride"), Player.InteractPrompt);
        await Tap("interact");
        Check("the same button gets on", Player.Ride == horse && horse.Occupied);
        await Frames(10);
        Check("the prompt says how to get off", Player.InteractPrompt.Contains("Get off"), Player.InteractPrompt);
        Vector3 hips = Player.GlobalPosition + Vector3.Up * 0.87f;
        Check("sits on the saddle", hips.DistanceTo(horse.Seat.GlobalPosition) < 0.05f && Player.WipClip == "ride_horse");
        await Tap("attack"); await Tap("jump"); await Tap("dash");
        Check("no attack, jump or dash from up there", Player.Ride == horse && !Player.Classes.Striker.IsBusy && Player.Motor.FreeToAct);

        // The three paces, up the road
        await Bring(horse, new(96f, 0.05f, 190f), 0f);
        Player.Rotation = Vector3.Zero;
        async Task<float> Pace(float push, bool fast, float seconds) { for (int i = 0; i < seconds * 60f; i++) { Steer(new(96f, 0f, 20f), fast, push); await Frames(1); } return horse.Speed; }
        float walk = await Pace(0.4f, false, 1.5f); string g1 = horse.Gait;
        float trot = await Pace(1f, false, 2f); string g2 = horse.Gait;
        float run = await Pace(1f, true, 3f); string g3 = horse.Gait;
        Check("walks, trots and gallops", g1 == "walk" && g2 == "trot" && g3 == "run" && Mathf.Abs(walk - 1.8f) < 0.2f && Mathf.Abs(trot - 4.5f) < 0.3f && Mathf.Abs(run - 11f) < 0.5f, $"{walk:0.0} {trot:0.0} {run:0.0} m/s");
        // A gallop turns wide: the side it is off after a turn right round
        float x = Local(horse.GlobalPosition).X;
        Loose();
        await Frames(120);
        Check("left alone it stops", horse.Speed == 0f && horse.Gait == "idle");

        // The river bank and the cliff
        foreach (var (name, from, to) in new[] { ("the river bank", new Vector3(112f, 0.05f, 206f), new Vector3(140f, 0f, 206f)), ("the edge of the cliff", new(232f, 0.1f, 134f), new(190f, 0f, 134f)) })
        {
            await Bring(horse, from, Mathf.Pi * 0.5f * (to.X > from.X ? -1f : 1f));
            for (int i = 0; i < 480; i++) { Steer(to, true); await Frames(1); }
            Loose();
            Check($"stops at {name} at a gallop", Mathf.Abs(Local(horse.GlobalPosition).Y - from.Y) < 0.8f && horse.Speed < 0.1f && horse.Balked, $"{Local(horse.GlobalPosition)}");
        }

        // Nowhere to stand
        await Bring(horse, new(96f, 0.05f, 190f), 0f);
        var pen = new Node3D();
        World.AddChild(pen);
        foreach (var (at, size) in new[] { (new Vector3(94.9f, 1.5f, 190f), new Vector3(1.2f, 3f, 8f)), (new(97.1f, 1.5f, 190f), new(1.2f, 3f, 8f)), (new(96f, 1.5f, 193.2f), new(4f, 3f, 3f)), (new(96f, 1.5f, 186.8f), new(4f, 3f, 3f)) })
        {
            var wall = new StaticBody3D { Position = World.At(at) - World.GlobalPosition };
            wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            pen.AddChild(wall);
        }
        await Frames(3);
        await Tap("interact");
        Check("walled in, it refuses and says so", Player.Ride == horse && Player.RideNote != "", Player.RideNote);
        pen.QueueFree();
        await Frames(3);
        await Tap("interact");
        await Frames(10);
        Check("with room it lets one off", Player.Ride == null && !horse.Occupied && StandsFree(out _));
        Check("class and way of moving are as before", Player.Classes.Kit is FighterKit && Player.Motor.Mode == mode && Player.WipClip == null && Player.WipVisualPose == null);

        // Forced off
        Player.GetOn(horse); await Frames(5);
        Player.Cinematic(true); await Frames(5);
        Check("a cutscene puts one down safely", Player.Ride == null && StandsFree(out _));
        Player.Cinematic(false);
        Player.GetOn(horse); await Frames(5);
        Player.Classes.Self.Endless = false;
        Player.Classes.Self.Health = 0.5f;
        Player.Classes.Self.Take(new HitInfo { Damage = 50f, Direction = Vector3.Forward });
        await Frames(5);
        Check("death throws one off", Player.Ride == null && !horse.Occupied && Player.CollisionMask != 0, $"alive {Player.Classes.Self.IsAlive}");
        Player.Respawn();
        await Frames(20);

        await TenTimes("Horse", horse, [new(96f, 0.05f, 150f), new(108f, 0.05f, 150f), new(96f, 0.1f, 90f), new(30f, 0.05f, 96f), new(47f, 0.05f, 150f), new(28f, 0.05f, 230f), new(140f, 0.12f, 224f), new(180f, 0.05f, 96f), new(224f, 0.12f, 96f), new(212f, 0.12f, 150f)]);

        // The motorcycle
        var bike = World.Motorcycle;
        await Bring(bike, new(96f, 0.05f, 190f), 0f);
        Player.GoTo(World.At(94.6f, 0.1f, 190f), -Mathf.Pi * 0.5f, 8);
        await Until(() => Player.InteractPrompt.Contains("Ride"), 3f);
        await Tap("interact");
        await Frames(10);
        Check("the button gets on the motorcycle", Player.Ride == bike && Player.WipClip == "ride_motorcycle", Player.InteractPrompt);
        var bones = (Skeleton3D)Player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        Vector3 hand = default;
        void Look() { for (int i = 0; i < bones.GetBoneCount(); i++) if (bones.GetBoneName(i).EndsWith("LeftHand")) hand = bike.Body.ToLocal(bones.ToGlobal(bones.GetBoneGlobalPose(i).Origin)); }
        bones.SkeletonUpdated += Look;
        await Frames(60);
        bones.SkeletonUpdated -= Look;
        Check("sits with the hands on the bars", hand.DistanceTo(new(-0.33f, 0.98f, -0.1f)) < 0.07f, $"{hand}");
        await Tap("interact");
        // The horse's places, but for the one inside a tree: the horse is pushed out of it sideways, this stays
        await TenTimes("Motorcycle", bike, [new(96f, 0.05f, 150f), new(108f, 0.05f, 150f), new(96f, 0.1f, 90f), new(30f, 0.05f, 96f), new(50f, 0.05f, 150f), new(28f, 0.05f, 230f), new(140f, 0.12f, 224f), new(180f, 0.05f, 96f), new(224f, 0.12f, 96f), new(212f, 0.12f, 150f)]);
        await Bring(bike, new(96f, 0.05f, 190f), 0f);
        Player.GetOn(bike);
        Player.Rotation = Vector3.Zero;
        for (int i = 0; i < 180; i++) { Steer(new(96f, 0f, 20f), true); await Frames(1); }
        Check("up the road at full steam, faster than the horse", bike.Speed > 12f && Player.Ride == bike, $"{bike.Speed:0.0} m/s");
        var block = new StaticBody3D { Position = bike.GlobalPosition - World.GlobalPosition + new Vector3(0f, 1.5f, -12f) };
        block.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(8f, 3f, 1f) } });
        World.AddChild(block);
        bool flung = false;
        for (int i = 0; i < 90 && !flung; i++) { Steer(new(96f, 0f, 20f), true); await Frames(1); flung = Player.Ride == null && Player.Motor.IsRagdolling; }
        Loose();
        Check("into a wall it throws the rider, who goes limp", flung && bike.Down && !bike.Occupied && Player.CollisionMask != 0);
        block.QueueFree();
        await Until(() => !Player.Motor.IsRagdolling && !Player.Motor.IsFallen, 12f);
        Check("and gets up again", Player.Classes.Self.IsAlive && !Player.Motor.IsRagdolling && Player.WipClip == null && Player.WipVisualPose == null, $"{Me}");
        Vector3 lies = Local(bike.GlobalPosition);
        Player.GoTo(World.At(lies.X + 1.4f, lies.Y + 0.1f, lies.Z), Mathf.Pi * 0.5f, 8);
        await Until(() => Player.InteractPrompt.Contains("Pick up"), 3f);
        Check("the fallen motorcycle can be picked up", Player.InteractPrompt.Contains("Pick up"), Player.InteractPrompt);
        await Tap("interact");
        await Until(() => bike.CanEnter(Player), 3f);
        Check("and ridden on", !bike.Down && Player.GetOn(bike));
        await Frames(5);
        for (int i = 0; i < 1200 && Player.Ride == bike; i++) { Steer(new(140f, 0f, 206f), false); if (i == 0) { await Bring(bike, new(112f, 0.05f, 206f), -Mathf.Pi * 0.5f); } await Frames(1); }
        Loose();
        await Frames(10);
        Check("ridden into the river it is back on the bank", Player.Ride == null && Local(bike.GlobalPosition).Y > -0.3f && !bike.Occupied, $"{Local(bike.GlobalPosition)}");

        await Bring(bike, new(106.5f, 0.05f, 155.4f), 0f);
        var boiler = bike.Engine.Boiler;
        boiler.TakeWater(-20f);
        float low = boiler.TankLevel;
        Player.GoTo(World.At(103.6f, 0.1f, 153.9f), Mathf.Pi, 8);
        await Until(() => Player.InteractPrompt.Contains("fill the tank"), 3f);
        Input.ActionPress(ButtonMap.Id("interact"));
        await Until(() => boiler.TankLevel > 0.95f, 5f);
        Input.ActionRelease(ButtonMap.Id("interact"));
        Check("the wagon's water butt fills it too", low < 0.5f && boiler.TankLevel > 0.95f, $"{low * 100f:0}% to {boiler.TankLevel * 100f:0}%, {Player.InteractPrompt}");

        // The boat
        await TenTimes("Rowboat", boat, [new(145.6f, -0.6f, 156.6f), new(145.6f, -0.6f, 157.6f), new(149.5f, -0.6f, 150f), new(130.5f, -0.6f, 24f), new(130.5f, -0.6f, 60f), new(149.5f, -0.6f, 112f), new(130.5f, -0.6f, 130f), new(149.5f, -0.6f, 180f), new(130.5f, -0.6f, 200f), new(149.5f, -0.6f, 236f)]);
        await Bring(boat, new(140f, -0.6f, 150f), 0f);
        Player.GetOn(boat);
        Player.Rotation = Vector3.Zero;
        for (int i = 0; i < 600; i++) { Steer(new(140f, 0f, 110f), false); await Frames(1); }
        Check("rowed up the river", Local(boat.GlobalPosition).Z < 138f && Mathf.Abs(boat.GlobalPosition.Y + 0.6f) < 0.25f && boat.Speed is > 1f and < 2.8f, $"{Local(boat.GlobalPosition)}, {boat.Speed:0.0} m/s");
        for (int i = 0; i < 1500; i++) { bool round = -boat.GlobalBasis.Z.X > -0.9f; Steer(Me + (round ? new Vector3(-1f, 0f, 0f) : new Vector3(0f, 0f, -1f)), false); await Frames(1); }
        Loose();
        Check("and never out of the water", Local(boat.GlobalPosition).X > 128.5f && Local(boat.GlobalPosition).Y < -0.3f, $"{Local(boat.GlobalPosition)}");
        await Bring(boat, new(140f, -0.6f, 150f), 0f);
        await Tap("interact");
        Check("no getting off in midstream", Player.Ride == boat && Player.RideNote != "");
        Player.ThrowOff();

        // Falling in on foot
        Player.GoTo(World.At(140f, 0.5f, 180f), 0f, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(60);
        Check("one swims in the river", Player.Classes.Self.Swims);
        bool out_ = await GoBy([new(156f, 0f, 180f)], false, 2f, 30f, () => { if (Player.Classes.Self.Swims) Input.ActionPress(ButtonMap.Id("jump")); else Input.ActionRelease(ButtonMap.Id("jump")); });
        Check("and gets out by the bank", out_ && Me.Y > -0.3f && Player.Classes.Self.Wading == 1f, $"{Me}");
    }
}

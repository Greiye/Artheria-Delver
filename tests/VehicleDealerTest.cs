using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;
using Rideables;

// The dealer: talked to with the button, and each of the three vehicles driven out to its place and then away by the player.
public partial class VehicleDealerTest : OpenWorldProbe
{
    private VehicleWorkshop Shop => World.Workshop;

    private async Task Before()
    {
        Player.GoTo(World.GlobalPosition + VehicleWorkshop.DealerAt + new Vector3(-1.7f, 0.05f, 0f), -Mathf.Pi * 0.5f, Player.Motor.Row.Rating);
        await Frames(40);
    }

    private async Task<bool> Brought(string which, int place, string how = "driven")
    {
        var ride = Shop.Named(which);
        float close = 99f, leaned = 0f;
        int frames = 0;
        bool filmed = false, seated = false;
        for (; frames < 60 * 32 && Shop.Bringing != null; frames++)
        {
            await Frames(1);
            Vector3 at = ((Node3D)ride).GlobalPosition;
            close = Mathf.Min(close, Mathf.Min(at.DistanceTo(Player.GlobalPosition), at.DistanceTo(Shop.Dealer.GlobalPosition)));
            leaned = Mathf.Max(leaned, Mathf.Abs(((Node3D)ride).GlobalRotation.Z));
            filmed |= Shop.Shot != null && GetViewport().GetCamera3D() != Player.Camera.Camera;
            if (ride.Seat != null && Shop.Bringing != null) seated |= Shop.Hand.Visible && (Shop.Hand.GlobalPosition + Shop.Hand.GlobalBasis.Y * 0.87f).DistanceTo(ride.Seat.GlobalPosition) < 0.3f;
        }
        var spot = VehicleWorkshop.Places[place];
        float off = (Local(((Node3D)ride).GlobalPosition) - spot.At).Length(), turned = Mathf.Abs(Mathf.AngleDifference(((Node3D)ride).GlobalRotation.Y, spot.North ? 0f : Mathf.Pi));
        Check($"the {which} comes to place {place}, {how}", Shop.Ended == how && Shop.Place == place && off < 1.2f && turned < 0.2f, $"{Shop.Ended} to {Shop.Place}, {off:0.00} m and {Mathf.RadToDeg(turned):0} degrees off, {frames / 60f:0.0} s");
        if (how == "driven") Check("  filmed, somebody at the wheel, nobody run over, upright", filmed && seated && close > 2f && leaned < 0.6f, $"filmed {filmed}, seated {seated}, {close:0.0} m, {leaned:0.00}");
        await Frames(10);
        Check("  and it is the player's again", GetViewport().GetCamera3D() == Player.Camera.Camera && Player.ProcessMode != ProcessModeEnum.Disabled && !ride.Occupied && ride.CanEnter(Player));
        return Shop.Ended == how;
    }

    protected override async Task Run()
    {
        Check("the jeep waits inside, behind the door", Local(World.Jeep.GlobalPosition).DistanceTo(VehicleWorkshop.Bay) < 0.3f && Shop.DoorOpen == 0f, $"{Local(World.Jeep.GlobalPosition)}");
        await Before();
        Check("the dealer can be talked to", Player.InteractPrompt.Contains("Talk"), Player.InteractPrompt);
        await Tap("interact");
        var talk = Shop.GetChildren().OfType<Conversation>().FirstOrDefault();
        Check("and talks", talk != null && await Until(() => talk.IsActive && talk.Balloon != null, 3f));
        // On through the lines with the button; the first answer is the jeep
        for (int i = 0; i < 60 && Shop.Bringing == null; i++)
        {
            foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventAction { Action = "ui_accept", Pressed = down, Strength = down ? 1f : 0f }); await Frames(3); }
            await Frames(14);
        }
        Check("asked for the jeep", Shop.Bringing == World.Jeep);
        if (Shop.Bringing == null) return;
        await Brought("jeep", 0);

        // Away with it
        await Until(() => !Shop.Hand.Visible, 20f);
        Check("the hand is back inside and the door comes down", !Shop.Hand.Visible && await Until(() => Shop.DoorOpen == 0f, 5f), $"{Shop.DoorOpen}");
        Player.GetOn(World.Jeep);
        await Frames(5);
        Vector3 from = World.Jeep.GlobalPosition;
        Input.ActionPress(ButtonMap.Id("forward"));
        await Frames(150);
        Input.ActionRelease(ButtonMap.Id("forward"));
        Check("the player drives it away", Player.Ride == World.Jeep && World.Jeep.GlobalPosition.DistanceTo(from) > 5f, $"{World.Jeep.GlobalPosition.DistanceTo(from):0.0} m");
        await Until(() => World.Jeep.RoadSpeed < 0.2f, 20f);
        Player.GetOff();
        World.Jeep.PutAt(World.GlobalPosition + VehicleWorkshop.Places[0].At, Mathf.Pi);

        // The first place is taken now, and the wagon comes in a bad state
        World.Yard.Condition.Remove("chimney");
        World.Yard.Condition.Set("grate", 0f);
        World.Wagon.Boiler.TakeWater(-1000f);
        await Before();
        Check("the wagon is sent for", Shop.Bring("wagon") && !Shop.Bring("jeep"));
        await Brought("wagon", 1);
        Check("  and runs: put right, filled and in steam", World.Yard.Condition.WhyNoSteam.Count == 0 && World.Wagon.Boiler.HasSteam);

        await Before();
        Shop.Bring("motorcycle");
        await Brought("motorcycle", 2);
        Check("  and stands on its wheels", !World.Motorcycle.Down);

        // Skipped with a button halfway
        await Before();
        World.Jeep.PutAt(World.GlobalPosition + VehicleWorkshop.Bay, Mathf.Pi * 0.5f);
        Shop.Bring("jeep");
        await Until(() => Shop.DoorOpen > 0.8f, 8f);
        Shop.Shot.End();
        await Brought("jeep", 0, "skipped");
        await Frames(40);
        Check("the wagon still stops for people afterwards", World.Wagon.People != 0u && World.Jeep.People != 0u);
    }
}

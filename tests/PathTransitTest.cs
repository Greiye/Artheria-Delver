using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Rideables;

// The ferry and the rope lift: carry whoever walks or sits on them, wait for whoever is in the way, and go on where nobody is.
public partial class PathTransitTest : OpenWorldProbe
{
    protected override async Task Run()
    {
        var ferry = World.Ferry;
        var lift = World.Lift;
        Player.GoTo(World.At(121f, 0.1f, 96f), -Mathf.Pi * 0.5f, 8);
        await Until(() => ferry.At == ferry.Stops[0], 60f);
        Check("the ferry comes to the west dock", ferry.At?.Name == "West dock");
        await GoBy([Local(ferry.GlobalPosition)], false, 0.6f, 12f);
        await Until(() => ferry.At == null, 10f);

        // Right round, walking in a square on the deck
        var stops = new List<string>();
        ferry.Arrived += stop => stops.Add(stop.Name);
        Vector3[] square = [new(-1.8f, 0f, -2f), new(1.8f, 0f, -2f), new(1.8f, 0f, 1.6f), new(-1.8f, 0f, 1.6f)];
        int leg = 0;
        float lowest = 9f, off = 0f;
        for (int i = 0; i < 60 * 70 && stops.Count < 2; i++)
        {
            Vector3 on = Player.GlobalPosition - ferry.GlobalPosition;
            if (((on - square[leg % 4]) with { Y = 0f }).Length() < 0.5f) leg++;
            Steer(Local(ferry.GlobalPosition) + square[leg % 4], false, 0.5f);
            await Frames(1);
            (lowest, off) = (Mathf.Min(lowest, on.Y), Mathf.Max(off, Mathf.Max(Mathf.Abs(on.X) - 3f, Mathf.Abs(on.Z) - 3.5f)));
        }
        Loose();
        Check("a whole loop, walking about on deck", stops.Count == 2 && stops[0] == "East dock" && stops[1] == "West dock" && leg > 6, $"{string.Join(", ", stops)}, {leg} sides walked");
        Check("never off it or through it", lowest > -0.1f && off <= 0f, $"lowest {lowest:0.00}, over the edge {off:0.00}");

        // Standing still while it goes
        await Until(() => ferry.At == null && ferry.Going.Length() > 1f, 12f);
        await Frames(30);
        Vector3 stood = Player.GlobalPosition - ferry.GlobalPosition;
        await Until(() => ferry.At != null, 20f);
        float slid = ((Player.GlobalPosition - ferry.GlobalPosition) - stood).Length();
        Check("standing still one doesn't slide", slid < 0.1f, $"{slid * 100f:0.0} cm in one crossing");

        // The bench, ten times over the way
        int sat = 0, up = 0;
        string wrong = "";
        for (int i = 0; i < 10; i++)
        {
            if (Player.GetOn(World.FerryBench)) sat++;
            await Frames(90);
            if (Player.GlobalPosition.DistanceTo(World.FerryBench.GlobalPosition) > 1.2f) wrong += " left behind";
            await Tap("interact");
            await Frames(25);
            if (Player.Ride == null && StandsFree(out string why) && Mathf.Abs(Me.Y) < 0.3f) up++; else { StandsFree(out why); wrong += $" [{i}] {why} {Player.RideNote}"; Player.ThrowOff(); }
        }
        Check("sits on the bench and gets up at ten points of the way", sat == 10 && up == 10, $"{sat}, {up}{wrong}");

        // In its way
        Player.GoTo(World.At(121f, 0.1f, 96f), 0f, 8);
        await Until(() => ferry.At == null && ferry.Next.Name == "East dock" && ferry.Along > 6f, 60f);
        var someone = new CharacterBody3D { Position = new(ferry.Position.X + 4.2f, 0.1f, 96f), CollisionLayer = 1 };
        someone.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f }, Position = Vector3.Up * 0.9f });
        World.AddChild(someone);
        await Frames(90);
        float held = ferry.Along;
        await Frames(60);
        Check("waits for somebody in its way", ferry.Blocked && ferry.Along == held && Local(ferry.GlobalPosition).X + 3f < someone.Position.X, $"{ferry.Along:0.00}");
        someone.QueueFree();
        await Frames(60);
        Check("and goes on after", !ferry.Blocked && ferry.Along > held);

        // Nobody near
        Player.GoTo(World.At(3f, 0.1f, 3f), 0f, 8);
        await Until(() => World.Cells.Root(new(2, 1)) == null, 6f);
        float was = ferry.Along;
        int arrived = stops.Count;
        await Frames(60 * 15);
        Check("goes on while its cell is gone", World.Cells.Root(new(2, 1)) == null && (ferry.Along != was || stops.Count > arrived));

        // The lift
        Player.GoTo(World.At(200f, 0.1f, 150f), -Mathf.Pi * 0.5f, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Until(() => lift.At != lift.Stops[0], 10f);        // one that has only just come, with its whole wait to go
        await Until(() => lift.At == lift.Stops[0], 60f);
        await GoBy([new(206.4f, 0f, 150f)], false, 0.5f, 8f);
        Check("onto the lift", Mathf.Abs(Me.X - 206.4f) < 1.4f && Me.Y > 0.05f, $"{Me}");
        await Until(() => lift.At == lift.Stops[1], 30f);
        Check("up the cliff with it", Mathf.Abs(Player.GlobalPosition.Y - OpenWorld.CliffTop) < 0.15f, $"{Me}");
        await GoBy([new(213f, 0f, 150f)], false, 0.8f, 6f);
        Check("off at the top", Me.X > 211f && Player.GlobalPosition.Y > OpenWorld.CliffTop - 0.2f && Player.IsOnFloor(), $"{Me}");
        await GoBy([new(206.4f, 0f, 150f)], false, 0.5f, 8f);
        await Until(() => lift.At == lift.Stops[1], 60f);
        if (Me.X > 208f) await GoBy([new(206.4f, 0f, 150f)], false, 0.5f, 8f);
        await Until(() => lift.At == lift.Stops[0], 40f);
        Check("and down again", Me.Y is > 0f and < 0.3f && Mathf.Abs(Me.X - 206.4f) < 1.5f, $"{Me}");

        // Under it
        await GoBy([new(200f, 0f, 150f)], false, 0.8f, 6f);
        await Until(() => lift.Along > 11f, 40f);
        Player.GlobalPosition = World.At(206.4f, 0.05f, 150f);
        await Frames(60 * 22);
        Check("stops above somebody's head", lift.Blocked && Local(lift.GlobalPosition).Y > 1.85f && Me.Y > -0.1f, $"{Local(lift.GlobalPosition).Y:0.00}");
        Player.GlobalPosition = World.At(200f, 0.05f, 150f);
        await Until(() => lift.At == lift.Stops[0], 10f);
        Check("and comes down once they are gone", lift.At == lift.Stops[0]);
    }
}

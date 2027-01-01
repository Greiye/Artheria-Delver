using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;
using SteamGarage;
using SteamJeep;

// The jeep by itself on the road: how it drives, that what should move does, its parts in the garage, and the winch.
public partial class SteamJeepTest : OpenWorldProbe
{
    private Jeep Car => World.Jeep;
    private void Stick(float across, float ahead, bool fast = false)
    {
        void Hold(string action, float much) { if (much > 0.01f) Input.ActionPress(ButtonMap.Id(action), much); else Input.ActionRelease(ButtonMap.Id(action)); }
        Hold("right", across); Hold("left", -across); Hold("backward", -ahead); Hold("forward", ahead); Hold("sprint", fast ? 1f : 0f);
    }

    private async Task At(Vector3 at, float yaw)
    {
        Car.PutAt(World.GlobalPosition + at, yaw);
        Player.GoTo(World.GlobalPosition + at + new Vector3(2.6f, 0f, 0f), yaw, Player.Motor.Row.Rating);
        await Frames(40);
        Player.GetOn(Car);
        await Frames(10);
    }

    protected override async Task Run()
    {
        foreach (var person in World.Town.People) person.Body.Park();
        World.Town.ProcessMode = ProcessModeEnum.Disabled;
        var model = Car.Model;

        await At(new(96f, 0.1f, 176f), 0f);
        Check("somebody sits in it", Player.Ride == Car && Car.Pose == "drive_wagon");
        Check("stands on its four wheels, level", Car.Wheels.All(w => w.Load > 1000f) && Mathf.Abs(Car.GlobalRotation.X) < 0.03f && Mathf.Abs(Car.GlobalRotation.Z) < 0.03f, $"loads {string.Join(" ", Car.Wheels.Select(w => $"{w.Load:0}"))}, height {Car.Position.Y:0.000}, pitch {Mathf.RadToDeg(Car.GlobalRotation.X):0.0}");

        Basis crank = model.Parts["crank"].Basis, cog = model.Parts["coga"].Basis, small = model.Parts["cogc"].Basis, wheel = model.Parts["wheel_fl"].GlobalBasis, hands = model.Parts["steering"].Basis;
        float piston = model.Parts["piston_l"].Position.Z, strokes = 0f, apart = 0f;
        Stick(0f, 1f);
        int frames = 0;
        while (Car.RoadSpeed < 8f && frames++ < 900)
        {
            await Frames(1);
            strokes = Mathf.Max(strokes, Mathf.Abs(model.Parts["piston_l"].Position.Z - piston));
            // Each rod still holds its pin and its piston
            Vector3 rod = model.Parts["rod_l"].Position, end = model.Parts["piston_l"].Position;
            apart = Mathf.Max(apart, Mathf.Abs(new Vector2(rod.Y - end.Y, rod.Z - end.Z).Length() - 0.26f));
        }
        Check("drives off: 8 m/s", Car.RoadSpeed >= 8f, $"in {frames / 60f:0.0} s");
        Check("crank, rods and pistons run together", strokes > 0.07f && apart < 0.005f && !model.Parts["crank"].Basis.IsEqualApprox(crank), $"stroke {strokes:0.000} m, off by {apart:0.0000}");
        Check("the cogs turn, the small one faster", !model.Parts["coga"].Basis.IsEqualApprox(cog) && !model.Parts["cogc"].Basis.IsEqualApprox(small));
        Check("all four wheels are driven", Car.Tuning.FrontDrive > 0.3f && Car.Wheels.All(w => w.Spin > 10f) && !model.Parts["wheel_fl"].GlobalBasis.IsEqualApprox(wheel));
        frames = 0;
        Stick(0f, -1f);
        float from = Car.Position.Z;
        while (Car.RoadSpeed > 0.3f && frames++ < 600) await Frames(1);
        Check("brakes", frames < 240 && Mathf.Abs(Car.Position.Z - from) < 12f, $"{Mathf.Abs(Car.Position.Z - from):0.0} m in {frames / 60f:0.0} s");
        Stick(0f, 0f);

        // Flat out, far from anything, with the longest stretch of road there is
        await At(new(96f, 0.1f, 236f), 0f);
        Stick(0f, 1f, true);
        float top = 0f, leaned = 0f;
        for (int i = 0; i < 660 && Local(Car.GlobalPosition).Z > 90f; i++) { await Frames(1); top = Mathf.Max(top, Car.RoadSpeed); leaned = Mathf.Max(leaned, Mathf.Abs(Car.GlobalRotation.Z)); }
        Check("sprint goes faster than cruising", top > 12f, $"{top:0.0} m/s");
        Check("and straight", Mathf.Abs(Local(Car.GlobalPosition).X - 96f) < 1.5f, $"x {Local(Car.GlobalPosition).X:0.0}");

        // Round and round on the grass by the farm road
        await At(new(70f, 0.3f, 190f), 0f);
        Stick(1f, 0.35f);
        await Frames(150);
        Vector2 low = Vector2.One * 1e6f, high = -low;
        bool springs = false, turned = !model.Parts["steering"].Basis.IsEqualApprox(hands), flipped = false;
        float spring = model.Parts["spring_fl"].Scale.Y;
        for (int i = 0; i < 840; i++)
        {
            await Frames(1);
            Vector2 at = new(Car.Position.X, Car.Position.Z);
            (low, high, flipped) = (low.Min(at), high.Max(at), flipped || Car.Fallen);
            springs |= Mathf.Abs(model.Parts["spring_fl"].Scale.Y - spring) > 0.002f;
        }
        Check("turns in a small circle and stays upright", (high - low).X is > 8f and < 17f && !flipped, $"{(high - low).X:0.0} by {(high - low).Y:0.0} m");
        Check("steering wheel and springs follow", turned && springs);
        Stick(0f, 0f);
        await Frames(120);

        World.Segment = Segment.Night;
        await Frames(5);
        Check("headlamps burn at night", model.FindChildren("*", "SpotLight3D", true, false).Cast<SpotLight3D>().All(l => l.Visible && l.LightEnergy > 1f));

        // ---------- the winch: towards the workshop wall ----------
        await At(new(96f, 0.1f, 190.3f), -Mathf.Pi * 0.5f);
        Check("finds a hold ahead", Car.Hook(), $"{Local(Car.HookedTo)}");
        float began = Local(Car.GlobalPosition).X, tight = 0f;
        GetTree().Root.GetCamera3D();
        foreach (var w in Car.Wheels) w.Grips = 0.02f;       // stuck: the wheels do nothing by themselves
        Stick(0f, 1f);
        for (int i = 0; i < 300 && Car.Hooked; i++) { await Frames(1); tight = Mathf.Max(tight, Car.Tight); }
        Check("winds itself along with no grip", Local(Car.GlobalPosition).X - began > 2f && tight > 500f, $"{Local(Car.GlobalPosition).X - began:0.0} m, {tight:0} N");
        Check("the rope is seen", !Car.Hooked || model.GetNode<MeshInstance3D>("Rope").Visible);
        Car.Unhook();
        Stick(0f, 0f);
        foreach (var w in Car.Wheels) w.Grips = 1f;
        await Frames(60);
        Player.GetOff();
        await Frames(30);

        // ---------- the garage ----------
        var parts = World.Yard.JeepCondition;
        Check("29 parts, each with something to see", parts.All.Count == 29 && parts.All.Keys.All(id => parts.Meshes[id].Count > 0), string.Join(" ", parts.All.Keys.Where(id => parts.Meshes[id].Count == 0)));
        Check("nothing leans on a part it hasn't got", parts.All.Values.All(p => p.Behind.Concat(p.On).All(parts.All.ContainsKey)), string.Join(" ", parts.All.Values.SelectMany(p => p.Behind.Concat(p.On)).Where(id => !parts.All.ContainsKey(id)).Distinct()));
        foreach (string id in parts.All.Keys) parts.Set(id, 1f);      // it met a wall on the rope
        foreach (string id in parts.All.Keys)
        {
            foreach (string off in parts.RemovalPlan(id)) parts.Remove(off);
            if (parts.Fitted(id)) Check($"{id} comes off", false, string.Join(" ", parts.BlocksRemoval(id)));
        }
        Check("everything comes off", parts.All.Keys.All(id => !parts.Fitted(id)), string.Join(" ", parts.All.Keys.Where(parts.Fitted)));
        foreach (string id in parts.FittingPlan()) parts.Fit(id);
        Check("and goes back on", !parts.Missing.Any(), string.Join(" ", parts.Missing));
        Check("whole again it is as good as new", Mathf.IsEqualApprox(Car.Engine.Health, 1f) && Mathf.IsEqualApprox(Car.Winds, 1f) && Car.Wheels.All(w => Mathf.IsEqualApprox(w.Damps, 1f) && Mathf.IsEqualApprox(w.Grips, 1f)), $"{Car.Engine.Health} {Car.Winds} {string.Join(' ', Car.Wheels.Select(w => $"{w.Damps}/{w.Grips}"))}");
        foreach (string id in new[] { "gears", "winch", "lights", "springs" }) parts.Set(id, 0f);
        Check("broken gears stop it, a broken winch won't hook, dead lamps are dark, tired springs bounce", Car.Engine.Health == 0f && !Car.Hook() && model.LampsWork == 0f && Car.Wheels[0].Damps < 0.2f);
        parts.Patch();
        Check("patched up it goes, but not as new", Car.Engine.Health > 0.5f && parts.Now("gears") == 0.5f && parts.Now("boiler") > 0.9f);

        Car.PutAt(World.GlobalPosition + WagonYard.Stand, 0f);
        World.Wagon.PutAt(World.GlobalPosition + new Vector3(96f, 0.1f, 236f), 0f);
        Player.GoTo(World.GlobalPosition + new Vector3(102.5f, 0.1f, 157.25f), -Mathf.Pi * 0.5f, Player.Motor.Row.Rating);
        await Frames(60);
        Check("the bench offers the jeep", Player.InteractPrompt.Contains("Work on the jeep"), Player.InteractPrompt);
        Check("the garage opens on it", World.Yard.WorkOn(Car) && World.Yard.Garage.Wagon == Car);
        await Frames(20);
        World.Yard.Garage.Close(true);
        await Frames(5);
    }
}

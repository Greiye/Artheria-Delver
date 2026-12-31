using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using SteamGarage;
using SteamPower;

// The wagon's parts by themselves, what their wear does to it, and then somebody working on it at the bench by the smithy
public partial class SteamGarageTest : OpenWorldProbe
{
    private Node3D _floor;
    private async Task<(SteamWagon.Wagon Wagon, WagonCondition Parts)> Fresh()
    {
        _floor?.QueueFree();
        AddChild(_floor = new Node3D { Position = new(-3000f, 0f, 0f) });
        var ground = new StaticBody3D { Position = new(0f, -0.5f, 0f) };
        ground.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(600f, 1f, 600f) } });
        _floor.AddChild(ground);
        var wagon = new SteamWagon.Wagon { Position = new(0f, 0.02f, 0f) };
        var parts = new WagonCondition();
        wagon.AddChild(parts);
        _floor.AddChild(wagon);
        await Frames(30);
        return (wagon, parts);
    }

    private async Task<float> Goes(SteamWagon.Wagon wagon, float pull, float seconds, Func<bool> until = null)
    {
        (wagon.Pull, wagon.Fast) = (pull, true);
        for (int i = 0; i < seconds * 60f; i++) { await Frames(1); if (until?.Invoke() ?? false) return i / 60f; }
        return seconds;
    }

    private async Task Taking()
    {
        var (wagon, parts) = await Fresh();
        Check("every part is seen, and starts sound", WagonParts.All.Keys.All(id => parts.Meshes[id].Count > 0) && parts.Overall > 0.9999f, string.Join(" ", WagonParts.All.Keys.Where(id => parts.Meshes[id].Count == 0)));
        Check("every part it names is there", WagonParts.All.Values.All(p => p.Behind.Concat(p.On).All(WagonParts.All.ContainsKey)));
        Check("what is behind another doesn't come off", !parts.Remove("tubes") && parts.BlocksRemoval("tubes").SequenceEqual(["smokebox"]));

        // Each by its own plan, and back again
        string stuck = "";
        foreach (string id in WagonParts.All.Keys)
        {
            foreach (string one in parts.RemovalPlan(id)) if (!parts.Remove(one)) stuck += $" {id}:{one}";
            if (parts.Fitted(id)) stuck += $" {id}";
            foreach (string one in parts.FittingPlan()) if (!parts.Fit(one)) stuck += $" {id}+{one}";
            if (parts.Missing.Any()) stuck += $" {id} left {string.Join(",", parts.Missing)}";
        }
        Check("each comes off and all goes back", stuck == "", stuck);
        foreach (string id in WagonParts.All.Keys) foreach (string one in parts.RemovalPlan(id)) if (parts.Fitted(one)) parts.Remove(one);
        Check("it comes apart to the last part", parts.Missing.Count() == WagonParts.All.Count);
        int count = parts.FittingPlan().Count;
        foreach (string one in parts.FittingPlan()) parts.Fit(one);
        Check("and goes together from nothing", count == WagonParts.All.Count && !parts.Missing.Any());

        parts.Set("chimney", 0.3f);
        Check("nothing is mended on the wagon", !parts.Repair("chimney") && !parts.Replace("chimney"));
        parts.Remove("chimney");
        int paid = 0;
        parts.Charge = (cost, _) => { paid += cost; return paid < 50; };
        bool mended = parts.Repair("chimney");
        float first = parts.Now("chimney");
        parts.Set("chimney", 0.3f); parts.Repair("chimney");
        Check("a mend tops out lower each time and costs", mended && Mathf.IsEqualApprox(first, 0.92f) && Mathf.IsEqualApprox(parts.Now("chimney"), 0.84f) && paid > 0, $"{first:0.00}, {parts.Now("chimney"):0.00}, {paid} paid");
        Check("a new one is refused without the money", !parts.Replace("chimney") && parts.Now("chimney") < 1f);
        parts.Charge = null;
        var kept = (Godot.Collections.Dictionary)Json.ParseString(Json.Stringify(parts.Save()));
        var (_, other) = await Fresh();
        other.Load(kept);
        Check("saved and loaded it is the same", !other.Fitted("chimney") && Mathf.IsEqualApprox(other.Now("chimney"), 0.84f) && other.Missing.Count() == 1);
    }

    private async Task Wear()
    {
        // Fractions of a sound one's
        async Task<(float Speed, float Stop, float Bar)> Run(params (string Id, float Now)[] worn)
        {
            var (wagon, parts) = await Fresh();
            foreach (var (id, now) in worn) parts.Set(id, now);
            await Goes(wagon, 1f, 9f);
            float speed = wagon.RoadSpeed, bar = wagon.Boiler.Pressure, from = wagon.Position.Z;
            await Goes(wagon, -1f, 12f, () => wagon.RoadSpeed < 0.3f);
            return (speed, (from - wagon.Position.Z) / Mathf.Max(speed * speed, 0.1f), bar);
        }
        var sound = await Run();
        var pistons = await Run(("piston_l", 0.1f), ("piston_r", 0.1f), ("valves", 0.2f));
        Check("worn pistons and valves pull less", pistons.Speed < sound.Speed * 0.85f && pistons.Speed > 1f, $"{pistons.Speed:0.0} against {sound.Speed:0.0} m/s after 9 s");
        var brakes = await Run(WagonParts.Ends.Select(e => ($"brake_{e}", 0.05f)).ToArray());
        Check("worn brakes take longer", brakes.Stop > sound.Stop * 1.6f, $"{brakes.Stop / sound.Stop:0.0} times as far");

        var (wagon, parts) = await Fresh();
        foreach (string id in new[] { "tubes", "boiler", "safety" }) parts.Set(id, 0.1f);
        await Frames(5);
        for (int i = 0; i < 1800; i++) wagon.Boiler.Step(0.1f, 0f, 0f);
        Check("a leaking boiler loses its pressure", wagon.Boiler.Pressure < 9f, $"{wagon.Boiler.Pressure:0.0} bar after 3 minutes, tight {wagon.Boiler.Tightness:0.00}");

        (wagon, parts) = await Fresh();
        parts.Set("pump", 0f);
        for (int i = 0; i < 18000 && !wagon.Boiler.PlugMelted; i++) wagon.Boiler.Step(0.1f, 0.02f, 0.5f);
        Check("without a pump it runs dry, which burns the tubes", wagon.Boiler.PlugMelted && parts.Now("tubes") < 0.7f && parts.Now("firebox") < 0.85f, $"tubes {parts.Now("tubes"):0.00}");

        (wagon, parts) = await Fresh();
        parts.Set("tank", 0f);
        await Frames(120);
        Check("a rusted tank drips", wagon.Boiler.TankLevel < 0.999f && wagon.Boiler.TankLevel > 0.95f, $"{wagon.Boiler.TankLevel:0.000} after 2 s");

        (wagon, parts) = await Fresh();
        foreach (string one in parts.RemovalPlan("tubes")) parts.Remove(one);
        await Frames(20);
        Check("an open boiler holds neither steam nor fire", wagon.Boiler.Pressure < 0.1f && !wagon.Boiler.Lit && parts.WhyNoSteam.Contains("tubes"));
        wagon.Boiler.Light();
        await Frames(20);
        Check("and can't be lit", !wagon.Boiler.Lit);

        (wagon, parts) = await Fresh();
        parts.Remove("chain");
        await Goes(wagon, 1f, 3f);
        Check("without the chain it goes nowhere", Mathf.Abs(wagon.RoadSpeed) < 0.1f, $"{wagon.RoadSpeed:0.00} m/s");

        // Ordinary driving wears a little, a wall a lot and only in front
        (wagon, parts) = await Fresh();
        parts.WearScale = 60f;
        await Goes(wagon, 1f, 20f);
        await Goes(wagon, -1f, 4f);
        Check("driving wears what works", parts.Now("piston_l") is < 0.97f and > 0.5f && parts.Now("brake_fl") < 0.995f && parts.Now("wheel_rl") < 0.99f, $"20 minutes' worth: piston {parts.Now("piston_l"):0.00}, brake {parts.Now("brake_fl"):0.00}, tyre {parts.Now("wheel_rl"):0.00}, whole {parts.Overall:0.00}");
        (wagon, parts) = await Fresh();
        parts.WearScale = 0f;
        await Goes(wagon, 1f, 3f);
        Check("or nothing, if turned off", parts.Overall > 0.9999f);
        var wall = new StaticBody3D { Position = new(0f, 2f, -60f) };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(30f, 4f, 1f) } });
        _floor.AddChild(wall);
        await Goes(wagon, 1f, 12f);
        Check("a wall damages the front of it", parts.Now("smokebox") < 0.9f && parts.Now("brake_rl") > 0.999f, $"smokebox {parts.Now("smokebox"):0.00}, tubes {parts.Now("tubes"):0.00}, whole {parts.Overall:0.00}");
        _floor.QueueFree();
        _floor = null;
        await Frames(2);
    }

    private async Task Tiers()
    {
        async Task<(float Speed, float Stop, float Up)> Run(int tier)
        {
            var (one, its) = await Fresh();
            foreach (string id in WagonParts.All.Keys) its.Make(id, tier);
            await Goes(one, 1f, 3f);
            float early = one.RoadSpeed, up = 1f;
            await Goes(one, 1f, 14f);
            float speed = one.RoadSpeed, from = one.Position.Z;
            await Goes(one, -1f, 12f, () => one.RoadSpeed < 0.3f);
            float stop = (from - one.Position.Z) / (speed * speed);
            await Goes(one, 1f, 8f);
            one.Steer = 1f;
            await Goes(one, 1f, 5f, () => { up = Mathf.Min(up, one.GlobalBasis.Y.Y); return false; });
            return (early, stop, up);
        }
        var (iron, steel, best) = (await Run(0), await Run(1), await Run(2));
        Check("each tier gets away faster than the last", steel.Speed > iron.Speed * 1.05f && best.Speed > steel.Speed * 1.05f, $"{iron.Speed:0.0}, {steel.Speed:0.0}, {best.Speed:0.0} m/s after 3 s");
        Check("and stops shorter", steel.Stop < iron.Stop && best.Stop < steel.Stop, $"{iron.Stop:0.000}, {steel.Stop:0.000}, {best.Stop:0.000} m per (m/s)²");
        Check("the best still stays on its wheels in a hard turn", best.Up > 0.94f, $"up {best.Up:0.000}");

        var (wagon, parts) = await Fresh();
        foreach (string id in new[] { "tubes", "grate" }) parts.Make(id, 2);
        var plain = new Boiler();
        foreach (var boiler in new[] { plain, wagon.Boiler }) { boiler.Load(plain.Save() with { Heat = 140f }); for (int i = 0; i < 300; i++) boiler.Step(0.1f, 0f, 0.5f); }
        Check("better tubes and grate raise steam faster", wagon.Boiler.Pressure > plain.Pressure + 0.5f, $"{plain.Pressure:0.0} and {wagon.Boiler.Pressure:0.0} bar");
        parts.Damage("tubes", 0.4f); parts.Damage("tank", 0.4f);
        Check("masterwork takes a third of the damage", Mathf.IsEqualApprox(1f - parts.Now("tubes"), 0.14f, 0.002f) && Mathf.IsEqualApprox(1f - parts.Now("tank"), 0.4f, 0.002f), $"{parts.Now("tubes"):0.00}, {parts.Now("tank"):0.00}");

        parts.Make("tank", 2);
        wagon.Boiler.TakeWater(1000f);
        float holds = wagon.Boiler.Tank;
        parts.Remove("pump"); parts.Remove("tank");
        int paid = 0;
        parts.Charge = (cost, _) => { paid = cost; return true; };
        parts.Replace("tank", 1); parts.Fit("tank");
        wagon.Boiler.TakeWater(1000f);
        Check("a bigger tank holds more, and costs more", holds > 224f && wagon.Boiler.Tank is > 186f and < 189f && paid == 250 && parts.Now("tank") == 1f, $"{holds:0}, {wagon.Boiler.Tank:0} kg, {paid} paid");
        Check("steel and masterwork show on the wagon, iron as before", parts.Meshes["tank"][0].MaterialOverride != null && parts.Meshes["chimney"][0].MaterialOverride == null && wagon.Model.Parts["fire"].MaterialOverride != null);

        var kept = (Godot.Collections.Dictionary)Json.ParseString(Json.Stringify(parts.Save()));
        var (_, other) = await Fresh();
        other.Load(kept);
        Check("the tiers are saved", other.Tier("tank") == 1 && other.Tier("tubes") == 2 && other.Tier("chimney") == 0);
        foreach (var part in kept.Values) part.AsGodotArray().RemoveAt(3);
        other.Load(kept);
        Check("and a save from before them is iron", WagonParts.All.Keys.All(id => other.Tier(id) == 0) && !other.Fitted("pump"));
    }

    private void Key(Key key, bool down) => GetViewport().PushInput(new InputEventKey { PhysicalKeycode = key, Pressed = down });
    private void Pad(JoyButton button, bool down = true) => GetViewport().PushInput(new InputEventJoypadButton { ButtonIndex = button, Pressed = down });

    private async Task Working()
    {
        var (yard, wagon) = (World.Yard, World.Wagon);
        var (garage, parts) = (yard.Garage, yard.Condition);
        Player.UseClass("Fighter");
        Player.GoTo(World.At(105.4f, 0.1f, 157.25f), Mathf.Pi * 0.5f, 8);
        await Frames(90);
        await Until(() => Player.InteractPrompt.Contains("Work on"), 3f);
        Check("the bench offers it", Player.InteractPrompt.Contains("Work on the wagon"), Player.InteractPrompt);
        var (camera, stood, steam) = (GetViewport().GetCamera3D(), wagon.GlobalTransform, wagon.Boiler.Pressure);
        await Tap("interact");
        await Frames(10);
        Check("the same button opens it", garage.IsOpen && Player.Reading && GetViewport().GetCamera3D() != camera, Player.InteractPrompt);
        if (!garage.IsOpen) return;

        // In front of the part, with a real ray
        garage.Look(WagonXray.Mode.Body);
        garage.Select("engine");
        await Frames(60);
        Vector2 at = GetViewport().GetCamera3D().UnprojectPosition(wagon.GlobalTransform * parts.Middle("engine"));
        Check("a click finds what it points at", garage.Pick(at) == "engine", $"{garage.Pick(at)} at {at}");
        garage.Select(null);
        garage.Look(WagonXray.Mode.Deep);
        string through = garage.Pick(at);
        Check("and looks through the casings in the deep view", through is "piston_l" or "piston_r" or "valves" or "tubes", through);
        garage.Look(WagonXray.Mode.Off);

        // Held and let go
        garage.Select("chimney");
        Key(Godot.Key.Space, true);
        await Frames(15);
        bool working = garage.IsWorking;
        Key(Godot.Key.Space, false);
        await Frames(5);
        Check("let go too soon the bolts go back", working && !garage.IsWorking && parts.Fitted("chimney"));
        Key(Godot.Key.Space, true);
        await Until(() => !parts.Fitted("chimney"), 5f);
        Key(Godot.Key.Space, false);
        Check("held it comes off", !parts.Fitted("chimney") && !garage.IsWorking);
        Pad(JoyButton.DpadRight);
        Pad(JoyButton.RightShoulder);
        Check("the tier is picked for a new part", garage.Choice == 1 && parts.Tier("chimney") == 1);
        Pad(JoyButton.A);
        await Until(() => parts.Fitted("chimney"), 5f);
        Pad(JoyButton.A, false);
        Check("on the pad it goes back on", parts.Fitted("chimney") && garage.OnPad);

        // Deep inside, with everything in the way
        parts.Set("tubes", 0.2f);
        garage.Select("tubes");
        garage.TakeOff("tubes");
        await Until(() => !garage.IsWorking, 15f);
        await Frames(15);
        Check("the tubes come out after the smokebox and chimney", !parts.Fitted("tubes") && !parts.Fitted("smokebox") && !parts.Fitted("chimney") && wagon.Boiler.Pressure < 0.1f);
        Pad(JoyButton.LeftShoulder);
        Check("and are mended on the bench", Mathf.IsEqualApprox(parts.Now("tubes"), 0.92f), $"{parts.Now("tubes"):0.00}");
        garage.TakeOff("wheel_fl");
        await Until(() => !garage.IsWorking, 10f);
        Check("it is lifted for a wheel", garage.Lifted && !parts.Fitted("wheel_fl") && wagon.GlobalPosition.Y - stood.Origin.Y > 0.9f, $"{wagon.GlobalPosition.Y - stood.Origin.Y:0.00} m up");
        garage.Lift(false);
        await Frames(30);
        Check("and won't come down or be left without it", garage.Lifted && !garage.Close() && garage.IsOpen);
        garage.PutAllOn();
        await Until(() => !garage.IsWorking, 25f);
        Check("all goes back on", !parts.Missing.Any());
        Key(Godot.Key.Escape, true); Key(Godot.Key.Escape, true);
        await Frames(60);
        Check("left again, all as it was", !garage.IsOpen && !Player.Reading && GetViewport().GetCamera3D() == camera && wagon.GlobalTransform.Origin.DistanceTo(stood.Origin) < 0.03f && wagon.Parked && wagon.Boiler.Pressure > steam - 1f && wagon.Boiler.Lit, $"{wagon.GlobalTransform.Origin.DistanceTo(stood.Origin):0.000} m off, {wagon.Boiler.Pressure:0.0} bar");
        Check("and nothing of the garage is left on it", !wagon.Model.GetNode<WagonInsides>("Insides").Parts.Values.SelectMany(m => m).Any(m => m.Visible) && wagon.Model.Parts.Values.All(m => m.Visible && m.MaterialOverlay == null) && wagon.Model.Parts["chimney"].MaterialOverride == parts.Look("chimney") && wagon.Model.Parts["boiler"].MaterialOverride == null);

        // Hurt in the middle of it
        await Frames(30);
        yard.WorkOn();
        garage.TakeOff("wheel_rr");
        await Until(() => !parts.Fitted("wheel_rr"), 8f);
        bool off = !parts.Fitted("wheel_rr");
        Player.ThrowOff();
        await Frames(60);
        Check("interrupted, the wheel is on and the camera is back", off && !garage.IsOpen && parts.Fitted("wheel_rr") && GetViewport().GetCamera3D() == camera && !wagon.Fallen, $"off {off}, open {garage.IsOpen}");

        // The wagon goes away while one is at it
        yard.WorkOn();
        await Frames(10);
        bool open = garage.IsOpen;
        var (loose, _) = await Fresh();
        garage.Close(true);
        await Frames(5);
        Player.Reading = true;
        garage.Open(loose);
        await Frames(5);
        bool second = garage.IsOpen;
        loose.QueueFree();
        await Frames(10);
        Check("the wagon freed, the garage closes", open && second && !garage.IsOpen && GetViewport().GetCamera3D() == camera);
    }

    protected override async Task Run()
    {
        await Taking();
        await Wear();
        await Tiers();
        await Working();
    }
}

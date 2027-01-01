using System.Collections.Generic;
using Godot;
using SteamGarage;
using SteamWagon;

namespace SteamJeep;

// The jeep's parts for the garage: those of the wagon where it has the same, and hood, gears, springs, lamps and winch
public partial class JeepCondition : WagonCondition
{
    public static readonly IReadOnlyDictionary<string, PartInfo> List = Build();
    private static readonly string[] Needs = { "boiler", "tubes", "firebox", "grate", "smokebox", "safety", "engine", "valves", "piston_l", "piston_r", "crank", "chain", "gears", "tank" };
    private static readonly string[] Pulls = { "engine", "valves", "piston_l", "piston_r", "crank", "chain", "gears" };

    public override IReadOnlyDictionary<string, PartInfo> All => List;
    public override string Called => "Steam jeep";
    protected override string[] Needed => Needs;
    protected override string[] Pulling => Pulls;
    private Jeep Jeep => (Jeep)Wagon;

    private static Dictionary<string, PartInfo> Build()
    {
        var all = new Dictionary<string, PartInfo>();
        var old = WagonParts.All;
        void Add(PartInfo part) => all[part.Id] = part;
        Vector3 up = Vector3.Up, down = Vector3.Down, front = Vector3.Forward, side = Vector3.Right;
        string[] none = [], hood = ["hood"];

        Add(old["chimney"] with { On = ["smokebox"] });
        Add(old["smokebox"] with { About = "The end of the boiler under the chimney, where the smoke gathers. A leak here spoils the draught.", Out = side, Behind = ["chimney"], On = ["boiler"] });
        Add(old["tubes"] with { Out = -side });            // it lies left of the middle and comes out to the right, through the smokebox
        Add(old["safety"] with { Label = "Dome and safety valve", On = ["boiler"] });
        Add(old["boiler"] with { Behind = ["chimney", "smokebox", "tubes", "safety"] });
        Add(old["grate"]);
        Add(old["firebox"] with { Behind = ["grate", "boiler"] });

        Add(new("hood", "Hood", "Engine", "The lid over the engine. It comes off before anything under it does.", 50, 4, up, none, none));
        Add(old["valves"] with { Out = up, Behind = hood });
        Add(old["piston_l"] with { Behind = hood });
        Add(old["piston_r"] with { Behind = hood });
        Add(old["engine"] with { About = "The two cylinders under the hood that the pistons run in.", Behind = ["hood", "valves", "piston_l", "piston_r"], On = none });
        Add(old["crank"] with { Behind = ["hood", "piston_l", "piston_r", "chain"] });
        Add(old["chain"] with { Label = "Drive shaft and belts", About = "Take the turn to the gears and all four wheels. Slack, they lose some of it.", Out = down, On = ["crank"] });
        Add(new("gears", "Side gears", "Engine", "The cogs on both flanks, run by belts. Chipped teeth waste the pull, and without them it doesn't move.", 85, 6, side, none, none));

        Add(old["pump"] with { Out = up });
        Add(old["tank"] with { About = "Under the seats, with a keg at the back. Rusted through, it drips empty." });
        foreach (string id in new[] { "wheel", "brake" }) foreach (string end in WagonParts.Ends) Add(old[$"{id}_{end}"]);
        Add(new("springs", "Springs", "Running gear", "A coil at each corner. Tired ones let it bounce and wallow.", 75, 8, down, none, none, NeededToRoll: true));
        Add(old["steering"]);

        Add(new("lights", "Headlamps and lanterns", "Fittings", "Burn from dusk till morning. Cracked ones are dim, broken ones dark.", 35, 4, front, none, none));
        Add(new("winch", "Winch", "Fittings", "Eighteen metres of rope on a drum. Hook it to something and drive forward: it pulls the jeep up to it.", 90, 4, front, none, none));
        return all;
    }

    protected override Dictionary<string, List<MeshInstance3D>> Find()
    {
        var model = Jeep.Model;
        var insides = model.GetNodeOrNull<JeepInsides>("Insides");
        if (insides == null) model.AddChild(insides = new JeepInsides { Name = "Insides" });
        var found = new Dictionary<string, List<MeshInstance3D>>();
        foreach (string id in All.Keys) found[id] = insides.Parts.TryGetValue(id, out var within) ? within : [];
        foreach (var (name, mesh) in model.Parts)
        {
            string id = name switch
            {
                "rod_l" => "piston_l", "rod_r" => "piston_r", "valve_l" or "valve_r" => "valves", "fire" => "firebox", "coga" or "cogb" or "cogc" => "gears",
                "hook" => "winch", _ => name.StartsWith("spring_") ? "springs" : name,
            };
            if (found.TryGetValue(id, out var list)) list.Add(mesh);
        }
        return found;
    }

    public override void Apply()
    {
        base.Apply();
        if (Meshes == null) return;
        Wagon.Engine.Health *= Does("gears", 0.7f);
        foreach (var wheel in Wagon.Wheels) wheel.Damps = Mathf.Max(0.05f, Does("springs", 0.15f));
        Jeep.Winds = Health("winch") <= 0.02f ? 0f : Does("winch", 0.3f);
        Jeep.Model.LampsWork = Health("lights") <= 0.02f ? 0f : Does("lights", 0.25f);
        Jeep.Model.Parts["lamp"].Visible = Fitted("lights");
    }

    protected override void Wears(float wears, float speed, float works)
    {
        Damage("gears", works * 0.6f * wears);
        Damage("lights", 0.02f * wears);
        if (Jeep.Tight > 100f) Damage("winch", 2f * wears);
        float bounce = 0f;
        foreach (var wheel in Wagon.Wheels) bounce += Mathf.Abs(wheel.Compression - wheel.Droop);
        Damage("springs", bounce * speed * 0.15f * wears);
    }
}

// Tubes, grate, pump and brakes, and the water in the boiler
public partial class JeepInsides : WagonInsides
{
    public override void _EnterTree()
    {
        if (Parts.Count > 0) return;
        var model = GetParent<JeepModel>();
        foreach (string whole in new[] { "tubes", "grate", "pump" }) Parts[whole] = [model.Put(whole, $"Inside_{whole}", this, seen: false)];
        for (int i = 0; i < 4; i++)
        {
            var brake = model.Put("brake", $"Inside_brake_{WagonParts.Ends[i]}", model.Wheel(i).Node, Vector3.Zero, false);
            if (i % 2 == 1) brake.Rotation = new(0f, Mathf.Pi, 0f);
            Parts[$"brake_{WagonParts.Ends[i]}"] = [brake];
        }
        MakeWater();
        // The wagon's drum of water, laid across and shortened
        Water.Transform = new Transform3D(new Basis(Vector3.Up, Mathf.Pi * 0.5f), new(-0.17f, 1.78f, 1.3f)).ScaledLocal(new(0.9f, 0.9f, 0.56f)).TranslatedLocal(new(0f, -1.27f, 1.45f));
    }

    public override void Show(Wagon wagon) => Fill(wagon);
}

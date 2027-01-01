using System.Collections.Generic;
using Godot;
using SteamWagon;

namespace SteamGarage;

// One part that comes off. Behind: what must be off before it comes off or goes on. On: what must be on before it goes on.
public sealed record PartInfo(string Id, string Label, string Group, string About, int Price, int Bolts, Vector3 Out, string[] Behind, string[] On, bool HoldsSteam = false, bool NeededToRoll = false);

// What a part is made of. Wears: how fast it wears and breaks. Better: the share of the part's best gain that it gives
public sealed record PartTier(string Name, float Wears, float Better, float Price, Color Ink, Color Metal)
{
    public static readonly IReadOnlyList<PartTier> All =
    [
        new("Iron", 1f, 0f, 1f, new(0.93f, 0.89f, 0.81f), Colors.White),
        new("Steel", 0.6f, 0.5f, 2.5f, new(0.62f, 0.8f, 0.97f), new(0.72f, 0.8f, 0.9f)),
        new("Masterwork", 0.35f, 1f, 6f, new(1f, 0.79f, 0.33f), new(1f, 0.74f, 0.3f)),
    ];
}

// The steam wagon's parts, in the order the list shows them, and which meshes each is
public static class WagonParts
{
    public const string InsidesFile = "res://addons/steam_garage/models/wagon-insides.glb";
    public static readonly string[] Ends = { "fl", "fr", "rl", "rr" };
    private static readonly string[] EndNames = { "front left", "front right", "rear left", "rear right" };

    public static readonly IReadOnlyDictionary<string, PartInfo> All = Build();

    // What the best of a part gains, and in what. The others only last longer
    private static readonly Dictionary<string, (float By, string What)> Gains = new()
    {
        ["chimney"] = (0.05f, "heat from the fire"), ["smokebox"] = (0.05f, "heat from the fire"), ["tubes"] = (0.15f, "heat from the fire"), ["grate"] = (0.15f, "heat from the fire"),
        ["valves"] = (0.1f, "pull"), ["piston_l"] = (0.15f, "pull on its side"), ["piston_r"] = (0.15f, "pull on its side"), ["engine"] = (0.1f, "pull"), ["crank"] = (0.03f, "pull"), ["chain"] = (0.03f, "pull"),
        ["pump"] = (0.4f, "water a second"), ["tank"] = (0.5f, "water carried"), ["steering"] = (0.3f, "turning speed"), ["gears"] = (0.05f, "pull"), ["springs"] = (0.25f, "damping"), ["lights"] = (0.6f, "light"), ["winch"] = (0.5f, "pull on the rope"), ["wheel"] = (0.1f, "grip"), ["brake"] = (0.3f, "braking"),
    };
    private static (float By, string What) GainOf(string id) => Gains.TryGetValue(id.StartsWith("wheel_") ? "wheel" : id.StartsWith("brake_") ? "brake" : id, out var gain) ? gain : default;
    public static float Gain(string id, int tier) => 1f + GainOf(id).By * PartTier.All[tier].Better;
    public static string Says(string id, int tier)
    {
        var (made, (by, what)) = (PartTier.All[tier], GainOf(id));
        string lasts = made.Wears == 1f ? "Ordinary wear" : $"Wears {(1f - made.Wears) * 100f:0}% slower";
        return by * made.Better == 0f ? lasts : $"{lasts}, {by * made.Better * 100f:0.#}% more {what}";
    }

    private static Dictionary<string, PartInfo> Build()
    {
        var all = new Dictionary<string, PartInfo>();
        void Add(PartInfo part) => all[part.Id] = part;
        Vector3 up = Vector3.Up, down = Vector3.Down, front = Vector3.Forward, side = Vector3.Right;
        string[] none = [];

        Add(new("chimney", "Chimney", "Boiler", "Draws air through the fire. Choked or gone, the fire burns dull and steam comes back slowly.", 60, 4, up, none, ["smokebox"]));
        Add(new("smokebox", "Smokebox", "Boiler", "Gathers the smoke in front of the boiler. A leak here spoils the draught.", 90, 6, front, ["chimney"], ["boiler"]));
        Add(new("tubes", "Fire tubes", "Boiler", "Carry the fire's heat through the water. Worn ones leak steam, and running the boiler dry burns them.", 140, 6, front, ["smokebox"], ["boiler"], HoldsSteam: true));
        Add(new("safety", "Safety valve", "Boiler", "Lets steam off above the working pressure. A worn one never quite shuts.", 40, 3, up, none, ["firebox"], HoldsSteam: true));
        Add(new("boiler", "Boiler shell", "Boiler", "Holds the water and the steam. Cracked seams leak, and the pressure won't stay up.", 320, 8, up, ["chimney", "smokebox", "tubes", "engine"], ["firebox"], HoldsSteam: true));
        Add(new("grate", "Grate", "Boiler", "The bars the coal lies on. Burnt bars choke the fire.", 50, 4, down, none, ["firebox"]));
        Add(new("firebox", "Firebox", "Boiler", "Where the coal burns, with water all round it.", 260, 8, down, ["grate", "safety", "boiler"], none, HoldsSteam: true));

        Add(new("valves", "Slide valves", "Engine", "Let steam in at one end of the stroke and out at the other. Worn, they waste it.", 90, 4, side, none, ["engine"]));
        foreach (var (end, name) in new[] { ("l", "Left"), ("r", "Right") })
            Add(new($"piston_{end}", $"{name} piston and rod", "Engine", "Pushed to and fro by the steam. Worn rings let it past: less pull for more steam.", 110, 4, up, none, ["engine", "crank"]));
        Add(new("engine", "Cylinders", "Engine", "The block on top of the boiler that the pistons run in.", 240, 8, up, ["valves", "piston_l", "piston_r"], ["boiler"]));
        Add(new("crank", "Crankshaft and flywheel", "Engine", "Turns the pistons' push into a turn.", 180, 6, up, ["piston_l", "piston_r", "chain"], none));
        Add(new("chain", "Drive chain", "Engine", "Takes the turn to the rear wheels. Slack, it loses some of it.", 70, 2, side, none, ["crank"]));

        Add(new("pump", "Feed pump", "Water", "Puts water from the tank into the boiler. When it fails the boiler runs dry.", 80, 4, side, none, ["tank"]));
        Add(new("tank", "Water tank", "Water", "Rides under the cab. Rusted through, it drips empty.", 100, 6, down, ["pump"], none));

        for (int i = 0; i < 4; i++) Add(new($"wheel_{Ends[i]}", $"Wheel, {EndNames[i]}", "Running gear", "A worn tyre slides sooner, in corners and under the brakes.", 60, 6, side, none, [$"brake_{Ends[i]}"], NeededToRoll: true));
        for (int i = 0; i < 4; i++) Add(new($"brake_{Ends[i]}", $"Brake, {EndNames[i]}", "Running gear", "A lined band round a drum. The lining wears away with stopping.", 45, 3, side, [$"wheel_{Ends[i]}"], none, NeededToRoll: true));
        Add(new("steering", "Steering wheel", "Running gear", "Worn joints turn it slowly and not as far.", 40, 1, up, none, none, NeededToRoll: true));
        return all;
    }

    // The meshes of each part. What the wagon itself doesn't show is put on it here, hidden, once
    public static Dictionary<string, List<MeshInstance3D>> Find(WagonModel model)
    {
        var insides = model.GetNodeOrNull<WagonInsides>("Insides");
        if (insides == null) model.AddChild(insides = new WagonInsides { Name = "Insides" });
        var found = new Dictionary<string, List<MeshInstance3D>>();
        foreach (string id in All.Keys) found[id] = insides.Parts.TryGetValue(id, out var within) ? within : [];
        foreach (var (name, mesh) in model.Parts)
        {
            string id = name switch { "rod_l" => "piston_l", "rod_r" => "piston_r", "fire" or "needle" or "regulator" => "firebox", _ => name };
            if (found.TryGetValue(id, out var list)) list.Add(mesh);
        }
        return found;
    }
}

// Tubes, grate, valves, pump and brakes, and the water in the boiler
public partial class WagonInsides : Node3D
{
    public Dictionary<string, List<MeshInstance3D>> Parts { get; } = new();
    public MeshInstance3D Water { get; protected set; }
    private const float Drum = 0.345f, From = -2.06f, To = -0.84f, Middle = 1.27f, ValveThrow = 0.05f;
    private static readonly Vector3 ValveAt = new(0.15f, 1.72f, -1.76f);
    private readonly MeshInstance3D[] _valves = new MeshInstance3D[2];
    private float _level = -1f;

    public override void _EnterTree()
    {
        if (Parts.Count > 0) return;
        var made = GD.Load<PackedScene>(WagonParts.InsidesFile).Instantiate();
        var meshes = new Dictionary<string, Mesh>();
        foreach (var node in made.FindChildren("*", "MeshInstance3D", true, false)) meshes[node.Name] = ((MeshInstance3D)node).Mesh;
        made.Free();
        MeshInstance3D Put(string part, string mesh, Node3D under, Vector3 at = default)
        {
            var one = new MeshInstance3D { Name = $"Inside_{part}", Mesh = meshes[mesh], Position = at, Visible = false };
            under.AddChild(one);
            if (!Parts.TryGetValue(part, out var list)) Parts[part] = list = [];
            list.Add(one);
            return one;
        }
        foreach (string whole in new[] { "tubes", "grate", "pump" }) Put(whole, whole, this);
        for (int i = 0; i < 2; i++) _valves[i] = Put("valves", "valve", this, ValveAt with { X = i == 0 ? -ValveAt.X : ValveAt.X });
        var model = GetParent<WagonModel>();
        for (int i = 0; i < 4; i++) Put($"brake_{WagonParts.Ends[i]}", "brake", model.Wheel(i).Node, new(i % 2 == 0 ? 0.17f : -0.17f, 0f, 0f));
        MakeWater();
    }

    protected void MakeWater() => AddChild(Water = new MeshInstance3D { Name = "Water", Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = new StandardMaterial3D { AlbedoColor = new(0.2f, 0.55f, 0.8f, 0.3f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled } });

    public virtual void Show(Wagon wagon)
    {
        // A quarter turn ahead of its piston
        for (int i = 0; i < 2; i++) _valves[i].Position = _valves[i].Position with { Z = ValveAt.Z + ValveThrow * Mathf.Sin(-wagon.Engine.Turned + (i == 0 ? 0f : Mathf.Pi * 0.5f) + Mathf.Pi * 0.5f) };
        Fill(wagon);
    }

    protected void Fill(Wagon wagon)
    {
        float level = Mathf.Snapped(Mathf.Clamp(wagon.Boiler.Level, 0f, 1f) * 0.86f, 0.01f);
        if (level == _level) return;
        Water.Mesh = level < 0.02f ? null : Filled(_level = level);
        _level = level;
    }

    // A lying drum filled so high
    private static ArrayMesh Filled(float level)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int n = 18;
        float top = Mathf.Asin(Mathf.Clamp(level * 2f - 1f, -1f, 1f));
        Vector3 At(int i, float z) { float a = Mathf.Lerp(-Mathf.Pi - top, top, i / (float)n); return new(Drum * Mathf.Cos(a), Middle + Drum * Mathf.Sin(a), z); }
        void Tri(Vector3 a, Vector3 b, Vector3 c) { st.AddVertex(a); st.AddVertex(b); st.AddVertex(c); }
        for (int i = 0; i <= n; i++)
        {
            int next = (i + 1) % (n + 1);      // the last side is the surface
            Tri(At(i, From), At(next, From), At(next, To)); Tri(At(i, From), At(next, To), At(i, To));
            if (i > 0 && i < n) foreach (float z in new[] { From, To }) Tri(At(0, z), At(i, z), At(i + 1, z));
        }
        return st.Commit();
    }
}

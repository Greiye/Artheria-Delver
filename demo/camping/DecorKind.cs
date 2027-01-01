using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

public enum DecorWay { Floor, Flat, Hang, Wall }

// Something to furnish a tent with. Size is its width and depth on the floor in metres. One with a stat makes the day after sleeping beside
// it better by Bonus, and takes one of the tent's few places for those; the rest are for looks.
public sealed record DecorKind(string Id, string Name, string Model, Vector2 Size, Stat? Stat = null, int Bonus = 0)
{
    public DecorWay Way { get; init; } = DecorWay.Floor;
    public float Scale { get; init; } = 1f;
    public string On { get; init; }                         // the model it lies on, and how high that is
    public float OnHeight { get; init; }
    public float Tall { get; init; } = 1f;
    public float Light { get; init; }                       // how high its flame is. 0 has none
    public bool PavilionOnly { get; init; }

    public const int Most = 3;                              // the most all props together add to one stat
    private const string Folder = "res://demo/camping/props/";

    public static readonly DecorKind[] All =
    [
        new("meat", "Hanging meat", Folder + "hangingMeat.glb", new(0.5f, 0.5f), ParkourClasses.Stat.Strength, 1) { Way = DecorWay.Hang },
        new("rack", "Weapon rack", Folder + "armory-rack.glb", new(1f, 0.5f), ParkourClasses.Stat.Strength, 2) { Scale = 0.66f, Tall = 1.42f },
        new("rug", "Rug", Folder + "rug.glb", new(1.5f, 1f), ParkourClasses.Stat.Endurance, 1) { Way = DecorWay.Flat, Scale = 0.74f },
        new("fire", "Fire basket", Folder + "market-fire-basket.glb", new(0.5f, 0.5f), ParkourClasses.Stat.Endurance, 2) { Scale = 0.85f, Tall = 0.64f, Light = 0.8f },
        new("book", "Open book", Folder + "openBook.glb", new(0.5f, 0.5f), ParkourClasses.Stat.Wisdom, 1) { On = Folder + "tavern-stool.glb", OnHeight = 0.53f, Tall = 0.6f },
        new("map", "Map table", Folder + "treasureMap.glb", new(1f, 1f), ParkourClasses.Stat.Wisdom, 2) { On = Folder + "table.glb", OnHeight = 0.78f, Tall = 0.8f },
        new("basin", "Washbasin", Folder + "washbasin.glb", new(0.75f, 0.5f), ParkourClasses.Stat.Charisma, 1),
        new("mirror", "Mirror", Folder + "mirror.glb", new(0.5f, 0.25f), ParkourClasses.Stat.Charisma, 2) { Way = DecorWay.Wall },
        new("candles", "Candelabra", Folder + "candelabra.glb", new(0.5f, 0.5f), ParkourClasses.Stat.Willpower, 1) { Scale = 0.85f, Tall = 1.35f, Light = 1.4f },
        new("bowl", "Offering bowl", Folder + "offeringBowl.glb", new(0.75f, 0.75f), ParkourClasses.Stat.Willpower, 2) { Tall = 0.9f },

        new("shelf", "Bookshelf", Folder + "bookshelf.glb", new(0.75f, 0.5f)) { Scale = 0.75f, Tall = 1.42f },
        new("chest", "Chest", Folder + "chest.glb", new(1f, 0.5f)) { Tall = 0.5f },
        new("table", "Table", Folder + "table.glb", new(1f, 1f)) { Tall = 0.78f },
        new("stool", "Stool", Folder + "tavern-stool.glb", new(0.5f, 0.5f)) { Tall = 0.53f },
        new("screen", "Folding screen", Folder + "foldingScreen.glb", new(1.5f, 0.25f)) { Scale = 0.8f, Tall = 1.4f },
        new("tapestry", "Tapestry", Folder + "tapestry.glb", new(1.25f, 0.25f)) { Way = DecorWay.Wall, Scale = 0.8f },
        new("lantern", "Lantern", Folder + "lantern.glb", new(0.5f, 0.5f)) { Way = DecorWay.Hang, Light = -0.3f },
        new("planter", "Planter", Folder + "planter.glb", new(1f, 0.5f)) { Tall = 0.62f },
        new("bed2", "Second bed", "res://addons/building_module/props/kaykit-bed_decorated.glb", new(1.5f, 1.5f)) { Scale = 0.5f, Tall = 0.45f, PavilionOnly = true },
    ];
    public static DecorKind Named(string id) => All.FirstOrDefault(k => k.Id == id);

    public string Gives => Stat is { } stat ? $"{stat} +{Bonus}" : "";

    // What sleeping among these is worth the day after. A second one of a kind adds nothing
    public static Dictionary<Stat, int> Worth(IEnumerable<DecorKind> kinds)
        => kinds.Where(k => k.Stat != null).Distinct().GroupBy(k => k.Stat.Value).ToDictionary(g => g.Key, g => Mathf.Min(g.Sum(k => k.Bonus), Most));

    public Node3D Make()
    {
        var all = new Node3D { Name = Id };
        Node3D Load(string path, float up)
        {
            var model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
            (model.Scale, model.Position) = (Vector3.One * Scale, Vector3.Up * up);
            all.AddChild(model);
            return model;
        }
        if (On != null) Load(On, 0f);
        var main = Load(Model, OnHeight);
        if (PavilionOnly) main.Position = -PackKind.Around(main).GetCenter() with { Y = 0f };
        if (Light != 0f) all.AddChild(new OmniLight3D { Position = Vector3.Up * Light, LightColor = new(1f, 0.72f, 0.4f), LightEnergy = 1.2f, OmniRange = 4f });
        return all;
    }
}

using System;
using AreaSound;
using Godot;

// What every place in the game sounds like. Sources: demo/sounds/CREDITS.md
public static class SoundPlaces
{
    private const string Beds = "res://demo/sounds/places/", Tunes = "res://demo/sounds/music/";
    public const string Exploration = Tunes + "exploration.ogg", Harvest = Tunes + "harvest_season.ogg", Moon = Tunes + "rising_moon.ogg", Market = Tunes + "market_day.ogg",
        Inn = Tunes + "old_tower_inn.ogg", Bard = Tunes + "bards_tale.ogg", Victory = Tunes + "victory.ogg", Defeat = Tunes + "defeat.ogg";
    private const string Morning = Beds + "morning.ogg", Woods = Beds + "woods.ogg", Night = Beds + "night.ogg", Crickets = Beds + "crickets.ogg", Crowd = Beds + "crowd.ogg", Cave = Beds + "cave.ogg";
    public const string Water = Beds + "river.ogg", Fire = Beds + "fire.ogg", Drips = Beds + "drips.ogg";

    // The training yard and its courses. No music: one comes here to fight or to climb
    public static readonly SoundPlace Yard = new("yard", Morning, -12f);
    public static readonly SoundPlace Hall = new("hall", "res://demo/sounds/hall_loop.wav", -4f, 0.25f);

    // Open country and the town in it, by the part of the day. At night only the insects play
    public static SoundPlace Country(Segment now) => now switch
    {
        Segment.Morning => new("country, morning", Morning, -10f, 0f, Harvest),
        Segment.Market => new("country, day", Woods, -12f, 0f, Exploration),
        Segment.Dusk => new("country, dusk", Crickets, -14f, 0f, Moon),
        _ => new("country, night", Night, -12f),
    };
    public static SoundPlace Town(Segment now) => now switch
    {
        Segment.Morning => new("town, morning", Morning, -13f),
        Segment.Market => new("town, market", Crowd, -14f, 0f, Market),
        Segment.Dusk => new("town, dusk", Crickets, -18f, 0f, Bard),
        _ => new("town, night", Night, -17f),
    };
    public static SoundPlace CoffeeShop(Segment now) => now == Segment.Night ? null : new("coffee shop", Crowd, -24f, 0.1f);

    // The campaign. The musicians stop when the brawl does not
    public static readonly SoundPlace NightMarket = new("night market", Crowd, -16f, 0f, Market);
    public static readonly SoundPlace Tavern = new("tavern", Crowd, -13f, 0.12f, Inn, Bard), TavernHushed = new("tavern, after", Crickets, -22f, 0.12f);
    public static readonly SoundPlace BackYard = new("back yard", Crickets, -12f);
    public static readonly SoundPlace Ruins = new("temple ruins", Woods, -12f, 0f, Exploration);
    public static readonly SoundPlace Dungeon = new("dungeon", Cave, -9f, 0.8f);
    public static readonly SoundPlace Flooded = new("flooded temple", Cave, -10f, 0.65f);

    // Beside each fire there is one
    public static SoundSpot Burning(Vector3 at, float loud = -4f, float reach = 14f, Func<bool> on = null) => new() { Name = "FireSound", Noise = Fire, Position = at, Loud = loud, Reach = reach, On = on };
    public static SoundSpot Dripping(Vector3 at) => new() { Name = "Drip", Noise = Drips, Position = at, Loud = -4f, Reach = 16f };
}

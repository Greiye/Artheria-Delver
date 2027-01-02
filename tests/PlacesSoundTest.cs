using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AreaSound;
using Godot;
using ParkourMovement;

// Run: godot --headless --fixed-fps 60 --path . res://tests/places_sound_test.tscn
// That each place sounds like itself, that music comes seldom and makes way, and that walls and caves are heard.
public partial class PlacesSoundTest : OpenWorldProbe
{
    private AreaSounds Air => Player.Ambience;
    private async Task Put(float x, float z, float y = 0.1f, int frames = 130)
    {
        Player.GoTo(World.At(x, y, z), 0f, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(frames);
    }
    private static SoundSpot Spot(Node under, string name) => under.FindChildren(name, "AudioStreamPlayer3D", true, false).OfType<SoundSpot>().First();
    private static AudioEffectReverb Echo(string bus)
    {
        int at = AudioServer.GetBusIndex(bus);
        for (int i = 0; i < AudioServer.GetBusEffectCount(at); i++) if (AudioServer.GetBusEffect(at, i) is AudioEffectReverb reverb && AudioServer.IsBusEffectEnabled(at, i)) return reverb;
        return null;
    }

    protected override async Task Run()
    {
        Player.Enemies = false;
        var files = typeof(SoundPlaces).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Where(f => f.IsLiteral && ((string)f.GetRawConstantValue()).EndsWith(".ogg")).Select(f => (string)f.GetRawConstantValue()).ToArray();
        Check("Every sound of a place is there", files.Length == 17 && files.All(f => ResourceLoader.Exists(f)), $"{files.Length}");
        Check("Beds loop, music doesn't", files.All(f => GD.Load<AudioStreamOggVorbis>(f).Loop == f.Contains("/places/")));

        // Coming somewhere
        Check("The town at market time", await Until(() => Air.Place?.Name == "town, market", 3f) && Air.Playing, Air.Place?.Name);
        Check("It has its music soon after coming", await Until(() => Air.Piece == SoundPlaces.Market, 8f), Air.Piece);
        var water = Spot(World, "RiverSound");

        // A fight
        Player.Music.Stir(20f);
        await Frames(50);
        Check("A fight stops it and has its own", Air.Piece == null && Player.Music.IsPlaying, $"{Air.Piece}, {Player.Music.Loudness:0.00}");
        Check("It ends with the bar it is in, and quiet follows", await Until(() => !Player.Music.IsPlaying, 16f) && Air.Wait >= 39f, $"{Air.Wait:0} s");

        // Out of town
        await Put(60f, 200f);
        Check("The country by day", Air.Place.Name == "country, day", Air.Place.Name);
        Check("Somewhere new has its own piece", await Until(() => Air.Piece == SoundPlaces.Exploration, 9f), $"{Air.Piece}, {Air.Wait:0} s");
        await Put(96f, 122f, frames: 30);
        Check("A moment over the border isn't a change", Air.Place.Name == "country, day", Air.Place.Name);
        await Frames(100);
        Check("After that it is", Air.Place.Name == "town, market", Air.Place.Name);
        await Frames(600);
        Check("What doesn't fit has faded, and coming back isn't coming anew", Air.Piece == null && Air.Wait > 150f, $"{Air.Piece}, {Air.Wait:0} s");

        // The day goes by
        World.Segment = Segment.Dusk;
        Check("Dusk in town has another", await Until(() => Air.Piece == SoundPlaces.Bard, 9f), Air.Piece);
        World.Segment = Segment.Night;
        await Frames(900);
        Check("At night there are only insects", Air.Place.Name == "town, night" && Air.Piece == null && Air.Playing, $"{Air.Place.Name}, {Air.Piece}");
        World.Segment = Segment.Morning;

        // The river and a fire
        await Put(122f, 96f);
        bool near = water.Playing;
        float beside = water.GlobalPosition.DistanceTo(Player.GlobalPosition);
        await Put(60f, 200f);
        Check("The river is heard beside it, not from afar", near && beside < 14f && !water.Playing, $"{beside:0} m");
        var fire = CampProps.Campfire();
        World.AddChild(fire);
        fire.GlobalPosition = World.At(63f, 0f, 200f);
        await Frames(40);
        var burning = Spot(fire, "FireSound");
        Check("A campfire is heard, in the open", burning.Playing && !burning.Behind);
        var wall = new StaticBody3D { Position = new(61.2f, 2f, 200f) };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(0.3f, 6f, 30f) } });
        World.AddChild(wall);
        fire.Position = new(68f, 0f, 200f);
        await Frames(40);
        Check("With a wall before it, duller", burning.Playing && burning.Behind && burning.AttenuationFilterCutoffHz == Walls.DullHz);
        Player.HitSounds.Play("ring", fire.GlobalPosition);
var blow = Player.HitSounds.GetChildren().OfType<AudioStreamPlayer3D>().Single(v => v.Playing && v.GlobalPosition.DistanceTo(fire.GlobalPosition) < 0.1f);
        Check("So is a blow behind it", blow.AttenuationFilterCutoffHz == Walls.DullHz);
        wall.QueueFree();
        for (int i = 0; i < 9; i++) World.AddChild(SoundPlaces.Burning(new(60f + i, 0.5f, 203f)));
        await Frames(40);
        int on = World.FindChildren("FireSound*", "AudioStreamPlayer3D", true, false).OfType<SoundSpot>().Concat(World.GetChildren().OfType<SoundSpot>()).Distinct().Count(s => s.Playing);
        Check("Only the nearest few at once", on == AreaSounds.Most && Air.Spots == on, $"{on}");

        // Speech, and the switch in the menu
        int voice = AudioServer.GetBusIndex(AudioBuses.Voice), music = AudioServer.GetBusIndex(AudioBuses.Music);
        Check("Music makes way for speech", voice > music && Enumerable.Range(0, AudioServer.GetBusEffectCount(music)).Count(i => AudioServer.GetBusEffect(music, i) is AudioEffectCompressor { Sidechain: var by } && by == AudioBuses.Voice) == 1);
        Air.Enabled = false;
        await Frames(30);
        bool off = !Air.Playing && !burning.Playing && Air.Piece == null;
        Air.Enabled = true;
        await Frames(30);
        Check("The menu can switch it off and on", off && Air.Playing);

        // Under the temple
        Check("No echo in the open", Echo(AudioBuses.Fight) == null);
        Chapter1.Open(Player, 3);
        await Frames(330);
        Check("The dungeon: cave air, an echo and no music", Air.Place.Name == "dungeon" && Air.Place.Music.Length == 0 && Air.Piece == null && Echo(AudioBuses.Fight) is { Wet: > 0.2f }, $"{Air.Place.Name}, {Echo(AudioBuses.Fight)?.Wet:0.00}");
        Air.Sting(SoundPlaces.Victory);
        Player.Music.Stir(20f);
        await Frames(60);
        Check("A moment of the story is heard out", Air.Piece == SoundPlaces.Victory, Air.Piece);
    }
}

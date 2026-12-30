using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// What the player's Bard knows and has ready, kept between games in the options file
public static class SongShelf
{
    public static void Load()
    {
        SongBook.Changed -= Save;
        SongBook.Forget();
        var saved = OptionsStore.ReadSection("songs");
        T[] Names<T>(string key) where T : struct, Enum => saved.TryGetValue(key, out var text) ? [.. text.AsString().Split(',').Where(n => Enum.IsDefined(typeof(T), n)).Select(Enum.Parse<T>)] : [];
        foreach (var song in Names<Song>("known")) SongBook.Learn(song);
        foreach (var rite in Names<Ritual>("rituals")) SongBook.Learn(rite);
        var set = Names<Song>("set");
        for (int i = 0; i < set.Length && i < SongBook.Places; i++) SongBook.Prepare(set[i], i);
        var rites = Names<Ritual>("ready");
        for (int i = 0; i < rites.Length && i < SongBook.RitePlaces; i++) SongBook.Prepare(rites[i], i);
        SongBook.Changed += Save;
    }

    private static void Save() => OptionsStore.WriteSection("songs", new()
    {
        ["known"] = string.Join(",", SongBook.Songs), ["rituals"] = string.Join(",", SongBook.Rituals), ["set"] = string.Join(",", SongBook.Set), ["ready"] = string.Join(",", SongBook.Rites),
    });
}

// Plays a tune by itself: the opening and then the verse, or a whole ritual, once
public partial class TunePlayer : Node
{
    private readonly List<AudioStreamPlayer> _voices = new();
    private double _time;
    private int _struck;

    public Tune Tune { get; private set; }          // null when nothing is on
    public VerseNote[] Notes { get; private set; } = [];
    public double Position => _time / BardKit.Beat;     // in beats

    public void Play(Tune tune)
    {
        (Tune, _time, _struck) = (tune, -0.25, 0);
        double each = tune.Quick ? 0.5 : 1;
        Notes = [.. tune.Steps.Select((c, i) => new VerseNote(i * each, c - '0', each)), .. tune.Verse?.Notes.Select(n => n with { At = n.At + tune.Steps.Length }) ?? []];
        foreach (var note in Notes) Prepare(note);
    }

    public void Stop() { Tune = null; foreach (var voice in _voices) voice.Stop(); }

    private static int Midi(VerseNote note) => BardKit.Key.Degree(note.Step).Midi + (note.Sharp ? 1 : 0);
    private static void Prepare(VerseNote note) => BandSounds.Get(Instrument.Lute, Midi(note));

    public override void _Process(double delta)
    {
        if (Tune == null) return;
        _time += delta / Engine.TimeScale;
        // Each push of a roll by itself
        for (; _struck < Notes.Length && Notes[_struck].At <= Position; _struck++)
        {
            var note = Notes[_struck];
            for (int i = 0; i < note.Roll; i++)
                if (i == 0) Sound(note);
                else GetTree().CreateTimer(note.Length * i / note.Roll * BardKit.Beat, true, false, true).Timeout += () => { if (IsInstanceValid(this) && Tune != null) Sound(note); };
        }
        if (Position > Notes[^1].End + 1) Tune = null;
    }

    private void Sound(VerseNote note)
    {
        var voice = _voices.Find(v => !v.Playing);
        if (voice == null)
        {
            AudioBuses.Ensure();
            _voices.Add(voice = new AudioStreamPlayer { Bus = AudioBuses.Music, VolumeDb = -6f });
            AddChild(voice);
        }
        voice.Stream = BandSounds.Get(Instrument.Lute, Midi(note));
        voice.Play();
    }
}

// A page of music lying about. Whoever takes it knows the song from then on, and hears it once. It is only there while the song is unknown.
// To put one in any level: AddChild(new SheetPage { Player = player, Teaches = "Reel", Position = ... })
public partial class SheetPage : Node3D
{
    // The five in the practice hall, set by hand
    public static readonly (string Name, Vector3 At, string Where)[] Hall =
    [
        ("Shanty", new(1.2f, 2.1f, 8.6f), "on the platform before the air dash gap"),
        ("Rag", new(-36f, 1.1f, -34f), "at the posts for precision jumps"),
        ("War Drums", new(-17.5f, 4.1f, -14f), "on the landing roll platform"),
        ("Reel", new(43.6f, 4.1f, -16.9f), "by the zip line"),
        ("Dawn", new(-37.5f, 12.1f, 16f), "at the top of the ragdoll tower"),
    ];

    public DemoPlayer Player { get; init; }
    public string Teaches { get; init; }            // a fight song's name or a ritual's
    public const float Reach = 1f;

    private int SongAt => _song ??= Array.FindIndex(BardSongs.Songs, s => s.Name == Teaches);
    private int RiteAt => _rite ??= Array.FindIndex(BardSongs.Rituals, r => r.Name == Teaches);
    private int? _song, _rite;                      // looked up once: they are asked for every frame
    public bool IsThere => !(SongAt >= 0 ? SongBook.Knows((Song)SongAt) : SongBook.Knows((Ritual)RiteAt));
    private Node3D _page;
    private TunePlayer _player;
    private float _time, _told;
    private FloatItem _label;

    public override void _Ready()
    {
        AddChild(_player = new TunePlayer());
        AddChild(_page = new Node3D { Position = Vector3.Up * 0.9f });
        var paper = YardSign.Box(_page, Vector3.Zero, new(0.34f, 0.46f, 0.012f), new(0.95f, 0.9f, 0.75f));
        paper.MaterialOverride = new StandardMaterial3D { AlbedoColor = new(0.95f, 0.9f, 0.75f), EmissionEnabled = true, Emission = new(0.9f, 0.7f, 0.3f), EmissionEnergyMultiplier = 0.35f };
        Color ink = new(0.12f, 0.1f, 0.08f);
        foreach (float side in new[] { 0.008f, -0.008f })
            for (int staff = 0; staff < 3; staff++)
            {
                float top = 0.17f - staff * 0.13f;
                for (int line = 0; line < 4; line++) YardSign.Box(_page, new(0f, top - line * 0.018f, side), new(0.28f, 0.003f, 0.002f), ink);
                for (int note = 0; note < 4; note++) YardSign.Box(_page, new(-0.1f + note * 0.065f, top - (note * 7 + staff * 5) % 4 * 0.018f, side), new(0.024f, 0.018f, 0.004f), ink);
            }
        AddChild(new Interactable { Range = 2.2f, AnchorHeight = 1.4f, Prompt = () => $"Take the sheet music: {Teaches}", Enabled = () => IsThere, Act = Take });
        _label = FloatingLabels.Register(() => GlobalPosition + Vector3.Up * 1.3f, () => _told > 0f ? $"Learned {Teaches}. Get it ready at a music stand" : "", () => FloatPriority.Interactable, new Color(1f, 0.85f, 0.45f));
    }

    public override void _ExitTree() => FloatingLabels.Unregister(_label);

    public override void _Process(double delta)
    {
        _told -= (float)delta;
        if (_page.Visible = IsThere) _page.Rotation = new(0f, _time += (float)delta, 0f);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (IsThere && IsInstanceValid(Player) && Player.GlobalPosition.DistanceTo(GlobalPosition) <= Reach) Take();
    }

    public void Take()
    {
        if (!IsThere) return;
        var tune = SongAt >= 0 ? BardSongs.Songs[SongAt] : BardSongs.Rituals[RiteAt];
        if (SongAt >= 0) SongBook.Learn((Song)SongAt); else SongBook.Learn((Ritual)RiteAt);
        Player.Found($"Sheet music: {Teaches}");
        _told = 6f;
        _player.Play(tune);
    }
}

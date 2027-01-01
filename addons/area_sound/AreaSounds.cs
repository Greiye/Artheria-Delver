using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace AreaSound;

// The air of wherever the player is, and music now and then. Music is kept for when it says something: on coming somewhere, and again only after
// minutes of quiet. It waits while people talk, stops for a fight, and a piece that doesn't fit the next place goes with the last one.
public partial class AreaSounds : Node
{
    public Func<Vector3> Ear { get; init; }                 // where sounds are heard from
    public Func<Vector3> Where { get; init; }               // and who it is that is somewhere
    public Func<bool> Fighting { get; init; } = () => false;
    public Func<bool> Talking { get; init; } = () => false;
    public SoundPlace Elsewhere { get; init; }              // outside every SoundArea

    public float Settle { get; set; } = 5f;                 // seconds from coming somewhere to its music
    public Vector2 Quiet { get; set; } = new(180f, 300f);   // from, to: seconds between two pieces
    public float AgainAfter { get; set; } = 600f;           // seconds until coming back somewhere counts as coming there
    public float AfterFight { get; set; } = 40f;            // seconds of quiet at the least
    public float MusicDb { get; set; } = -13f;
    public static int Most = 6;                             // spots heard at once

    public SoundPlace Place { get; private set; }
    public string Piece { get; private set; }               // what is playing, or null
    public float Wait { get; private set; }                 // seconds of quiet left
    public bool Playing => _beds[_bed].Playing;
    public int Spots { get; private set; }
    public bool Enabled { get => _enabled; set { _enabled = value; if (!value) Silence(); } }

    private const float Silent = -60f, Looks = 0.25f, Stays = 1f, Crosses = 3f, Leaves = 4f, Breaks = 0.5f;
    private bool _enabled = true, _sting;
    private readonly AudioStreamPlayer[] _beds = [new(), new()];
    private readonly float[] _share = [0f, 0f];
    private readonly AudioStreamPlayer _music = new();
    private readonly Dictionary<string, double> _heard = new();
    private readonly List<(float Far, SoundSpot Spot)> _near = new();
    private int _bed, _turn;
    private float _look, _new, _left = 1f, _fade, _echo;    // _left: 1..0, how much of the piece is left while it fades. _fade: over how many seconds, 0 is not
    private double _clock;
    private SoundPlace _next;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;               // the world goes on behind menus and scenes
        AudioBuses.Ensure();
        foreach (var bed in _beds) { bed.Bus = AudioBuses.Ambience; AddChild(bed); }
        _music.Bus = AudioBuses.Music;
        _music.Finished += Ended;
        AddChild(_music);
    }

    public override void _Process(double delta)
    {
        if (!_enabled) return;
        float dt = (float)delta;
        _clock += delta;
        if ((_look -= dt) <= 0f) { Look(Looks - _look); _look = Looks; }
        for (int i = 0; i < 2; i++)
        {
            float to = i == _bed && Place?.Bed != null ? 1f : 0f;
            if (_share[i] == to) continue;
            _share[i] = Mathf.MoveToward(_share[i], to, dt / Crosses);
            Level(i);
        }
        Score(dt);
        Echoes(dt);
    }

    // For a moment of the story: this piece now, whatever else is going on
    public void Sting(string piece)
    {
        if (!_enabled) return;
        Start(piece);
        _sting = true;
    }

    private void Look(float since)
    {
        Vector3 ear = Ear();
        var here = SoundArea.At(Where()) ?? Elsewhere;
        // A step over the border and back isn't a change
        if (here?.Name == Place?.Name) _next = null;
        else if (Place == null) Enter(here);
        else if (_next?.Name != here?.Name) (_next, _new) = (here, 0f);
        else if ((_new += since) >= Stays) Enter(here);

        _near.Clear();
        foreach (var spot in SoundSpot.All)
        {
            float far = spot.From(ear);
            if (far < spot.Reach) _near.Add((far / spot.Reach, spot)); else if (spot.Playing) spot.Stop();
        }
        _near.Sort(static (a, b) => a.Far.CompareTo(b.Far));
        Spots = Mathf.Min(Most, _near.Count);
        for (int i = 0; i < _near.Count; i++) if (i < Most) _near[i].Spot.Hear(ear); else _near[i].Spot.Stop();
    }

    private void Enter(SoundPlace here)
    {
        bool first = Place == null, same = here?.Bed != null && here.Bed == Place?.Bed;
        (Place, _next) = (here, null);
        if (same) Level(_bed);
        else if (here?.Bed != null)
        {
            _bed = 1 - _bed;
            _share[_bed] = first ? 1f : 0f;
            _beds[_bed].Stream = GD.Load<AudioStream>(here.Bed);
            Level(_bed);
            _beds[_bed].Play(GD.Randf() * (float)_beds[_bed].Stream.GetLength());
        }
        if (Piece != null && !_sting && Array.IndexOf(Music, Piece) < 0) Fade(Leaves);
        if (Music.Length > 0 && (!_heard.TryGetValue(here.Name, out double last) || _clock - last > AgainAfter)) Wait = Mathf.Min(Wait, Settle);
    }
    private string[] Music => Place?.Music ?? [];

    private void Level(int i)
    {
        if (_share[i] <= 0f) { _beds[i].Stop(); return; }
        // Equal power, so that there is no hole in the middle of a change
        _beds[i].VolumeDb = (i == _bed ? _loud[i] = Place?.BedDb ?? 0f : _loud[i]) + Db(Mathf.Sin(_share[i] * Mathf.Pi * 0.5f));
    }
    private readonly float[] _loud = [0f, 0f];

    private void Score(float dt)
    {
        bool fight = Fighting();
        if (fight && !_sting)
        {
            if (Piece != null) Fade(Breaks);
            Wait = Mathf.Max(Wait, AfterFight);
        }
        if (Piece != null)
        {
            if (_fade <= 0f) return;
            _left -= dt / _fade;
            if (_left <= 0f) { _music.Stop(); Ended(); } else _music.VolumeDb = MusicDb + Db(_left);
            return;
        }
        if (Music.Length == 0 || fight || Talking()) return;
        Wait -= dt;
        if (Wait > 0f) return;
        _heard[Place.Name] = _clock;
        Start(Music[_turn++ % Music.Length]);
    }

    private void Start(string piece)
    {
        (Piece, _left, _fade, _sting) = (piece, 1f, 0f, false);
        Wait = (float)GD.RandRange(Quiet.X, Quiet.Y);       // from when it ends. Coming somewhere new makes it shorter
        _music.Stream = GD.Load<AudioStream>(piece);
        _music.VolumeDb = MusicDb;
        _music.Play();
    }

    private void Fade(float seconds) => _fade = _fade <= 0f ? seconds : Mathf.Min(_fade, seconds);

    private void Ended() => (Piece, _sting, _fade) = (null, false, 0f);

    // Caves and halls give steps, blows and voices back
    private void Echoes(float dt)
    {
        float to = Place?.Echo ?? 0f;
        if (_echo == to) return;
        _echo = Mathf.MoveToward(_echo, to, dt / Crosses);
        Resound();
    }

    private void Resound()
    {
        foreach (string name in new[] { AudioBuses.Movement, AudioBuses.Fight, AudioBuses.Voice })
        {
            int bus = AudioServer.GetBusIndex(name), slot = -1;
            for (int i = 0; i < AudioServer.GetBusEffectCount(bus) && slot < 0; i++) if (AudioServer.GetBusEffect(bus, i) is AudioEffectReverb) slot = i;
            if (slot < 0) AudioServer.AddBusEffect(bus, new AudioEffectReverb { PredelayMsec = 35f, Damping = 0.6f, Hipass = 0.15f, Dry = 1f }, slot = AudioServer.GetBusEffectCount(bus));
            var reverb = (AudioEffectReverb)AudioServer.GetBusEffect(bus, slot);
            (reverb.RoomSize, reverb.Wet) = (Mathf.Lerp(0.35f, 0.9f, _echo), _echo * 0.35f);
            AudioServer.SetBusEffectEnabled(bus, slot, _echo > 0f);
        }
    }

    private void Silence()
    {
        foreach (var bed in _beds) bed.Stop();
        foreach (var spot in SoundSpot.All) spot.Stop();
        _music.Stop();
        (Place, _next, Piece, _sting, _fade, _look) = (null, null, null, false, 0f, 0f);
        _share[0] = _share[1] = 0f;
    }

    public override void _ExitTree()
    {
        if (_echo <= 0f) return;
        _echo = 0f;
        Resound();
    }

    private static float Db(float share) => share <= 0f ? Silent : Mathf.Max(Silent, Mathf.LinearToDb(share));
}

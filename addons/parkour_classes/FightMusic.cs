using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Music for as long as a fight lasts, in two layers that run in step: Low from the first blow, High on top as it gets hard.
// It begins with a gong, and ends with the bar it is in. Drawing a weapon with nobody about is not a fight: it takes a blow (tell it of each with Stir) or someone coming.
// A Bard in combat stance has a band of their own, and it makes way for that.
[GlobalClass]
public partial class FightMusic : Node
{
    [Export] public AudioStreamOggVorbis Low { get; set; }      // both loop, and are equally long. Empty: the ones in the music folder
    [Export] public AudioStreamOggVorbis High { get; set; }
    [Export] public AudioStream Opening { get; set; }           // once, over the start
    [Export] public bool InStance { get; set; }                 // also for as long as the combat stance is up, without a fight
    [Export] public float Bar { get; set; } = 3f;               // seconds
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float VolumeDb { get; set; } = -12f;
    [Export] public float FadeIn { get; set; } = 0.6f;          // seconds
    [Export] public float FadeOut { get; set; } = 4f;
    [Export] public float Hold { get; set; } = 6f;              // seconds it goes on after the last blow, out of combat stance
    [Export] public float Calm { get; set; } = 12f;             // seconds without blows for the heat to go

    public ClassController Classes { get; set; }
    public bool Threatened { get; set; }                        // set by the host: someone is after them, blows or not

    public float Heat { get; private set; }                     // 0..1, how hard the fight is
    public float Loudness { get; private set; }                 // 0..1, of the whole
    public float HighLoudness { get; private set; }             // 0..1, of the upper layer
    public bool IsPlaying => _player.Playing;

    private const float Silent = -60f;

    private readonly AudioStreamPlayer _player = new(), _opening = new();
    private readonly AudioStreamSynchronized _both = new() { StreamCount = 2 };
    private float _left, _rest;                                 // _rest: seconds to the end of the bar
    private bool _was;

    public override void _Ready()
    {
        Low ??= GD.Load<AudioStreamOggVorbis>("res://addons/parkour_classes/music/fight_low.ogg");
        High ??= GD.Load<AudioStreamOggVorbis>("res://addons/parkour_classes/music/fight_high.ogg");
        Opening ??= GD.Load<AudioStream>("res://addons/parkour_classes/music/fight_gong.ogg");
        Low.Loop = High.Loop = true;
        _both.SetSyncStream(0, Low);
        _both.SetSyncStream(1, High);
        _both.SetSyncStreamVolume(1, Silent);
        AudioBuses.Ensure();
        _player.Bus = AudioBuses.Music;
        _player.Stream = _both;
        AddChild(_player);
        (_opening.Bus, _opening.Stream) = (AudioBuses.Music, Opening);
        AddChild(_opening);
    }

    // A blow given or taken, with its damage
    public void Stir(float damage)
    {
        _left = Hold;
        Heat = Mathf.Min(1f, Heat + 0.06f + damage / 90f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var self = Classes?.Self;
        bool alive = self?.IsAlive != false, theirs = Classes is { InCombat: true, Kit.MakesMusic: true };
        bool fighting = Enabled && alive && !theirs && ((InStance && Classes?.InCombat == true) || Threatened || _left > 0f);
        _left = alive ? Mathf.Max(0f, _left - dt) : 0f;
        Heat = alive ? Mathf.Max(0f, Heat - dt / Calm) : 0f;

        if (fighting && Loudness <= 0f) { _opening.VolumeDb = VolumeDb; _opening.Play(); }
        // Not in the middle of a bar, unless the fight is lost, switched off or the Bard's
        if (_was && !fighting && Enabled && alive && !theirs) _rest = Bar - _player.GetPlaybackPosition() % Bar;
        _rest = fighting || !Enabled || !alive || theirs ? 0f : Mathf.Max(0f, _rest - dt);
        _was = fighting;
        if (_rest > 0f) return;

        Loudness = Mathf.MoveToward(Loudness, fighting ? 1f : 0f, dt / (fighting || theirs ? FadeIn : FadeOut));
        if (Loudness <= 0f)
        {
            if (_player.Playing) _player.Stop();
            HighLoudness = 0f;
            return;
        }
        bool hurt = self != null && self.Health < self.MaxHealth * 0.35f;
        HighLoudness = Mathf.MoveToward(HighLoudness, hurt ? 1f : Mathf.SmoothStep(0.15f, 0.55f, Heat), dt / 1.5f);
        _player.VolumeDb = VolumeDb + Db(Loudness);
        _both.SetSyncStreamVolume(1, Db(HighLoudness));
        if (!_player.Playing) _player.Play();
    }

    private static float Db(float share) => share <= 0f ? Silent : Mathf.Max(Silent, Mathf.LinearToDb(share));
}

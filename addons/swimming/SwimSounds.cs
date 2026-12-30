using Godot;

namespace Swimming;

// Splashes, strokes and darts, from whoever swims
public partial class SwimSounds : AudioStreamPlayer3D
{
    private static AudioStream Of(string name) => GD.Load<AudioStream>($"res://addons/swimming/sounds/{name}.ogg");
    private AudioStreamPlaybackPolyphonic _voices;
    private AudioStream _splash, _dart;
    private AudioStream[] _strokes;
    private int _next;

    public override void _Ready()
    {
        (_splash, _dart, _strokes) = (Of("splash"), Of("dart"), [Of("stroke_1"), Of("stroke_2")]);
        (Stream, UnitSize, MaxDistance) = (new AudioStreamPolyphonic { Polyphony = 6 }, 7f, 40f);
    }

    private void Say(AudioStream what, float decibels, float pitch = 1f)
    {
        if (!Playing) { Play(); _voices = (AudioStreamPlaybackPolyphonic)GetStreamPlayback(); }
        _voices?.PlayStream(what, 0f, decibels, pitch);
    }

    // speed: how fast they came down on it, m/s
    public void Splash(float speed) => Say(_splash, Mathf.Clamp(speed * 1.5f - 14f, -14f, 3f));
    public void Stroke(bool under) => Say(_strokes[_next ^= 1], under ? -16f : -8f, under ? 0.6f : 1f);
    public void Dart() => Say(_dart, -4f, 0.8f);
}

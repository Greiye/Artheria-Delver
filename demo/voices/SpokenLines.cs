using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Godot;

// The recorded voices: a clip for each line somebody says in English, and for the Japanese of the lesson. tools/record_voices.py makes them, after a line is
// written or changed; cast.json says who has which voice.
public static class SpokenLines
{
    // The same as key() in the script. Numbers are left out, since they change while playing: they are read, not heard
    public static string Key(string text) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(string.Join(' ', Numbers.Replace(text, " ").Split((char[])null, StringSplitOptions.RemoveEmptyEntries)))))[..12].ToLowerInvariant();
    private static readonly Regex Numbers = new(@"\{\{.*?\}\}|[0-9]+");

    // A line in one of our languages the way somebody hears it: the words they know in spoken English, the others in the language. Null unless all of it is recorded
    public static AudioStream Of(Tongue tongue, Heard heard)
    {
        var clips = heard.Runs.Select(run => Of(tongue.Shown, NameOf(run))).ToArray();
        if (clips.Length == 0 || clips.Contains(null)) return null;
        var whole = new AudioStreamPlaylist { Loop = false, FadeTime = 0f, StreamCount = clips.Length };
        for (int i = 0; i < clips.Length; i++) whole.SetListStream(i, clips[i]);
        return whole;
    }
    public static string NameOf((string Text, bool Foreign) run) => run.Foreign ? $"~{run.Text}" : run.Text;

    // The silence the script leaves at the end of a clip in one of our languages
    public static float PauseAfter(string run) => run[^1] is '.' or '!' or '?' ? 0.4f : run[^1] == ',' ? 0.12f : 0.03f;

    // Null when it has not been recorded
    public static AudioStream Of(string who, string text)
    {
        string file = $"res://demo/voices/{who.ToLowerInvariant()}/{Key(text)}.ogg";
        return ResourceLoader.Exists(file) ? GD.Load<AudioStream>(file) : null;
    }

    // One after another, by somebody who isn't in a talk
    public static void Say(Node host, string who, params string[] lines)
    {
        var next = new Queue<AudioStream>();
        foreach (string line in lines) if (Of(who, line) is { } clip) next.Enqueue(clip);
        var player = new AudioStreamPlayer { Name = "SpokenLine", Bus = ParkourMovement.AudioBuses.Voice, ProcessMode = Node.ProcessModeEnum.Always };
        host.AddChild(player);
        void Go()
        {
            if (!next.TryDequeue(out var clip)) { player.QueueFree(); return; }
            player.Stream = clip;
            player.Play();
        }
        player.Finished += Go;
        Go();
    }
}

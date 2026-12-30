using System.Collections.Generic;
using BuildingModule;
using Godot;
using ParkourMovement;
using ParkourWeapons;

// What machines and traps sound like. Single noises go through the fight's own HitSounds; those that run on hang from the
// part that makes them.
public static class TrapSounds
{
    public const float Earshot = 32f;       // metres. A trap further off must not take a voice from the fight at hand

    // Recording, louder by, pitch
    public static readonly Dictionary<string, (string Name, float Louder, float Pitch)> Single = new()
    {
        ["click"] = ("trap_click", 4f, 1f), ["warn"] = ("trap_click", 0f, 1.35f), ["lever"] = ("lever", 4f, 1f), ["chest"] = ("trap_lid", -4f, 0.9f),
        ["spikes"] = ("trap_spikes", 0f, 1f), ["darts"] = ("trap_dart", 0f, 1f), ["flame"] = ("trap_flame", 0f, 1f), ["shot"] = ("shot", -6f, 1.3f),
        ["blade"] = ("trap_blade", 0f, 1f), ["crush"] = ("trap_crush", 3f, 1f), ["boulder"] = ("trap_crush", 5f, 0.75f),
        ["door"] = ("door_swing", 0f, 1f), ["door_shut"] = ("trap_lid", -3f, 1.2f), ["gate"] = ("gate_chain", 0f, 1f), ["gate_shut"] = ("gate_shut", 0f, 1f), ["lid"] = ("trap_lid", 1f, 1f),
    };
    public static readonly Dictionary<string, (string Name, float Volume)> Running = new()
    {
        ["saw"] = ("saw_loop", -8f), ["wall"] = ("grind_loop", -5f), ["boulder"] = ("boulder_loop", 0f), ["shock"] = ("shock_loop", -10f),
    };

    private static readonly Dictionary<string, AudioStreamWav> _loops = new();

    public static void Hear(BuildingMachines machines, HitSounds sounds)
    {
        machines.Heard += (_, what, at) =>
        {
            if (!Single.TryGetValue(what, out var sound) || !GodotObject.IsInstanceValid(sounds) || sounds.GetViewport()?.GetCamera3D() is not { } ear || ear.GlobalPosition.DistanceTo(at) > Earshot) return;
            sounds.Play(sound.Name, at, sound.Louder, sound.Pitch);
        };
        // A voice goes with the part it hangs from
        var voices = new Dictionary<int, AudioStreamPlayer3D>();
        machines.Droned += (part, what, from) =>
        {
            if (voices.Remove(part.Id, out var old) && GodotObject.IsInstanceValid(old)) old.QueueFree();
            if (!Running.TryGetValue(what, out var sound)) return;
            AudioBuses.Ensure();
            from.AddChild(voices[part.Id] = new AudioStreamPlayer3D { Name = "Noise", Stream = Loop(sound.Name), VolumeDb = sound.Volume, UnitSize = 5f, MaxDistance = Earshot, Bus = AudioBuses.Fight, Autoplay = true });
        };
    }

    public static AudioStreamWav Loop(string name)
    {
        if (_loops.TryGetValue(name, out var loop)) return loop;
        loop = GD.Load<AudioStreamWav>($"res://demo/sounds/machines/{name}.wav");
        (loop.LoopMode, loop.LoopEnd) = (AudioStreamWav.LoopModeEnum.Forward, (int)(loop.GetLength() * loop.MixRate));
        return _loops[name] = loop;
    }
}

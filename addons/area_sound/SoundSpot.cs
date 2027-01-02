using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace AreaSound;

// Something that goes on making its noise where it stands: a fire, a river, a drip. Only the nearest few are heard (AreaSounds.Most).
public partial class SoundSpot : AudioStreamPlayer3D
{
    internal static readonly List<SoundSpot> All = new();

    public string Noise { get; init; }
    public float Loud { get; init; }                        // dB
    public float Reach { get; init; } = 18f;                // m
    public bool Muffles { get; init; } = true;              // duller with a wall before it
    public Func<Vector3, Vector3> Nearest { get; init; }    // for something long: the point of it nearest to the ear
    public Func<bool> On { get; init; }

    public bool Behind { get; private set; }

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public override void _Ready()
    {
        AudioBuses.Ensure();
        (Stream, Bus, VolumeDb, MaxDistance, UnitSize) = (GD.Load<AudioStream>(Noise), AudioBuses.Ambience, Loud, Reach, Reach * 0.22f);
    }

    internal float From(Vector3 ear)
    {
        if (Nearest != null) GlobalPosition = Nearest(ear);
        return On?.Invoke() == false ? float.MaxValue : GlobalPosition.DistanceTo(ear);
    }

    internal void Hear(Vector3 ear)
    {
        Behind = Muffles && Walls.Between(this, ear, GlobalPosition);
        (AttenuationFilterCutoffHz, VolumeDb) = (Behind ? Walls.DullHz : Walls.ClearHz, Loud - (Behind ? Walls.Quieter : 0f));
        // Each somewhere else in the recording, so that two fires don't crackle together
        if (!Playing) Play(GD.Randf() * (float)Stream.GetLength());
    }
}

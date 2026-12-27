using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace CaptureTool;

// Tiny replay: inputs + seed + version + periodic state checkpoints.
// Kilobytes next to a 23 MB clip. Playback re-injects the inputs in-engine
// (CaptureTool.PlayReplay); deterministic games reproduce the run, others
// still show exactly what was pressed and when.
public sealed class ReplayFile
{
    public string Version { get; set; } = "";
    public long Seed { get; set; }
    public int Fps { get; set; } = 30;
    public string Tag { get; set; } = "";
    public double MarkSeconds { get; set; } = -1;
    public List<ReplayEvent> Events { get; set; } = new();
    public List<ReplayCheckpoint> Checkpoints { get; set; } = new();

    public void Save(string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = false }));

    public static ReplayFile Load(string path) =>
        JsonSerializer.Deserialize<ReplayFile>(File.ReadAllText(path)) ?? new ReplayFile();
}

public sealed class ReplayEvent
{
    public int Frame { get; set; }
    public string Kind { get; set; } = "";   // key / button / axis
    public int Code { get; set; }            // Key / JoyButton / JoyAxis value
    public bool Pressed { get; set; }
    public float Value { get; set; }         // axis position
}

public sealed class ReplayCheckpoint
{
    public int Frame { get; set; }
    public string State { get; set; } = "";  // host-supplied, e.g. pos/vel/hp
}

// One frame of input state for the exported-clip overlay.
public struct InputSnapshot
{
    public bool[] Buttons;        // A B X Y LB RB LT RT Jump... host order below
    public float LeftX, LeftY, RightX, RightY;
    public double Seconds;
    public static readonly string[] Labels = { "A", "B", "X", "Y", "LB", "RB", "LT", "RT" };
}

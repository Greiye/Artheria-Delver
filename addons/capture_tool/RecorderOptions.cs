using System;
using System.Collections.Generic;

namespace CaptureTool;

// Pure recorder export math: quality presets, size estimates, auto-split
// boundaries. No Godot types, so tests can check the numbers headless.
//
// Default target: clips that paste into chat — 720p30, every file <= 23 MB.
public enum RecorderQuality { Low, Medium, High }
public enum RecorderFormat { Mp4, Avi }

public sealed class RecorderOptions
{
    public int Height { get; set; } = 720;              // 480 / 720 / 1080
    public int Fps { get; set; } = 30;                  // 24 / 30 / 60
    public RecorderQuality Quality { get; set; } = RecorderQuality.Medium;
    public RecorderFormat Format { get; set; } = RecorderFormat.Mp4;
    public double MaxFileMb { get; set; } = 23;         // per-file cap
    public bool AutoSplit { get; set; } = true;         // cut into _001, _002...
    public bool InputOverlay { get; set; } = true;      // buttons/sticks on exported clip
    public bool MultiCam { get; set; } = false;         // main+top+side split-screen (opt-in, extra renders)

    public const double DefaultMaxFileMb = 23;

    // Auto-end cap (Michael, 2026-12-26): recording stops gracefully
    // at 23 MB — read as 23 MiB = 24,117,248 bytes — finalizing the
    // clip and replay exactly as a manual stop does.
    public long CapBytes => (long)(MaxFileMb * 1024 * 1024);
    public static bool ShouldAutoStop(long bytesWritten, long capBytes)
        => capBytes > 0 && bytesWritten >= capBytes;
    public bool ShouldAutoStop(long bytesWritten) => ShouldAutoStop(bytesWritten, CapBytes);

    // Width for a 16:9 frame at Height (even, video-safe).
    public int Width => Math.Max(2, Height * 16 / 9 / 2 * 2);

    // Target video bitrate. Scaled from 720p30 Medium = 4000 kbps by pixel
    // rate; quality multiplies. ffmpeg gets this as -maxrate, so the cap
    // below is a hard ceiling, not a hope.
    public int BitrateKbps
    {
        get
        {
            double scale = (double)(Width * Height) / (1280 * 720) * Fps / 30.0;
            double q = Quality switch { RecorderQuality.Low => 0.55, RecorderQuality.High => 1.8, _ => 1.0 };
            return Math.Max(300, (int)Math.Round(4000 * scale * q / 100.0) * 100);
        }
    }

    public int Crf => Quality switch { RecorderQuality.Low => 28, RecorderQuality.High => 18, _ => 23 };
    public float JpegQuality => Quality switch { RecorderQuality.Low => 0.75f, RecorderQuality.High => 0.92f, _ => 0.85f };

    // Estimated MB for a clip of the given length (video only, no audio).
    public double EstimateMb(double seconds) => BitrateKbps * 1000.0 / 8 * seconds / 1_000_000;
    public double MbPerMinute => EstimateMb(60);

    // Seconds that fit under the cap, with 8% headroom for container/index.
    public double ChunkSeconds => MaxFileMb * 0.92 / Math.Max(0.001, EstimateMb(1));
    public int ChunkFrames => Math.Max(1, (int)Math.Floor(ChunkSeconds * Fps));

    // Frame ranges [start, end) for a recording of totalFrames frames.
    // AutoSplit off (or it all fits) = one range. Every range is at most
    // ChunkFrames, so every exported file stays under MaxFileMb.
    public List<(int Start, int End)> ChunkRanges(int totalFrames)
    {
        var ranges = new List<(int, int)>();
        if (totalFrames <= 0) return ranges;
        if (!AutoSplit) { ranges.Add((0, totalFrames)); return ranges; }
        for (int start = 0; start < totalFrames; start += ChunkFrames)
            ranges.Add((start, Math.Min(totalFrames, start + ChunkFrames)));
        return ranges;
    }

    // "clip.avi" part 2 of 3 -> "clip_002.avi"; single part keeps the name.
    public static string PartPath(string path, int part, int parts)
    {
        if (parts <= 1) return path;
        int dot = path.LastIndexOf('.');
        return dot < 0 ? $"{path}_{part:000}" : $"{path[..dot]}_{part:000}{path[dot..]}";
    }

    public RecorderOptions Clone() => (RecorderOptions)MemberwiseClone();

    public void Sanitize()
    {
        Height = Height <= 480 ? 480 : Height <= 720 ? 720 : 1080;
        Fps = Fps <= 24 ? 24 : Fps <= 30 ? 30 : 60;
        MaxFileMb = Math.Clamp(MaxFileMb, 1, 2000);
    }
}

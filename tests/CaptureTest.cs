using System;
using System.IO;
using System.Text;
using Godot;
using CaptureTool;
using CaptureNode = CaptureTool.CaptureTool;

// Headless test for addons/capture_tool: node defaults, input actions, HUD
// hide/restore, output folder, headless no-capture safety, AviWriter bytes.
// Run: godot --headless --fixed-fps 60 --path . res://tests/capture_test.tscn
// Still manual (needs a display): actual photo/clip pixels, ffmpeg mp4
// conversion, Saved event on a real save, button look.
public partial class CaptureTest : Node
{
    private int _bad;
    private void Check(bool ok, string what) { if (!ok) _bad++; GD.Print((ok ? "ok    " : "FAIL  ") + what); }

    public override void _Ready()
    {
        try { Defaults(); HudToggle(); Output(); HeadlessSafety(); Avi(); Recorder(); Replay(); Overlay(); Angles(); }
        catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private CaptureNode Make()
    {
        var tool = new CaptureNode();
        AddChild(tool); // _Ready binds actions and builds buttons
        return tool;
    }

    private void Defaults()
    {
        var tool = Make();
        Check(tool.PhotoKey == Key.P && tool.RecordKey == Key.F9 && tool.HideKey == Key.H, "default keys P/F9/H");
        Check(tool.Fps == 30 && tool.MaxWidth == 1280 && tool.MaxSeconds == 120f && tool.ConvertToMp4, "clip defaults 30fps/1280/120s/mp4");
        Check(tool.Options.Height == 720 && tool.Options.MaxFileMb == 23 && tool.Options.AutoSplit && tool.Options.InputOverlay, "recorder defaults 720p/23MB/split/overlay");
        Check(tool.Prefix == "capture" && tool.Folder == "" && !tool.IsRecording && tool.Layer == 100, "prefix/folder/idle/layer defaults");
        Check(InputMap.HasAction(CaptureNode.PhotoAction) && InputMap.HasAction(CaptureNode.RecordAction)
            && InputMap.HasAction(CaptureNode.HideAction), "photo/record/hide actions bound in _Ready");
        bool buttons = false;
        foreach (var n in tool.FindChildren("*", "Button", true, false)) buttons = true;
        Check(buttons, "capture buttons built");
        tool.QueueFree();
    }

    private void Angles()
    {
        var body = new Node3D();
        AddChild(body);
        (body.Position, body.Rotation) = (new(5f, 2f, -3f), new(0f, 0.7f, 0f));
        var rig = new AngleRig { Subject = body };
        AddChild(rig);
        bool placed = rig.Cameras.Count == 8, looking = placed;
        Vector3 middle = body.Position + Vector3.Up * rig.Height;
        for (int i = 0; i < rig.Cameras.Count; i++)
        {
            Vector3 seen = body.ToLocal(rig.Cameras[i].GlobalPosition);      // the subject faces -Z, its right is +X
            float degrees = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(seen.X, -seen.Z)), 360f);
            placed &= Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(degrees), Mathf.DegToRad(AngleRig.Views[i].Degrees))) < 0.01f;
            looking &= (-rig.Cameras[i].GlobalBasis.Z).Dot(rig.Cameras[i].GlobalPosition.DirectionTo(middle)) > 0.999f;
        }
        Check(placed, "eight views stand where their names say, by the subject's own front and right");
        Check(looking, "every view looks at the subject");
        float yaw = rig.Yaw;
        body.Rotation = new(0f, 2f, 0f);
        rig._Process(0.1);
        Check(Mathf.IsEqualApprox(rig.Yaw, yaw), "the views keep their heading while the subject turns");
        rig.Turn = true; rig._Process(0.1);
        Check(Mathf.Abs(rig.Yaw - 2f) < 0.01f, "Turn makes them turn with it");
        Check(GetViewport().Disable3D, "the scene behind the grid is not drawn");
        RemoveChild(rig); rig.Free(); body.Free();
        Check(!GetViewport().Disable3D, "and is drawn again afterwards");
    }

    private void HudToggle()
    {
        var hud = new CanvasLayer();
        AddChild(hud);
        var tool = Make();
        tool.Hud = hud;
        var hide = new InputEventAction { Action = CaptureNode.HideAction, Pressed = true };
        tool._UnhandledInput(hide);
        Check(!tool.Visible && !hud.Visible, "hide action hides tool + HUD");
        tool._UnhandledInput(hide);
        Check(tool.Visible && hud.Visible, "hide action again restores tool + HUD");
        tool.QueueFree();
        hud.QueueFree();
    }

    private void Output()
    {
        var tool = Make();
        tool.Folder = "user://capture-test-out";
        string folder = tool.OutputFolder();
        Check(Directory.Exists(folder) && folder.EndsWith("capture-test-out"), $"output folder created: {folder}");
        Check(tool.OutputFolder() == folder, "output folder stable across calls");
        tool.QueueFree();
    }

    private void HeadlessSafety()
    {
        // Headless has no display: photo/record must refuse cleanly, not crash
        // or wedge IsRecording on.
        var tool = Make();
        bool saved = false;
        tool.Saved += _ => saved = true;
        tool.TakePhoto();
        tool.StartRecording();
        Check(!tool.IsRecording, "headless record refused, not recording");
        tool.ToggleRecording();
        tool.StopRecording(); // no-op when idle
        Check(!tool.IsRecording && !saved, "toggle/stop idle no-ops, no Saved event");
        tool.QueueFree();
    }

    private void Recorder()
    {
        var o = new RecorderOptions();
        Check(o.Width == 1280 && o.BitrateKbps == 4000, $"720p30 medium = 1280 wide, 4000 kbps ({o.BitrateKbps})");
        Check(Math.Abs(o.EstimateMb(46) - 23) < 0.01, $"46s @4000kbps = 23MB ({o.EstimateMb(46):0.00})");
        Check(o.ChunkSeconds < 46 && o.ChunkSeconds > 40, $"chunk seconds under cap with headroom ({o.ChunkSeconds:0.0})");
        var ranges = o.ChunkRanges(o.ChunkFrames * 2 + 10);
        Check(ranges.Count == 3 && ranges[0] == (0, o.ChunkFrames) && ranges[2].End == o.ChunkFrames * 2 + 10,
            "split ranges cover all frames, none over chunk size");
        Check(o.ChunkRanges(10).Count == 1 && o.ChunkRanges(0).Count == 0, "short/empty recordings: 1 / 0 ranges");
        o.AutoSplit = false;
        Check(o.ChunkRanges(999999).Count == 1, "auto-split off = one range");
        Check(RecorderOptions.PartPath("clip.avi", 2, 3) == "clip_002.avi" && RecorderOptions.PartPath("clip.avi", 1, 1) == "clip.avi",
            "part naming _002, single keeps name");
        // Auto-end cap: 23 MiB exactly, threshold at >= cap.
        Check(o.CapBytes == 23L * 1024 * 1024, $"cap is 23 MiB = 24,117,248 bytes ({o.CapBytes})");
        Check(!RecorderOptions.ShouldAutoStop(o.CapBytes - 1, o.CapBytes)
            && RecorderOptions.ShouldAutoStop(o.CapBytes, o.CapBytes)
            && RecorderOptions.ShouldAutoStop(o.CapBytes + 500_000, o.CapBytes)
            && !RecorderOptions.ShouldAutoStop(0, o.CapBytes),
            "auto-stop threshold: under keeps recording, at/over ends");
        Check(!o.ShouldAutoStop(8_900_000), "8.9 MB clip (Michael's upload) under cap, keeps recording");
        var hi = new RecorderOptions { Height = 1080, Fps = 60, Quality = RecorderQuality.High };
        var lo = new RecorderOptions { Height = 480, Fps = 24, Quality = RecorderQuality.Low };
        Check(hi.BitrateKbps > o.BitrateKbps && lo.BitrateKbps < o.BitrateKbps, "bitrate scales with res/fps/quality");
        // Persist round-trip (restores defaults after, so later runs stay clean)
        var tool = Make();
        tool.Options.Height = 480; tool.Options.MaxFileMb = 10; tool.Options.AutoSplit = false;
        tool.SaveOptions();
        var tool2 = Make();
        Check(tool2.Options.Height == 480 && tool2.Options.MaxFileMb == 10 && !tool2.Options.AutoSplit, "options persist across instances");
        tool2.Options.Height = 720; tool2.Options.MaxFileMb = 23; tool2.Options.AutoSplit = true;
        tool2.SaveOptions();
        tool.QueueFree(); tool2.QueueFree();
    }

    private void Replay()
    {
        string path = ProjectSettings.GlobalizePath("user://capture-test.replay.json");
        var r = new ReplayFile { Version = "0.1.0", Seed = 42, Fps = 30, MarkSeconds = 7.5 };
        r.Events.Add(new ReplayEvent { Frame = 3, Kind = "key", Code = (int)Key.Space, Pressed = true });
        r.Checkpoints.Add(new ReplayCheckpoint { Frame = 150, State = "pos=1,2,3" });
        r.Save(path);
        var loaded = ReplayFile.Load(path);
        Check(loaded.Seed == 42 && loaded.Events.Count == 1 && loaded.Checkpoints[0].State == "pos=1,2,3" && loaded.MarkSeconds == 7.5,
            "replay save/load round-trip");
        Check(new FileInfo(path).Length < 100_000, "replay file tiny");
        File.Delete(path);
    }

    private void Overlay()
    {
        var img = Image.CreateEmpty(640, 360, false, Image.Format.Rgb8);
        img.Fill(Colors.Black);
        OverlayPainter.Paint(img, new InputSnapshot
        {
            Buttons = new[] { true, false, false, false, false, false, false, true },
            LeftX = 1, LeftY = 0, Seconds = 65.3,
        });
        bool painted = false;
        for (int y = 280; y < 360 && !painted; y++)
            for (int x = 0; x < 200; x++)
                if (img.GetPixel(x, y).G > 0.9f) { painted = true; break; }
        Check(painted, "input overlay paints pressed button/stick pixels bottom-left");
    }

    private void Avi()
    {
        string path = ProjectSettings.GlobalizePath("user://capture-test.avi");
        byte[] even = { 0xFF, 0xD8, 1, 2, 0xFF, 0xD9 };
        byte[] odd = { 0xFF, 0xD8, 1, 0xFF, 0xD9 };
        long bytesAfterHeader;
        using (var avi = new AviWriter(path, 640, 360, 30))
        {
            bytesAfterHeader = avi.Bytes;
            avi.AddFrame(even);
            avi.AddFrame(odd); // odd length gets a pad byte
            avi.AddFrame(even);
            Check(avi.Frames == 3, "writer counts 3 frames");
            Check(avi.Bytes == bytesAfterHeader + 3 * 8 + 6 + 6 + 6, $"frame chunks 8-byte tag+size each, odd padded ({avi.Bytes - bytesAfterHeader} bytes)");
        }
        byte[] data = File.ReadAllBytes(path);
        string text = Encoding.ASCII.GetString(data);
        Check(text.StartsWith("RIFF") && text.Substring(8, 4) == "AVI ", "RIFF/AVI header");
        Check(BitConverter.ToUInt32(data, 4) == data.Length - 8, "RIFF size patched to file length - 8");
        Check(text.Contains("MJPG") && text.Contains("movi") && text.Contains("idx1"), "MJPG/movi/idx1 chunks present");
        Check(BitConverter.ToUInt32(data, 48) == 3, "avih total frames patched to 3");
        int chunks = 0;
        for (int i = 0; i + 4 <= data.Length; i++)
            if (text.Substring(i, 4) == "00dc") chunks++;
        Check(chunks == 6, $"3 frame chunks + 3 index entries ({chunks} 00dc tags)");
        File.Delete(path);
    }
}

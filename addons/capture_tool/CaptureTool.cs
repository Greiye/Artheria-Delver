using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace CaptureTool;

// In-game screenshots and video clips, saved locally. Add it to any scene.
//
// Clips are Motion-JPEG .avi segments, converted to .mp4 when ffmpeg is
// installed. Recorder options (Recorder button): resolution, fps, quality,
// format, per-file size cap with auto-split (default 720p30, <=23 MB per
// file so clips paste into chat), input overlay, multi-cam. Mark key
// timestamps a bug moment; export centers +-5 s on it. Every clip also
// writes a tiny .replay.json (inputs+seed+version+checkpoints), and the
// bug-bundle key zips clip(s)+replay+log+screenshot+state. Video only.
[GlobalClass]
public partial class CaptureTool : CanvasLayer
{
    public const string PhotoAction = "capture_photo", RecordAction = "capture_record", HideAction = "capture_hide";
    public const string MarkAction = "capture_mark", BundleAction = "capture_bundle";
    private const string SettingsPath = "user://capture_tool.cfg";

    [Export] public Key PhotoKey { get; set; } = Key.P;
    [Export] public Key RecordKey { get; set; } = Key.F9;
    [Export] public Key HideKey { get; set; } = Key.H;
    [Export] public Key MarkKey { get; set; } = Key.M;
    [Export] public Key BundleKey { get; set; } = Key.F10;
    [Export] public JoyButton PhotoButton { get; set; } = JoyButton.DpadUp;
    [Export] public JoyButton RecordButton { get; set; } = JoyButton.DpadDown;
    [Export] public CanvasLayer Hud { get; set; }
    [Export] public string Prefix { get; set; } = "capture";
    [Export] public string Folder { get; set; } = "";
    [Export] public int Fps { get; set; } = 30;
    [Export] public int MaxWidth { get; set; } = 1280;
    [Export] public float MaxSeconds { get; set; } = 120f;
    [Export] public bool ConvertToMp4 { get; set; } = true;

    // Host hooks: file-name tag, replay seed + periodic state checkpoint.
    // Set by a host that reads the pad's record button itself, for a menu on it. True leaves that press alone; the key still records at once
    public Func<InputEvent, bool> Defers { get; set; }
    public void ShowOptions() { ChromeVisible = true; _panel.Visible = !_panel.Visible; RefreshEstimate(); }
    public void OpenFolder() => OS.ShellOpen(OutputFolder());
    public void HideText()
    {
        Visible = !Visible;
        if (Hud != null) Hud.Visible = Visible;
    }

    public Func<string> Tag { get; set; }
    public Func<long> Seed { get; set; }
    public Func<string> Checkpoint { get; set; }
    // Host hook: true while a clip/photo is being captured. The host
    // applies minimal transparent UI and restores the prior mode after
    // (standing rule: clips default to minimized, transparent UI).
    public Action<bool> ClipUi { get; set; }
    public bool ChromeVisible { get => _chrome?.Visible ?? true; set { if (_chrome != null && !IsRecording) _chrome.Visible = value; } }

    public RecorderOptions Options { get; private set; } = new();
    public event Action<string> Saved;
    public bool IsRecording { get; private set; }
    public double MarkSeconds { get; private set; } = -1;
    public List<string> LastClipParts { get; private set; } = new();
    public string LastReplayPath { get; private set; }
    public string LastBundlePath { get; private set; }

    private Button _photoButton, _recordButton;
    private VBoxContainer _chrome;
    private Label _message, _estimate;
    private PanelContainer _panel;
    private float _messageTime;
    private string _title, _basePath;
    private ReplayFile _replay;
    private double _nextCheckpoint;
    private readonly Dictionary<int, int> _axisBucket = new();

    private BlockingCollection<Frame> _queue;
    private Task _writer;
    private double _elapsed;
    private int _nextFrame, _shownSecond;
    private volatile bool _capReached;          // writer thread: size cap hit, main thread stops gracefully
    public bool AutoEndedAtCap { get; private set; }

    // Multi-cam: extra viewports sharing the world (opt-in; 2 extra renders).
    private SubViewport _topView, _sideView;
    private Camera3D _topCam, _sideCam;

    // Replay playback state.
    private ReplayFile _playing;
    private int _playFrame, _playEvent;
    public bool IsPlayingReplay => _playing != null;

    private readonly record struct Frame(Image Image, int Index, InputSnapshot Input, Image Top, Image Side);

    public override void _Ready()
    {
        Layer = 100;
        ProcessMode = ProcessModeEnum.Always;
        _title = ProjectSettings.GetSetting("application/config/name").AsString();
        LoadOptions();

        Bind(PhotoAction, PhotoKey, PhotoButton);
        Bind(RecordAction, RecordKey, RecordButton);
        Bind(HideAction, HideKey, JoyButton.Invalid);
        Bind(MarkAction, MarkKey, JoyButton.Invalid);
        Bind(BundleAction, BundleKey, JoyButton.Invalid);

        var box = _chrome = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Begin };
        box.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        box.GrowHorizontal = Control.GrowDirection.Begin;
        box.OffsetRight = box.OffsetLeft = -16f;
        box.OffsetTop = 16f;
        AddChild(box);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        box.AddChild(row);
        _photoButton = AddButton(row, "", TakePhoto);
        _recordButton = AddButton(row, "", ToggleRecording);
        AddButton(row, "Mark [M]", Mark);
        AddButton(row, "Bug bundle [F10]", ExportBugBundle);
        AddButton(row, "Recorder", ShowOptions);
        AddButton(row, "Open folder", OpenFolder);
        _message = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        box.AddChild(_message);
        BuildPanel(box);
        UpdateButton();

        RenderingServer.FramePostDraw += OnFrameDrawn;
    }

    public override void _ExitTree()
    {
        RenderingServer.FramePostDraw -= OnFrameDrawn;
        if (IsRecording) StopRecording();
        _writer?.Wait(TimeSpan.FromSeconds(30));
    }

    // ---------- options panel ----------
    private void BuildPanel(Container parent)
    {
        _panel = new PanelContainer { Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        parent.AddChild(_panel);
        var v = new VBoxContainer();
        _panel.AddChild(v);
        v.AddChild(new Label { Text = "Recorder options" });

        OptionRow(v, "Resolution", new[] { "480p", "720p", "1080p" },
            Options.Height == 480 ? 0 : Options.Height == 720 ? 1 : 2,
            i => { Options.Height = new[] { 480, 720, 1080 }[i]; Changed(); });
        OptionRow(v, "FPS", new[] { "24", "30", "60" },
            Options.Fps == 24 ? 0 : Options.Fps == 30 ? 1 : 2,
            i => { Options.Fps = new[] { 24, 30, 60 }[i]; Changed(); });
        OptionRow(v, "Quality", new[] { "Low", "Medium", "High" }, (int)Options.Quality,
            i => { Options.Quality = (RecorderQuality)i; Changed(); });
        OptionRow(v, "Format", new[] { "MP4 (ffmpeg)", "AVI (MJPEG)" }, (int)Options.Format,
            i => { Options.Format = (RecorderFormat)i; Changed(); });

        var capRow = new HBoxContainer();
        capRow.AddChild(new Label { Text = "Max file MB" });
        var cap = new SpinBox { MinValue = 1, MaxValue = 2000, Step = 1, Value = Options.MaxFileMb, FocusMode = Control.FocusModeEnum.None };
        cap.ValueChanged += val => { Options.MaxFileMb = val; Changed(); };
        capRow.AddChild(cap);
        v.AddChild(capRow);

        CheckRow(v, "Auto-split at cap (_001, _002...)", Options.AutoSplit, on => { Options.AutoSplit = on; Changed(); });
        CheckRow(v, "Input overlay on clip", Options.InputOverlay, on => { Options.InputOverlay = on; Changed(); });
        CheckRow(v, "Multi-cam (main+top+side)", Options.MultiCam, on => { Options.MultiCam = on; Changed(); });

        _estimate = new Label();
        v.AddChild(_estimate);
        RefreshEstimate();
    }

    private void OptionRow(Container parent, string label, string[] items, int selected, Action<int> picked)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = label });
        var opt = new OptionButton { FocusMode = Control.FocusModeEnum.None };
        foreach (string item in items) opt.AddItem(item);
        opt.Selected = selected;
        opt.ItemSelected += idx => picked((int)idx);
        row.AddChild(opt);
        parent.AddChild(row);
    }

    private void CheckRow(Container parent, string label, bool on, Action<bool> toggled)
    {
        var check = new CheckBox { Text = label, ButtonPressed = on, FocusMode = Control.FocusModeEnum.None };
        check.Toggled += val => toggled(val);
        parent.AddChild(check);
    }

    private void Changed() { Options.Sanitize(); SyncExports(); SaveOptions(); RefreshEstimate(); }

    private void RefreshEstimate()
    {
        if (_estimate == null) return;
        _estimate.Text = Options.AutoSplit
            ? $"~{Options.MbPerMinute:0.0} MB/min @ {Options.BitrateKbps} kbps\nsplit every ~{Options.ChunkSeconds:0} s, each <= {Options.MaxFileMb:0} MB"
            : $"~{Options.MbPerMinute:0.0} MB/min @ {Options.BitrateKbps} kbps\nno split: one file, may exceed {Options.MaxFileMb:0} MB";
    }

    private void SyncExports()
    {
        Fps = Options.Fps;
        MaxWidth = Options.Width;
        ConvertToMp4 = Options.Format == RecorderFormat.Mp4;
    }

    public void SaveOptions()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("recorder", "height", Options.Height);
        cfg.SetValue("recorder", "fps", Options.Fps);
        cfg.SetValue("recorder", "quality", (int)Options.Quality);
        cfg.SetValue("recorder", "format", (int)Options.Format);
        cfg.SetValue("recorder", "max_mb", Options.MaxFileMb);
        cfg.SetValue("recorder", "auto_split", Options.AutoSplit);
        cfg.SetValue("recorder", "input_overlay", Options.InputOverlay);
        cfg.SetValue("recorder", "multi_cam", Options.MultiCam);
        cfg.Save(SettingsPath);
    }

    public void LoadOptions()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(SettingsPath) == Error.Ok)
        {
            Options.Height = (int)cfg.GetValue("recorder", "height", Options.Height);
            Options.Fps = (int)cfg.GetValue("recorder", "fps", Options.Fps);
            Options.Quality = (RecorderQuality)(int)cfg.GetValue("recorder", "quality", (int)Options.Quality);
            Options.Format = (RecorderFormat)(int)cfg.GetValue("recorder", "format", (int)Options.Format);
            Options.MaxFileMb = (double)cfg.GetValue("recorder", "max_mb", Options.MaxFileMb);
            Options.AutoSplit = (bool)cfg.GetValue("recorder", "auto_split", Options.AutoSplit);
            Options.InputOverlay = (bool)cfg.GetValue("recorder", "input_overlay", Options.InputOverlay);
            Options.MultiCam = (bool)cfg.GetValue("recorder", "multi_cam", Options.MultiCam);
            Options.Sanitize();
        }
        SyncExports();
    }

    // ---------- input ----------
    public override void _Input(InputEvent e)
    {
        if (!IsRecording || _replay == null) return;
        int frame = (int)(_elapsed * Options.Fps);
        switch (e)
        {
            case InputEventKey k when !k.Echo:
                _replay.Events.Add(new ReplayEvent { Frame = frame, Kind = "key", Code = (int)k.PhysicalKeycode, Pressed = k.Pressed });
                break;
            case InputEventJoypadButton b:
                _replay.Events.Add(new ReplayEvent { Frame = frame, Kind = "button", Code = (int)b.ButtonIndex, Pressed = b.Pressed });
                break;
            case InputEventJoypadMotion m:
                int bucket = (int)Math.Round(m.AxisValue * 5);
                if (_axisBucket.GetValueOrDefault((int)m.Axis) != bucket)
                {
                    _axisBucket[(int)m.Axis] = bucket;
                    _replay.Events.Add(new ReplayEvent { Frame = frame, Kind = "axis", Code = (int)m.Axis, Value = m.AxisValue });
                }
                break;
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Hit(e, PhotoAction)) TakePhoto();
        else if (Hit(e, RecordAction)) { if (Defers?.Invoke(e) != true) ToggleRecording(); }
        else if (Hit(e, MarkAction)) Mark();
        else if (Hit(e, BundleAction)) ExportBugBundle();
        else if (Hit(e, HideAction)) HideText();
    }

    private static bool Hit(InputEvent e, string action) => e.IsActionPressed(action) && (e is not InputEventJoypadMotion || Input.IsActionJustPressedByEvent(action, e));

    private static void Bind(string action, Key key, JoyButton button)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action, 0.5f);
        if (key != Key.None) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key, Device = -1 });
        if (button != JoyButton.Invalid) InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = -1 });
    }

    private static string KeyOf(string action)
    {
        foreach (var e in InputMap.ActionGetEvents(action))
            if (e is InputEventKey k) return $" [{OS.GetKeycodeString(k.PhysicalKeycode)}]";
        return "";
    }

    public override void _Process(double delta)
    {
        if (_messageTime > 0f && (_messageTime -= (float)delta) <= 0f) _message.Text = "";
        if (Engine.GetProcessFrames() % 30 == 0) UpdateButton();
        if (_playing != null) StepReplay();
        if (!IsRecording) return;
        _elapsed += delta;
        if (_elapsed >= _nextCheckpoint && _replay != null)
        {
            _nextCheckpoint = _elapsed + 5;
            _replay.Checkpoints.Add(new ReplayCheckpoint
            {
                Frame = (int)(_elapsed * Options.Fps),
                State = Checkpoint?.Invoke() ?? "",
            });
        }
        if ((int)_elapsed != _shownSecond) UpdateButton();
        // Writer tracks bytes written (no disk stat); this flag check
        // is the cheap cadence. Auto-end finalizes like a manual stop.
        if (_capReached) StopRecording(autoEnded: true);
        else if (_elapsed >= MaxSeconds) StopRecording();
    }

    public string OutputFolder()
    {
        string folder = Folder != "" ? ProjectSettings.GlobalizePath(Folder)
            : Path.Combine(OS.GetSystemDir(OS.SystemDir.Pictures) is { Length: > 0 } p ? p : OS.GetUserDataDir(), SafeName(_title));
        Directory.CreateDirectory(folder);
        return folder;
    }

    public async void TakePhoto()
    {
        ClipUi?.Invoke(true);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Image image = Grab();
        ClipUi?.Invoke(false);
        if (image == null) return;
        try
        {
            string path = NewPath("png");
            Task.Run(() =>
            {
                Error error = image.SavePng(path);
                Report(error == Error.Ok ? new List<string> { path } : null, error.ToString());
            });
        }
        catch (Exception e) { Report(null, e.Message); }
    }

    public void ToggleRecording()
    {
        if (IsRecording) StopRecording(); else StartRecording();
    }

    // Timestamp the bug moment; export centers +-5 s around it.
    public void Mark()
    {
        if (!IsRecording) { Show("Mark: start recording first"); return; }
        MarkSeconds = _elapsed;
        if (_replay != null) _replay.MarkSeconds = MarkSeconds;
        Show($"Marked {_elapsed:0.0}s — export will center +-5s");
    }

    public void StartRecording()
    {
        if (IsRecording) return;
        if (_writer is { IsCompleted: false }) { Show("Still saving the last clip"); return; }
        Image first = Grab();
        if (first == null) return;

        Options.Sanitize();
        SyncExports();
        float scale = Math.Min(1f, Options.Width / (float)first.GetWidth());
        int width = Math.Max(2, (int)(first.GetWidth() * scale) / 2 * 2);
        int height = Math.Max(2, (int)(first.GetHeight() * scale) / 2 * 2);
        try { _basePath = NewPath("avi"); }
        catch (Exception e) { Report(null, e.Message); return; }

        _replay = new ReplayFile
        {
            Version = ProjectSettings.GetSetting("application/config/version", "").AsString(),
            Seed = Seed?.Invoke() ?? 0,
            Fps = Options.Fps,
            Tag = Tag?.Invoke() ?? "",
        };
        MarkSeconds = -1;
        _axisBucket.Clear();
        _nextCheckpoint = 0;
        SetupMultiCam(width, height);

        var queue = _queue = new BlockingCollection<Frame>(8);
        _elapsed = 0;
        _nextFrame = 0;
        _capReached = false;
        AutoEndedAtCap = false;
        IsRecording = true;
        if (_chrome != null) _chrome.Visible = false;   // recorder chrome is not part of the clip
        ClipUi?.Invoke(true);
        UpdateButton();
        Show($"Recording {Options.Height}p{Options.Fps}, auto-ends at {Options.MaxFileMb:0} MB");
        var opts = Options.Clone();
        string basePath = _basePath;
        var replay = _replay;
        _writer = Task.Run(() => WriteClip(queue, basePath, width, height, opts, replay, () => MarkSeconds));
    }

    public void StopRecording(bool autoEnded = false)
    {
        if (!IsRecording) return;
        IsRecording = false;
        AutoEndedAtCap = autoEnded;
        if (_chrome != null) _chrome.Visible = true;
        ClipUi?.Invoke(false);
        _queue.CompleteAdding();
        TeardownMultiCam();
        UpdateButton();
        Show(autoEnded
            ? $"Recording auto-ended at {Options.MaxFileMb:0} MB cap — saving clip..."
            : "Saving clip...");
    }

    private void SetupMultiCam(int width, int height)
    {
        TeardownMultiCam();
        if (!Options.MultiCam || GetViewport().GetCamera3D() == null) return;
        (_topView, _topCam) = MakeCamView(width / 2, height / 3);
        (_sideView, _sideCam) = MakeCamView(width / 2, height / 3);
    }

    private (SubViewport, Camera3D) MakeCamView(int w, int h)
    {
        var view = new SubViewport
        {
            Size = new Vector2I(Math.Max(2, w), Math.Max(2, h)),
            World3D = GetViewport().World3D,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        var cam = new Camera3D { Current = true };
        view.AddChild(cam);
        AddChild(view);
        return (view, cam);
    }

    private void TeardownMultiCam()
    {
        _topView?.QueueFree(); _sideView?.QueueFree();
        _topView = _sideView = null; _topCam = _sideCam = null;
    }

    private InputSnapshot Snapshot() => new()
    {
        Buttons = new[]
        {
            Input.IsJoyButtonPressed(0, JoyButton.A) || Input.IsKeyPressed(Key.Space),
            Input.IsJoyButtonPressed(0, JoyButton.B),
            Input.IsJoyButtonPressed(0, JoyButton.X),
            Input.IsJoyButtonPressed(0, JoyButton.Y),
            Input.IsJoyButtonPressed(0, JoyButton.LeftShoulder),
            Input.IsJoyButtonPressed(0, JoyButton.RightShoulder),
            Input.GetJoyAxis(0, JoyAxis.TriggerLeft) > 0.3f,
            Input.GetJoyAxis(0, JoyAxis.TriggerRight) > 0.3f,
        },
        LeftX = Input.GetJoyAxis(0, JoyAxis.LeftX), LeftY = Input.GetJoyAxis(0, JoyAxis.LeftY),
        RightX = Input.GetJoyAxis(0, JoyAxis.RightX), RightY = Input.GetJoyAxis(0, JoyAxis.RightY),
        Seconds = _elapsed,
    };

    private void OnFrameDrawn()
    {
        if (!IsRecording) return;
        if (_writer.IsCompleted) { StopRecording(); return; }
        int index = (int)(_elapsed * Options.Fps);
        if (index < _nextFrame || _queue.Count >= _queue.BoundedCapacity) return;
        Image image = GetViewport().GetTexture().GetImage();
        if (image == null) return;

        Image top = null, side = null;
        var mainCam = GetViewport().GetCamera3D();
        if (_topCam != null && mainCam != null)
        {
            Vector3 focus = mainCam.GlobalPosition - mainCam.GlobalTransform.Basis.Z * 6f;
            _topCam.GlobalPosition = focus + Vector3.Up * 14f;
            _topCam.LookAt(focus, -mainCam.GlobalTransform.Basis.Z);
            _sideCam.GlobalPosition = focus + mainCam.GlobalTransform.Basis.X * 12f + Vector3.Up * 2f;
            _sideCam.LookAt(focus, Vector3.Up);
            top = _topView.GetTexture().GetImage();
            side = _sideView.GetTexture().GetImage();
        }
        if (_queue.TryAdd(new Frame(image, index, Snapshot(), top, side))) _nextFrame = index + 1;
    }

    // Worker thread. Recording auto-ends at the size cap (23 MiB
    // default): the frame that would cross it is not written, the
    // writer flags the main thread to stop gracefully, and queued
    // frames after the cap are discarded while the AVI finalizes and
    // the replay saves exactly as a manual stop. Bytes are tracked
    // from the writer stream, never stat-ed. Skipped frames repeat
    // the previous one.
    private void WriteClip(BlockingCollection<Frame> queue, string basePath, int width, int height,
        RecorderOptions opts, ReplayFile replay, Func<double> mark)
    {
        var segments = new List<string>();
        try
        {
            bool mp4 = opts.Format == RecorderFormat.Mp4;
            int framesWritten = 0;
            bool capped = false;
            AviWriter avi = null;
            byte[] last = null;

            void Add(byte[] jpeg)
            {
                if (capped) return;
                if (avi == null) { segments.Add(basePath); avi = new AviWriter(basePath, width, height, opts.Fps); }
                if (framesWritten > 0 && RecorderOptions.ShouldAutoStop(avi.Bytes + jpeg.Length, opts.CapBytes))
                {
                    capped = true;
                    _capReached = true;
                    return;
                }
                avi.AddFrame(jpeg);
                framesWritten++;
            }

            foreach (var frame in queue.GetConsumingEnumerable())
            {
                while (last != null && framesWritten < frame.Index) Add(last);
                var image = frame.Image;
                if (image.GetWidth() != width || image.GetHeight() != height)
                    image.Resize(width, height, Image.Interpolation.Bilinear);
                image.Convert(Image.Format.Rgb8);
                if (frame.Top != null && frame.Side != null) CompositeMultiCam(image, frame.Top, frame.Side);
                if (opts.InputOverlay) OverlayPainter.Paint(image, frame.Input);
                last = image.SaveJpgToBuffer(opts.JpegQuality);
                image.Dispose();
                frame.Top?.Dispose(); frame.Side?.Dispose();
                Add(last);
            }
            avi?.Dispose();

            // One segment: drop the _001 suffix.
            if (segments.Count == 1 && segments[0] != basePath)
            {
                File.Move(segments[0], basePath, overwrite: true);
                segments[0] = basePath;
            }

            var outputs = mp4 ? segments.Select(s => ToMp4(s, opts)).ToList() : segments;
            double markAt = mark();
            if (markAt >= 0 && mp4) outputs = TrimToMark(outputs, markAt, opts);
            else if (markAt >= 0)
                File.WriteAllText(Path.ChangeExtension(basePath, "mark.txt"),
                    $"bug mark at {markAt:0.0}s (AVI export: trim +-5s manually, or use MP4 format)");

            string replayPath = Path.ChangeExtension(basePath, "replay.json");
            replay.MarkSeconds = markAt;
            replay.Save(replayPath);
            LastReplayPath = replayPath;
            LastClipParts = outputs;
            Report(outputs, "");
        }
        catch (Exception e) { Report(null, e.Message); }
    }

    private static void CompositeMultiCam(Image main, Image top, Image side)
    {
        int w = main.GetWidth(), h = main.GetHeight(), stripH = h / 3;
        foreach (var (img, x0) in new[] { (top, 0), (side, w / 2) })
        {
            img.Resize(w / 2, stripH, Image.Interpolation.Bilinear);
            img.Convert(Image.Format.Rgb8);
            main.BlitRect(img, new Rect2I(0, 0, w / 2, stripH), new Vector2I(x0, h - stripH));
        }
    }

    // ffmpeg with a hard bitrate ceiling; re-encode once smaller if the
    // result still exceeds the cap (container overhead, noisy scenes).
    private static string ToMp4(string avi, RecorderOptions opts)
    {
        string mp4 = Path.ChangeExtension(avi, "mp4");
        int kbps = opts.BitrateKbps;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!RunFfmpeg(new[] { "-loglevel", "quiet", "-nostdin", "-y", "-i", avi,
                    "-c:v", "libx264", "-preset", "veryfast", "-crf", opts.Crf.ToString(),
                    "-maxrate", kbps + "k", "-bufsize", kbps * 2 + "k",
                    "-pix_fmt", "yuv420p", "-movflags", "+faststart", mp4 })) break;
            long size = new FileInfo(mp4).Length;
            long cap = (long)(opts.MaxFileMb * 1_000_000);
            if (!opts.AutoSplit || size <= cap) { File.Delete(avi); return mp4; }
            kbps = Math.Max(200, (int)(kbps * (cap / (double)size) * 0.95));
        }
        if (File.Exists(mp4) && new FileInfo(mp4).Length > 0 && !opts.AutoSplit) { File.Delete(avi); return mp4; }
        try { File.Delete(mp4); } catch { /* keep avi */ }
        return avi;
    }

    // Concat segments, cut +-5 s around the mark, re-split at the cap.
    private static List<string> TrimToMark(List<string> parts, double markAt, RecorderOptions opts)
    {
        string dir = Path.GetDirectoryName(parts[0]);
        string stem = Path.GetFileNameWithoutExtension(parts[0]).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '_');
        string listPath = Path.Combine(dir, stem + "-concat.txt");
        string joined = Path.Combine(dir, stem + "-joined.mp4");
        try
        {
            File.WriteAllLines(listPath, parts.Select(p => $"file '{p.Replace("'", "'\\''")}'"));
            if (!RunFfmpeg(new[] { "-loglevel", "quiet", "-nostdin", "-y", "-f", "concat", "-safe", "0",
                    "-i", listPath, "-c", "copy", joined })) return parts;
            string pattern = Path.Combine(dir, stem + "_%03d.mp4");
            var args = new List<string> { "-loglevel", "quiet", "-nostdin", "-y",
                "-ss", Math.Max(0, markAt - 5).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                "-i", joined, "-t", "10",
                "-c:v", "libx264", "-preset", "veryfast", "-crf", opts.Crf.ToString(),
                "-maxrate", opts.BitrateKbps + "k", "-bufsize", opts.BitrateKbps * 2 + "k",
                "-pix_fmt", "yuv420p", "-movflags", "+faststart" };
            if (opts.AutoSplit)
            {
                args.AddRange(new[] { "-f", "segment", "-segment_time",
                    opts.ChunkSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                    "-reset_timestamps", "1", pattern });
            }
            else args.Add(Path.Combine(dir, stem + ".mp4"));
            if (!RunFfmpeg(args.ToArray())) return parts;
            foreach (string p in parts) File.Delete(p);
            var trimmed = Directory.GetFiles(dir, stem + "_*.mp4").OrderBy(p => p).ToList();
            if (trimmed.Count == 1)
            {
                string single = Path.Combine(dir, stem + ".mp4");
                File.Move(trimmed[0], single, overwrite: true);
                trimmed[0] = single;
            }
            return trimmed.Count > 0 ? trimmed : parts;
        }
        catch { return parts; }
        finally
        {
            try { File.Delete(listPath); File.Delete(joined); } catch { /* best effort */ }
        }
    }

    private static bool RunFfmpeg(string[] args)
    {
        try
        {
            var info = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, CreateNoWindow = true };
            foreach (string arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info);
            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch { return false; } // ffmpeg not installed
    }

    // ---------- bug bundle ----------
    // One key: zip = clip part(s) + replay + log + screenshot + state dump.
    public void ExportBugBundle()
    {
        if (IsRecording) { Show("Stop recording first, then bundle"); return; }
        try
        {
            string folder = OutputFolder();
            string stamp = DateTime.Now.ToString("yyyy-MM-dd-HH-mm-ss");
            string zipPath = Path.Combine(folder, SafeName($"{Prefix}-bug-{stamp}").Replace(' ', '-') + ".zip");
            Image shot = Grab();
            string shotPath = Path.Combine(folder, $"bug-{stamp}.png");
            shot?.SavePng(shotPath);

            string state = System.Text.Json.JsonSerializer.Serialize(new
            {
                title = _title,
                version = ProjectSettings.GetSetting("application/config/version", "").AsString(),
                tag = Tag?.Invoke() ?? "",
                seed = Seed?.Invoke() ?? 0,
                checkpoint = Checkpoint?.Invoke() ?? "",
                markSeconds = MarkSeconds,
                options = new
                {
                    Options.Height, Options.Fps, quality = Options.Quality.ToString(),
                    format = Options.Format.ToString(), Options.MaxFileMb, Options.AutoSplit,
                    Options.InputOverlay, Options.MultiCam, bitrateKbps = Options.BitrateKbps,
                },
                clipParts = LastClipParts.Select(p => new { file = Path.GetFileName(p), mb = Mb(p) }),
            }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (string part in LastClipParts)
                    if (File.Exists(part)) zip.CreateEntryFromFile(part, Path.GetFileName(part));
                if (LastReplayPath != null && File.Exists(LastReplayPath))
                    zip.CreateEntryFromFile(LastReplayPath, Path.GetFileName(LastReplayPath));
                if (shot != null && File.Exists(shotPath))
                    zip.CreateEntryFromFile(shotPath, Path.GetFileName(shotPath));
                string log = ProjectSettings.GlobalizePath("user://logs/godot.log");
                if (File.Exists(log)) zip.CreateEntryFromFile(log, "godot.log");
                var entry = zip.CreateEntry("state.json");
                using var writer = new StreamWriter(entry.Open());
                writer.Write(state);
            }
            LastBundlePath = zipPath;
            Report(new List<string> { zipPath }, "");
        }
        catch (Exception e) { Report(null, e.Message); }
    }

    // ---------- replay playback ----------
    // Re-injects recorded inputs frame by frame. StepReplay advances one
    // frame (call it manually while paused for frame-step inspection).
    public void PlayReplay(string path)
    {
        _playing = ReplayFile.Load(path);
        _playFrame = 0;
        _playEvent = 0;
        Show($"Playing replay: {_playing.Events.Count} inputs, seed {_playing.Seed}");
    }

    public void StepReplay()
    {
        if (_playing == null) return;
        while (_playEvent < _playing.Events.Count && _playing.Events[_playEvent].Frame <= _playFrame)
        {
            var e = _playing.Events[_playEvent++];
            InputEvent ev = e.Kind switch
            {
                "key" => new InputEventKey { PhysicalKeycode = (Key)e.Code, Pressed = e.Pressed },
                "button" => new InputEventJoypadButton { ButtonIndex = (JoyButton)e.Code, Pressed = e.Pressed },
                _ => new InputEventJoypadMotion { Axis = (JoyAxis)e.Code, AxisValue = e.Value },
            };
            Input.ParseInputEvent(ev);
        }
        _playFrame++;
        int last = _playing.Events.Count > 0 ? _playing.Events[^1].Frame : 0;
        if (_playFrame > last + _playing.Fps) { _playing = null; Show("Replay done"); }
    }

    private Image Grab()
    {
        Image image = DisplayServer.GetName() == "headless" ? null : GetViewport().GetTexture().GetImage();
        if (image == null) Show("Capture is not available without a display");
        return image;
    }

    private string NewPath(string extension)
    {
        string tag = Tag?.Invoke() is { Length: > 0 } t ? t + "-" : "";
        string name = SafeName($"{Prefix}-{tag}{DateTime.Now:yyyy-MM-dd-HH-mm-ss-fff}").Replace(' ', '-');
        return Path.Combine(OutputFolder(), $"{name}.{extension}");
    }

    private static string SafeName(string name)
    {
        foreach (char c in "\\/:*?\"<>|") name = name.Replace(c, '_');
        return name.Trim();
    }

    private static double Mb(string path) =>
        File.Exists(path) ? Math.Round(new FileInfo(path).Length / 1_000_000.0, 2) : 0;

    private void Report(List<string> paths, string error) => Callable.From(() =>
    {
        if (!IsInstanceValid(this)) return;
        if (paths == null || paths.Count == 0)
        {
            Show($"Capture failed: {error}");
            GD.PushWarning($"Capture failed: {error}");
            return;
        }
        string sizes = string.Join(", ", paths.Select(p => $"{Path.GetFileName(p)} ({Mb(p):0.0} MB)"));
        Show($"Saved {sizes}");
        foreach (string p in paths) { GD.Print($"Saved {p} ({Mb(p):0.0} MB)"); Saved?.Invoke(p); }
    }).CallDeferred();

    private void Show(string text) { if (_message != null) { _message.Text = text; _messageTime = 6f; } }

    private void UpdateButton()
    {
        if (_recordButton == null) return;
        _shownSecond = (int)_elapsed;
        string time = $"{_shownSecond / 60}:{_shownSecond % 60:00}";
        _recordButton.Text = (OS.HasFeature("web") ? "" : IsRecording ? "■ " : "● ") + (IsRecording ? $"Stop {time}" : "Record") + KeyOf(RecordAction);   // a browser lends no font for the signs
        _photoButton.Text = $"Photo{KeyOf(PhotoAction)}";
        _recordButton.Modulate = IsRecording ? new Color(1f, 0.4f, 0.4f) : Colors.White;
        GetWindow().Title = IsRecording ? $"● REC {time} - {_title}" : _title;
    }

    private static Button AddButton(Container parent, string text, Action pressed)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }
}

using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// How fast a thumb plays the Bard's wheel, and how late sound and pushes come on this TV and pad. From the pause menu under Sound or its stand in the hall.
// The world waits meanwhile. Clicks to tap along to first, then as many right notes as fit: the same one, neighbours, and across the wheel.
public partial class StickTest : CanvasLayer
{
    public const float Beat = 0.6f, PartTime = 8f;
    private const int Clicks = 12, Warm = 4;

    public readonly record struct Part(string Name, string Tell, string Steps);
    public static readonly Part[] Parts =
    [
        new("Clicks", "Push down on every click", "1"),
        new("Same note", "Push down again and again, as fast as you can", "1"),
        new("Neighbours", "Slide or push to the lit note, as fast as you can", "12321232"),
        new("Across", "Push to the lit note, as fast as you can", "15372648"),
    ];

    // What the last test found: seconds from one right note to the next that three in four were faster than, by part, and how late the taps were
    public static readonly Dictionary<string, float> Gaps = new();
    public static float? Late { get; private set; }

    public int At { get; private set; } = -1;       // the part, or the number of parts when done
    private readonly NoteWheel _wheel = new();
    private WheelView _view;
    private Label _text;
    private AudioStreamPlayer _click;
    private readonly List<float> _taps = new(), _notes = new();
    private float _time, _wait;
    private int _place, _clicked;
    private bool _wasPaused, _leaving;

    public static StickTest Begin(Node near)
    {
        var tree = near.GetTree();
        if (tree.Root.GetNodeOrNull<StickTest>("StickTest") is { } on) return on;
        var test = new StickTest { Name = "StickTest", Layer = 60, ProcessMode = ProcessModeEnum.Always };
        tree.Root.AddChild(test);
        return test;
    }

    public override void _Ready()
    {
        _wasPaused = GetTree().Paused;
        GetTree().Paused = true;
        var back = new ColorRect { Color = new Color(0.05f, 0.05f, 0.07f, 0.93f) };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(back);
        AddChild(_view = new WheelView { Starts = [] });
        _view.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_text = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        (_text.AnchorLeft, _text.AnchorRight, _text.OffsetTop) = (0.1f, 0.9f, 40f);
        _text.AddThemeFontSizeOverride("font_size", 24);
        AddChild(_click = new AudioStreamPlayer { Stream = BandSounds.Get(Instrument.Drum, 72) });
        Go(0);
    }

    public override void _ExitTree() => GetTree().Paused = _wasPaused;

    // Every press is the test's own, so the pause menu underneath doesn't hear it
    public override void _Input(InputEvent e)
    {
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B or JoyButton.Start } or InputEventKey { Pressed: true, PhysicalKeycode: Key.Escape }) _leaving = true;
        else if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.A } or InputEventKey { Pressed: true, PhysicalKeycode: Key.Enter })
        {
            if (At < Parts.Length) Go(At);
            else
            {
                if (Late is { } by) { BardKit.Delay = Mathf.Clamp(Mathf.Round(by * 100f) / 100f, 0f, 0.3f); OptionsStore.Save("sound.bards-sound-delay"); }
                _leaving = true;
            }
        }
        else if (_leaving && e is InputEventJoypadButton { Pressed: false } or InputEventKey { Pressed: false }) QueueFree();      // on letting go, so the game doesn't take the press
        if (e is not InputEventMouse) GetViewport().SetInputAsHandled();
    }

    private void Go(int part)
    {
        (At, _time, _wait, _place, _clicked) = (part, 0f, 1.5f, 0, 0);
        _taps.Clear();
        _notes.Clear();
        _wheel.Clear();
        _view.Visible = part < Parts.Length;
        if (part == Parts.Length) _text.Text = Results();
    }

    public override void _Process(double delta)
    {
        if (At >= Parts.Length || _leaving) return;
        float dt = (float)(delta / Engine.TimeScale);
        var part = Parts[At];
        int want = part.Steps[_place % part.Steps.Length] - '0';
        Vector2 stick = new(Input.GetJoyAxis(0, JoyAxis.RightX), -Input.GetJoyAxis(0, JoyAxis.RightY));
        (_view.Next, _view.Stick, _view.Title) = (want, stick, part.Name);
        _text.Text = $"{part.Tell}\n{At + 1} of {Parts.Length}     {PadLayout.Name(PadSlot.A, true)} starts this part again     {PadLayout.Name(PadSlot.B, true)} leaves";
        if ((_wait -= dt) > 0f) return;
        _time += dt;
        int note = _wheel.Begin(stick, dt, [want]);
        if (note > 0) _view.Ring(note);
        if (At == 0)
        {
            if (_clicked < Clicks && _time >= _clicked * Beat) { _click.Play(); _clicked++; }
            _view.Pulse = Mathf.PosMod(_time, Beat) / Beat;
            if (note > 0) _taps.Add(Mathf.PosMod(_time + Beat / 2f, Beat) - Beat / 2f + (_time < (Warm - 0.5f) * Beat ? 100f : 0f));
            if (_time < Clicks * Beat) return;
            // The first few only find the beat. How long the wheel waits for the stick to settle is its own
            var taps = _taps.Where(t => t < 50f).Order().ToArray();
            Late = taps.Length >= 5 ? taps[taps.Length / 2] : null;
        }
        else
        {
            if (note == want) { _notes.Add(_time); _place++; }
            if (_time < PartTime) return;
            var gaps = _notes.Zip(_notes.Skip(1), (a, b) => b - a).Order().ToArray();
            if (gaps.Length >= 5) Gaps[part.Name] = gaps[gaps.Length * 3 / 4]; else Gaps.Remove(part.Name);
        }
        Go(At + 1);
    }

    public static string Results()
    {
        var lines = Parts.Skip(1).Select(p => Gaps.TryGetValue(p.Name, out float gap)
            ? $"{p.Name}: a note every {gap:0.00} s, {1f / gap:0.0} a second{(gap > BardSongs.Fastest ? $". Slower than the quickest notes in the songs, {BardSongs.Fastest:0.00} s" : "")}" : $"{p.Name}: too few right notes to say");
        string late = Late is { } by ? $"Your taps come {Mathf.Abs(by) * 1000f:0} ms {(by >= 0f ? "after" : "before")} the clicks" : "Too few taps to measure the delay";
        if (Late == null) return $"{string.Join("\n", lines)}\n\n{late}\n\n{PadLayout.Name(PadSlot.B, true)} leaves";
        return $"{string.Join("\n", lines)}\n\n{late}\n\n{PadLayout.Name(PadSlot.A, true)} {(Late is > 0f ? "sets the Bard's sound delay to that" : "sets the Bard's sound delay to 0")}     {PadLayout.Name(PadSlot.B, true)} leaves it as it is";
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// Where the Bard gets songs ready: four for fights, on the buttons that pick them with LB held, and two rituals. Every song that is known is listed, with its notes and what it sounds like.
// The world waits meanwhile.
public partial class MusicStand : CanvasLayer
{
    public const float Repeat = 0.22f;
    private static readonly PadSlot[] Slots = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB];
    private static readonly JoyButton[] Buttons = [JoyButton.X, JoyButton.Y, JoyButton.B, JoyButton.RightShoulder];
    private static readonly Color Ink = new(0.92f, 0.92f, 0.9f), Dim = new(0.55f, 0.55f, 0.58f), Gold = new(1f, 0.82f, 0.3f);
    private static readonly int Fights = BardSongs.Songs.Length, Rows = Fights + BardSongs.Rituals.Length;

    public int Row { get; private set; }
    public bool Carrying { get; private set; }          // the song in this row, on its way to a place
    private readonly Label[] _rows = new Label[Rows];
    private Label _set, _help, _about;
    private WheelView _wheel;
    private TunePlayer _tune;
    private readonly List<WheelView.Bead> _lane = new();
    private bool _wasPaused, _leaving;
    private float _held;

    public static MusicStand Open(Node near)
    {
        var tree = near.GetTree();
        if (tree.Root.GetNodeOrNull<MusicStand>("MusicStand") is { } on) return on;
        var stand = new MusicStand { Name = "MusicStand", Layer = 60, ProcessMode = ProcessModeEnum.Always };
        tree.Root.AddChild(stand);
        return stand;
    }

    // The thing itself: a post with a slanted board and a page on it
    public static void Build(Node3D parent, Vector3 at)
    {
        YardSign.Cylinder(parent, at + Vector3.Up * 0.55f, 0.035f, 1.1f, YardSign.WoodDark, collide: true);
        YardSign.Cylinder(parent, at + Vector3.Up * 0.03f, 0.22f, 0.06f, YardSign.WoodDark);
        YardSign.Box(parent, at + new Vector3(0f, 1.18f, 0f), new(0.62f, 0.44f, 0.03f), YardSign.Wood).RotationDegrees = new(-25f, 0f, 0f);
        YardSign.Box(parent, at + new Vector3(0f, 1.19f, 0.025f), new(0.5f, 0.36f, 0.01f), YardSign.Paint).RotationDegrees = new(-25f, 0f, 0f);
        parent.AddChild(new Interactable { Position = at, AnchorHeight = 1.6f, Prompt = () => "Get songs ready", Act = () => Open(parent) });
    }

    private static Tune TuneAt(int row) => row < Fights ? BardSongs.Songs[row] : BardSongs.Rituals[row - Fights];
    private static bool Known(int row) => row < Fights ? SongBook.Knows((Song)row) : SongBook.Knows((Ritual)(row - Fights));
    private static int PlaceOf(int row) => row < Fights ? Array.IndexOf(SongBook.Set, (Song)row) : Array.IndexOf(SongBook.Rites, (Ritual)(row - Fights));
    private static int Places(int row) => row < Fights ? SongBook.Places : SongBook.RitePlaces;
    private static string Spaced(string steps) => string.Join(" ", steps.ToCharArray());
    private static string NameOf(int place) => PadLayout.Name(Slots[place], true);

    public override void _Ready()
    {
        _wasPaused = GetTree().Paused;
        GetTree().Paused = true;
        var back = new ColorRect { Color = new Color(0.05f, 0.05f, 0.07f, 0.98f) };
        back.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(back);
        Label Text(Control parent, int size) { var label = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart }; label.AddThemeFontSizeOverride("font_size", size); parent.AddChild(label); return label; }
        void Fill(Control what, float left, float top, float right, float bottom) => (what.AnchorLeft, what.AnchorTop, what.AnchorRight, what.AnchorBottom) = (left, top, right, bottom);
        var list = new VBoxContainer();
        AddChild(list);
        Fill(list, 0.05f, 0.05f, 0.57f, 0.86f);
        Text(list, 26).Text = "Songs for fights";
        for (int i = 0; i < Rows; i++)
        {
            if (i == Fights) Text(list, 26).Text = "\nRituals";
            _rows[i] = Text(list, 19);
        }
        var side = new Control { ClipContents = true };
        AddChild(side);
        Fill(side, 0.58f, 0.34f, 0.98f, 0.92f);
        side.AddChild(_wheel = new WheelView());
        AddChild(_set = new Label());
        Fill(_set, 0.6f, 0.1f, 0.97f, 0.34f);
        _set.AddThemeFontSizeOverride("font_size", 20);
        _about = Text(back, 18);
        Fill(_about, 0.05f, 0.86f, 0.55f, 0.92f);
        _help = Text(back, 18);
        Fill(_help, 0.05f, 0.93f, 0.97f, 1f);
        AddChild(_tune = new TunePlayer());
        Refresh();
    }

    public override void _ExitTree() => GetTree().Paused = _wasPaused;

    private void Refresh()
    {
        for (int i = 0; i < Rows; i++)
        {
            var tune = TuneAt(i);
            string ready = PlaceOf(i) is >= 0 and var place ? $"    ready{(i < Fights ? $" on {NameOf(place)}" : "")}" : "";
            _rows[i].Text = $"{(i == Row ? Carrying ? ">> " : "> " : "   ")}{(Known(i) ? $"{tune.Name}   {Spaced(tune.Steps)}   {tune.Does}{ready}" : $"{tune.Name}   not learned yet")}";
            _rows[i].Modulate = i == Row ? Gold : Known(i) ? Ink : Dim;
        }
        _set.Text = "Ready\n" + string.Join("\n", SongBook.Set.Select((s, i) => $"{NameOf(i),-3} {BardSongs.Songs[(int)s].Name}")) + "\nRituals: " + string.Join(", ", SongBook.Rites.Select(r => BardSongs.Rituals[(int)r].Name));
        var at = TuneAt(Row);
        string where = SheetPage.Hall.FirstOrDefault(p => p.Name == at.Name).Where;
        _about.Text = Known(Row) ? $"{at.Title}, {at.Verse?.Sign ?? (at.Quick ? "9/8" : "3/4")}" : where != null ? $"Its sheet music is in the practice hall, {where}" : "Its sheet music is still to be found";
        _help.Text = Carrying ? $"{at.Name} goes on: {string.Join("   ", Enumerable.Range(0, Places(Row)).Select(i => $"{NameOf(i)} / {i + 1}"))}      {PadLayout.Name(PadSlot.A, true)} / Enter: never mind"
            : $"{PadLayout.Name(PadSlot.A, true)} / Enter: get it ready    {PadLayout.Name(PadSlot.Y, true)} / Space: hear it    {PadLayout.Name(PadSlot.B, true)} / Escape: leave";
    }

    private void Move(int by)
    {
        if (Carrying) return;
        Row = Mathf.PosMod(Row + by, Rows);
        _tune.Stop();
        Refresh();
    }

    // Every press is the stand's own, so nothing underneath hears it
    public override void _Input(InputEvent e)
    {
        if (e is InputEventJoypadButton { Pressed: true } pad)
        {
            int place = Array.IndexOf(Buttons, pad.ButtonIndex);
            if (Carrying && place >= 0) Put(place);
            else if (pad.ButtonIndex == JoyButton.A) Take();
            else if (Carrying) { }
            else if (pad.ButtonIndex == JoyButton.Y) Hear();
            else if (pad.ButtonIndex is JoyButton.B or JoyButton.Start) _leaving = true;
            else if (pad.ButtonIndex is JoyButton.DpadUp or JoyButton.DpadDown) Move(pad.ButtonIndex == JoyButton.DpadUp ? -1 : 1);
        }
        else if (e is InputEventKey { Pressed: true } key)
        {
            if (Carrying && key.PhysicalKeycode is >= Key.Key1 and <= Key.Key4) Put((int)(key.PhysicalKeycode - Key.Key1));
            else if (key.PhysicalKeycode is Key.Enter && !key.Echo) Take();
            else if (key.PhysicalKeycode is Key.Escape) { if (Carrying) Take(); else _leaving = true; }
            else if (key.PhysicalKeycode is Key.Space && !Carrying && !key.Echo) Hear();
            else if (key.PhysicalKeycode is Key.Up or Key.W) Move(-1);
            else if (key.PhysicalKeycode is Key.Down or Key.S) Move(1);
        }
        else if (_leaving && e is InputEventJoypadButton { Pressed: false } or InputEventKey { Pressed: false } && _leaving) QueueFree();      // on letting go, so the game doesn't take the press
        if (e is not InputEventMouse) GetViewport().SetInputAsHandled();
    }

    private void Take()
    {
        if (Known(Row)) Carrying = !Carrying;
        Refresh();
    }

    private void Put(int place)
    {
        if (place >= Places(Row)) return;
        if (Row < Fights) SongBook.Prepare((Song)Row, place); else SongBook.Prepare((Ritual)(Row - Fights), place);
        Carrying = false;
        Refresh();
    }

    private void Hear()
    {
        if (!Known(Row)) return;
        if (_tune.Tune != null) _tune.Stop(); else _tune.Play(TuneAt(Row));
    }

    public override void _Process(double delta)
    {
        float push = Input.GetJoyAxis(0, JoyAxis.LeftY);
        if (Mathf.Abs(push) < 0.5f) _held = 0f;
        else if ((_held -= (float)(delta / Engine.TimeScale)) <= 0f) { _held = Repeat; Move(push > 0f ? 1 : -1); }

        var tune = TuneAt(Row);
        bool known = Known(Row);
        (_wheel.Title, _wheel.Tune, _wheel.Next, _wheel.Lane, _wheel.Place) = (known ? tune.Name : "", known ? tune : null, 0, null, 0);
        if (_tune.Tune == null) return;
        // The same lane as in a fight
        double at = _tune.Position;
        _lane.Clear();
        foreach (var note in _tune.Notes)
        {
            if (note.At <= at && note.At > at - 0.06) _wheel.Ring(note.Step);
            if (note.At > at - 1.4 && note.At < at + WheelView.Ahead) _lane.Add(new(note.Step, (float)(note.At - at), (float)note.Length, note.At <= at ? 1 : 0, note.Sharp ? "#" : note.Roll > 1 ? $"x{note.Roll}" : ""));
        }
        _wheel.Next = _tune.Notes.FirstOrDefault(n => n.At > at).Step;
        double meter = tune.Verse?.Meter ?? (tune.Quick ? 4.5 : 3), from = tune.Verse != null && at >= tune.Steps.Length - 0.5 ? tune.Steps.Length + tune.Verse.Pickup : 0;
        (_wheel.Lane, _wheel.LaneBar, _wheel.LaneMeter) = (_lane, (float)(from - at), (float)meter);
    }
}

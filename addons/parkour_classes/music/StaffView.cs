using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// A staff in the top right corner that writes down what is played as it is played: clef, key, accidentals, bars, note lengths and chord names.
// It moves to the left with the beat. Everything on it is drawn, as fonts seldom have the signs.
public partial class StaffView : Control
{
    private sealed class Written
    {
        public double At, Until = -1;           // in beats. Until is where its length is known to end
        public Pitch[] Notes;
        public string[] Signs;
        public string Chord = "";
        public int Octave;                      // written this many octaves away from how it sounds
        public Color Color;
    }

    public const float Wide = 500f, High = 192f, Top = 64f;
    private const float Gap = 9f, Line = 82f, PerBeat = 56f;     // between lines, the top line, a beat's width
    private const int TopStep = 38;                                                 // F5
    private static readonly Color Back = new(0.05f, 0.07f, 0.1f, 0.78f), Ink = new(0.95f, 0.95f, 0.92f), Faint = new(1f, 1f, 1f, 0.45f), Lit = new(0.56f, 0.82f, 0.86f);
    private static readonly int[] SharpSteps = [38, 35, 39, 36, 33, 37, 34], FlatSteps = [34, 37, 33, 36, 32, 35, 31];

    private readonly List<Written> _notes = new();
    private readonly Dictionary<int, int> _altered = new();
    private MusicKey _key;
    private int _bar = int.MinValue;
    private Font _font;

    public string Time { get; set; } = "4/4";
    public double Meter { get; set; } = 4;                     // beats to a bar
    public double BarFrom { get; set; }                         // a beat that a bar begins on
    public (double At, Pitch? Note, double Length)[] Coming { get; set; } = [];      // still to be played, right of the pen. No note is a rest
    private float Now => Coming.Length > 0 ? Wide * 0.5f : Wide - 58f;      // where the pen is
    public double Beat { get; set; }
    public string Title { get; set; } = "";
    public string Settings { get; set; } = "";
    public string[] Hints { get; set; } = [];
    public string Last { get; private set; } = "";          // what was written last, in words: "C", "bEb" with a flat sign, for tests
    public int Count { get; private set; }                  // notes and chords written since it was made
    public MusicKey Key { get => _key; set { if (_key != value) { _key = value; Clear(); } } }

    public void Clear() { _notes.Clear(); _altered.Clear(); _bar = int.MinValue; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _font = ThemeDB.FallbackFont;
    }

    public override void _Process(double delta) { if (IsVisibleInTree()) QueueRedraw(); }

    // Length in beats, or 0 for as long as it is until the next one
    public void Write(Pitch[] notes, Color color, int octave = 0, double length = 0)
    {
        int bar = (int)Math.Floor((Beat - BarFrom) / Meter + 0.03);
        if (bar != _bar) { _altered.Clear(); _bar = bar; }
        var signs = notes.Select(n =>
        {
            int now = _altered.GetValueOrDefault(n.Step, _key.AlterOf(n.Letter));
            _altered[n.Step] = n.Alter;
            return now == n.Alter ? "" : n.Alter switch { 1 => "#", -1 => "b", 2 => "##", -2 => "bb", _ => "n" };
        }).ToArray();
        // Keys pressed together on the keyboard are one chord, on one stem
        if (_notes.LastOrDefault() is { } last && Beat - last.At < 0.22 && last.Octave == octave && !notes.Any(n => last.Notes.Any(o => o.Step == n.Step)))
        {
            var both = last.Notes.Zip(last.Signs).Concat(notes.Zip(signs)).OrderBy(n => n.First.Midi).ToArray();
            (last.Notes, last.Signs) = (both.Select(n => n.First).ToArray(), both.Select(n => n.Second).ToArray());
            last.Chord = Chords.Name(last.Notes);
            Last = string.Join(" ", both.Select(n => n.Second + n.First.Name));
            Count++;
            return;
        }
        if (length <= 0 && _notes.LastOrDefault() is { Until: < 0 } before) before.Until = Beat;
        _notes.Add(new() { At = Beat, Until = length > 0 ? Beat + length : -1, Notes = notes, Signs = signs, Chord = notes.Length > 1 ? Chords.Name(notes) : "", Octave = octave, Color = color });
        Last = string.Join(" ", notes.Select((n, i) => signs[i] + n.Name));
        Count++;
        _notes.RemoveAll(n => Beat - n.At > 12);
    }

    private Vector2 _o;
    private float Y(int step) => Line + (TopStep - step) * Gap * 0.5f;

    public override void _Draw()
    {
        _o = new(Size.X - Wide - 16f, Top);
        DrawSetTransform(_o);
        DrawRect(new Rect2(0f, 0f, Wide, High), Back);
        Text(new(12f, 20f), Title, 14, Lit);
        DrawString(_font, new(150f, 20f), Settings, HorizontalAlignment.Right, Wide - 162f, 13, Ink);
        for (int i = 0; i < 5; i++) DrawLine(new(12f, Line + i * Gap), new(Wide - 12f, Line + i * Gap), Faint, 1f);
        Clef(new(27f, Line + 3f * Gap));
        int signs = Math.Abs(_key.Fifths);
        for (int i = 0; i < signs; i++) Sign(_key.Fifths > 0 ? "#" : "b", new(46f + i * 8f, Y((_key.Fifths > 0 ? SharpSteps : FlatSteps)[i])), Ink);
        float left = 74f + signs * 8f;
        Text(new(left - 18f, Line + 2f * Gap - 2f), Time.Split('/')[0], 18, Ink);
        Text(new(left - 18f, Line + 4f * Gap - 2f), Time.Split('/')[1], 18, Ink);

        DrawLine(new(Now, Line - 8f), new(Now, Line + 4f * Gap + 8f), Lit with { A = 0.35f }, 2f);
        for (double bar = BarFrom + (Math.Floor((Beat - BarFrom) / Meter) + (Coming.Length > 0 ? 2 : 0)) * Meter; X(bar) - 16f > left; bar -= Meter) if (X(bar) < Wide) DrawLine(new(X(bar) - 16f, Line), new(X(bar) - 16f, Line + 4f * Gap), Faint, 1.5f);

        Written before = null;
        foreach (var note in _notes)
        {
            float x = X(note.At);
            if (x < left + 14f) continue;
            Color ink = note.Color with { A = Mathf.Clamp((x - left - 14f) / 40f, 0f, 1f) };
            double length = note.Until >= 0 ? note.Until - note.At : Math.Max(1, Beat - note.At);
            Chord(note, x, length, ink);
            if (note.Octave != 0 && before?.Octave != note.Octave) Text(new(x - 6f, note.Octave > 0 ? Line - 26f : Line + 4f * Gap + 30f), note.Octave > 0 ? "8va" : "8vb", 11, ink);
            before = note;
            if (note.Chord != "") Text(new(x - 6f, 48f), Plain(note.Chord), 14, Lit with { A = ink.A });
            else Text(new(x - 5f, 48f), Plain(note.Notes[0].Name), 12, ink with { A = ink.A * 0.7f });
        }
        foreach (var (at, note, length) in Coming)
        {
            float x = X(at);
            if (x < Now - 20f) continue;
            if (x > Wide - 20f) break;
            if (note is not { } pitch) { Rest(new(x, Line + 2f * Gap), length, Lit with { A = 0.55f }); continue; }
            Chord(new Written { At = at, Notes = [pitch], Signs = [pitch.Alter != _key.AlterOf(pitch.Letter) ? pitch.Alter > 0 ? "#" : "n" : ""] }, x, length, Lit with { A = 0.55f });
            Text(new(x - 5f, 48f), pitch.Name, 12, Lit with { A = 0.55f });
        }
        for (int i = 0; i < Hints.Length; i++) Text(new(12f, High - 8f - (Hints.Length - 1 - i) * 17f), Hints[i], 12, i == Hints.Length - 1 ? Faint : Ink with { A = 0.8f });
    }

    private float X(double at) => Now + (float)(at - Beat) * PerBeat;

    private void Chord(Written w, float x, double length, Color ink)
    {
        var steps = w.Notes.Select(n => n.Step - 7 * w.Octave).ToArray();
        bool hollow = length > 1.6, whole = length > 3.2, up = steps.Average() < 34;
        for (int i = 0; i < steps.Length; i++)
        {
            float y = Y(steps[i]);
            for (int s = 40; s <= steps[i]; s += 2) DrawLine(new(x - 9f, Y(s)), new(x + 9f, Y(s)), Faint with { A = Mathf.Max(ink.A * 0.6f, 0f) }, 1f);
            for (int s = 28; s >= steps[i]; s -= 2) DrawLine(new(x - 9f, Y(s)), new(x + 9f, Y(s)), Faint with { A = Mathf.Max(ink.A * 0.6f, 0f) }, 1f);
            Head(new(x, y), hollow, whole, ink);
            Sign(w.Signs[i], new(x - 13f, y), ink);
            if (Dotted(length)) DrawCircle(new(x + 11f, y - (steps[i] % 2 == 0 ? Gap * 0.5f : 0f)), 1.8f, ink, true, -1f, true);
        }
        if (whole) return;
        float low = Y(steps.Min()), high = Y(steps.Max());
        Vector2 foot = up ? new(x + 5f, low - 1f) : new(x - 5f, high + 1f), tip = up ? new(x + 5f, high - 29f) : new(x - 5f, low + 29f);
        DrawLine(foot, tip, ink, 1.4f, true);
        if (hollow || length > 0.8) return;
        for (int flag = 0; flag < (length > 0.4 ? 1 : 2); flag++)
        {
            float way = up ? 1f : -1f;
            Vector2 at = tip + new Vector2(0f, way * flag * 7f);
            DrawPolyline([at, at + new Vector2(4f, way * 6f), at + new Vector2(7f, way * 10f), at + new Vector2(6f, way * 17f)], ink, 1.8f, true);
        }
    }

    private static bool Dotted(double length) => Math.Abs(length - 1.5) < 0.01 || Math.Abs(length - 3) < 0.01 || Math.Abs(length - 0.75) < 0.01;

    // A zigzag for a beat, a hook for half of one
    private void Rest(Vector2 at, double length, Color ink)
    {
        if (length < 0.8) { DrawCircle(at + new Vector2(-3f, -4f), 2.2f, ink, true, -1f, true); DrawPolyline([at + new Vector2(-3f, -3f), at + new Vector2(4f, -6f), at + new Vector2(-1f, 9f)], ink, 1.6f, true); }
        else DrawPolyline([at + new Vector2(-3f, -13f), at + new Vector2(3f, -5f), at + new Vector2(-2f, 0f), at + new Vector2(4f, 7f), at + new Vector2(-2f, 6f), at + new Vector2(1f, 13f)], ink, 2.2f, true);
    }

    private void Head(Vector2 at, bool hollow, bool whole, Color ink)
    {
        var ring = new Vector2[17];
        for (int i = 0; i < ring.Length; i++) ring[i] = at + (Vector2.FromAngle(Mathf.Tau * i / 16f) * new Vector2(whole ? 6.6f : 5.8f, whole ? 4f : 3.9f)).Rotated(whole ? 0f : -0.35f);
        if (hollow) DrawPolyline(ring, ink, 1.8f, true);
        else DrawColoredPolygon(ring[..16], ink);
    }

    // Sharp, flat, natural, or two of the first
    private void Sign(string sign, Vector2 at, Color ink)
    {
        if (sign.Length == 2) { Sign(sign[..1], at - new Vector2(7f, 0f), ink); sign = sign[..1]; }
        void L(float x1, float y1, float x2, float y2, float wide) => DrawLine(at + new Vector2(x1, y1), at + new Vector2(x2, y2), ink, wide, true);
        switch (sign)
        {
            case "#":
                L(-1.6f, -8.5f, -1.6f, 9.5f, 1.2f); L(1.6f, -9.5f, 1.6f, 8.5f, 1.2f);
                L(-4f, -2f, 4f, -4.2f, 2.2f); L(-4f, 4.2f, 4f, 2f, 2.2f);
                break;
            case "b":
                L(-2.5f, -13f, -2.5f, 5f, 1.3f);
                DrawPolyline([at + new Vector2(-2.5f, -1f), at + new Vector2(0.5f, -3.6f), at + new Vector2(3f, -2.2f), at + new Vector2(2.6f, 0.8f), at + new Vector2(-2.5f, 5f)], ink, 1.9f, true);
                break;
            case "n":
                L(-2.2f, -9.5f, -2.2f, 4f, 1.2f); L(2.2f, -4f, 2.2f, 9.5f, 1.2f);
                L(-2.2f, -2.4f, 2.2f, -4f, 2.2f); L(-2.2f, 4f, 2.2f, 2.4f, 2.2f);
                break;
        }
    }

    // The treble clef, curling round G. In gaps from that line, y up: a stroke of changing width
    private static readonly (float X, float Y, float Wide)[] Stroke =
    [
        (0.35f, 0.05f, 0.16f), (0.1f, 0.5f, 0.18f), (-0.45f, 0.35f, 0.2f), (-0.6f, -0.2f, 0.2f), (-0.15f, -0.85f, 0.2f), (0.6f, -0.85f, 0.26f), (1.05f, -0.15f, 0.34f), (0.75f, 0.75f, 0.34f),
        (0f, 0.98f, 0.28f), (-0.95f, 0.55f, 0.3f), (-1.3f, -0.3f, 0.4f), (-1.05f, 0.9f, 0.42f), (-0.35f, 1.9f, 0.4f), (0.45f, 2.75f, 0.36f), (0.72f, 3.7f, 0.26f), (0.4f, 4.45f, 0.18f),
        (-0.1f, 3.9f, 0.24f), (-0.12f, 2.9f, 0.24f), (0.12f, 1f, 0.17f), (0.42f, -1.4f, 0.16f), (0.35f, -2.35f, 0.2f), (-0.25f, -2.65f, 0.24f), (-0.65f, -2.2f, 0.3f),
    ];

    private void Clef(Vector2 g)
    {
        Vector2 At(int i) { var s = Stroke[Mathf.Clamp(i, 0, Stroke.Length - 1)]; return g + new Vector2(s.X, -s.Y) * Gap; }
        for (int i = 0; i < Stroke.Length - 1; i++)
            for (int j = 0; j < 8; j++)
            {
                float t = j / 8f, u = (j + 1) / 8f, wide = Mathf.Lerp(Stroke[i].Wide, Stroke[i + 1].Wide, t) * Gap;
                Vector2 a = At(i).CubicInterpolate(At(i + 1), At(i - 1), At(i + 2), t), b = At(i).CubicInterpolate(At(i + 1), At(i - 1), At(i + 2), u);
                DrawLine(a, b, Ink, wide * 0.8f, true);
            }
        DrawCircle(g + new Vector2(-0.45f, 2.1f) * Gap, 0.36f * Gap, Ink);
    }

    private bool? _hasSigns;
    private string Plain(string text) => (_hasSigns ??= _font.HasChar('\u266d') && _font.HasChar('\u266f')) ? text : text.Replace('\u266d', 'b').Replace('\u266f', '#');
    private void Text(Vector2 at, string text, int size, Color color) => DrawString(_font, at, Plain(text), HorizontalAlignment.Left, -1f, size, color);
}

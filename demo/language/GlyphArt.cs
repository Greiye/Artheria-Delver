using System;
using Godot;

// Procedural drawing for the corner teacher: glyphs from their stroke
// polylines inside a category frame, and the notebook's sketch pictures.
// No image assets; everything is lines on the paper.
public partial class GlyphArt : Control
{
    public GlyphWord Word;                  // draw this glyph, or null for a sketch
    public string Sketch;                   // gloss whose picture to draw
    public Color Ink = new("2b2118");
    public bool Lit;                        // selected: amber frame

    public GlyphArt() { MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, Size);
        if (Lit) DrawRect(rect, new Color("d8a24a"), false, 3f);
        float pad = Mathf.Min(Size.X, Size.Y) * 0.14f;
        var box = new Rect2(pad, pad, Size.X - pad * 2f, Size.Y - pad * 2f);
        if (Word != null) DrawGlyph(box);
        else if (Sketch != null) DrawSketch(box);
    }

    private Vector2 At(Rect2 box, float x, float y) => box.Position + new Vector2(x * box.Size.X, y * box.Size.Y);

    private void Line(Rect2 box, params (float X, float Y)[] pts)
    {
        for (int i = 1; i < pts.Length; i++)
            DrawLine(At(box, pts[i - 1].X, pts[i - 1].Y), At(box, pts[i].X, pts[i].Y), Ink, 2.5f, true);
    }

    private void Ring(Rect2 box, float x, float y, float r, bool filled = false)
    {
        var at = At(box, x, y);
        float radius = r * Mathf.Min(box.Size.X, box.Size.Y);
        if (filled) DrawCircle(at, radius, Ink);
        else DrawArc(at, radius, 0f, Mathf.Tau, 32, Ink, 2.5f, true);
    }

    private void DrawGlyph(Rect2 box)
    {
        // Category frame: person arch, action chevron, object square, other diamond
        switch (Word.Category)
        {
            case "person":
                Line(box, (0.08f, 0.95f), (0.08f, 0.35f));
                DrawArc(At(box, 0.5f, 0.35f), 0.42f * box.Size.X, Mathf.Pi, Mathf.Tau, 24, Ink, 2.5f, true);
                Line(box, (0.92f, 0.35f), (0.92f, 0.95f));
                break;
            case "action":
                Line(box, (0.05f, 0.1f), (0.95f, 0.5f), (0.05f, 0.9f));
                break;
            case "object":
                DrawRect(box, Ink, false, 2.5f);
                break;
            default:
                Line(box, (0.5f, 0.02f), (0.98f, 0.5f), (0.5f, 0.98f), (0.02f, 0.5f), (0.5f, 0.02f));
                break;
        }
        var inner = box.Grow(-Mathf.Min(box.Size.X, box.Size.Y) * 0.16f);
        foreach (var stroke in Word.Strokes)
            for (int i = 1; i < stroke.Length; i++)
                DrawLine(At(inner, stroke[i - 1][0], stroke[i - 1][1]), At(inner, stroke[i][0], stroke[i][1]), Ink, 3f, true);
    }

    // One little picture per meaning, for the sketch page's left side.
    private void DrawSketch(Rect2 box)
    {
        switch (Sketch)
        {
            case "hello":   // a waving hand
                Line(box, (0.4f, 0.9f), (0.4f, 0.45f), (0.3f, 0.3f));
                Line(box, (0.5f, 0.45f), (0.5f, 0.2f));
                Line(box, (0.6f, 0.45f), (0.68f, 0.25f));
                Line(box, (0.4f, 0.9f), (0.65f, 0.9f), (0.65f, 0.5f));
                Line(box, (0.78f, 0.3f), (0.9f, 0.2f));
                Line(box, (0.8f, 0.45f), (0.95f, 0.42f));
                break;
            case "me":      // a person, solid
                Ring(box, 0.5f, 0.25f, 0.14f, filled: true);
                Line(box, (0.5f, 0.4f), (0.5f, 0.65f), (0.32f, 0.92f));
                Line(box, (0.5f, 0.65f), (0.68f, 0.92f));
                Line(box, (0.5f, 0.48f), (0.3f, 0.62f));
                Line(box, (0.5f, 0.48f), (0.7f, 0.62f));
                break;
            case "you":     // a person, hollow, pointed at
                Ring(box, 0.62f, 0.25f, 0.14f);
                Line(box, (0.62f, 0.4f), (0.62f, 0.65f), (0.46f, 0.92f));
                Line(box, (0.62f, 0.65f), (0.78f, 0.92f));
                Line(box, (0.08f, 0.45f), (0.38f, 0.45f));
                Line(box, (0.3f, 0.35f), (0.4f, 0.45f), (0.3f, 0.55f));
                break;
            case "go":      // footprints away
                Ring(box, 0.3f, 0.8f, 0.09f, filled: true);
                Ring(box, 0.52f, 0.58f, 0.09f, filled: true);
                Ring(box, 0.72f, 0.36f, 0.09f, filled: true);
                Line(box, (0.78f, 0.22f), (0.92f, 0.1f));
                Line(box, (0.8f, 0.1f), (0.92f, 0.1f), (0.92f, 0.22f));
                break;
            case "see":     // an eye
                Line(box, (0.08f, 0.5f), (0.5f, 0.2f), (0.92f, 0.5f), (0.5f, 0.8f), (0.08f, 0.5f));
                Ring(box, 0.5f, 0.5f, 0.13f, filled: true);
                break;
            case "seek":    // a magnifier
                Ring(box, 0.42f, 0.42f, 0.26f);
                Line(box, (0.6f, 0.6f), (0.88f, 0.88f));
                Ring(box, 0.42f, 0.42f, 0.05f, filled: true);
                break;
            case "gold":    // a coin
                Ring(box, 0.5f, 0.5f, 0.34f);
                Ring(box, 0.5f, 0.5f, 0.24f);
                Line(box, (0.5f, 0.36f), (0.5f, 0.64f));
                Line(box, (0.42f, 0.44f), (0.58f, 0.44f));
                Line(box, (0.42f, 0.56f), (0.58f, 0.56f));
                break;
            case "danger":  // a warning triangle
                Line(box, (0.5f, 0.12f), (0.9f, 0.85f), (0.1f, 0.85f), (0.5f, 0.12f));
                Line(box, (0.5f, 0.42f), (0.5f, 0.64f));
                Ring(box, 0.5f, 0.74f, 0.035f, filled: true);
                break;
            case "not":     // a crossed-out ring
                Ring(box, 0.5f, 0.5f, 0.36f);
                Line(box, (0.25f, 0.75f), (0.75f, 0.25f));
                break;
            case "free":    // a bird out of an open cage
                Line(box, (0.15f, 0.35f), (0.15f, 0.9f), (0.55f, 0.9f));
                Line(box, (0.55f, 0.9f), (0.85f, 0.62f));
                Line(box, (0.45f, 0.42f), (0.68f, 0.2f), (0.72f, 0.42f), (0.9f, 0.3f));
                Ring(box, 0.62f, 0.38f, 0.04f, filled: true);
                break;
            case "help":    // two hands under a crate
                Line(box, (0.3f, 0.15f), (0.7f, 0.15f), (0.7f, 0.5f), (0.3f, 0.5f), (0.3f, 0.15f));
                Line(box, (0.3f, 0.15f), (0.7f, 0.5f));
                Line(box, (0.12f, 0.78f), (0.42f, 0.6f));
                Line(box, (0.88f, 0.78f), (0.58f, 0.6f));
                break;
            case "talk":    // a speech bubble
                Line(box, (0.12f, 0.2f), (0.88f, 0.2f), (0.88f, 0.62f), (0.42f, 0.62f), (0.26f, 0.85f), (0.26f, 0.62f), (0.12f, 0.62f), (0.12f, 0.2f));
                Ring(box, 0.34f, 0.41f, 0.035f, filled: true);
                Ring(box, 0.5f, 0.41f, 0.035f, filled: true);
                Ring(box, 0.66f, 0.41f, 0.035f, filled: true);
                break;
        }
    }
}

// Her voice. Glyph words are synthesized syllable blips, one pitch family per
// category (person low, action mid, object bright, other high). Japanese
// goes through the real pronunciation path: the OS text-to-speech voice for
// Japanese when the machine has one; otherwise a soft blip and the panel
// says so, rather than pretending.
public partial class LanguageVoice : Node
{
    private AudioStreamPlayer _player;
    public bool JapaneseVoiceFound { get; private set; }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_player = new AudioStreamPlayer { VolumeDb = -8f });
    }

    private static float Pitch(string category) => category switch
    {
        "person" => 220f,
        "action" => 330f,
        "object" => 520f,
        _ => 660f,
    };

    public void Blip(GlyphWord word)
    {
        const int rate = 22050;
        int count = rate / 4;
        var data = new byte[count * 2];
        float pitch = Pitch(word.Category) * (1f + (word.Syllable.Length - 2) * 0.06f);
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / rate;
            float envelope = Mathf.Sin(Mathf.Pi * i / count);
            float sample = Mathf.Sin(Mathf.Tau * pitch * t) * 0.6f
                + Mathf.Sin(Mathf.Tau * pitch * 2f * t) * 0.2f;
            short value = (short)(sample * envelope * 12000f);
            data[i * 2] = (byte)(value & 0xff);
            data[i * 2 + 1] = (byte)(value >> 8);
        }
        _player.Stream = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate,
            Data = data,
        };
        _player.Play();
    }

    // True when a real Japanese voice spoke it.
    public bool SpeakJapanese(string text)
    {
        try
        {
            foreach (var voice in DisplayServer.TtsGetVoicesForLanguage("ja"))
            {
                JapaneseVoiceFound = true;
                DisplayServer.TtsSpeak(text.Replace("___", ""), voice, 50, 1f, 0.9f);
                return true;
            }
        }
        catch (Exception) { /* no TTS on this machine: the blip path below */ }
        JapaneseVoiceFound = false;
        Blip(LanguageCornerData.Word("talk"));
        return false;
    }
}

using System;
using Godot;

namespace ParkourClasses;

// The note wheel round the Bard: every note a colour, the next one of the tune lit, and the tune below with how far along it is.
public partial class WheelView : Control
{
    private const float Radius = 118f;
    private static readonly Color Back = new(0.05f, 0.07f, 0.1f, 0.55f), Ink = new(0.95f, 0.95f, 0.92f), Gold = new(1f, 0.82f, 0.3f);
    private Font _font;
    private readonly float[] _rung = new float[9];

    public Func<Vector3> Centre { get; set; }
    public Vector2 Stick { get; set; }              // up is +Y
    public int Next { get; set; }                   // 0 for none in particular
    public (int Step, string Name)[] Starts { get; set; } = [];      // where each tune begins, while none has been
    public Tune Tune { get; set; }
    public int Place { get; set; }
    public string Title { get; set; } = "";
    public float Pulse { get; set; }                // 0 on the beat, to 1 at the next

    public void Ring(int step) => _rung[step] = 1f;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _font = ThemeDB.FallbackFont;
    }

    public override void _Process(double delta)
    {
        for (int i = 1; i < _rung.Length; i++) _rung[i] = Mathf.Max(0f, _rung[i] - (float)delta * 3f);
        if (IsVisibleInTree()) QueueRedraw();
    }

    private static Color Paint(int step) => Color.FromHsv((step - 1) / 8f, 0.6f, 1f);
    private static Vector2 Out(Vector2 way) => new(way.X, -way.Y);

    public override void _Draw()
    {
        Vector2 at = Size * 0.5f;
        if (GetViewport().GetCamera3D() is { } camera && Centre?.Invoke() is { } body && !camera.IsPositionBehind(body)) at = camera.UnprojectPosition(body);
        at = at.Min(Size - new Vector2(Radius + 40f, Radius + 90f)).Max(new Vector2(Radius + 40f, Radius + 40f));

        DrawArc(at, Radius, 0f, Mathf.Tau, 64, Back, 34f, true);
        DrawArc(at, Radius - 22f - 14f * Pulse, 0f, Mathf.Tau, 48, Ink with { A = 0.5f * (1f - Pulse) }, 2f, true);
        for (int i = 1; i <= 8; i++)
        {
            Vector2 spot = at + Out(NoteWheel.Way(i)) * Radius;
            bool next = i == Next;
            DrawCircle(spot, (next ? 17f : 12f) + 7f * _rung[i], Paint(i) with { A = next || _rung[i] > 0f ? 1f : 0.55f }, true, -1f, true);
            if (next) DrawArc(spot, 22f, 0f, Mathf.Tau, 32, Gold, 3f, true);
            Text(spot + new Vector2(0f, 5f), i.ToString(), 14, Colors.Black);
        }
        foreach (var (step, name) in Starts) Text(at + Out(NoteWheel.Way(step)) * (Radius + 40f) + new Vector2(0f, 5f), name, 14, Gold);
        if (Stick.Length() > 0.1f) DrawLine(at, at + Out(Stick.LimitLength()) * (Radius - 24f), Ink with { A = 0.8f }, 3f, true);

        float under = at.Y + Radius + 44f;
        if (Title != "") Text(new(at.X, under), Title, 15, Ink);
        if (Tune == null) return;
        const float gap = 21f;
        for (int i = 0; i < Tune.Steps.Length; i++)
        {
            int step = Tune.Steps[i] - '0';
            Vector2 spot = new(at.X + (i - (Tune.Steps.Length - 1) * 0.5f) * gap, under + 20f), way = Out(NoteWheel.Way(step)) * 7f;
            Color ink = i < Place ? Ink with { A = 0.35f } : i == Place ? Gold : Paint(step);
            DrawLine(spot - way, spot + way, ink, 2.5f, true);
            foreach (float side in new[] { 2.5f, -2.5f }) DrawLine(spot + way, spot + way + way.Rotated(side) * 0.7f, ink, 2.5f, true);
        }
    }

    private void Text(Vector2 at, string text, int size, Color color)
    {
        at.X -= _font.GetStringSize(text, HorizontalAlignment.Left, -1f, size).X * 0.5f;
        DrawStringOutline(_font, at, text, HorizontalAlignment.Left, -1f, size, 4, color == Colors.Black ? new Color(1f, 1f, 1f, 0.4f) : new Color(0f, 0f, 0f, 0.7f));
        DrawString(_font, at, text, HorizontalAlignment.Left, -1f, size, color);
    }
}

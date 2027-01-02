using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace FieldBook;

// One open spread: a list on the left page, what is picked from it on the right, and the buttons along the bottom. A page with something else
// to do overrides what it needs. Everything is drawn by hand and only when it changes, so an open book costs next to nothing.
public abstract partial class Leaf : Control
{
    public const float Top = Book.TabHigh, Left = 128f, Right = 1146f, LineWide = 800f, FirstRow = 188f, RowHigh = 56f;
    public const int Shown = 14;                // rows that fit on the page

    // What can be picked. Act is null for a heading
    public sealed record Row(string Text, string Note = "", bool Heading = false, bool Done = false, object Of = null);

    public abstract string Tab { get; }
    public virtual string Title => Tab;
    public virtual (string Button, string Does)[] Keys => [];
    public Reader Reader { get; internal set; }
    public Func<string, string> ButtonName { get; set; } = s => s;      // "accept", "back" and so on, as the host's pad or keys call them
    public IReadOnlyList<Row> Rows => _rows;
    public int At { get; private set; } = -1;
    public Row Picked => At >= 0 && At < _rows.Count ? _rows[At] : null;
    public event Action Moved;

    private List<Row> _rows = [];
    private int _from;

    protected Leaf()
    {
        Size = new(Book.Across, Book.Down + Book.TabHigh);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    // Put together again each time the page is opened
    protected virtual IEnumerable<Row> Fill() => [];
    protected virtual void Pick(Row row) { }
    protected virtual void Changed() { }
    protected virtual void DrawRight() { }
    public virtual void Closing() { }

    // True if the page used it. The book takes the rest: tabs, and back
    public virtual bool Hear(InputEvent e)
    {
        if (e.IsActionPressed("ui_down", true)) return Step(1);
        if (e.IsActionPressed("ui_up", true)) return Step(-1);
        if (e.IsActionPressed("ui_accept")) { if (Picked is { } row) Pick(row); return true; }
        if (e is InputEventMouseButton { Pressed: true } click)
        {
            if (click.ButtonIndex == MouseButton.WheelDown) return Step(1);
            if (click.ButtonIndex == MouseButton.WheelUp) return Step(-1);
            if (click.ButtonIndex == MouseButton.Left && RowAt(click.Position) is var i and >= 0)
            {
                if (At == i && click.DoubleClick) Pick(_rows[i]); else Go(i);
                return true;
            }
        }
        return false;
    }

    public virtual void Tick(float dt) { }      // while it lies open

    public void Refill()
    {
        object was = Picked?.Of ?? Picked?.Text;
        _rows = [];
        foreach (var row in Fill())
        {
            if (row.Heading && _rows.Count > 0) _rows.Add(new("", Heading: true));      // room above it
            _rows.Add(row);
        }
        At = _rows.FindIndex(r => !r.Heading && (r.Of ?? r.Text).Equals(was));
        if (At < 0) At = _rows.FindIndex(r => !r.Heading);
        Keep();
        Changed();
        QueueRedraw();
    }

    public bool Step(int by)
    {
        if (!_rows.Any(r => !r.Heading)) return true;
        int to = At;
        do to = Mathf.PosMod(to + by, _rows.Count); while (_rows[to].Heading);
        Go(to);
        return true;
    }

    public void Go(int row)
    {
        if (row == At) return;
        At = row;
        Keep();
        Changed();
        Moved?.Invoke();
        QueueRedraw();
    }

    // The picked row on the page, and its heading with it
    private void Keep()
    {
        int first = At > 0 && _rows[At - 1].Heading ? At - 1 : At;
        if (first < _from) _from = first;
        if (At >= _from + Shown) _from = At - Shown + 1;
        _from = Mathf.Clamp(_from, 0, Mathf.Max(0, _rows.Count - Shown));
    }

    private int RowAt(Vector2 at)
    {
        if (at.X < Left - 20f || at.X > Left + LineWide) return -1;
        int i = Mathf.FloorToInt((at.Y - Top - FirstRow + 42f) / RowHigh);
        return i >= 0 && i < Shown && i + _from < _rows.Count && !_rows[i + _from].Heading ? i + _from : -1;
    }

    public override void _Draw()
    {
        if (Title != "") Write(Ink.Title, Left, 92f, Title, 76, Ink.Dark);
        for (int i = 0; i < Shown && i + _from < _rows.Count; i++)
        {
            var row = _rows[i + _from];
            float y = FirstRow + i * RowHigh;
            if (i + _from == At) Wash(Left, y, LineWide - 60f);
            if (row.Heading) { Write(Ink.Note, Left, y, row.Text, 46, Ink.Faded); if (row.Note != "") Write(Ink.Note, Left, y, row.Note, 36, Ink.Faded, LineWide - 80f, HorizontalAlignment.Right); continue; }
            DrawRow(row, y);
        }
        // More of them above or below
        if (_from > 0) Write(Ink.Note, Left + LineWide - 150f, FirstRow - RowHigh + 6f, $"{_from} above", 34, Ink.Faded);
        if (_rows.Count > _from + Shown) Write(Ink.Note, Left + LineWide - 150f, FirstRow + Shown * RowHigh - 6f, $"{_rows.Count - _from - Shown} below", 34, Ink.Faded);
        DrawRight();
        DrawKeys();
    }

    // One line of the left page, its wash already under it
    protected virtual void DrawRow(Row row, float y)
    {
        Write(Ink.Plain, Left, y, row.Text, 40, row.Done ? Ink.Faded : Ink.Dark, LineWide - 80f);
        if (row.Note != "") Write(Ink.Plain, Left, y, row.Note, 36, Ink.Faded, LineWide - 80f, HorizontalAlignment.Right);
        if (row.Done) Stroke(new(Left - 6f, y - 12f), new(Left + 8f + Mathf.Min(LineWide - 80f, Ink.Plain.GetStringSize(row.Text, fontSize: 40).X), y - 16f), Ink.Faded, 3f);
    }

    protected void DrawKeys()
    {
        float x = Left;
        foreach (var (button, does) in Keys)
        {
            string name = ButtonName(button);
            float wide = Ink.Plain.GetStringSize(name, fontSize: 30).X;
            DrawStyleBox(new StyleBoxFlat { BgColor = Ink.Dark, CornerRadiusTopLeft = 15, CornerRadiusTopRight = 15, CornerRadiusBottomLeft = 15, CornerRadiusBottomRight = 15 }, new(x, Top + 1030f, wide + 26f, 38f));
            Write(Ink.Plain, x + 13f, 1059f, name, 30, Ink.Paper);
            Write(Ink.Plain, x + wide + 38f, 1059f, does, 32, Ink.Faded);
            x += wide + 38f + Ink.Plain.GetStringSize(does, fontSize: 32).X + 40f;
        }
    }

    // --- the pen. y counts from the top of the page

    protected void Write(Font font, float x, float y, string text, int size, Color color, float wide = -1f, HorizontalAlignment side = HorizontalAlignment.Left)
        => DrawString(font, new(x, Top + y), text, side, wide, size, color);

    // Lines broken to the width. Gives the height they took
    protected float Tell(float x, float y, string text, Font font, int size, Color color, float wide = LineWide)
    {
        DrawMultilineString(font, new(x, Top + y), text, HorizontalAlignment.Left, wide, size, -1, color);
        return font.GetMultilineStringSize(text, HorizontalAlignment.Left, wide, size).Y;
    }

    protected void Stroke(Vector2 from, Vector2 to, Color color, float width) => DrawLine(from + new Vector2(0f, Top), to + new Vector2(0f, Top), color, width, true);

    // A brush of lamp amber behind what is picked
    protected void Wash(float x, float y, float wide) => DrawColoredPolygon([new(x - 20f, Top + y - 40f), new(x + wide * 0.5f, Top + y - 44f), new(x + wide + 8f, Top + y - 38f), new(x + wide, Top + y + 13f), new(x + wide * 0.4f, Top + y + 16f), new(x - 14f, Top + y + 12f)], Ink.Amber with { A = 0.62f });

    // A box to tick
    protected void Tick(float x, float y, string text, bool done)
    {
        DrawPolyline([new(x, Top + y - 26f), new(x + 27f, Top + y - 28f), new(x + 28f, Top + y), new(x + 1f, Top + y + 1f), new(x, Top + y - 28f)], Ink.Dark, 3f, true);
        if (done) DrawPolyline([new(x + 5f, Top + y - 15f), new(x + 13f, Top + y - 4f), new(x + 36f, Top + y - 38f)], Ink.Rust, 4.5f, true);
        Write(Ink.Plain, x + 52f, y, text, 40, done ? Ink.Faded : Ink.Dark);
    }

    // A picture of the game drawn in pen. Keep it and change its Texture
    protected TextureRect Sketch(Rect2 on)
    {
        var ink = new ShaderMaterial { Shader = new Shader { Code = Ink.SketchShader } };
        ink.SetShaderParameter("ink", Ink.Dark);
        var sketch = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore, Material = ink };
        AddChild(sketch);
        (sketch.Position, sketch.Size) = (on.Position + new Vector2(0f, Top), on.Size);
        return sketch;
    }
}

// The names on the brass
internal partial class TabNames : Control
{
    public Reader Reader { get; init; }
    public int Over { get; set; } = -1;

    public override void _Draw()
    {
        for (int i = 0; i < Reader.Leaves.Count; i++)
        {
            var on = Reader.Book.TabRect(i);
            bool open = i == Reader.At;
            DrawRect(on, open ? new("dcb566") : i == Over ? new("a98848") : new Color("8a6d3a"));
            DrawString(Ink.Title, new(on.Position.X, 66f), Reader.Leaves[i].Tab, HorizontalAlignment.Center, on.Size.X, 54, open ? Ink.Dark : new Color("2b1f0e"));
        }
    }
}

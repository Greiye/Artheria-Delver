using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace FieldBook;

// A page of pictures in place of rows: three by three on each side, pasted in and named underneath
public abstract partial class Gallery : Leaf
{
    public sealed record Card(string Name, string Says = "", Texture2D Picture = null, Action Opens = null, string Empty = "");

    public const int Columns = 3, Lines = 3, OnSpread = Columns * Lines * 2;
    public const float CardWide = 248f, CardHigh = 150f, Gap = 28f, FirstLine = 150f, LineHigh = 282f;

    protected bool AsRows { get; set; }         // a page of rows for the while, as any other leaf

    private readonly List<TextureRect> _pictures = [];
    private List<Card> _cards = [];
    private ShaderMaterial _pen;

    protected abstract IEnumerable<Card> Cards();
    protected override IEnumerable<Row> Fill() => (_cards = [.. Cards()]).Select(c => new Row(c.Name, c.Says, Of: c.Name));
    protected override void Pick(Row row) { if (At >= 0 && At < _cards.Count) _cards[At].Opens?.Invoke(); }

    // Where card i is pasted, and how straight
    public static Rect2 Place(int i)
    {
        int on = i % OnSpread, side = on / (Columns * Lines), line = on % (Columns * Lines) / Columns, column = on % Columns;
        return new((side == 0 ? Left : Right) + column * (CardWide + Gap), FirstLine + line * LineHigh, CardWide, CardHigh);
    }
    private static float Tilt(int i) => Mathf.DegToRad(((i * 37 + 3) % 7 - 3) * 0.4f);

    protected override void Changed()
    {
        _pen ??= new ShaderMaterial { Shader = new Shader { Code = Ink.SketchShader } };
        _pen.SetShaderParameter("ink", Ink.Dark);
        while (_pictures.Count < _cards.Count)
        {
            var picture = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, MouseFilter = MouseFilterEnum.Ignore, Material = _pen };
            AddChild(picture);
            _pictures.Add(picture);
        }
        int spread = Mathf.Max(At, 0) / OnSpread;
        for (int i = 0; i < _pictures.Count; i++)
        {
            var card = !AsRows && i < _cards.Count ? _cards[i] : null;
            var on = Place(i);
            (_pictures[i].Visible, _pictures[i].Texture) = (card?.Picture != null && i / OnSpread == spread, card?.Picture);
            (_pictures[i].Position, _pictures[i].Size, _pictures[i].PivotOffset, _pictures[i].Rotation) = (on.Position + new Vector2(0f, Top), on.Size, on.Size * 0.5f, Tilt(i));
        }
    }

    public override bool Hear(InputEvent e)
    {
        if (AsRows) return base.Hear(e);
        if (e.IsActionPressed("ui_right", true)) return Move(1, 0);
        if (e.IsActionPressed("ui_left", true)) return Move(-1, 0);
        if (e.IsActionPressed("ui_down", true)) return Move(0, 1);
        if (e.IsActionPressed("ui_up", true)) return Move(0, -1);
        if (e.IsActionPressed("ui_accept")) { if (Picked is { } row) Pick(row); return true; }
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click && CardAt(click.Position) is var i and >= 0)
        {
            if (At == i) Pick(Rows[i]); else Go(i);
            return true;
        }
        return false;
    }

    // Across both sides as one sheet of six by three
    public bool Move(int right, int down)
    {
        if (At < 0) return true;
        int spread = At / OnSpread, on = At % OnSpread, each = Columns * Lines;
        int column = on / each * Columns + on % Columns + right, line = Mathf.Clamp(on % each / Columns + down, 0, Lines - 1);
        if (column >= Columns * 2 && (spread + 1) * OnSpread < Rows.Count) (spread, column) = (spread + 1, 0);
        else if (column < 0 && spread > 0) (spread, column) = (spread - 1, Columns * 2 - 1);
        column = Mathf.Clamp(column, 0, Columns * 2 - 1);
        int to;
        do to = spread * OnSpread + column / Columns * each + line * Columns + column % Columns; while (to >= Rows.Count && --column >= 0);
        if (to < Rows.Count) Go(to);
        return true;
    }

    private int CardAt(Vector2 at)
    {
        int spread = Mathf.Max(At, 0) / OnSpread;
        for (int i = spread * OnSpread; i < Mathf.Min(Rows.Count, (spread + 1) * OnSpread); i++)
        {
            var on = Place(i);
            if (new Rect2(on.Position + new Vector2(0f, Top), on.Size + new Vector2(0f, 56f)).HasPoint(at)) return i;
        }
        return -1;
    }

    public override void _Draw()
    {
        if (AsRows) { base._Draw(); return; }
        if (Title != "") Write(Ink.Title, Left, 92f, Title, 76, Ink.Dark);
        if (Picked is { Note: not "" } said) Tell(Right, 88f, said.Note, Ink.Note, 38, Ink.Faded, LineWide - 40f);
        int spread = Mathf.Max(At, 0) / OnSpread;
        for (int i = spread * OnSpread; i < Mathf.Min(Rows.Count, (spread + 1) * OnSpread); i++)
        {
            var card = _cards[i];
            var on = Place(i);
            bool picked = i == At;
            float w = on.Size.X * 0.5f, h = on.Size.Y * 0.5f;
            DrawSetTransform(on.GetCenter() + new Vector2(0f, Top), Tilt(i));
            // Pasted in: a lighter slip of paper, and a line of ink around the drawing
            DrawRect(new(-w - 9f, -h - 9f, on.Size.X + 18f, on.Size.Y + 18f), new Color("ead7ab") with { A = 0.55f });
            DrawPolyline([new(-w - 3f, -h - 2f), new(w + 2f, -h - 3f), new(w + 3f, h + 2f), new(-w - 2f, h + 3f), new(-w - 3f, -h - 3f)], picked ? Ink.Rust : Ink.Dark, picked ? 6f : 2.5f, true);
            if (card.Picture == null) DrawString(Ink.Note, new(-w, 12f), card.Empty, HorizontalAlignment.Center, on.Size.X, 38, Ink.Faded);
            float y = h + 48f;
            if (picked) DrawColoredPolygon([new(-w - 6f, y - 36f), new(0f, y - 40f), new(w + 8f, y - 34f), new(w + 2f, y + 12f), new(-20f, y + 15f), new(-w - 2f, y + 11f)], Ink.Amber with { A = 0.62f });
            DrawString(Ink.Plain, new(-w - 10f, y), card.Name, HorizontalAlignment.Center, on.Size.X + 20f, 36, Ink.Dark);
        }
        DrawSetTransform(Vector2.Zero);
        int spreads = (Rows.Count + OnSpread - 1) / OnSpread;
        if (spreads > 1) Write(Ink.Note, Right + LineWide - 160f, 1059f, $"{spread + 1} of {spreads}", 34, Ink.Faded);
        DrawKeys();
    }
}

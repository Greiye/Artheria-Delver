using System;
using System.Collections.Generic;
using Godot;

namespace PaperJournal;

// A sheet of paper and a stick of charcoal. Holds how dark every point is and nothing else: what is drawn on it means nothing to the game.
public sealed class SketchPage
{
    public const int Wide = 1024, High = 720;
    public const int MostUndo = 20;

    public ImageTexture Picture { get; }                // the ink, white on black: put it on paper with a shader or a colour
    public bool Changed { get; private set; }           // since it was last saved
    public bool Empty => Array.TrueForAll(_ink, b => b == 0);
    public int CanUndo => _undo.Count;

    private byte[] _ink = new byte[Wide * High];
    private byte[] _before;                             // as it was when the stroke began
    private readonly LinkedList<byte[]> _undo = new();
    private bool _stale;
    private static readonly byte[] Grain = MakeGrain();

    public SketchPage(byte[] png = null)
    {
        if (png != null)
        {
            var was = new Image();
            if (was.LoadPngFromBuffer(png) == Error.Ok)
            {
                was.Convert(Image.Format.L8);
                if (was.GetWidth() == Wide && was.GetHeight() == High) _ink = was.GetData();
            }
        }
        Picture = ImageTexture.CreateFromImage(Image.CreateFromData(Wide, High, false, Image.Format.L8, _ink));
    }

    // The tooth of the paper: charcoal takes on the high points first
    private static byte[] MakeGrain()
    {
        var dice = new Random(3);
        var rough = new float[128 * 128];
        for (int i = 0; i < rough.Length; i++) rough[i] = (float)dice.NextDouble();
        var grain = new byte[128 * 128];
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
            grain[y * 128 + x] = (byte)(255f * (rough[y * 128 + x] * 0.55f + (rough[y * 128 + (x + 1) % 128] + rough[(y + 1) % 128 * 128 + x]) * 0.225f));
        return grain;
    }

    public void Begin() => _before = (byte[])_ink.Clone();

    // One piece of a stroke, in points of the page. press 0..1
    public void Line(Vector2 from, Vector2 to, float width, float press, bool erase)
    {
        if (_before == null) Begin();
        float far = from.DistanceTo(to), step = Mathf.Max(1f, width * 0.2f);
        int count = Mathf.Max(1, Mathf.CeilToInt(far / step));
        for (int i = 1; i <= count; i++) Stamp(from.Lerp(to, i / (float)count), width * 0.5f, press, erase);
        (_stale, Changed) = (true, true);
    }

    private void Stamp(Vector2 at, float radius, float press, bool erase)
    {
        int x0 = Math.Max(0, (int)(at.X - radius - 1f)), x1 = Math.Min(Wide - 1, (int)(at.X + radius + 1f));
        int y0 = Math.Max(0, (int)(at.Y - radius - 1f)), y1 = Math.Min(High - 1, (int)(at.Y + radius + 1f));
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        {
            float edge = Mathf.Clamp(radius + 0.5f - at.DistanceTo(new(x, y)), 0f, 1f);
            if (edge <= 0f) continue;
            ref byte ink = ref _ink[y * Wide + x];
            if (erase) { ink = (byte)(ink * (1f - edge * 0.6f)); continue; }
            float tooth = Mathf.Clamp((press * 1.25f - Grain[(y & 127) * 128 + (x & 127)] / 255f) * 3f, 0.05f, 1f);
            float most = 255f * tooth * edge;
            if (ink < most) ink = (byte)Mathf.Lerp(ink, most, 0.6f);
        }
    }

    public void End()
    {
        if (_before == null) return;
        if (!_before.AsSpan().SequenceEqual(_ink))
        {
            _undo.AddLast(_before);
            if (_undo.Count > MostUndo) _undo.RemoveFirst();
        }
        _before = null;
    }

    public bool Undo()
    {
        End();
        if (_undo.Last == null) return false;
        _ink = _undo.Last.Value;
        _undo.RemoveLast();
        (_stale, Changed) = (true, true);
        return true;
    }

    // To the screen, once a frame at most
    public void Show()
    {
        if (!_stale) return;
        _stale = false;
        Picture.Update(Image.CreateFromData(Wide, High, false, Image.Format.L8, _ink));
    }

    public byte[] Save() { Changed = false; return Image.CreateFromData(Wide, High, false, Image.Format.L8, _ink).SavePngToBuffer(); }
    public byte InkAt(int x, int y) => _ink[y * Wide + x];
}

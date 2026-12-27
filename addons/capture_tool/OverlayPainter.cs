using System;
using Godot;

namespace CaptureTool;

// Draws the input overlay straight onto exported frames (never on screen):
// button squares + stick dots, bottom-left, with a timestamp. CPU pixels,
// tiny 3x5 font — no extra viewport, no perf hit worth measuring.
public static class OverlayPainter
{
    private static readonly Color Bg = new(0, 0, 0, 0.55f);
    private static readonly Color On = new(0.2f, 1f, 0.4f);
    private static readonly Color Off = new(0.35f, 0.35f, 0.35f);
    private static readonly Color Ink = Colors.White;

    public static void Paint(Image img, InputSnapshot s)
    {
        int w = img.GetWidth(), h = img.GetHeight();
        int scale = Math.Max(1, h / 360);
        int boxW = 150 * scale, boxH = 64 * scale, x0 = 8 * scale, y0 = h - boxH - 8 * scale;
        if (boxW > w || boxH > h) return;
        Rect(img, x0, y0, boxW, boxH, Bg, blend: true);

        // Timestamp m:ss.t
        string t = $"{(int)s.Seconds / 60}:{(int)s.Seconds % 60:00}.{(int)(s.Seconds * 10) % 10}";
        Text(img, t, x0 + 4 * scale, y0 + 3 * scale, scale, Ink);

        // Buttons: 8 squares in a row, label under each
        for (int i = 0; i < 8; i++)
        {
            int bx = x0 + (4 + i * 18) * scale, by = y0 + 14 * scale, bs = 13 * scale;
            Rect(img, bx, by, bs, bs, s.Buttons != null && i < s.Buttons.Length && s.Buttons[i] ? On : Off);
            Text(img, InputSnapshot.Labels[i], bx, by + bs + 2 * scale, scale, Ink);
        }

        // Sticks: two circles (squares) with a dot at deflection
        Stick(img, x0 + 18 * scale, y0 + 44 * scale, 9 * scale, s.LeftX, s.LeftY);
        Stick(img, x0 + 52 * scale, y0 + 44 * scale, 9 * scale, s.RightX, s.RightY);
        Text(img, "L", x0 + 4 * scale, y0 + 42 * scale, scale, Ink);
        Text(img, "R", x0 + 38 * scale, y0 + 42 * scale, scale, Ink);
    }

    private static void Stick(Image img, int cx, int cy, int r, float ax, float ay)
    {
        Rect(img, cx - r, cy - r, r * 2, r * 2, Off);
        int dx = (int)(Math.Clamp(ax, -1, 1) * (r - 2)), dy = (int)(Math.Clamp(ay, -1, 1) * (r - 2));
        Rect(img, cx + dx - 2, cy + dy - 2, 5, 5, On);
    }

    private static void Rect(Image img, int x, int y, int w, int h, Color c, bool blend = false)
    {
        for (int j = Math.Max(0, y); j < Math.Min(img.GetHeight(), y + h); j++)
            for (int i = Math.Max(0, x); i < Math.Min(img.GetWidth(), x + w); i++)
                img.SetPixel(i, j, blend ? img.GetPixel(i, j).Lerp(c, c.A) : c);
    }

    // 3x5 font, rows top->bottom, bits left->right. Only glyphs the overlay uses.
    private static readonly System.Collections.Generic.Dictionary<char, string[]> Font = new()
    {
        ['0'] = new[] { "111", "101", "101", "101", "111" }, ['1'] = new[] { "010", "110", "010", "010", "111" },
        ['2'] = new[] { "111", "001", "111", "100", "111" }, ['3'] = new[] { "111", "001", "111", "001", "111" },
        ['4'] = new[] { "101", "101", "111", "001", "001" }, ['5'] = new[] { "111", "100", "111", "001", "111" },
        ['6'] = new[] { "111", "100", "111", "101", "111" }, ['7'] = new[] { "111", "001", "010", "010", "010" },
        ['8'] = new[] { "111", "101", "111", "101", "111" }, ['9'] = new[] { "111", "101", "111", "001", "111" },
        [':'] = new[] { "000", "010", "000", "010", "000" }, ['.'] = new[] { "000", "000", "000", "000", "010" },
        ['A'] = new[] { "010", "101", "111", "101", "101" }, ['B'] = new[] { "110", "101", "110", "101", "110" },
        ['X'] = new[] { "101", "101", "010", "101", "101" }, ['Y'] = new[] { "101", "101", "010", "010", "010" },
        ['L'] = new[] { "100", "100", "100", "100", "111" }, ['R'] = new[] { "110", "101", "110", "101", "101" },
        ['T'] = new[] { "111", "010", "010", "010", "010" }, [' '] = new[] { "000", "000", "000", "000", "000" },
    };

    private static void Text(Image img, string text, int x, int y, int scale, Color c)
    {
        foreach (char ch in text)
        {
            if (Font.TryGetValue(ch, out var rows))
                for (int r = 0; r < 5; r++)
                    for (int col = 0; col < 3; col++)
                        if (rows[r][col] == '1')
                            Rect(img, x + col * scale, y + r * scale, scale, scale, c);
            x += 4 * scale;
        }
    }
}

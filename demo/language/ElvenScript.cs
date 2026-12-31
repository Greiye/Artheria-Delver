using System;
using System.Collections.Generic;
using Godot;

// How elven is written: a vine from top to bottom, a joint for every syllable. The consonant grows out on its right, the vowel on its left, and it ends
// in a curl. All of it is lines and leaves worked out from the sound, so every word of Elven.cs can be drawn. In a box of 0 to 1.
public static class ElvenScript
{
    private static readonly Dictionary<GlyphWord, (Vector2[] Points, bool Leaf)[]> _drawn = new();

    public static (Vector2[] Points, bool Leaf)[] Of(GlyphWord word)
    {
        if (_drawn.TryGetValue(word, out var drawn)) return drawn;
        var all = new List<(Vector2[], bool)>();
        var stem = new Vector2[25];
        for (int i = 0; i < stem.Length; i++) stem[i] = Stem(i / 24f * 0.88f);
        all.Add((stem, false));
        all.Add((Curve(new(0.5f, 0.88f), new(0.5f, 1.02f), new(0.72f, 1.02f), new(0.68f, 0.9f)), false));
        int n = word.Syllables.Length;
        float high = 0.84f / n, size = Mathf.Min(high, 0.4f);
        for (int i = 0; i < n; i++)
        {
            var joint = Stem(0.04f + high * (i + 0.5f));
            foreach (var (points, leaf) in Consonant(word.Syllables[i].Consonant)) all.Add((Place(points, joint, size, 1f), leaf));
            foreach (var (points, leaf) in Vowel(word.Syllables[i].Vowel)) all.Add((Place(points, joint, size, -1f), leaf));
        }
        return _drawn[word] = [.. all];
    }

    private static Vector2 Stem(float y) => new(0.5f + 0.035f * Mathf.Sin(y * Mathf.Tau * 1.15f), y);
    private static Vector2[] Place(Vector2[] points, Vector2 joint, float size, float side) => Array.ConvertAll(points, p => joint + new Vector2(p.X * side, p.Y) * size);

    private static Vector2[] Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        var points = new Vector2[13];
        for (int i = 0; i < points.Length; i++) points[i] = a.BezierInterpolate(b, c, d, i / 12f);
        return points;
    }

    private static Vector2[] Ring(Vector2 at, float radius)
    {
        var points = new Vector2[21];                      // closed: the last point is the first
        for (int i = 0; i < points.Length; i++) points[i] = at + Vector2.FromAngle(i / 20f * Mathf.Tau) * radius;
        return points;
    }

    private static Vector2[] LeafAt(Vector2 from, Vector2 tip, float fat = 0.3f)
    {
        Vector2 way = tip - from, side = way.Orthogonal() * fat;
        return [.. Curve(from, from + way * 0.3f + side, from + way * 0.7f + side, tip), .. Curve(tip, from + way * 0.7f - side, from + way * 0.3f - side, from)[1..^1]];
    }

    // From the joint out to the right, y down
    private static (Vector2[], bool)[] Consonant(string c) => c switch
    {
        "" => [],
        "s" => [(Curve(new(0, 0.3f), new(0.9f, 0.4f), new(0.95f, -0.45f), new(0.4f, -0.2f)), false)],
        "v" => [(Curve(new(0, -0.3f), new(0.9f, -0.4f), new(0.95f, 0.45f), new(0.4f, 0.2f)), false)],
        "n" => [(LeafAt(new(0, 0.15f), new(0.85f, -0.3f)), true)],
        "m" => [(LeafAt(new(0, 0.05f), new(0.75f, -0.4f), 0.24f), true), (LeafAt(new(0, 0.05f), new(0.8f, 0.3f), 0.24f), true)],
        "r" => [(Curve(new(0, 0.3f), new(0.3f, 0.2f), new(0.6f, 0f), new(0.8f, -0.4f)), false)],
        "l" => [(Curve(new(0, 0.1f), new(0.15f, 0.1f), new(0.25f, 0.05f), new(0.36f, 0f)), false), (Ring(new(0.6f, 0f), 0.24f), false)],
        "y" => [(Curve(new(0, 0f), new(0.2f, 0f), new(0.3f, 0f), new(0.42f, 0f)), false), (Curve(new(0.42f, 0f), new(0.55f, 0f), new(0.8f, -0.1f), new(0.8f, -0.4f)), false), (Curve(new(0.42f, 0f), new(0.55f, 0f), new(0.8f, 0.1f), new(0.8f, 0.4f)), false)],
        "h" => [(Curve(new(0, 0f), new(0.3f, -0.12f), new(0.5f, 0.12f), new(0.8f, 0f)), false), (Curve(new(0.8f, -0.32f), new(0.88f, -0.1f), new(0.88f, 0.1f), new(0.8f, 0.32f)), false)],
        "t" => [(Curve(new(0, -0.02f), new(0.3f, -0.05f), new(0.6f, -0.15f), new(0.8f, -0.36f)), false), (Curve(new(0, 0.3f), new(0.3f, 0.27f), new(0.6f, 0.17f), new(0.8f, -0.04f)), false)],
        "d" => [(Curve(new(0, -0.3f), new(0.4f, -0.25f), new(0.6f, 0f), new(0.6f, 0.12f)), false), (Ring(new(0.6f, 0.27f), 0.12f), true)],
        "k" => [(Curve(new(0, 0f), new(0.3f, -0.05f), new(0.6f, -0.2f), new(0.72f, -0.4f)), false), (Curve(new(0.3f, -0.07f), new(0.5f, 0.05f), new(0.65f, 0.2f), new(0.8f, 0.38f)), false)],
        "sh" => [(Curve(new(0, -0.22f), new(0.4f, -0.6f), new(0.45f, 0.15f), new(0.85f, -0.25f)), false), (Curve(new(0, 0.22f), new(0.4f, -0.16f), new(0.45f, 0.59f), new(0.85f, 0.19f)), false)],
        _ => throw new ArgumentException($"No letter for {c}"),
    };

    // The same way out, turned over to the left
    private static (Vector2[], bool)[] Vowel(char v) => v switch
    {
        'a' => [(LeafAt(new(0, 0.1f), new(0.62f, -0.2f), 0.26f), true)],
        'e' => [(Ring(new(0.32f, -0.14f), 0.085f), true), (Ring(new(0.32f, 0.16f), 0.085f), true)],
        'i' => [(Ring(new(0.34f, 0f), 0.1f), true)],
        'o' => [(Ring(new(0.42f, 0f), 0.2f), false)],
        _ => [(Curve(new(0, -0.05f), new(0.5f, -0.2f), new(0.66f, 0.1f), new(0.46f, 0.34f)), false)],
    };

    public static void Draw(CanvasItem on, Rect2 box, GlyphWord word, Color ink, float wide) => Draw(on, box, Tongues.Elven, word, ink, wide);

    // Any language's
    public static void Draw(CanvasItem on, Rect2 box, Tongue tongue, GlyphWord word, Color ink, float wide)
    {
        if (tongue.Real != null)
        {
            var font = ThemeDB.FallbackFont;
            string text = tongue.Said(word);
            int size = Mathf.Max(8, (int)(box.Size.Y * 0.5f * Mathf.Min(1f, box.Size.X * 0.94f / font.GetStringSize(text, fontSize: (int)(box.Size.Y * 0.5f)).X)));
            on.DrawString(font, box.Position + new Vector2(0f, box.Size.Y / 2f + size * 0.35f), text, HorizontalAlignment.Center, box.Size.X, size, ink);
            return;
        }
        foreach (var (points, leaf) in tongue.Draw(word))
        {
            var at = Array.ConvertAll(points, p => box.Position + p * box.Size);
            if (leaf) on.DrawColoredPolygon(at[0].IsEqualApprox(at[^1]) ? at[..^1] : at, ink);
            on.DrawPolyline(leaf ? [.. at, at[0]] : at, ink, leaf ? wide * 0.5f : wide, true);
        }
    }

    // Lines of words, as they stand on a stone. The letters keep their shape and stay in the middle
    public static void DrawLines(CanvasItem on, Rect2 box, IReadOnlyList<string[]> lines, Color ink, Tongue tongue = null)
    {
        int most = 0;
        foreach (var line in lines) most = Math.Max(most, line.Length);
        float high = box.Size.Y / lines.Count, side = Mathf.Min(high * 0.86f, box.Size.X / most);
        for (int i = 0; i < lines.Count; i++)
            for (int k = 0; k < lines[i].Length; k++)
            {
                float x = box.GetCenter().X + (k - lines[i].Length / 2f) * side;
                Draw(on, new Rect2(x, box.Position.Y + i * high + (high - side) / 2f, side, side), tongue ?? Tongues.Elven, (tongue ?? Tongues.Elven).Word(lines[i][k]), ink, Mathf.Max(1.5f, side * 0.06f));
            }
    }
}

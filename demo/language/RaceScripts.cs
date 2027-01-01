using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// How the other peoples write. Each word is drawn from its sounds, like elven is (ElvenScript): what a sound looks like hangs on its place in the
// language's list of sounds, so every one has a shape of its own. In a box of 0 to 1, worked out here in one of 100.
public static class RaceScripts
{
    private sealed class Sheet
    {
        public readonly List<(Vector2[], bool)> All = new();
        public void Line(params Vector2[] points) => All.Add((points, false));
        public void Fill(params Vector2[] points) => All.Add((points, true));
        public void Dot(Vector2 at, float r) => Fill(Oval(at, r, r));
        public void Ring(Vector2 at, float r) => Line([.. Oval(at, r, r), at + new Vector2(r, 0f)]);
        // A cut: broad where the chisel went in
        public void Wedge(float ax, float ay, float bx, float by, float w)
        {
            Vector2 a = new(ax, ay), b = new(bx, by), side = (b - a).Normalized().Orthogonal() * w;
            Fill(a + side, a - side, b);
        }
        public (Vector2[], bool)[] Done => [.. All.Select(s => (Array.ConvertAll(s.Item1, p => p / 100f), s.Item2))];
    }

    private static Vector2[] Oval(Vector2 at, float rx, float ry) => [.. Enumerable.Range(0, 18).Select(i => at + new Vector2(Mathf.Cos(i * Mathf.Tau / 18f) * rx, Mathf.Sin(i * Mathf.Tau / 18f) * ry))];
    private static Vector2 Round(Vector2 at, float r, float angle) => at + Vector2.FromAngle(angle) * r;

    // Orcish: a heavy bar, and an upright cut under it for every syllable. What is struck into its upper half is the consonant, into its lower half the vowel
    public static (Vector2[], bool)[] Orcish(Tongue tongue, GlyphWord word)
    {
        var on = new Sheet();
        on.Fill(new(4f, 6f), new(96f, 10f), new(92f, 19f), new(7f, 16f));
        float wide = 84f / word.Syllables.Length;
        for (int i = 0; i < word.Syllables.Length; i++)
        {
            var (consonant, vowel) = word.Syllables[i];
            float x = 8f + wide * (i + 0.5f), r = Mathf.Min(wide * 0.42f, 17f);
            int cuts = tongue.Sound(consonant) + 1;
            on.Wedge(x, 16f, x, 96f, Mathf.Min(6f, r * 0.45f));
            if ((cuts & 1) != 0) on.Wedge(x + r, 27f, x + 1f, 44f, 4.4f);
            if ((cuts & 2) != 0) on.Wedge(x - r, 27f, x - 1f, 44f, 4.4f);
            if ((cuts & 4) != 0) on.Wedge(x - r, 52f, x + r, 47f, 4f);
            if ((cuts & 8) != 0) on.Wedge(x - r, 60f, x + r, 60f, 3.4f);
            switch (vowel)
            {
                case 'a': on.Wedge(x - r, 80f, x + r, 80f, 5f); break;
                case 'e': on.Wedge(x - r, 88f, x + r, 72f, 5f); break;
                case 'i': on.Wedge(x - r, 74f, x + r, 74f, 3.6f); on.Wedge(x - r, 86f, x + r, 86f, 3.6f); break;
                case 'o': on.Wedge(x - r, 92f, x, 73f, 4.2f); on.Wedge(x + r, 92f, x, 73f, 4.2f); break;
                case 'u': on.Wedge(x - r, 71f, x, 90f, 4.2f); on.Wedge(x + r, 71f, x, 90f, 4.2f); break;
            }
        }
        return on.Done;
    }

    // Infernling: an alchemy circle with a figure in it that has a corner for every syllable. Consonants stand on the corners outside, vowels in them
    public static (Vector2[], bool)[] Infernling(Tongue tongue, GlyphWord word)
    {
        var on = new Sheet();
        Vector2 middle = new(50f, 50f);
        int n = word.Syllables.Length, corners = Math.Max(n, 3);
        const float Radius = 29f;
        on.Ring(middle, Radius);
        float Angle(int i) => -Mathf.Pi / 2f + i * Mathf.Tau / corners;
        on.Line([.. Enumerable.Range(0, corners + 1).Select(i => Round(middle, Radius, Angle(i)))]);
        for (int i = 0; i < n; i++)
        {
            var (consonant, vowel) = word.Syllables[i];
            float a = Angle(i);
            Vector2 way = Vector2.FromAngle(a), side = way.Orthogonal();
            Vector2 T(float x, float y) => middle + way * (Radius + y) + side * x;
            int k = tongue.Sound(consonant);
            if (k >= 0)
            {
                switch (k % 5)
                {
                    case 0: on.Line(T(0, 0), T(0, 8)); on.Line(T(-8, 17), T(0, 8), T(8, 17)); break;
                    case 1: on.Line(T(-8, 1), T(0, 17), T(8, 1)); break;
                    case 2: on.Line(T(0, 0), T(-7, 8.5f), T(0, 17), T(7, 8.5f), T(0, 0)); break;
                    case 3: on.Line(T(-7, 0), T(-7, 16), T(7, 6), T(7, 17)); break;
                    default: on.Line(T(0, 0), T(0, 18)); on.Line(T(-8, 12), T(8, 12)); break;
                }
                if (k / 5 == 1) on.Line(T(-9, 5), T(9, 5));
                if (k / 5 == 2) { on.Dot(T(-11, 9), 2.6f); on.Dot(T(11, 9), 2.6f); }
            }
            Vector2 V(float r, float by = 0f) => Round(middle, r, a + by);
            switch (vowel)
            {
                case 'a': on.Dot(V(11f), 3.6f); break;
                case 'e': on.Line(V(7f, 0.9f), V(17f), V(7f, -0.9f)); break;
                case 'i': on.Line(V(5f), V(17f)); break;
                case 'o': on.Ring(V(11f), 4f); break;
                case 'u': on.Line(V(15f, 0.5f), V(6f), V(15f, -0.5f)); break;
            }
        }
        return on.Done;
    }

    // Halfling: one line of the pen with a loop for every syllable, up or down like a tune, and the vowel on its other side
    public static (Vector2[], bool)[] Halfling(Tongue tongue, GlyphWord word)
    {
        var on = new Sheet();
        int n = word.Syllables.Length;
        float wide = 90f / n;
        var pen = new List<Vector2> { new(5f, 50f) };
        void Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d) { for (int i = 1; i <= 10; i++) pen.Add(a.BezierInterpolate(b, c, d, i / 10f)); }
        for (int i = 0; i < n; i++)
        {
            var (consonant, vowel) = word.Syllables[i];
            int k = tongue.Sound(consonant);
            float x = 5f + wide * i, middle = x + wide / 2f, up = k % 2 == 0 ? -1f : 1f, tall = k < 0 ? 0f : up * (k / 2 % 3) switch { 0 => 42f, 1 => 32f, _ => 22f };
            float fat = Mathf.Min(wide * 0.48f, 16f) * ((k / 2 % 3) switch { 0 => 0.7f, 1 => 0.95f, _ => 1f });
            if (k < 0) pen.Add(new(x + wide, 50f));
            else
            {
                Curve(new(x, 50f), new(middle + fat * 0.9f, 50f), new(middle + fat, 50f + tall * 0.35f), new(middle + fat, 50f + tall * 0.6f));
                Curve(new(middle + fat, 50f + tall * 0.6f), new(middle + fat, 50f + tall * 1.13f), new(middle - fat, 50f + tall * 1.13f), new(middle - fat, 50f + tall * 0.6f));
                Curve(new(middle - fat, 50f + tall * 0.6f), new(middle - fat, 50f + tall * 0.35f), new(middle - fat * 0.9f, 50f), new(x + wide, 50f));
                if (k / 6 == 1) on.Dot(new(middle, 50f + tall * 0.62f), 3.4f);
                if (k / 6 == 2) on.Line(new(middle - fat, 50f + tall * 0.62f), new(middle + fat, 50f + tall * 0.62f));
            }
            Vector2 at = new(middle, 50f - (k < 0 ? 1f : up) * 14f);
            switch (vowel)
            {
                case 'a': on.Dot(at, 4.2f); break;
                case 'e': on.Dot(at - new Vector2(5f, 0f), 3f); on.Dot(at + new Vector2(5f, 0f), 3f); break;
                case 'i': on.Line(at - new Vector2(0f, 5.5f), at + new Vector2(0f, 5.5f)); break;
                case 'o': on.Ring(at, 4.8f); break;
                case 'u': on.Line(at + new Vector2(-7f, -3f), at + new Vector2(-3.5f, 3f), at + new Vector2(3.5f, 3f), at + new Vector2(7f, -3f)); break;
            }
        }
        on.Line([.. pen]);
        return on.Done;
    }

    // Beastmen: for every syllable the marks of a claw, and under them a paw. Its toes are the vowel
    private static readonly float[][][] Claws =
    [
        [[-16, -34, -22, 30], [2, -36, -4, 32], [20, -34, 14, 30]], [[-22, -30, 20, 28], [22, -30, -20, 28]], [[-10, -34, -16, 30], [12, -34, 6, 30]],
        [[-24, -20, 24, -28], [-26, 0, 26, -8], [-22, 20, 22, 12]], [[-26, -32, -30, 24], [-10, -36, -14, 30], [6, -36, 2, 30], [22, -32, 18, 24]],
    ];
    public static (Vector2[], bool)[] Beastmen(Tongue tongue, GlyphWord word)
    {
        var on = new Sheet();
        int n = word.Syllables.Length;
        float wide = 96f / n, size = Mathf.Min(0.88f, wide / 58f);
        for (int i = 0; i < n; i++)
        {
            var (consonant, vowel) = word.Syllables[i];
            Vector2 at = new(2f + wide * (i + 0.5f), 34f);
            int k = tongue.Sound(consonant);
            if (k >= 0)
            {
                foreach (var c in Claws[k % 5]) Claw(on, at + new Vector2(c[0], c[1]) * size, at + new Vector2(c[2], c[3]) * size, 5f * size, 4.6f * size + 0.5f);
                if (k / 5 == 1) Claw(on, at + new Vector2(-24f, 33f) * size, at + new Vector2(26f, 31f) * size, 2f * size, 3.4f * size + 0.5f);    // dragged off to the side
                if (k / 5 == 2) on.Dot(at + new Vector2(0f, -3f) * size, 8f * size);
            }
            int toes = vowel switch { 'a' => 4, 'e' => 3, 'i' => 2, 'o' => 1, 'u' => 0, _ => -1 };
            if (toes < 0) continue;
            float r = 11f * size + 0.6f;
            Vector2 paw = new(at.X, k < 0 ? 56f : 83f);
            on.Fill(Oval(paw + new Vector2(0f, r * 0.5f), r * 1.15f, r * 0.9f));
            for (int t = 0; t < toes; t++) on.Dot(Round(paw + new Vector2(0f, r * 0.45f), r * 1.75f, -Mathf.Pi / 2f + (t - (toes - 1) / 2f) * 0.62f), r * 0.4f);
        }
        return on.Done;
    }

    private static void Claw(Sheet on, Vector2 a, Vector2 b, float bend, float w)
    {
        Vector2 way = b - a, side = way.Normalized().Orthogonal();
        var (left, right) = (new List<Vector2>(), new List<Vector2>());
        for (int i = 1; i < 10; i++)
        {
            float t = i / 10f, fat = w * Mathf.Pow(Mathf.Sin(Mathf.Pi * Mathf.Pow(t, 0.6f)), 0.8f);
            Vector2 p = a + way * t + side * Mathf.Sin(t * Mathf.Pi) * bend;
            left.Add(p + side * fat);
            right.Insert(0, p - side * fat);
        }
        on.Fill([a, .. left, b, .. right]);
    }

    // Giant: a knot with six ends, for their six fingers. The first vowel is how it is tied, the second what is in its middle, and between the ends
    // stand the consonants, each in two of the six gaps
    public static (Vector2[], bool)[] Giant(Tongue tongue, GlyphWord word)
    {
        var on = new Sheet();
        Vector2 middle = new(50f, 50f);
        var vowels = word.Syllables.Where(s => s.Vowel != ' ').Select(s => s.Vowel).ToArray();
        var (cords, deep) = vowels[0] switch { 'a' => (2, 0.3f), 'e' => (1, 0.24f), 'i' => (1, 0.44f), 'o' => (3, 0.42f), _ => (2, 0.5f) };
        Knot(on, middle, cords, deep);
        Vector2 c = middle;
        switch (vowels.Skip(1).FirstOrDefault(v => v != vowels[0], vowels[0]))
        {
            case 'a': on.Dot(c, 4.5f); break;
            case 'e': on.Dot(c - new Vector2(5f, 0f), 3f); on.Dot(c + new Vector2(5f, 0f), 3f); break;
            case 'i': on.Line(c - new Vector2(0f, 6f), c + new Vector2(0f, 6f)); break;
            case 'o': on.Ring(c, 5f); break;
            case 'u': on.Line(c - new Vector2(6f, 0f), c + new Vector2(6f, 0f)); on.Line(c - new Vector2(0f, 6f), c + new Vector2(0f, 6f)); break;
        }
        int gap = 0;
        foreach (var (consonant, _) in word.Syllables)
        {
            int k = tongue.Sound(consonant) + 1;
            if (k == 0) continue;                                   // a long vowel
            foreach (int mark in new[] { k / 4, k % 4 })
            {
                float a = -Mathf.Pi / 2f + (gap++ + 0.5f) * Mathf.Tau / 6f;
                Vector2 at = Round(middle, 43f, a), way = Vector2.FromAngle(a);
                if (mark == 1) on.Dot(at, 3.6f);
                if (mark == 2) on.Line(at - way * 5f, at + way * 5f);
                if (mark == 3) on.Line(at - way.Orthogonal() * 5.5f, at + way.Orthogonal() * 5.5f);
            }
        }
        // The vowels after the second, as dots at the foot
        for (int i = 0; i < vowels.Length - 2 && i < 3; i++) on.Dot(new(44f + i * 6f, 97f), "aeiou".IndexOf(vowels[i + 2]) * 0.4f + 1f);
        return on.Done;
    }

    // Catfolk: an eye for every syllable. How it is open is the vowel, and which whiskers stand by it the consonant
    public static (Vector2[], bool)[] Catfolk(Tongue tongue, GlyphWord word)
    {
        var on = new Sheet();
        int n = word.Syllables.Length;
        float wide = 96f / n, r = Mathf.Min(wide * 0.36f, 24f);
        for (int i = 0; i < n; i++)
        {
            var (consonant, vowel) = word.Syllables[i];
            Vector2 at = new(2f + wide * (i + 0.5f), 50f);
            int whiskers = tongue.Sound(consonant) + 1;
            Vector2[] Lid(float side) => [.. Enumerable.Range(0, 13).Select(k => at + new Vector2(-r + r * k / 6f, side * r * 0.78f * Mathf.Sin(k * Mathf.Pi / 12f)))];
            if (vowel != ' ') { on.Line(Lid(-1f)); on.Line(Lid(1f)); }
            // Two above and two below, leaning out
            for (int k = 0; k < 4; k++)
                if ((whiskers >> k & 1) != 0)
                {
                    float x = k % 2 == 0 ? -1f : 1f, y = k < 2 ? -1f : 1f;
                    Vector2 a = at + new Vector2(x * r * 0.3f, y * r * 0.98f), b = at + new Vector2(x * r * 1.02f, y * (r * 0.98f + 22f)), bend = new(x * r * 0.35f, y * 14f);
                    on.Line([.. Enumerable.Range(0, 7).Select(s => a.BezierInterpolate(a + new Vector2(0f, y * 6f), a + bend, b, s / 6f))]);
                }
            switch (vowel)
            {
                case 'a': on.Dot(at, r * 0.42f); break;
                case 'e': on.Line(at - new Vector2(r * 0.55f, 0f), at + new Vector2(r * 0.55f, 0f)); break;
                case 'i': on.Fill(at - new Vector2(0f, r * 0.62f), at + new Vector2(r * 0.17f, 0f), at + new Vector2(0f, r * 0.62f), at - new Vector2(r * 0.17f, 0f)); break;
                case 'o': on.Ring(at, r * 0.4f); break;
                case 'u': on.Dot(at - new Vector2(r * 0.36f, 0f), r * 0.17f); on.Dot(at + new Vector2(r * 0.36f, 0f), r * 0.17f); break;
            }
        }
        return on.Done;
    }

    // Cords going round over and under each other. Where one goes under it stops short
    private static void Knot(Sheet on, Vector2 middle, int cords, float deep)
    {
        const int Steps = 120;
        (Vector2 At, float Height) Point(int cord, int i)
        {
            float a = i * Mathf.Tau / Steps, wave = 6f / cords * a + cord * Mathf.Tau / cords;
            return (Round(middle, 27f * (1f + deep * Mathf.Cos(wave)), a - Mathf.Pi / 2f), Mathf.Sin(wave));
        }
        var all = Enumerable.Range(0, cords).Select(c => Enumerable.Range(0, Steps).Select(i => Point(c, i)).ToArray()).ToArray();
        for (int c = 0; c < cords; c++)
        {
            bool Under(int i) => all.Where((_, o) => o != c).Any(other => other.Any(p => p.Height > all[c][i].Height + 0.2f && p.At.DistanceTo(all[c][i].At) < 6.5f));
            var hidden = Enumerable.Range(0, Steps).Select(Under).ToArray();
            int start = Math.Max(0, Array.IndexOf(hidden, true));
            var run = new List<Vector2>();
            for (int i = 0; i <= Steps; i++)
            {
                int at = (start + i) % Steps;
                if (!hidden[at]) { run.Add(all[c][at].At); if (i < Steps) continue; }
                if (run.Count > 1) on.Line([.. run]);
                run.Clear();
            }
        }
    }
}

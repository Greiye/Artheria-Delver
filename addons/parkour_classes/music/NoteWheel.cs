using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Eight notes round the right stick, after Wandersong: 1 straight down, and up the scale clockwise, so 5 is straight up. Y is up here.
public sealed class NoteWheel
{
    public const float Push = 0.6f, Rest = 0.35f;           // of the stick: a note, and back in the middle
    private const float Settle = 0.03f, Steady = 0.2f, Apart = 0.5f, Snap = 0.21f;      // seconds; radians: still the same push, far enough for another note, and past the line a note that fits still counts

    private Vector2 _from, _aim;
    private int _last;
    private float _time;

    public static Vector2 Way(int step) => new(-Mathf.Sin((step - 1) * Mathf.Pi / 4f), -Mathf.Cos((step - 1) * Mathf.Pi / 4f));

    // The nearest note, or one that fits and is almost as near
    public static int At(Vector2 push, IEnumerable<int> wanted)
    {
        int near = 1;
        float least = float.MaxValue, best = Mathf.Pi / 8f + Snap;
        for (int i = 1; i <= 8; i++) if (Mathf.Abs(push.AngleTo(Way(i))) is var off && off < least) (near, least) = (i, off);
        foreach (int step in wanted) if (Mathf.Abs(push.AngleTo(Way(step))) is var off && off < best) (near, best) = (step, off);
        return near;
    }

    // The note that begins now, or 0. Pushing out to one or sliding round to it begins it; the same one again needs the middle first
    public int Begin(Vector2 stick, float dt, IEnumerable<int> wanted)
    {
        if (stick.Length() < Rest) { Clear(); return 0; }
        if (stick.Length() < Push || (_last > 0 && Mathf.Abs(stick.AngleTo(_from)) < Apart)) { _time = 0f; return 0; }
        if (_time <= 0f || Mathf.Abs(stick.AngleTo(_aim)) > Steady) (_aim, _time) = (stick, 0f);
        if ((_time += dt) < Settle) return 0;
        int step = At(stick, wanted), was = _last;
        (_from, _last, _time) = (stick, step, 0f);
        return step == was ? 0 : step;
    }

    public void Clear() => (_last, _time) = (0, 0f);
}

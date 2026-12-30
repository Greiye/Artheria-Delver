using Godot;

namespace Swimming;

// How a swimmer moves: where they push, in all three directions, against water that carries them along.
public sealed class SwimMotion
{
    public const float Stroke = 2.2f, Kick = 3.5f, Dart = 5f, Sink = 0.2f;      // m/s
    public const float Float = 1.35f;           // how deep the feet are with the head out, m
    public const float DartTime = 0.35f, DartRest = 0.9f, DartBreath = 2f;      // s
    private const float Gain = 6f, Drag = 40f;  // m/s²: the arms and legs, and water against a fall
    private const float Dips = 0.42f;           // at the surface: how steeply down one must push to go under, 0 to 1

    private Vector3 _dart;
    private float _darting, _rest;

    public bool IsDarting => _darting > 0f;
    public bool AtSurface { get; private set; }

    // A quick push sideways or back
    public bool TryDart(Vector3 way)
    {
        if (_rest > 0f || way == Vector3.Zero) return false;
        (_dart, _darting, _rest) = (way.Normalized() * Dart, DartTime, DartTime + DartRest);
        return true;
    }

    // wish: where to, no longer than 1. feet: how far they are under the surface, m. fit: times the speeds
    public Vector3 Step(Vector3 v, Vector3 wish, float feet, bool kick, float fit, Vector3 flow, float dt)
    {
        (_darting, _rest) = (_darting - dt, _rest - dt);
        AtSurface = feet < Float + 0.5f;
        if (AtSurface && wish.Y > -Dips * Mathf.Max(wish.Length(), 0.01f)) wish.Y = 0f;
        Vector3 target = wish.LimitLength() * (kick ? Kick : Stroke) * fit;
        if (_darting > 0f) target = _dart * fit;
        float room = (feet - Float) * 4f;       // up to where the head is out and no further
        if (AtSurface && target.Y >= 0f) target.Y = Mathf.Clamp(room, -1f, 1f);
        else if (target.Y > 0f) target.Y = Mathf.Min(target.Y, Mathf.Max(room, 0f));
        else if (wish == Vector3.Zero && _darting <= 0f) target.Y = -Sink;
        Vector3 own = v - flow;
        float most = Kick * fit + 0.3f;
        own = own.MoveToward(target, (_darting > 0f || own.Length() > most ? Drag : Gain) * dt);
        return own + flow;
    }

    public void Reset() => (_darting, _rest) = (0f, 0f);
}

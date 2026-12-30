using System.Collections.Generic;
using Godot;

// Left alone, goes to the nearest point of interest, does something there, then waits again. No nodes: the host moves and animates.
public sealed class IdleBrain
{
    public enum State { Waiting, Seeking, Acting }
    public float After = 10f, Range = 12f, Reach = 0.9f, ActFor = 6f, StuckAfter = 2f;
    public State Doing { get; private set; }
    public Vector3 Spot { get; private set; }
    private float _time, _best;

    public void Stop() => (Doing, _time) = (State.Waiting, 0f);

    // True once the next tick would set off
    public bool Due(float dt) => Doing == State.Waiting && _time + dt >= After;

    private static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

    // The way to walk this tick, flat and of length one, or zero
    public Vector3 Tick(float dt, Vector3 at, bool busy, IEnumerable<Vector3> spots)
    {
        if (busy) { Stop(); return Vector3.Zero; }
        _time += dt;
        if (Doing == State.Waiting)
        {
            if (_time < After) return Vector3.Zero;
            _time = 0f;
            float nearest = Range;
            foreach (var spot in spots)
                if (Mathf.Abs(spot.Y - at.Y) < 1.5f && Flat(spot - at) <= nearest) (Doing, Spot, nearest) = (State.Seeking, spot, Flat(spot - at));
            if (Doing == State.Waiting) return Vector3.Zero;
            _best = float.MaxValue;
        }
        if (Doing == State.Acting)
        {
            if (_time >= ActFor) Stop();
            return Vector3.Zero;
        }
        float far = Flat(Spot - at);
        if (far <= Reach) { (Doing, _time) = (State.Acting, 0f); return Vector3.Zero; }
        if (far < _best - 0.25f) (_best, _time) = (far, 0f);
        else if (_time > StuckAfter) { Stop(); return Vector3.Zero; }
        return ((Spot - at) with { Y = 0f }).Normalized();
    }
}

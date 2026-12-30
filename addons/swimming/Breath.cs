using Godot;

namespace Swimming;

// The air someone has under water. Holding it lasts Seconds; hard work uses it Hard times as fast. Out of it, Drowning health a second.
public sealed class Breath
{
    public const float Seconds = 45f, Hard = 2f, Refill = 2f, Drowning = 10f, Low = 0.3f;

    public float Lungs { get; set; } = 1f;          // times the seconds: how fit they are
    public float Left { get; private set; } = 1f;   // 0 to 1
    public bool IsOut => Left <= 0f;
    public float SecondsLeft => Left * Seconds * Lungs;

    // Returns the health lost
    public float Tick(float dt, bool under, bool hard)
    {
        if (!under) { Left = Mathf.Min(1f, Left + dt / Refill); return 0f; }
        bool was = IsOut;
        Left = Mathf.Max(0f, Left - dt * (hard ? Hard : 1f) / (Seconds * Lungs));
        return was ? Drowning * dt : 0f;
    }

    public void Spend(float seconds) => Left = Mathf.Max(0f, Left - seconds / (Seconds * Lungs));
    public void Fill() => Left = 1f;
}

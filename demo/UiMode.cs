using Godot;

// UI modes (Michael, 2026-12-26): clips default to minimized, transparent
// UI — essential indicators only, no debug blocks or control lists.
// Full / Minimal-transparent / Hidden, manually selectable for normal
// play; Minimal auto-applies while recording/capturing and the prior
// mode is restored after.
public enum UiMode { Full, Minimal, Hidden }

public sealed class ClipUiState
{
    public const float DefaultOpacity = 0.35f;

    public UiMode Mode { get; private set; } = UiMode.Full;
    public bool Recording { get; private set; }
    private float _opacity = DefaultOpacity;
    public float Opacity
    {
        get => _opacity;
        set => _opacity = Mathf.Clamp(value, 0.05f, 1f);
    }

    // What is actually on screen right now.
    public UiMode Effective => Recording ? UiMode.Minimal : Mode;

    public void SetMode(UiMode mode) => Mode = mode;
    public void BeginRecording() => Recording = true;
    public void EndRecording() => Recording = false;   // prior Mode stands again
}

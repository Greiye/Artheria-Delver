using Godot;
using ParkourClasses;

namespace ParkourSports;

// The shot meter beside the player, what the release was worth, and the count of shots.
public partial class ShotHud : Control
{
    public BasketballKit Kit { get; init; }

    private static readonly Color Green = new(0.3f, 0.95f, 0.4f), Amber = new(1f, 0.75f, 0.2f), Red = new(1f, 0.35f, 0.3f);
    private const float Tall = 130f, Wide = 13f;
    private string _text = "";
    private Color _tint = Colors.White;
    private float _left;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void Tell(string text, ShotCall call)
        => (_text, _tint, _left) = (text, call == ShotCall.Excellent ? Green : call is ShotCall.SlightlyEarly or ShotCall.SlightlyLate ? Amber : Red, 1.3f);

    public override void _Process(double delta)
    {
        _left -= (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        void Say(string text, Vector2 at, int size, Color color)
        {
            DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1f, size, 6, new Color(0f, 0f, 0f, 0.7f));
            DrawString(font, at, text, HorizontalAlignment.Left, -1f, size, color);
        }
        string count = $"{Kit.Points} pts   {Kit.Made}/{Kit.Taken}{(Kit.Streak > 1 ? $"   {Kit.Streak} in a row" : "")}";
        Say(count, new Vector2((Size.X - font.GetStringSize(count, HorizontalAlignment.Left, -1f, 26).X) * 0.5f, 92f), 26, Colors.White);

        if (GetViewport().GetCamera3D() is not { } camera || Kit.Host == null) return;
        Vector3 chest = Kit.Host.Self.Body.GlobalPosition + Vector3.Up * 1.35f;
        if (camera.IsPositionBehind(chest)) return;
        Vector2 at = camera.UnprojectPosition(chest) + new Vector2(78f, -Tall * 0.5f);
        if (Kit.Play == BallPlay.Shoot && Kit.LastCall == null)
        {
            // Full at the ideal moment; the band is what still drops
            float full = BasketballKit.TooLate, share = Mathf.Clamp(Kit.Meter / full, 0f, 1f), ideal = BasketballKit.IdealAt / full, band = Kit.Green / full;
            DrawRect(new Rect2(at - Vector2.One * 3f, new Vector2(Wide + 6f, Tall + 6f)), new Color(0f, 0f, 0f, 0.6f));
            DrawRect(new Rect2(at + new Vector2(0f, Tall * (1f - ideal - band)), new Vector2(Wide, Mathf.Max(Tall * band * 2f, 1f))), Green with { A = 0.55f });
            DrawRect(new Rect2(at + new Vector2(0f, Tall * (1f - share)), new Vector2(Wide, Tall * share)), new Color(1f, 1f, 1f, 0.8f));
            DrawRect(new Rect2(at + new Vector2(-4f, Tall * (1f - ideal) - 1f), new Vector2(Wide + 8f, 2f)), Green);
        }
        if (_left > 0f) Say(_text, at + new Vector2(24f, Tall * 0.4f), 24, _tint with { A = Mathf.Min(1f, _left * 2f) });
    }
}

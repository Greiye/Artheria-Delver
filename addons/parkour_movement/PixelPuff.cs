using Godot;

namespace ParkourMovement;

// A round speck or puff a few pixels across, in steps from the middle out: for sparks, smoke and mist. Every kind is made once and shared.
// The last step is short of the edge: a gradient in steps never reaches what begins at 1, and the corners would show
public static class PixelPuff
{
    private static GradientTexture2D _spark, _smoke, _mist;
    public static Texture2D Spark => _spark ??= Make(8, [0f, 0.4f, 0.7f, 0.95f], [1f, 0.6f, 0.25f, 0f]);
    public static Texture2D Smoke => _smoke ??= Make(32, [0f, 0.4f, 0.65f, 0.85f, 0.96f], [0.9f, 0.65f, 0.4f, 0.18f, 0f]);
    public static Texture2D Mist => _mist ??= Make(32, [0f, 0.25f, 0.5f, 0.75f, 0.96f], [0.85f, 0.6f, 0.38f, 0.14f, 0f]);

    // Gives a particle's paint the picture, unsmoothed
    public static void On(BaseMaterial3D paint, Texture2D puff) => (paint.AlbedoTexture, paint.TextureFilter) = (puff, BaseMaterial3D.TextureFilterEnum.Nearest);

    private static GradientTexture2D Make(int pixels, float[] from, float[] strength) => new()
    {
        Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new(0.5f, 0.5f), FillTo = new(0.5f, 0f), Width = pixels, Height = pixels,
        Gradient = new Gradient { InterpolationMode = Gradient.InterpolationModeEnum.Constant, Offsets = from, Colors = System.Array.ConvertAll(strength, s => new Color(1f, 1f, 1f, s)) },
    };
}

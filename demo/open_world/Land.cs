using System;
using Godot;

// How high the open world's ground is and what is laid there, from the picture that tools/open_world made the cells' ground from. All from the
// world's own corner. Two metres to a dot, between them as the ground itself is cut
public static class Land
{
    private const float Step = 2f;
    private static readonly Vector2I Corner = new(0, -128);
    private static float[] _dots;       // height, earth, paving
    private static int _wide, _deep;

    private static void Read()
    {
        if (_dots != null) return;
        var picture = GD.Load<Image>(OpenWorld.Folder + "/ground/heights.res");
        (_wide, _deep) = (picture.GetWidth(), picture.GetHeight());
        var bytes = picture.GetData();
        var dots = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, dots, 0, bytes.Length);
        _dots = dots;
    }

    private static float Of(int what, float x, float z)
    {
        Read();
        float u = Mathf.Clamp((x - Corner.X) / Step, 0f, _wide - 1.001f), v = Mathf.Clamp((z - Corner.Y) / Step, 0f, _deep - 1.001f);
        int i = (int)u, j = (int)v;
        (u, v) = (u - i, v - j);
        float At(int a, int b) => _dots[((j + b) * _wide + i + a) * 3 + what];
        return u + v < 1f ? At(0, 0) + u * (At(1, 0) - At(0, 0)) + v * (At(0, 1) - At(0, 0)) : At(1, 1) + (1f - u) * (At(0, 1) - At(1, 1)) + (1f - v) * (At(1, 0) - At(1, 1));
    }

    public static float Height(float x, float z) => Of(0, x, z);
    public static float Level(float x, float z) => Mathf.Max(Height(x, z), 0f);      // over the river: its banks
    public static bool Paved(float x, float z) => Of(1, x, z) > 0.5f || Of(2, x, z) > 0.5f;

    // Within reach of the walls round the world
    public static bool Inside(Vector3 at, float margin) => at.X > margin && at.Z < 256f - margin && at.X < (at.Z < 0f ? 128f : 256f) - margin && at.Z > (at.X < 128f - margin ? -128f : 0f) + margin;
}

using Godot;

namespace Swimming;

// Wavering light over everything inside a box of water. Needs the depth and normal pictures, so Forward+
public static class Caustics
{
    private static NoiseTexture2D _cells;

    public static MeshInstance3D Over(Aabb room, float surface, float strength = 0.5f)
    {
        _cells ??= new NoiseTexture2D
        {
            Width = 512, Height = 512, Seamless = true, GenerateMipmaps = true,
            Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.02f, FractalType = FastNoiseLite.FractalTypeEnum.None, CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance, DomainWarpEnabled = true, DomainWarpAmplitude = 18f },
        };
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://addons/swimming/caustics.gdshader") };
        look.SetShaderParameter("cells", _cells);
        look.SetShaderParameter("half_size", room.Size * 0.5f);
        look.SetShaderParameter("surface", surface);
        look.SetShaderParameter("strength", strength);
        return new MeshInstance3D { Name = "Caustics", Position = room.GetCenter(), Mesh = new BoxMesh { Size = room.Size }, MaterialOverride = look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }
}

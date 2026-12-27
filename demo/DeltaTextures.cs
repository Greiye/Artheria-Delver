using Godot;

// Thin forwarding wrapper: the DeltaTextures core moved to
// addons/building_module/DeltaTextures.cs (namespace BuildingModule) so the
// building reader can texture pieces without referencing demo/ types.
// New code should use BuildingModule.DeltaTextures directly.
public static class DeltaTextures
{
    public static bool Enabled => BuildingModule.DeltaTextures.Enabled;
    public static Material Paint(Color c) => BuildingModule.DeltaTextures.Paint(c);
    public static int Restyle(Node root) => BuildingModule.DeltaTextures.Restyle(root);
    public static void Fog(Node sceneRoot, Color color, float begin = 30f, float end = 95f)
        => BuildingModule.DeltaTextures.Fog(sceneRoot, color, begin, end);
}

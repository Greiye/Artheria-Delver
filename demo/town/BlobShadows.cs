using Godot;

// The shadows of the people about town: a soft spot under each, all in one draw call, instead of every body drawn again for the sun.
// One to a scene with Townsfolk in it. Whoever isn't one of them, the player included, keeps the sun's own shadow.
public partial class BlobShadows : MultiMeshInstance3D
{
    public const int Most = 64;
    public const float Wide = 1.15f, Reach = 45f;        // metres across, and how far off they are drawn, gone where the fog begins
    private const float Over = 0.07f;                    // the paving lies 5.5 cm over the ground people stand on

    public override void _Ready()
    {
        (TopLevel, GlobalTransform) = (true, Transform3D.Identity);
        CastShadow = ShadowCastingSetting.Off;
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = Most, VisibleInstanceCount = 0, Mesh = new PlaneMesh { Size = Vector2.One } };
        MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://demo/town/blob.gdshader") };
        CustomAabb = new(Vector3.One * -4000f, Vector3.One * 8000f);     // they come and go all over the place, and none drawn costs nothing
    }

    public override void _Process(double delta)
    {
        int shown = 0;
        if (GetViewport().GetCamera3D() is { } camera)
            foreach (var who in Townsfolk.All)
            {
                if (shown == Most) break;
                if (!who.IsVisibleInTree()) continue;
                Vector3 at = who.Ground + Vector3.Up * Over;
                float far = camera.GlobalPosition.DistanceTo(at);
                if (far > Reach || !camera.IsPositionInFrustum(at)) continue;
                Multimesh.SetInstanceTransform(shown, new(Basis.FromScale(new Vector3(Wide, 1f, Wide) * who.Size), at));
                Multimesh.SetInstanceColor(shown++, new(1f, 1f, 1f, Mathf.Min(1f, (Reach - far) / 8f)));
            }
        if (Multimesh.VisibleInstanceCount != shown) Multimesh.VisibleInstanceCount = shown;
    }
}

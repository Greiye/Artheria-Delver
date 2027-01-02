using System.Collections.Generic;
using Godot;
using ParkourWeapons;

// The castle yard's props, modelled in Marmor: demo/training/models/*.marmor, made into .glb by tools/gen_weapon_models.mjs.
public static class YardModel
{
    // Textures from Poly Haven, CC0. Laid on by world position, so they run on from one piece to the next without a seam
    public static readonly StandardMaterial3D Wall = Surface("castle_wall_slates", new(0.86f, 0.88f, 0.92f), 3.2f);
    public static readonly StandardMaterial3D Block = Surface("castle_wall_slates", new(1.3f, 1.28f, 1.22f), 2.4f);     // paler, so that what one climbs stands out from the walls
    public static readonly StandardMaterial3D Planks = Surface("wood_planks_dirt", new(0.95f, 1f, 1.05f), 2f);

    // The cobbled walks of both yards, as x, z and size: round the walls, and from place to place. All else is packed earth
    private static readonly Rect2[] Walks =
    {
        new(-44f, -42f, 104f, 4.5f), new(-44f, 41.5f, 104f, 4.5f), new(-44f, -42f, 4.5f, 88f), new(55.5f, -42f, 4.5f, 88f),     // round the training yard
        new(-36f, -92f, 72f, 4.5f), new(-36f, -92f, 4.5f, 50f), new(31.5f, -92f, 4.5f, 50f),                                      // round the building yard
        new(-2.6f, -92f, 5.2f, 138f), new(-44f, 17.6f, 104f, 4.8f), new(43.5f, 17.6f, 5f, 11f),                                   // north to south, east to west, to the dojo
    };
    public static readonly ShaderMaterial Ground = PackedEarth();

    private static readonly Dictionary<string, Material> Stuffs = new();
    private static readonly Dictionary<string, Mesh> Meshes = new();

    public static MeshInstance3D Make(string model)
    {
        if (!Meshes.TryGetValue(model, out var mesh))
        {
            var scene = GD.Load<PackedScene>($"res://demo/training/models/{model}.glb").Instantiate();
            mesh = (Mesh)scene.GetNode<MeshInstance3D>("all").Mesh.Duplicate();
            scene.Free();
            for (int i = 0; i < mesh.GetSurfaceCount(); i++) mesh.SurfaceSetMaterial(i, MadeOf(mesh.SurfaceGetMaterial(i).ResourceName));
            Meshes[model] = mesh;
        }
        return new MeshInstance3D { Name = model, Mesh = mesh };
    }

    private static Material MadeOf(string stuff)
    {
        if (stuff is "wood" or "metal" or "leather") return WeaponModels.MadeOf(stuff);
        if (Stuffs.TryGetValue(stuff, out var made)) return made;
        StandardMaterial3D paint;
        if (stuff == "stone") { paint = (StandardMaterial3D)Wall.Duplicate(); paint.AlbedoColor = new(1.5f, 1.52f, 1.56f); }
        else if (stuff is "ember" or "lamp")
        {
            Color glow = stuff == "ember" ? new(1f, 0.36f, 0.08f) : new(1f, 0.72f, 0.36f);
            paint = new() { AlbedoColor = glow, EmissionEnabled = true, Emission = glow, EmissionEnergyMultiplier = stuff == "ember" ? 2.5f : 0.9f };
        }
        else
        {
            paint = (StandardMaterial3D)WeaponModels.MadeOf(stuff == "plaster" ? "leather" : "wood").Duplicate();
            paint.Roughness = 1f;
        }
        paint.VertexColorUseAsAlbedo = stuff is not ("ember" or "lamp");
        return Stuffs[stuff] = paint;
    }

    private static ShaderMaterial PackedEarth()
    {
        const float step = 0.5f, reach = 4f;    // metres a pixel of the map, and how far from an edge it still tells
        Rect2 all = Walks[0];
        foreach (var walk in Walks) all = all.Merge(walk);
        all = all.Grow(reach);
        var map = Image.CreateEmpty((int)(all.Size.X / step), (int)(all.Size.Y / step), false, Image.Format.R8);
        for (int y = 0; y < map.GetHeight(); y++)
            for (int x = 0; x < map.GetWidth(); x++)
            {
                Vector2 at = all.Position + new Vector2(x + 0.5f, y + 0.5f) * step;
                float inside = -reach;
                foreach (var walk in Walks)
                {
                    Vector2 off = walk.Size * 0.5f - (at - walk.GetCenter()).Abs();
                    inside = Mathf.Max(inside, Mathf.Min(off.X, off.Y));
                }
                map.SetPixel(x, y, new Color(0.5f + 0.5f * Mathf.Min(inside / reach, 1f), 0f, 0f));
            }
        var ground = new ShaderMaterial { Shader = GD.Load<Shader>("res://demo/training/yard_ground.gdshader") };
        foreach (var (name, picture) in new[] { ("cobbles", "cobble_px"), ("earth", "earth_px"), ("noise", "ground_noise") })
            ground.SetShaderParameter(name, GD.Load<Texture2D>($"res://demo/textures/{picture}.png"));
        ground.SetShaderParameter("walks", ImageTexture.CreateFromImage(map));
        ground.SetShaderParameter("corner", all.Position);
        ground.SetShaderParameter("size", new Vector2(map.GetWidth(), map.GetHeight()) * step);
        return ground;
    }

    private static StandardMaterial3D Surface(string texture, Color tint, float metres) => new()
    {
        AlbedoTexture = GD.Load<Texture2D>($"res://demo/textures/{texture}_diff_1k.jpg"), AlbedoColor = tint, Roughness = 0.95f,
        NormalEnabled = true, NormalTexture = GD.Load<Texture2D>($"res://demo/textures/{texture}_nor_gl_1k.jpg"),
        Uv1Triplanar = true, Uv1WorldTriplanar = true, Uv1Scale = Vector3.One / metres, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
    };

    // The obstacles of the course: what was painted orange is timber, the rest stone. Only how they look
    public static void Dress(Node course)
    {
        foreach (var node in course.GetChildren())
        {
            if (node is CsgBox3D floor && node.Name.ToString().StartsWith("Floor")) floor.MaterialOverride = Ground;
            else if (node is CsgShape3D block && block.Get("material").AsGodotObject() is StandardMaterial3D flat && flat.AlbedoTexture == null)
                block.MaterialOverride = flat.AlbedoColor.R > flat.AlbedoColor.B * 1.5f ? Planks : Block;
            else if (node is StaticBody3D and not Target && node.GetNodeOrNull<MeshInstance3D>("Mesh") is { } bar) bar.MaterialOverride = Planks;
        }
    }

    // Words for the front of a signpost, made smaller until they fit its board
    public static Label3D Words(string text, float wide = 1.76f, float high = 0.78f, float middle = 1.66f)
    {
        const int size = 40;
        float pixel = 0.004f;
        while (pixel > 0.001f && ThemeDB.FallbackFont.GetMultilineStringSize(text, HorizontalAlignment.Center, wide / pixel, size).Y * pixel > high) pixel -= 0.0002f;
        return new Label3D
        {
            Text = text, Position = new Vector3(0f, middle, 0.06f), PixelSize = pixel, FontSize = size, Width = wide / pixel, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(0.98f, 0.94f, 0.86f), DoubleSided = false,
        };
    }
}

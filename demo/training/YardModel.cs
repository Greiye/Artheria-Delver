using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourWeapons;

// The castle yard's props, modelled in Marmor: demo/training/models/*.marmor, made into .glb by tools/gen_weapon_models.mjs.
public static class YardModel
{
    // Drawn by tools/pixel_tiles.py. Laid on by world position, so they run on from one piece to the next without a seam
    public static readonly ShaderMaterial Wall = Tile("blocks", new(0.8f, 0.84f, 0.92f));
    public static readonly ShaderMaterial Block = Tile("blocks", new(1.6f, 1.54f, 1.38f));     // paler, so that what one climbs stands out from the walls
    public static readonly ShaderMaterial Planks = Tile("planks", Vector3.One);
    // The same with a rim, for what stands free: see Rim
    private static readonly ShaderMaterial RimBlock = Tile("blocks_rim", new(1.55f, 1.5f, 1.36f), 8f);
    private static readonly ShaderMaterial RimPlanks = Tile("planks_rim", Vector3.One * 1.1f, 4f);
    private static readonly ShaderMaterial Stone = Tile("blocks", new(1.5f, 1.52f, 1.56f));     // props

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
        if (stuff is "wood" or "metal" or "leather" or "nine") return WeaponModels.Paint(stuff);
        if (stuff == "stone") return Stone;
        if (Stuffs.TryGetValue(stuff, out var made)) return made;
        StandardMaterial3D paint;
        if (stuff is "ember" or "lamp")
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

    private const float MapStep = 0.5f;    // metres a pixel of the map
    private static Image _map;
    private static ImageTexture _mapped;
    private static Vector2 _mapCorner;

    // What stands on the ground, in metres of the world: weeds and shade gather round it, painted into the map the ground reads anyway
    public static void Foot(IEnumerable<Aabb> things)
    {
        const float reach = 2f;
        _ = Ground;
        foreach (var thing in things)
        {
            if (thing.Position.Y > 0.15f || thing.End.Y < 0.4f) continue;      // in the air, or flat
            Rect2 on = new(thing.Position.X, thing.Position.Z, thing.Size.X, thing.Size.Z), near = on.Grow(reach);
            var (from, to) = ((Vector2I)((near.Position - _mapCorner) / MapStep).Floor(), (Vector2I)((near.End - _mapCorner) / MapStep).Ceil());
            for (int y = Mathf.Max(from.Y, 0); y < Mathf.Min(to.Y, _map.GetHeight()); y++)
                for (int x = Mathf.Max(from.X, 0); x < Mathf.Min(to.X, _map.GetWidth()); x++)
                {
                    Vector2 at = _mapCorner + new Vector2(x + 0.5f, y + 0.5f) * MapStep;
                    float away = ((at - on.GetCenter()).Abs() - on.Size * 0.5f).Max(Vector2.Zero).Length();
                    var was = _map.GetPixel(x, y);
                    if (1f - away / reach > was.G) _map.SetPixel(x, y, new(was.R, 1f - away / reach, 0f));
                }
        }
        _mapped.Update(_map);
    }

    private static ShaderMaterial PackedEarth()
    {
        const float step = MapStep, reach = 4f;    // how far from an edge it still tells
        Rect2 all = Walks[0];
        foreach (var walk in Walks) all = all.Merge(walk);
        all = all.Grow(reach);
        var map = Image.CreateEmpty((int)(all.Size.X / step), (int)(all.Size.Y / step), false, Image.Format.Rg8);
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
        ground.SetShaderParameter("walks", _mapped = ImageTexture.CreateFromImage(map));
        ground.SetShaderParameter("corner", _mapCorner = all.Position);
        _map = map;
        ground.SetShaderParameter("size", new Vector2(map.GetWidth(), map.GetHeight()) * step);
        return ground;
    }

    private static ShaderMaterial Tile(string picture, Vector3 tint, float border = 0f)
    {
        var tile = new ShaderMaterial { Shader = GD.Load<Shader>(border > 0f ? "res://addons/pixel_style/pixel_rim.gdshader" : "res://demo/textures/pixel_tile.gdshader") };
        if (border > 0f) tile.SetShaderParameter("border", border);
        tile.SetShaderParameter("picture", GD.Load<Texture2D>($"res://{(border > 0f ? "addons/pixel_style" : "demo/textures")}/{picture}_px.png"));
        tile.SetShaderParameter("tint", tint);
        if (border > 0f) return tile;
        tile.SetShaderParameter("noise", GD.Load<Texture2D>("res://demo/textures/ground_noise.png"));
        tile.SetShaderParameter("upright", picture == "planks");
        if (picture == "blocks") tile.SetShaderParameter("foot", 0f);
        return tile;
    }

    // The obstacles of the course: what was painted orange is timber, the rest stone. Only how they look
    public static void Dress(Node course)
    {
        Foot(course.GetChildren().OfType<CsgBox3D>().Where(b => !b.Name.ToString().StartsWith("Floor")).Select(b => b.GlobalTransform * new Aabb(b.Size * -0.5f, b.Size)));
        foreach (var node in course.GetChildren())
        {
            if (node is CsgBox3D floor && node.Name.ToString().StartsWith("Floor")) floor.MaterialOverride = Ground;
            else if (node is CsgShape3D block && block.Get("material").AsGodotObject() is StandardMaterial3D flat && flat.AlbedoTexture == null)
            {
                bool timber = flat.AlbedoColor.R > flat.AlbedoColor.B * 1.5f;
                if (block is CsgBox3D box) Rim(box, box.Size, timber || Mathf.Min(Mathf.Max(box.Size.X, box.Size.Z), box.Size.Y) < 0.4f);     // too thin for edge stones: a wooden post
                else block.MaterialOverride = timber ? Planks : Block;
            }
            else if (node is StaticBody3D and not Target && node.GetNodeOrNull<MeshInstance3D>("Mesh") is { } bar)
            {
                if (bar.Mesh is CylinderMesh round) Rim(bar, new(round.BottomRadius * 2f, round.Height, round.BottomRadius * 2f), true, true); else bar.MaterialOverride = Planks;
            }
        }
    }

    // Edge stones round a block, rails and iron corners round a crate, a band at each end of a post. Size is the mesh's own, in metres
    public static void Rim(GeometryInstance3D thing, Vector3 size, bool timber, bool post = false)
    {
        thing.MaterialOverride = timber ? RimPlanks : RimBlock;
        thing.SetInstanceShaderParameter("size", size);
        thing.SetInstanceShaderParameter("post", post);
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

using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Dresses a body's meshes in the shader that shows marks, folds and water, over whatever plain material they have on, and keeps up when
// that changes. Everyone unhurt in the same clothes shares one material. Who has something painted on gets their own.
public sealed class BodyLook
{
    private const string Folder = "res://addons/parkour_classes/marks/";
    private static readonly Dictionary<StandardMaterial3D, ShaderMaterial> Made = new();
    private static readonly Dictionary<(Texture2D, Texture2D), ImageTexture> Dyes = new();
    private static readonly Dictionary<ShaderMaterial, StandardMaterial3D> Mine = new();      // and what each goes over
    private static Shader _one, _both, _plate;
    private static Texture2D _marks;
    public static Texture2D Marks => _marks ??= GD.Load<Texture2D>(Folder + "body_marks.png");

    private sealed class Piece { public MeshInstance3D On; public Material[] Worn; public bool Plate; }

    private readonly Skeleton3D _skeleton;
    private readonly Dictionary<ShaderMaterial, ShaderMaterial> _own = new();
    private List<Piece> _pieces = new();
    private ImageTexture _paint;

    public IEnumerable<MeshInstance3D> Meshes { get { foreach (var p in _pieces) if (!p.Plate) yield return p.On; } }
    public bool Any => _pieces.Count > 0;

    public BodyLook(Skeleton3D skeleton) => _skeleton = skeleton;

    // Call now and then: clothes get changed. True when the body has other meshes than before
    public bool Dress()
    {
        bool other = false;
        var found = new List<Piece>();
        foreach (var node in _skeleton.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (node is not MeshInstance3D { Skin: not null, Mesh: ArrayMesh mesh, MaterialOverride: null } on) continue;
            var piece = _pieces.Find(p => p.On == on);
            if (BodyChart.Sew(mesh, on.Skin, _skeleton) is not { } sewn) continue;
            if (sewn != mesh) { on.Mesh = sewn; other = true; }
            piece ??= new Piece { On = on, Worn = new Material[sewn.GetSurfaceCount()] };
            if (piece.Worn.Length != sewn.GetSurfaceCount()) piece.Worn = new Material[sewn.GetSurfaceCount()];
            for (int s = 0; s < piece.Worn.Length; s++) Wrap(piece, s);
            other |= !_pieces.Contains(piece);
            found.Add(piece);
        }
        if (found.Count > 0)
            foreach (var child in _skeleton.GetChildren())
            {
                if (child is not BoneAttachment3D plate || !plate.Name.ToString().StartsWith("Plate_")) continue;
                if (plate.GetChildOrNull<MeshInstance3D>(0) is not { Mesh: ArrayMesh mesh, MaterialOverride: null } on) continue;
                var piece = _pieces.Find(p => p.On == on);
                if (piece == null)
                {
                    if (BodyChart.SewPlate(mesh, on.Transform, plate.BoneName, found[0].On.Skin, _skeleton) is not { } sewn) continue;
                    var made = new Material[mesh.GetSurfaceCount()];
                    for (int s = 0; s < made.Length; s++) made[s] = on.GetSurfaceOverrideMaterial(s);
                    on.Mesh = sewn;
                    for (int s = 0; s < made.Length; s++) on.SetSurfaceOverrideMaterial(s, made[s]);
                    piece = new Piece { On = on, Worn = new Material[made.Length], Plate = true };
                    other = true;
                }
                for (int s = 0; s < piece.Worn.Length; s++) Wrap(piece, s);
                found.Add(piece);
            }
        other |= found.Count != _pieces.Count;
        _pieces = found;
        return other;
    }

    private void Wrap(Piece piece, int s)
    {
        var now = piece.On.GetSurfaceOverrideMaterial(s);
        if (now != null && now == piece.Worn[s]) return;
        if (now is ShaderMaterial own && Mine.ContainsKey(own)) { piece.Worn[s] = now; return; }      // a part cut off one that was dressed
        if ((now ?? piece.On.Mesh.SurfaceGetMaterial(s)) is not StandardMaterial3D plain || For(plain, piece.On.Mesh.SurfaceGetMaterial(s), piece.Plate) is not { } look) return;
        piece.On.SetSurfaceOverrideMaterial(s, piece.Worn[s] = _paint == null ? look : Own(look));
    }

    private ShaderMaterial Own(ShaderMaterial look)
    {
        if (_own.TryGetValue(look, out var mine)) return mine;
        Mine[mine = _own[look] = (ShaderMaterial)look.Duplicate()] = Mine[look];
        mine.SetShaderParameter("painted", _paint);
        mine.SetShaderParameter("hurt", true);
        return mine;
    }

    // From now on this is painted on them
    public void Paint(ImageTexture paint)
    {
        if (_paint == paint) return;
        _paint = paint;
        foreach (var mine in _own.Values) mine.SetShaderParameter("painted", paint);
        foreach (var piece in _pieces)
            for (int s = 0; s < piece.Worn.Length; s++)
                if (piece.Worn[s] is ShaderMaterial look && !_own.ContainsValue(look)) piece.On.SetSurfaceOverrideMaterial(s, piece.Worn[s] = Own(look));
    }

    public void Set(StringName what, Vector4 to) { foreach (var piece in _pieces) if (GodotObject.IsInstanceValid(piece.On)) piece.On.SetInstanceShaderParameter(what, to); }

    // What someone put on that surface, under the marks. Null for the mesh's own
    public static StandardMaterial3D Under(MeshInstance3D on, int s = 0)
    {
        var now = on.GetSurfaceOverrideMaterial(s);
        if (now is ShaderMaterial look && Mine.TryGetValue(look, out var plain)) now = plain;
        return now == on.Mesh.SurfaceGetMaterial(s) ? null : now as StandardMaterial3D;
    }

    // Nobody wears these any more
    public void Undress() { foreach (var look in _own.Values) Mine.Remove(look); _own.Clear(); }

    // Null for one with more to it than a picture, a colour and a dye: those stay as they are
    private static ShaderMaterial For(StandardMaterial3D plain, Material source, bool plate = false)
    {
        if (Made.TryGetValue(plain, out var look)) return look;
        if (plain.NormalEnabled || plain.EmissionEnabled || plain.Transparency != BaseMaterial3D.TransparencyEnum.Disabled || plain.NextPass != null) return Made[plain] = null;
        bool both = plain.CullMode == BaseMaterial3D.CullModeEnum.Disabled;
        look = new ShaderMaterial { ResourceName = plain.ResourceName, Shader = plate ? _plate ??= GD.Load<Shader>(Folder + "body_marks_plate.gdshader") : both ? _both ??= GD.Load<Shader>(Folder + "body_marks_two_sided.gdshader") : _one ??= GD.Load<Shader>(Folder + "body_marks.gdshader") };
        look.SetShaderParameter("skin", plain.AlbedoTexture);
        look.SetShaderParameter("tint", plain.AlbedoColor);
        look.SetShaderParameter("rough", plain.Roughness);
        look.SetShaderParameter("marks", Marks);
        if (plate) look.SetShaderParameter("metal", plain.Metallic);
        var face = BodyChart.FaceOf(source);
        look.SetShaderParameter("under", face.Under ?? new(0.71f, 0.61f, 0.54f));
        if (face.Eyes.Length > 0)
        {
            Vector4 Box(Rect2 r) => new(r.GetCenter().X, r.GetCenter().Y, r.Size.X * 0.5f, r.Size.Y * 0.5f);
            look.SetShaderParameter("eye_a", Box(face.Eyes[0]));
            look.SetShaderParameter("eye_b", Box(face.Eyes[^1]));
        }
        if (plain.DetailEnabled && plain.DetailAlbedo is { } dye) look.SetShaderParameter("dye", Dye(plain.DetailMask, dye));
        Mine[look] = plain;
        return Made[plain] = look;
    }

    // The dye where the mask lets it through and white elsewhere, in one picture
    private static ImageTexture Dye(Texture2D mask, Texture2D dye)
    {
        if (Dyes.TryGetValue((mask, dye), out var both)) return both;
        var color = Flat(dye.GetImage(), Image.Format.Rgb8);
        if (mask == null) return Dyes[(mask, dye)] = ImageTexture.CreateFromImage(color);
        var through = Flat(mask.GetImage(), Image.Format.L8);
        int wide = through.GetWidth(), high = through.GetHeight();
        byte[] m = through.GetData(), c = color.GetData(), to = new byte[wide * high * 3];
        for (int y = 0; y < high; y++)
            for (int x = 0; x < wide; x++)
            {
                int i = y * wide + x, from = (y * color.GetHeight() / high * color.GetWidth() + x * color.GetWidth() / wide) * 3;
                for (int k = 0; k < 3; k++) to[i * 3 + k] = (byte)(255 + (c[from + k] - 255) * m[i] / 255);
            }
        return Dyes[(mask, dye)] = ImageTexture.CreateFromImage(Image.CreateFromData(wide, high, false, Image.Format.Rgb8, to));
    }

    private static Image Flat(Image image, Image.Format format)
    {
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(format);
        return image;
    }
}

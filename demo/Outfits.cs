using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

public enum Outfit { Fitted, LabCoat }

// What KORI wears. Every outfit is a mesh for the one skeleton in kori.glb, so changing clothes swaps the mesh and leaves
// the clips, the weapons and the springs as they are. The fitted one shows the body's own shape: nothing pokes through unseen.
public static class Outfits
{
    public static readonly string[] Names = ["Fitted top and leggings", "Lab coat"];
    private static readonly string[] Files = ["res://demo/models/kori_fitted.glb", "res://demo/models/kori.glb"];

    // The first of each is no pick: the class's color, or the outfit's own without a class
    public static readonly (string Name, Color Color)[] Tops =
    [
        ("Class color", new(0.45f, 0.55f, 0.72f)), ("Slate", new(0.45f, 0.55f, 0.72f)), ("White", new(0.95f, 0.95f, 0.95f)), ("Black", new(0.13f, 0.13f, 0.15f)),
        ("Crimson", new(0.72f, 0.14f, 0.18f)), ("Teal", new(0.12f, 0.58f, 0.56f)), ("Violet", new(0.5f, 0.34f, 0.72f)), ("Gold", new(0.9f, 0.68f, 0.2f)),
    ];
    public static readonly (string Name, Color Color)[] Leggings =
    [
        ("Charcoal", new(0.24f, 0.25f, 0.3f)), ("Grey", new(0.55f, 0.56f, 0.6f)), ("Navy", new(0.14f, 0.2f, 0.4f)), ("Plum", new(0.36f, 0.16f, 0.34f)), ("Moss", new(0.3f, 0.38f, 0.22f)), ("Sand", new(0.75f, 0.66f, 0.5f)),
    ];

    // Where the suit is on the fitted texture, front and back, and where its leggings are (tools/kori/low.py prints them)
    private static readonly Rect2I[] Suit = [new(648, 0, 318, 465), new(0, 465, 318, 465)], Legs = [new(712, 165, 190, 300), new(64, 630, 190, 300)];
    private const int Texture = 1024, Small = 512;

    // Where the models have skin, hair and eyes on their textures, for the marks on them. Taken from the pictures themselves, in pixels
    public static void Chart()
    {
        static Rect2[] On(float size, params Rect2[] all) => all.Select(r => new Rect2(r.Position / size, r.Size / size)).ToArray();
        Rect2[] eyes = On(Texture, new(48, 172, 86, 48), new(190, 172, 86, 48));
        var kori = new Color(0.93f, 0.83f, 0.77f);
        BodyChart.Faces["kori_fitted_0"] = new(On(Texture, new(0, 0, 648, 353), new(734, 465, 276, 92)), On(Texture, new Rect2(318, 465, 416, 208)), eyes, kori);
        BodyChart.Faces["kori_0"] = new(On(Texture, new(0, 0, 648, 353), new(170, 724, 300, 100)), On(Texture, new Rect2(528, 362, 416, 208)), eyes, kori);
        BodyChart.Faces["soldier_HeadTexture"] = new([], [], On(256, new Rect2(6, 72, 60, 36)));
        BodyChart.Faces["soldier_BootsAndSkinTexture"] = new(On(256, new Rect2(116, 156, 140, 100)), [], []);
    }
    private static Rect2I Shrunk(Rect2I at) => new(at.Position * Small / Texture, at.Size * Small / Texture);

    private static readonly Dictionary<Outfit, (Mesh Mesh, Skin Skin)> Sewn = new();
    private static readonly Dictionary<(Color, Color), StandardMaterial3D> Dyed = new();
    private static ImageTexture _mask;

    // classColor is null without a class
    public static void Wear(Node3D model, Outfit outfit, int top, int legs, Color? classColor)
    {
        if (model.FindChild("KORI", true, false) is not MeshInstance3D body) return;
        var (mesh, skin) = Sew(outfit);
        if (body.Mesh != mesh)
        {
            body.SetSurfaceOverrideMaterial(0, null);
            (body.Mesh, body.Skin) = (mesh, skin);
        }
        foreach (var springs in model.FindChildren("CoatSprings", "SpringBoneSimulator3D", true, false).Cast<SpringBoneSimulator3D>()) springs.Active = outfit == Outfit.LabCoat;
        Color? picked = top > 0 ? Tops[top].Color : classColor;
        if (outfit == Outfit.LabCoat) CombatDummy.Dress(model, picked);
        else body.SetSurfaceOverrideMaterial(0, Dye(mesh, picked ?? Tops[0].Color, Leggings[legs].Color));
    }

    private static (Mesh, Skin) Sew(Outfit outfit)
    {
        if (Sewn.TryGetValue(outfit, out var sewn)) return sewn;
        var model = GD.Load<PackedScene>(Files[(int)outfit]).Instantiate();
        var body = (MeshInstance3D)model.FindChild("KORI", true, false);
        sewn = Sewn[outfit] = (body.Mesh, body.Skin);
        model.Free();
        return sewn;
    }

    // The suit is painted white, so a dye goes on as it is and the shading stays
    private static StandardMaterial3D Dye(Mesh mesh, Color top, Color legs)
    {
        if (Dyed.TryGetValue((top, legs), out var paint)) return paint;
        if (_mask == null)
        {
            var mask = Image.CreateEmpty(Small, Small, false, Image.Format.L8);
            foreach (var cell in Suit) mask.FillRect(Shrunk(cell), Colors.White);
            _mask = ImageTexture.CreateFromImage(mask);
        }
        var dye = Image.CreateEmpty(Small, Small, false, Image.Format.Rgb8);
        dye.Fill(top);
        foreach (var cell in Legs) dye.FillRect(Shrunk(cell), legs);
        paint = (StandardMaterial3D)mesh.SurfaceGetMaterial(0).Duplicate();
        (paint.DetailEnabled, paint.DetailBlendMode, paint.DetailMask, paint.DetailAlbedo) = (true, BaseMaterial3D.BlendModeEnum.Mul, _mask, ImageTexture.CreateFromImage(dye));
        return Dyed[(top, legs)] = paint;
    }
}

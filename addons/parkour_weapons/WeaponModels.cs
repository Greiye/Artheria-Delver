using System;
using Godot;

namespace ParkourWeapons;

// Simple built-in models and sounds; the sword and the knife are imported. -Z is forward, +Y is up.
public static class WeaponModels
{
    private static StandardMaterial3D Paint(float grey, float metal) => new() { AlbedoColor = new Color(grey, grey, grey * 1.05f), Metallic = metal, Roughness = 0.45f };

    private static void Box(Node3D parent, Vector3 size, Vector3 at, Material paint, float pitch = 0f) =>
        parent.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = paint }, Position = at, Rotation = new Vector3(pitch, 0f, 0f) });

    public static Node3D Pistol()
    {
        var gun = new Node3D { Name = "Pistol" };
        var dark = Paint(0.1f, 0.6f);
        Box(gun, new(0.028f, 0.034f, 0.19f), new(0f, 0.05f, -0.055f), dark);
        Box(gun, new(0.024f, 0.022f, 0.15f), new(0f, 0.024f, -0.045f), Paint(0.16f, 0.2f));
        Box(gun, new(0.026f, 0.11f, 0.045f), new(0f, -0.03f, 0.02f), Paint(0.07f, 0f), 0.25f);
        Box(gun, new(0.008f, 0.006f, 0.05f), new(0f, -0.012f, -0.035f), dark);
        Box(gun, new(0.004f, 0.01f, 0.006f), new(0f, 0.071f, -0.14f), dark);
        return gun;
    }

    public static readonly Vector3 Muzzle = new(0f, 0.05f, -0.16f);

    public static Node3D Knife() => Named("Knife", Part("dagger", Forward.Scaled(Vector3.One * 0.85f)));

    // A short sledgehammer, held near the end
    public static Node3D Hammer()
    {
        var hammer = new Node3D { Name = "Hammer" };
        var iron = Paint(0.3f, 0.8f);
        Box(hammer, new(0.03f, 0.036f, 0.62f), new(0f, 0f, -0.22f), new StandardMaterial3D { AlbedoColor = new Color(0.4f, 0.26f, 0.14f), Roughness = 0.8f });
        Box(hammer, new(0.09f, 0.21f, 0.09f), new(0f, 0f, -0.52f), iron);
        Box(hammer, new(0.1f, 0.03f, 0.1f), new(0f, 0.1f, -0.52f), iron);
        Box(hammer, new(0.1f, 0.03f, 0.1f), new(0f, -0.1f, -0.52f), iron);
        return hammer;
    }

    // Four separate parts. Long enough in the grip for a second hand, and the point where the fighting counts on it (BladePose.Tip)
    public static Node3D Sword() => Named("Sword", Part("longsword", Forward, "blade"), Part("longsword", Forward, "guard"), Part("longsword", Forward, "grip"), Part("longsword", Forward, "pommel"));

    // Models made in Marmor (models/*.marmor, tools/gen_weapon_models.mjs) stand up +Y from the hand with the edge toward +X.
    // This lays them along -Z, edge down
    public static readonly Basis Forward = new(Vector3.Down, Vector3.Forward, Vector3.Right);

    // One group of parts of such a model, in its wood, metal and leather
    public static MeshInstance3D Part(string model, Basis turn, string part = "all")
    {
        var scene = GD.Load<PackedScene>($"res://addons/parkour_weapons/models/{model}.glb").Instantiate();
        var made = new MeshInstance3D { Name = part, Mesh = scene.GetNode<MeshInstance3D>(part).Mesh, Basis = turn };
        scene.Free();
        for (int i = 0; i < made.Mesh.GetSurfaceCount(); i++) made.SetSurfaceOverrideMaterial(i, MadeOf(made.Mesh.SurfaceGetMaterial(i).ResourceName));
        return made;
    }

    private static readonly System.Collections.Generic.Dictionary<string, StandardMaterial3D> Stuffs = new();
    private static StandardMaterial3D MadeOf(string stuff)
    {
        if (Stuffs.TryGetValue(stuff, out var paint)) return paint;
        bool metal = stuff == "metal";
        return Stuffs[stuff] = new StandardMaterial3D
        {
            ResourceName = stuff, AlbedoTexture = GD.Load<Texture2D>($"res://addons/parkour_weapons/models/{stuff}.png"), VertexColorUseAsAlbedo = true,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps,
            Metallic = metal ? 0.4f : 0f, Roughness = metal ? 0.4f : 0.85f,     // all metal would be black where there is nothing to reflect
        };
    }

    private static Node3D Named(string name, params Node3D[] parts)
    {
        var whole = new Node3D { Name = name };
        foreach (var part in parts) whole.AddChild(part);
        return whole;
    }

    // Puts a weapon in a hand of a Mixamo-style skeleton, in metres whatever the skeleton's scale
    public static Node3D InHand(Skeleton3D skeleton, Node3D weapon, string side = "Right")
    {
        int Bone(string ending) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }
        int hand = Bone(side + "Hand");
        float scale = skeleton.GlobalBasis.Scale.X;
        Transform3D wrist = skeleton.GetBoneGlobalRest(hand);
        Vector3 along = (wrist.Origin - skeleton.GetBoneGlobalRest(Bone(side + "ForeArm")).Origin).Normalized(), thumb = ParkourMovement.HandIK.Thumb(along);
        var grip = new Transform3D(new Basis(along.Cross(thumb), thumb, -along) * Basis.FromScale(Vector3.One / scale), wrist.Origin + along * (0.09f / scale));
        var holder = new BoneAttachment3D { BoneName = skeleton.GetBoneName(hand) };
        skeleton.AddChild(holder);
        holder.AddChild(weapon);
        weapon.Transform = wrist.AffineInverse() * grip;
        return weapon;
    }

    public static AudioStreamWav Shot() => Noise(0.35f, 16f, 0.9f, 90f);
    public static AudioStreamWav Thunk() => Noise(0.12f, 45f, 0.5f, 160f);

    private static AudioStreamWav Noise(float seconds, float decay, float volume, float hum)
    {
        const int rate = 22050;
        var random = new Random(1);
        var data = new byte[(int)(seconds * rate) * 2];
        float smooth = 0f;
        for (int i = 0; i < data.Length / 2; i++)
        {
            float t = i / (float)rate;
            smooth = Mathf.Lerp(smooth, (float)random.NextDouble() * 2f - 1f, 0.5f);
            float v = Mathf.Clamp((smooth * 1.4f + 0.5f * Mathf.Sin(Mathf.Tau * hum * t)) * Mathf.Exp(-decay * t) * volume, -1f, 1f);
            BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)(v * 32000f));
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = data };
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The bags, and what hangs on the outside of them, on a body: the player's and the one in the pack's screen. Metres from a bone, the body facing -Z.
public partial class PackGear : Node
{
    public Func<string> InHand { get; init; }       // that one is not also on the body

    private readonly List<(string Id, BoneAttachment3D On)> _worn = [];

    public void Wear(Skeleton3D skeleton, IReadOnlyCollection<PackKind> bags, IEnumerable<(PackPlace Place, PackKind Kind)> outside)
    {
        foreach (var (_, on) in _worn) { on.GetParent()?.RemoveChild(on); on.QueueFree(); }
        _worn.Clear();
        float deep = bags.Any(b => b.Id == "backpack") ? 0.32f : bags.Any(b => b.Id == "light_pack") ? 0.26f : 0.15f;     // how far back a thing on the back lies
        foreach (var bag in bags)
        {
            var (bone, at) = bag.Bag.On switch { "waist" => ("Hips", new Vector3(0f, 0.04f, 0f)), "thigh" => ("RightUpLeg", new Vector3(0.09f, -0.2f, 0f)), _ => ("Spine2", new Vector3(0f, -0.08f, 0.19f)) };
            Put(skeleton, bag.Id, bag.Model(), bone, new Transform3D(Basis.Identity, at));
        }
        foreach (var (place, kind) in outside)
        {
            var model = kind.Model();
            var around = PackKind.Around(model);
            model.Position -= around.GetCenter();
            var holder = new Node3D();
            holder.AddChild(model);
            float half = around.Size.Y * 0.5f;
            var (bone, at, turn) = place.Id switch
            {
                "hipL" => ("Hips", new Vector3(-0.22f, 0.06f - half, 0.03f), new Vector3(Mathf.Pi - 0.25f, 0f, 0f)),     // point down and back
                "hipR" => ("Hips", new Vector3(0.22f, 0.02f - half, 0.03f), new Vector3(Mathf.Pi - 0.25f, 0f, 0f)),
                "back" => ("Spine2", new Vector3(0f, -0.1f, deep), new Vector3(0f, 0f, -0.65f)),
                "sideL" => ("Spine2", new Vector3(-0.21f, -0.12f, 0.19f), Vector3.Zero),
                _ => ("Spine2", new Vector3(0.21f, -0.12f, 0.19f), Vector3.Zero),
            };
            Put(skeleton, kind.Id, holder, bone, new Transform3D(Basis.FromEuler(turn), at));
        }
    }

    private void Put(Skeleton3D skeleton, string id, Node3D model, string bone, Transform3D where)
    {
        int index = Enumerable.Range(0, skeleton.GetBoneCount()).FirstOrDefault(i => skeleton.GetBoneName(i).EndsWith(bone));
        var on = new BoneAttachment3D { Name = $"Gear_{id}", BoneName = skeleton.GetBoneName(index) };
        skeleton.AddChild(on);
        on.AddChild(model);
        // The skeleton is made facing +Z, and in its own scale
        float scale = skeleton.GlobalBasis.Scale.X;
        var rest = skeleton.GetBoneGlobalRest(index);
        var body = new Basis(Vector3.Up, Mathf.Pi);
        model.Transform = rest.AffineInverse() * new Transform3D(body * where.Basis * Basis.FromScale(Vector3.One / scale), rest.Origin + body * where.Origin / scale) * model.Transform;
        _worn.Add((id, on));
    }

    public override void _Process(double delta)
    {
        if (InHand == null) return;
        string held = InHand();
        foreach (var (id, on) in _worn) on.Visible = id != held;
    }

    private static readonly Color Canvas = new(0.23f, 0.27f, 0.18f), Leather = new(0.27f, 0.17f, 0.09f);

    private static Node3D Made(params (Vector3 At, Vector3 Size, Color Color)[] boxes)
    {
        var all = new Node3D();
        foreach (var (at, size, color) in boxes)
            all.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.9f } }, Position = at });
        return all;
    }

    public static Node3D Belt() => Made((new(0f, 0f, -0.115f), new(0.3f, 0.05f, 0.02f), Leather), (new(0f, 0f, 0.125f), new(0.3f, 0.05f, 0.02f), Leather),
        (new(-0.155f, 0f, 0.005f), new(0.02f, 0.05f, 0.26f), Leather), (new(0.155f, 0f, 0.005f), new(0.02f, 0.05f, 0.26f), Leather), (new(0f, 0f, -0.13f), new(0.07f, 0.06f, 0.015f), new(0.6f, 0.5f, 0.25f)));

    public static Node3D Pouch() => Made((Vector3.Zero, new(0.07f, 0.17f, 0.12f), Canvas), (new(0.005f, 0.065f, 0f), new(0.08f, 0.05f, 0.13f), Leather), (new(-0.03f, 0.11f, 0f), new(0.015f, 0.08f, 0.03f), Leather));

    public static Node3D LightPack() => Made((Vector3.Zero, new(0.26f, 0.3f, 0.11f), Canvas), (new(0f, 0.11f, 0.01f), new(0.27f, 0.09f, 0.12f), Leather));

    public static Node3D Backpack() => Made((Vector3.Zero, new(0.34f, 0.44f, 0.17f), Canvas), (new(0f, 0.17f, 0.01f), new(0.35f, 0.12f, 0.19f), Leather),
        (new(0f, -0.08f, 0.1f), new(0.24f, 0.18f, 0.05f), Canvas), (new(0f, 0.27f, 0f), new(0.3f, 0.09f, 0.12f), Leather));
}

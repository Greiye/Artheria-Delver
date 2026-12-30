using Godot;

// Mesh2Motion's horse (CC0) with a saddle, facing -Z, its hooves at the origin
public static class HorseModel
{
    public const string Path = "res://demo/open_world/models/horse.glb";

    public static Node3D Make()
    {
        var holder = new Node3D { Name = "Model" };
        var model = GD.Load<PackedScene>(Path).Instantiate<Node3D>();
        holder.AddChild(model);
        model.Rotation = new(0f, Mathf.Pi, 0f);
        return holder;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// Draw calls by name, for the list under the counter. Godot knows three kinds exactly: the scene, the shadows and the UI.
// What they are (people, buildings, trees...) it does not know, so everything drawn is sorted into a group by what it hangs under and how it is called.
// Two numbers per group: an estimate of what is on screen now (surfaces in view; Godot may merge some), and, after Measure,
// exactly how far the whole count falls with that group hidden, its shadows included.
public static class DrawGroups
{
    public static readonly string[] Names = ["People", "Buildings", "Trees and plants", "Props", "Vehicles", "Ground", "Effects"];
    public const int People = 0, Buildings = 1, Plants = 2, Props = 3, Vehicles = 4, Ground = 5, Effects = 6;

    private static readonly string[] PlantWords = ["tree", "pine", "bush", "grass", "fern", "vine", "leaf", "leaves", "plant", "flower", "ivy", "moss", "trunk", "hedge", "reed", "crop", "wheat"];
    private static readonly string[] VehicleWords = ["jeep", "wagon", "cart", "boat", "ferry", "motorcycle", "bike", "vehicle", "wheel", "horse", "lift"];
    private static readonly string[] GroundWords = ["ground", "terrain", "floor", "cobble", "road", "path", "water", "river", "sea", "grassland", "field", "land", "far_", "cell"];
    private static readonly string[] BuildingWords = ["wall", "house", "roof", "tower", "arch", "building", "gate", "door", "window", "stair", "bridge", "church", "tavern", "shop", "temple", "pillar", "column", "battlement", "yard", "arcade", "cave", "rock", "cliff", "room", "hall", "beam", "fence"];

    // The group of one drawn thing: the nearest thing above it that says what it is
    public static int Of(Node drawn)
    {
        if (drawn is GpuParticles3D or CpuParticles3D or Label3D or SpriteBase3D or Decal) return Effects;
        if (drawn is BlobShadows) return People;
        if (drawn.Name == "JoinedThings") return Props;        // a cell's small things, its trees and fences among them
        // Not the scene itself or what holds it: a yard is not a wall because it is called one
        var top = drawn.GetTree().Root;
        for (Node at = drawn; at != null && at != top && at.GetParent() != top && at.SceneFilePath != "res://demo/parkour_test.tscn"; at = at.GetParent())
        {
            if (at is Skeleton3D or CharacterBody3D) return People;
            if (at is VehicleBody3D) return Vehicles;
            if (at is MultiMeshInstance3D) { if (Has(at, GroundWords)) return Ground; if (!Has(at, BuildingWords)) return Plants; }
            string kind = at.GetType().Name;
            if (kind is "Building" or "BuildingPiece" || kind.StartsWith("Building")) return Buildings;
            if (Has(at, VehicleWords)) return Vehicles;
            if (Has(at, PlantWords)) return Plants;
            if (Has(at, GroundWords)) return Ground;
            if (Has(at, BuildingWords)) return Buildings;
        }
        return Props;
    }

    private static bool Has(Node node, string[] words)
    {
        string name = node.Name.ToString().ToLowerInvariant(), kind = node.GetType().Name.ToLowerInvariant();
        foreach (var word in words) if (name.Contains(word) || kind.Contains(word)) return true;
        return false;
    }

    // Everything that is drawn in the 3D world, sorted
    public static List<GeometryInstance3D>[] Sort(SceneTree tree)
    {
        var groups = Names.Select(_ => new List<GeometryInstance3D>()).ToArray();
        foreach (var node in tree.Root.FindChildren("*", "GeometryInstance3D", true, false)) groups[Of(node)].Add((GeometryInstance3D)node);
        return groups;
    }

    // Surfaces of it that the camera has in view: one draw call each, unless Godot merges them
    public static int[] OnScreen(List<GeometryInstance3D>[] groups, Camera3D camera)
    {
        var counts = new int[Names.Length];
        if (camera == null) return counts;
        var planes = camera.GetFrustum();
        for (int g = 0; g < groups.Length; g++)
            foreach (var drawn in groups[g])
            {
                if (!GodotObject.IsInstanceValid(drawn) || !drawn.IsInsideTree() || !drawn.IsVisibleInTree()) continue;
                var box = drawn.GlobalTransform * drawn.GetAabb();
                Vector3 middle = box.GetCenter();
                float radius = box.Size.Length() * 0.5f;
                bool inView = true;
                foreach (var plane in planes) if (plane.DistanceTo(middle) > radius) { inView = false; break; }
                if (inView) counts[g] += Surfaces(drawn);
            }
        return counts;
    }

    private static int Surfaces(GeometryInstance3D drawn) => drawn switch
    {
        MeshInstance3D { Mesh: { } mesh } => mesh.GetSurfaceCount(),
        MultiMeshInstance3D { Multimesh.Mesh: { } mesh } => mesh.GetSurfaceCount(),
        _ => 1,
    };

    // Hides one group at a time for a few frames and writes down how far the count of the whole frame falls. It flickers: for testing only
    public static async Task<int[]> Measure(Node host, List<GeometryInstance3D>[] groups)
    {
        var tree = host.GetTree();
        async Task<int> Count()
        {
            for (int i = 0; i < 4; i++) await host.ToSignal(tree, SceneTree.SignalName.ProcessFrame);       // the count is of the frame drawn last
            return (int)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        }
        var falls = new int[Names.Length];
        int all = await Count();
        for (int g = 0; g < groups.Length; g++)
        {
            var shown = groups[g].Where(d => GodotObject.IsInstanceValid(d) && d.Visible).ToList();
            foreach (var drawn in shown) drawn.Visible = false;
            falls[g] = Math.Max(0, all - await Count());
            foreach (var drawn in shown) if (GodotObject.IsInstanceValid(drawn)) drawn.Visible = true;
        }
        await Count();
        return falls;
    }
}

using System.Linq;
using System.Threading.Tasks;
using Godot;
using SceneTuning;

// What the tuning may and may not touch, headless.
public partial class SceneTuningTest : Node
{
    private int _failures;

    public override async void _Ready()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Frames(3);
        Chapter1.Open(player, 5);
        await Frames(10);
        var intro = map.GetNode<DelveIntro>("DelveIntro");

        Check("Occlusion culling is on", GetViewport().UseOcclusionCulling);
        var occluders = intro.GetNode("Occluders").GetChildren().OfType<OccluderInstance3D>().ToArray();
        Check("The street, the tavern and the temple have occluders", occluders.Length > 40, $"{occluders.Length}");
        var walls = intro.FindChildren("*", "CollisionShape3D", true, false).Cast<CollisionShape3D>().Where(s => s.Shape is BoxShape3D && s.GetParent().GetScript().Obj == null).ToArray();
        Check("Each one lies inside a wall", occluders.All(o => walls.Any(w => w.GlobalPosition.IsEqualApprox(o.GlobalPosition) && ((BoxShape3D)w.Shape).Size > ((BoxOccluder3D)o.Occluder).Size)));
        foreach (var door in intro.GetChildren().OfType<CampaignDoor>())
            Check($"{door.Name} has none, so it can be seen through when open", occluders.All(o => o.GlobalPosition.DistanceTo(door.GlobalPosition + Vector3.Up * 1.25f) > 0.3f));

        var small = intro.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Where(m => m.VisibilityRangeEnd > 0f).ToArray();
        Check("Small things go with the distance, big ones never", small.Length > 0 && small.All(m => (m.GlobalTransform * m.GetAabb()).GetLongestAxisSize() < 0.7f), $"{small.Length}");
        Check("Nobody loses a limb to it", small.All(m => m.GetParent() is not Skeleton3D));

        var crowd = intro.FindChildren("*", "", true, false).OfType<SparseAnimation>().ToArray();
        int steps = crowd.Sum(c => c.Steps);
        await Frames(30);
        Check("Townsfolk nobody sees don't animate", crowd.Length > 15 && crowd.Sum(c => c.Steps) == steps, $"{crowd.Length} people");     // headless, nothing is seen
        var walker = intro.GetChildren().OfType<Townsfolk>().First(t => t.To != null);
        Vector3 from = walker.Position;
        await Frames(120);
        Check("They walk on all the same", walker.Position.DistanceTo(from) > 0.5f);

        var sun = map.GetNode<DirectionalLight3D>("Sun");
        Check("The sun keeps its shadow, over a shorter reach", sun.ShadowEnabled && sun.DirectionalShadowMaxDistance == 60f);
        Check("The camera stops where the fog is solid", player.Camera.Camera.Far >= map.GetNode<WorldEnvironment>("WorldEnvironment").Environment.FogDepthEnd, $"{player.Camera.Camera.Far}");
        intro.Free();
        Check("And off again once the place is gone", !GetViewport().UseOcclusionCulling);
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok, string more = "")
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(more == "" ? "" : $" ({more})")}");
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// The wood in the open world: what its trees cost, what stands where, and climbing a lookout by its holds.
//   godot --headless --fixed-fps 60 --path . res://tests/forest_test.tscn
public partial class ForestTest : OpenWorldProbe
{
    private static bool Trace => OS.GetCmdlineUserArgs().Contains("trace");

    protected override async Task Run()
    {
        // The budget: near, 26 m, 70 m
        foreach (string name in new[] { "tree_tall", "tree_broad", "tree_low", "tree_pine" })
        {
            var mesh = ImporterMesh.FromMesh(GD.Load<ArrayMesh>($"{Forest.Folder}/{name}.res"));
            int near = 0, far = 0, levels = 9;
            for (int i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                near += mesh.GetSurfaceArrays(i)[(int)Mesh.ArrayType.Index].AsInt32Array().Length / 3;
                levels = Math.Min(levels, mesh.GetSurfaceLodCount(i));
                far += mesh.GetSurfaceLodIndices(i, mesh.GetSurfaceLodCount(i) - 1).Length / 3;
            }
            Check($"{name} keeps to the budget", near <= 1000 && far <= 60 && levels == 2, $"{near} near, {far} far, {levels} levels");
        }

        Player.GoTo(World.At(50f, 0.1f, 14f), 0.9f, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(30);
        var wood = World.Cells.Root(new(0, 0));
        var trees = wood.GetChildren().OfType<StaticBody3D>().Where(n => n.Name.ToString().StartsWith("Tree")).ToArray();
        Check("the wood stands", trees.Length > 40, $"{trees.Length} trees");
        Check("one blade patch for all the grass", wood.GetChildren().OfType<MultiMeshInstance3D>().Select(g => g.Multimesh).Distinct().Count() == 1 && wood.GetChildren().OfType<MultiMeshInstance3D>().First().Multimesh.InstanceCount > 1000);
        Check("the path is clear", await GoBy([new(47f, 0f, 18f), new(38f, 0f, 27f), new(33f, 0f, 36f), new(34f, 0f, 46f), new(41f, 0f, 55f)], false, 1.5f, 12f));
        Loose();

        bool before = Player.Motor.LimbClimbing;
        var lookouts = GetTree().GetNodesInGroup("climb_tree").Cast<Node3D>().OrderBy(n => n.Name.ToString()).ToArray();
        Check("three lookouts", lookouts.Length == 3);
        foreach (var tree in lookouts)
        {
            Vector3 out_ = tree.GlobalBasis.Z, foot = tree.GlobalPosition + out_ * 1.1f;
            Player.GoTo(foot + Vector3.Up * 0.05f, Mathf.Atan2(out_.X, out_.Z), 8);
            await Frames(20);
            Check($"{tree.Name}: limb climbing is on beside it", Player.Motor.LimbClimbing);
            Input.ActionPress(ButtonMap.Id("forward")); Input.ActionPress(ButtonMap.Id("jump"));
            await Frames(4);
            Input.ActionRelease(ButtonMap.Id("jump"));
            bool held = await Until(() => Player.Motor.IsLimbClimbing, 1.5f);
            bool up = false;
            for (int i = 0; i < 1500 && !up; i++)
            {
                // A jump takes one from hanging on the edge up on to the boards
                if (Player.Motor.IsOnLedge && i % 30 == 0) Input.ActionPress(ButtonMap.Id("jump")); else Input.ActionRelease(ButtonMap.Id("jump"));
                if (Trace && i > 500 && i % 20 == 0) GD.Print($"      {Player.GlobalPosition.Y:0.00} limb {Player.Motor.IsLimbClimbing} ledge {Player.Motor.IsOnLedge} mantle {Player.Motor.IsMantling} grip {Player.Motor.Grip:0.00} floor {Player.IsOnFloor()}");
                await Frames(1);
                up = Player.IsOnFloor() && Player.GlobalPosition.Y > tree.GlobalPosition.Y + 5.4f;
            }
            Loose();
            await Frames(30);
            Check($"{tree.Name}: climbed by its holds to the boards", held && up && Player.GlobalPosition.Y > tree.GlobalPosition.Y + 5.4f, $"held {held}, at {Player.GlobalPosition.Y - tree.GlobalPosition.Y:0.0} m");
        }
        Player.GoTo(World.At(33f, 0.1f, 46f), 0f, 8);
        await Frames(10);
        Check("and as it was away from them", Player.Motor.LimbClimbing == before);

        foreach (var segment in Enum.GetValues<Segment>()) { World.WakeTo(segment); await Frames(5); }
        var root = GetTree().Root;
        var was = (root.Scaling3DScale, root.Scaling3DMode);
        PixelLook.On = true;
        await Frames(2);
        Check("whole-screen pixels are whole", Mathf.IsZeroApprox(1f / root.Scaling3DScale % 1f) && root.Scaling3DMode == Viewport.Scaling3DModeEnum.Nearest);
        PixelLook.On = false;
        await Frames(2);
        Check("and go again", (root.Scaling3DScale, root.Scaling3DMode) == was && !PixelLook.On);
    }
}

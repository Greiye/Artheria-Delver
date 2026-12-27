using System.Threading.Tasks;
using Godot;

namespace WeaponCrafting;

// Renders the weapon bench for visual checks:
//   godot --path . res://tests/crafting_bench_capture.tscn -- --out=<dir>
// Saves the bench with a falchion ghost over a steel ingot, before and after the
// shape is sufficient (live name change), at 1920x1080.
public partial class CraftingBenchCapture : Node
{
    public override async void _Ready()
    {
        string outDir = "user://crafting-bench-capture";
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--out=")) outDir = arg["--out=".Length..];
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(outDir));
        GetWindow().Size = new Vector2I(1920, 1080);
        var bench = new WeaponBench { Folder = "user://capture_weapons" };
        AddChild(bench);
        for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        bench.Take(Blank.Billet, "ash");
        bench.SawAt(-0.19);   // 12 cm grip, so the shape judges like a sword
        var ingot = bench.Take(Blank.Ingot, "steel");
        bench.SetGhostTarget("falchion");
        await Shot(outDir, "01-ghost-target-ingot");

        bench.HeatForge();
        for (int i = 0; i < 6; i++) bench.DrawBench();
        bench.FlattenBench(); bench.FlattenBench();
        bench.GrindBench();
        await Shot(outDir, "02-drawn-straight-blade");

        bench.BendBench(1); bench.BendBench(1); bench.BendBench(1);
        GD.Print($"live name {bench.LiveFormName}, ghost {bench.GhostSimilarity:F0}%");
        await Shot(outDir, "03-falchion-sufficient");

        bench.Take(Blank.Board, "oak");
        bench.SetGhostTarget("heater shield");
        await Shot(outDir, "04-shield-board-ghost");
        GetTree().Quit(0);
    }

    private async Task Shot(string outDir, string name)
    {
        for (int i = 0; i < 40; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string path = $"{outDir}/{name}.png";
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print("saved " + ProjectSettings.GlobalizePath(path));
    }
}

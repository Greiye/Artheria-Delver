using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Soak: 24 automated Chapter 1 loops, varied haggle/push/death/slow-time, state-leak checks.
// Run: godot --headless --fixed-fps 60 --path . res://tests/chapter1_soak_test.tscn
public partial class Chapter1SoakTest : Node
{
    private int _failures;
    private void Check(string name, bool ok, string detail = "")
    {
        if (!ok) { GD.Print("FAIL " + name + " — " + detail); _failures++; }
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "SOAK ALL PASSED" : $"SOAK {_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private static Button FindButton(Node root, string text)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is Button b && b.Text.StartsWith(text)) return b;
            if (FindButton(child, text) is { } found) return found;
        }
        return null;
    }

    private static int CountNamed(Node root, string name)
    {
        int n = root.Name == name ? 1 : 0;
        foreach (var child in root.GetChildren()) n += CountNamed(child, name);
        return n;
    }

    private async Task Run()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        await Frames(2);
        player.UseClass("Fighter");
        var self = player.Classes.Self;
        int[] chas = [8, 11, 15, 19];
        long alloc0 = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        int foes0 = -1;

        for (int run = 0; run < 24; run++)
        {
            // Fresh chapter each loop: free previous chapter + tavern, reset player state.
            map.GetNodeOrNull<Chapter1>("Chapter1")?.QueueFree();
            map.GetNodeOrNull<TavernCampaign>("TavernCampaign")?.QueueFree();
            await Frames(3);
            (self.Health, self.Stamina, self.StaminaCap) = (self.MaxHealth, 100f, 1f);
            player.SlowMotion.IsSlow = false;
            self.Stats.Charisma = chas[run % 4];
            var chapter = Chapter1.Open(player);
            await Frames(3);
            Check($"run{run} tavern", chapter.Now == Chapter1.Phase.Tavern, $"{chapter.Now}");
            Check($"run{run} fresh state", chapter.Gold == 0 && chapter.Deaths == 0 && chapter.Verbs.Count == 0 && !chapter.HasArtifact);

            chapter.BeginHaggle();
            await Frames(2);
            Check($"run{run} one haggle overlay", CountNamed(chapter, "HaggleCenter") == 1, $"{CountNamed(chapter, "HaggleCenter")}");
            var tavern = map.GetNodeOrNull<TavernCampaign>("TavernCampaign");
            Check($"run{run} no win overlay", tavern is { EndScreenShown: false });
            Check($"run{run} three loan cards", CountNamed(chapter, "HaggleCardFail") == 1
                && CountNamed(chapter, "HaggleCardPass") == 1 && CountNamed(chapter, "HaggleCardGreat") == 1);
            if (run % 2 == 0 && FindButton(chapter, "Push") is { } push) { push.EmitSignal(Button.SignalName.Pressed); await Frames(2); }
            Check($"run{run} still one overlay after push", CountNamed(chapter, "HaggleCenter") == 1);
            // Accept the rated-tier card (VN option cards replace the old Accept button).
            Button rated = null;
            void FindRated(Node n) { foreach (var c in n.GetChildren()) { if (c is Button b && b.Name == "HaggleCard" + chapter.Tier) rated = b; FindRated(c); } }
            FindRated(chapter);
            Check($"run{run} rated card enabled", rated is { Disabled: false });
            rated?.EmitSignal(Button.SignalName.Pressed);
            await Frames(3);
            Check($"run{run} floor1 loan", chapter.Now == Chapter1.Phase.Floor1 && chapter.Loan.Length >= 1, $"{chapter.Now} {string.Join(",", chapter.Loan)}");
            Check($"run{run} haggle overlay gone", CountNamed(chapter, "HaggleCenter") == 0);

            // Death on a rotating floor.
            int deathFloor = run % 3;
            if (deathFloor == 0) await Die(player, chapter, run);

            player.GlobalPosition = Chapter1.Site + new Vector3(0, 0.5f, -5);
            await Frames(8);
            Check($"run{run} artifact", chapter.HasArtifact && chapter.Now == Chapter1.Phase.Floor2, $"{chapter.Now}");
            if (run % 3 == 0) { player.SlowMotion.IsSlow = true; await Frames(30); player.SlowMotion.IsSlow = false; }
            if (deathFloor == 1) await Die(player, chapter, run);

            player.GlobalPosition = Chapter1.Site + new Vector3(0, -11f, 55);
            await Frames(8);
            player.GlobalPosition = Chapter1.Site + new Vector3(0, -8.4f, 64.6f);
            for (int i = 0; i < 4; i++) { chapter.DrainCore(); await Frames(2); }
            Check($"run{run} golem down", chapter.Now == Chapter1.Phase.Gold, $"{chapter.Now}");
            // Walk the opening (no teleport past wall): step through x 4 -> 12 at z 64.
            for (float x = 4f; x <= 12f; x += 2f) { player.GlobalPosition = Chapter1.Site + new Vector3(x, -11f, 64); await Frames(3); }
            Check($"run{run} gold via opening", chapter.Gold == 500 && chapter.Now == Chapter1.Phase.Floor3, $"{chapter.Gold} {chapter.Now}");
            if (deathFloor == 2) await Die(player, chapter, run);

            if (run == 0)
            {
                // Standing about for 31 s among the floor's enemies may cost another life.
                // Collapse timer expiry: fast-forward, all 3 seal doors should show.
                await Frames(1900);   // 31 s at fixed 60 fps: first room seals
                Check("collapse seals first room at 30s", chapter.GetNode<Node3D>("Seal0").Visible && !chapter.GetNode<Node3D>("Seal1").Visible);
            }

            player.GlobalPosition = Chapter1.Site + new Vector3(0, 0.5f, 112);
            await Frames(8);
            Check($"run{run} done cap restored", chapter.Now == Chapter1.Phase.Done && self.StaminaCap == 1f, $"{chapter.Now} cap {self.StaminaCap}");
            Check($"run{run} one hub overlay", CountNamed(chapter, "HubCenter") == 1);
            Check($"run{run} deaths counted", run == 0 ? chapter.Deaths >= 1 : chapter.Deaths == 1, $"{chapter.Deaths}");

            int foes = 0;
            foreach (var child in map.GetChildren()) if (child is ClassEnemy) foes++;
            if (foes0 < 0) foes0 = foes;
            Check($"run{run} foe count stable", foes <= foes0 + 3, $"{foes} vs first {foes0}");
            GD.Print($"run {run} ok cha={chas[run % 4]} tier={chapter.Tier} loan={chapter.Loan.Length} foes={foes}");
        }
        clock.Stop();
        long allocMb = (GC.GetAllocatedBytesForCurrentThread() - alloc0) / (1024 * 1024);
        GD.Print($"SOAK 24 runs in {clock.Elapsed.TotalSeconds:0.0}s, allocated {allocMb} MB total");
    }

    private async Task Die(DemoPlayer player, Chapter1 chapter, int run)
    {
        var self = player.Classes.Self;
        self.Take(new HitInfo { Damage = 9999f, Unblockable = true });
        await Frames(10);
        Check($"run{run} death registered", chapter.Deaths >= 1, $"{chapter.Deaths}");
        for (int i = 0; i < 600 && !self.IsAlive; i++) await Frames(10);   // out-cold respawn
        Check($"run{run} respawned alive", self.IsAlive);
    }
}

using System;
using System.Threading.Tasks;
using Godot;

// Headless Chapter 1 slice test: rules + flow Floor1 -> artifact -> Floor2 -> golem -> gold -> Floor3 -> recap.
// Run: godot --headless --fixed-fps 60 --path . res://tests/chapter1_test.tscn
public partial class Chapter1Test : Node
{
    private int _failures;
    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Run()
    {
        // Rules
        Check("Haggle tiers", Chapter1Rules.Haggle(9) == Chapter1Rules.Tier.Fail
            && Chapter1Rules.Haggle(10) == Chapter1Rules.Tier.Pass
            && Chapter1Rules.Haggle(14) == Chapter1Rules.Tier.Great);
        Check("Push risks tier", Chapter1Rules.Push(14, Chapter1Rules.Tier.Great) == Chapter1Rules.Tier.Pass
            && Chapter1Rules.Push(18, Chapter1Rules.Tier.Great) == Chapter1Rules.Tier.Great);
        Check("Loan tiers", Chapter1Rules.Loan(Chapter1Rules.Tier.Fail).Length == 1
            && Chapter1Rules.Loan(Chapter1Rules.Tier.Great).Length == 3);
        Check("Stamina caps", Chapter1Rules.StaminaCap(1) == 1f && Chapter1Rules.StaminaCap(2) == 0.6f
            && Chapter1Rules.StaminaCap(3, 0f) == 0.75f && Chapter1Rules.StaminaCap(3, 1f) == 1f);
        var (stam, hp) = Chapter1Rules.TrapHit(100f);
        Check("Trap stamina-first, no one-shot", stam == 30f && hp == 0f
            && Chapter1Rules.TrapHit(0f).Health <= 12f);
        Check("Collapse seals", Chapter1Rules.SealedRooms(0) == 0 && Chapter1Rules.SealedRooms(31) == 1
            && Chapter1Rules.SealedRooms(200) == 3);
        Check("Sentinel cap", Chapter1Rules.CanSpawnSentinel(1) && !Chapter1Rules.CanSpawnSentinel(2));
        Check("Monster AI decisions", ParkourClasses.MonsterBehavior.Decide(ParkourClasses.MonsterKind.Sentinel, 2f, 0f, 0f) == ParkourClasses.MonsterAction.TelegraphSlam
            && ParkourClasses.MonsterBehavior.Decide(ParkourClasses.MonsterKind.Sporecap, 8f, 0f, 0f) == ParkourClasses.MonsterAction.SporePuff
            && ParkourClasses.MonsterBehavior.Decide(ParkourClasses.MonsterKind.Sporecap, 8f, 0f, 0f, dead: true) == ParkourClasses.MonsterAction.DeathCloud
            && ParkourClasses.MonsterBehavior.Decide(ParkourClasses.MonsterKind.Screecher, 10f, 14f, 0f) == ParkourClasses.MonsterAction.Swoop
            && ParkourClasses.MonsterBehavior.Decide(ParkourClasses.MonsterKind.Screecher, 10f, 0f, 0f) == ParkourClasses.MonsterAction.Idle);
        Check("Noise: crouch silent, sprint loud", ParkourClasses.MonsterBehavior.NoiseRadius(1.5f, false, true) == 0f
            && ParkourClasses.MonsterBehavior.NoiseRadius(7f, true, false) == 14f);
        Check("Torch/hub/settings rules", Chapter1Rules.TorchRadius(1f) == 9f && Chapter1Rules.HubPrice("buyout") == 200
            && Chapter1Rules.TrapPower(30f) == 30f * Chapter1Rules.TrapDamageScale);

        // Flow in the real map/player
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        await Frames(2);
        player.UseClass("Fighter");
        player.Classes.Self.Stats.Charisma = 14;
        var chapter = Chapter1.Open(player);
        await Frames(5);
        Check("Starts at tavern phase", chapter.Now == Chapter1.Phase.Tavern, $"{chapter.Now}");
        chapter.BeginHaggle();
        Check("Haggle great at Cha 14", chapter.Tier == Chapter1Rules.Tier.Great);
        var tavern = map.GetNodeOrNull<TavernCampaign>("TavernCampaign");
        Check("Win overlay suppressed in chapter flow", tavern is { SuppressEndScreen: true, EndScreenShown: false });
        int cards = 0; bool ratedEnabled = false, dialogue = false, plate = false;
        void Walk(Node n) { foreach (var c in n.GetChildren()) { if (c.Name.ToString().StartsWith("HaggleCard")) { cards++; if (c is Button b && b.Name == "HaggleCardGreat" && !b.Disabled) ratedEnabled = true; } if (c.Name == "DialogueBox") dialogue = true; if (c.Name == "Nameplate") plate = true; Walk(c); } }
        Walk(chapter);
        bool portrait = false; void Walk2(Node n) { foreach (var c in n.GetChildren()) { if (c.Name == "BanditPortrait") portrait = true; Walk2(c); } } Walk2(chapter);
        Check("VN haggle: 3 cards, rated enabled, dialogue+nameplate+webm portrait", cards == 3 && ratedEnabled && dialogue && plate && portrait, $"cards {cards} portrait {portrait}");
        chapter.StartDungeon();
        await Frames(5);
        Check("Floor 1, cap 1.00, slow-time locked", chapter.Now == Chapter1.Phase.Floor1
            && player.Classes.Self.StaminaCap == 1f && !player.SlowMotion.Allowed
            && chapter.Loan.Length == 3, string.Join(",", chapter.Loan));
        Check("Cave air on the camera, sun off", player.GetViewport().GetCamera3D()?.Environment != null && !map.GetNode<DirectionalLight3D>("Sun").Visible);
        // Out of the water by a fallen slab, then the whole way in on foot: landing, plank bridge, disc.
        string stuck = "";
        foreach (var (edge, z) in new[] { (7f, -26f), (-7f, -30f), (7.6f, -8f), (-7.6f, -5.5f), (3f, 1.2f), (-3f, 1.2f), (-6.6f, -19.5f) })
        {
            float side = Mathf.Sign(edge);
            player.GoTo(Chapter1.Site + new Vector3(edge + side * 3.9f, -1.2f, z), side * Mathf.Pi / 2, player.Motor.Row.Rating);
            await Frames(20);
            float wade = player.GlobalPosition.Y;
            Input.ActionPress("forward");
            for (int i = 0; i < 240 && (player.GlobalPosition.X - Chapter1.Site.X) * side > edge * side - 0.6f; i++) await Frames(1);
            Input.ActionRelease("forward");
            var end = player.GlobalPosition - Chapter1.Site;
            if (wade > -1f || end.Y < -0.1f || end.X * side > edge * side - 0.6f) stuck += $" slab ({edge}, {z}): wade {wade:0.00}, ends {end};";
        }
        Check("Wades, and walks out up every fallen slab", stuck == "", stuck);
        player.GoTo(Chapter1.Site + new Vector3(0, 0.2f, -28), Mathf.Pi, player.Motor.Row.Rating);
        await Frames(10);
        float lowest = 0f;
        Input.ActionPress("forward");
        for (int i = 0; i < 1200 && !chapter.HasArtifact; i++) { await Frames(1); if (!chapter.HasArtifact) lowest = Mathf.Min(lowest, player.GlobalPosition.Y); }
        Input.ActionRelease("forward");
        Check("Walks the bridge to the treasure dry", chapter.HasArtifact && lowest > -0.3f, $"lowest {lowest:0.00}, at {player.GlobalPosition - Chapter1.Site}");
        await Frames(10);
        Check("Artifact -> Floor 2 drop, cap 0.60, slow-time unlocked", chapter.HasArtifact
            && chapter.Now == Chapter1.Phase.Floor2 && player.Classes.Self.StaminaCap == 0.6f
            && player.SlowMotion.Allowed, $"{chapter.Now} cap {player.Classes.Self.StaminaCap}");
        player.GlobalPosition = Chapter1.Site + new Vector3(0, -11f, 55);
        await Frames(10);
        Check("Golem phase", chapter.Now == Chapter1.Phase.Golem, $"{chapter.Now}");
        bool RayBlocked()
        {
            var q = PhysicsRayQueryParameters3D.Create(Chapter1.Site + new Vector3(4, -10, 64), Chapter1.Site + new Vector3(14, -10, 64));
            return chapter.GetWorld3D().DirectSpaceState.IntersectRay(q).Count > 0;
        }
        Check("Gold opening sealed by fake wall before golem", RayBlocked());
        player.GlobalPosition = Chapter1.Site + new Vector3(0, -8.4f, 64.6f);
        for (int i = 0; i < 4; i++) { chapter.DrainCore(); await Frames(2); }
        await Frames(3);
        Check("Core drained -> gold opens", chapter.Core == 0f && chapter.Now == Chapter1.Phase.Gold, $"{chapter.Now}");
        Check("Gold opening passable after golem (no east wall)", !RayBlocked());
        player.GlobalPosition = Chapter1.Site + new Vector3(14, -11f, 64);
        await Frames(10);
        Check("Gold taken -> Floor 3", chapter.Gold == 500 && chapter.Now == Chapter1.Phase.Floor3, $"{chapter.Gold} {chapter.Now}");
        player.GlobalPosition = Chapter1.Site + new Vector3(0, 0.5f, 112);
        await Frames(10);
        int hub = 0; void Walk3(Node n) { foreach (var c in n.GetChildren()) { if (c.Name.ToString().StartsWith("HubCard")) hub++; Walk3(c); } } Walk3(chapter);
        Check("Escape -> tavern hub 3 cards", chapter.Now == Chapter1.Phase.Done && hub == 3
            && player.Classes.Self.StaminaCap == 1f, $"{chapter.Now} hub {hub}");
        Check("Rock is whole (no bad points)", RockIsWhole(chapter));
        int pool = chapter.LightPoolActive, visited = chapter.Visited.Count;
        var view = player.GetViewport().GetCamera3D();
        chapter.QueueFree();
        await Frames(2);
        Check("Leaving gives the sky back", view?.Environment == null && map.GetNode<DirectionalLight3D>("Sun").Visible);
        Check("Torch pool capped, map visited", pool <= 4 && visited >= 2,
            $"pool {pool} visited {visited}");
    }

    private static bool RockIsWhole(Node root)
    {
        foreach (var node in root.FindChildren("*Rock", "MeshInstance3D", true, false))
            foreach (var at in ((MeshInstance3D)node).Mesh.GetFaces())
                if (!at.IsFinite()) return false;
        return true;
    }
}

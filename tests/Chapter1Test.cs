using System;
using System.Linq;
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
        ProcessMode = ProcessModeEnum.Always;
        try { await Run(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Sight(Chapter1 chapter, DemoPlayer player, WorldEnvironment world, Godot.Environment daylight, float far)
    {
        var camera = player.Camera.Camera;
        float behind = camera.GlobalPosition.DistanceTo(player.GlobalPosition + Vector3.Up * 1.4f);
        Check("Floor 2 goes black past the torch, counted from the character", chapter.SightLimited && world.Environment.FogEnabled
            && world.Environment.FogLightColor == Colors.Black && Mathf.Abs(world.Environment.FogDepthEnd - behind - chapter.SightRange) < 0.5f,
            $"range {chapter.SightRange:0.0} fog ends {world.Environment.FogDepthEnd:0.0} camera {behind:0.0} behind");
        Check("The cave's own air goes black with it", camera.Environment is { FogEnabled: true } air && air.FogLightColor == Colors.Black
            && air.FogDepthEnd == world.Environment.FogDepthEnd, $"{camera.Environment?.FogDepthEnd}");
        Check("The camera stops drawing where nothing can show", camera.Far <= Chapter1.Landmarks && camera.Far >= world.Environment.FogDepthEnd, $"{camera.Far}");
        SystemRegistry.SetPending("limited-sight", false);
        await Frames(2);
        Check("Switched off mid-game, the map's environment is back at once", !chapter.SightLimited && world.Environment == daylight && camera.Far == far
            && camera.Environment is { FogEnabled: false });
        SystemRegistry.SetPending("limited-sight", true);
        await Frames(2);
        Check("And on again", chapter.SightLimited && world.Environment != daylight);
        float seconds = Chapter1Rules.TorchBurnSeconds;
        Chapter1Rules.TorchBurnSeconds = 0.5f;
        player.GlobalPosition = Chapter1.Site + new Vector3(0, -11f, 26);   // away from every brazier
        await Frames(240);
        Check("The torch burns for as long as its setting says, and sight closes in with it", chapter.TorchBurn == 0f
            && Mathf.Abs(chapter.SightRange - Chapter1Rules.SightRange(0f)) < 0.1f, $"torch {chapter.TorchBurn:0.00} range {chapter.SightRange:0.0}");
        Chapter1Rules.TorchBurnSeconds = seconds;
        player.GlobalPosition = Chapter1.Site + new Vector3(-6, -11f, 13);
        await Frames(120);
        Check("A brazier lights it again and sight opens up", chapter.TorchBurn > 0.9f && chapter.SightRange > Chapter1Rules.SightRange(0.9f) - 0.5f,
            $"torch {chapter.TorchBurn:0.00} range {chapter.SightRange:0.0}");
    }

    private async Task Run()
    {
        OptionsStore.File = "user://chapter1_test.cfg";     // flips a system switch: not the player's own
        SystemRegistry.Reload();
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

        float metres = Chapter1Rules.SightMetres;
        Check("Sight: full torch the whole range, dead torch a third, wider on the way out", Mathf.IsEqualApprox(Chapter1Rules.SightRange(1f), metres)
            && Mathf.IsEqualApprox(Chapter1Rules.SightRange(0f), metres / 3f) && Chapter1Rules.SightRange(0f, 1f) > 60f);

        // Flow in the real map/player
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        await Frames(2);
        player.UseClass("Fighter");
        player.Classes.Self.Stats.Charisma = 14;
        map.ProcessMode = ProcessModeEnum.Pausable;
        var chapter = Chapter1.Open(player);
        await Frames(5);
        Check("Starts in the night market, and things hurt", chapter.Now == Chapter1.Phase.Intro && chapter.Part == 1 && !GameMode.Debug, $"{chapter.Now}");
        var intro = map.GetNode<DelveIntro>("DelveIntro");
        intro.Shot.End();
        DelveIntro.Equip(player, DelveIntro.WareNamed("longsword"));
        chapter.BeginHaggle();
        await Frames(5);
        Check("Haggle great at Cha 14", chapter.Tier == Chapter1Rules.Tier.Great && chapter.Now == Chapter1.Phase.Haggle);
        var talk = intro.Dialogue;
        for (int i = 0; i < 20 && talk.Balloon?.ResponseCount == 0; i++) { talk.Balloon.CompleteTyping(); talk.Balloon.Advance(); await Frames(5); }
        Check("The loan is a talk: three terms and a push, all open at 14", talk.Balloon?.ResponseCount == 4 && Enumerable.Range(0, 4).All(i => !talk.Balloon.ResponseDisabled(i)), $"{talk.Balloon?.ResponseCount}");
        talk.Balloon.CompleteTyping();
        talk.Balloon.ChooseResponse(0);
        for (int i = 0; i < 20 && talk.IsActive; i++) { talk.Balloon?.CompleteTyping(); talk.Balloon?.Advance(); await Frames(5); }
        Check("Agreed: the torch, the rope and the grapple, and on to Part 2", chapter.Loan.Length == 3 && chapter.Part == 2 && intro.Now == DelveIntro.Beat.Leaving, $"{chapter.Loan.Length} {chapter.Part} {intro.Now}");
        intro.QueueFree();
        await Frames(2);
        chapter.StartDungeon();
        await Frames(5);
        var world = map.GetNode<WorldEnvironment>("WorldEnvironment");
        var daylight = world.Environment;
        float far = player.Camera.Camera.Far;
        Check("Floor 1 is sunlit: sight not limited", !chapter.SightLimited);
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
            await Frames(10);       // on the top, not still on its way up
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
        chapter.Shot.End();
        await Frames(2);
        Check("Artifact -> Floor 2 drop, cap 0.60, slow-time unlocked", chapter.HasArtifact
            && chapter.Now == Chapter1.Phase.Floor2 && player.Classes.Self.StaminaCap == 0.6f
            && player.SlowMotion.Allowed, $"{chapter.Now} cap {player.Classes.Self.StaminaCap}");
        await Sight(chapter, player, world, daylight, far);
        player.GlobalPosition = Chapter1.Site + new Vector3(0, -11.95f, 57);
        await Frames(10);
        Check("Golem phase", chapter.Now == Chapter1.Phase.Golem, $"{chapter.Now}");
        bool RayBlocked()
        {
            var q = PhysicsRayQueryParameters3D.Create(Chapter1.Site + new Vector3(4, -10, 64), Chapter1.Site + new Vector3(14, -10, 64));
            return chapter.GetWorld3D().DirectSpaceState.IntersectRay(q).Count > 0;
        }
        Check("Gold opening sealed by fake wall before golem", RayBlocked());
        for (int i = 0; i < 3; i++) { chapter.Guardian.Break(); await Frames(2); }
        await Frames(3);
        Check("Core drained -> gold opens", chapter.Core == 0f && chapter.Now == Chapter1.Phase.Gold, $"{chapter.Now}");
        Check("Gold opening passable after golem (no east wall)", !RayBlocked());
        player.GlobalPosition = Chapter1.Site + new Vector3(14, -11f, 64);
        await Frames(10);
        Check("Gold taken -> Floor 3", chapter.Gold == 500 && chapter.Now == Chapter1.Phase.Floor3, $"{chapter.Gold} {chapter.Now}");
        player.GlobalPosition = Chapter1.Site + new Vector3(0, 0.5f, 112);
        await Frames(10);
        Check("Out of the dungeon: the map's environment and camera are back", !chapter.SightLimited && world.Environment == daylight
            && player.Camera.Camera.Far == far, $"far {player.Camera.Camera.Far}");
        Check("Out, and the Dealmaker pays", chapter.Now == Chapter1.Phase.Done && chapter.Talking is { IsActive: true } && player.Classes.Self.StaminaCap == 1f, $"{chapter.Now}");
        for (int i = 0; i < 20 && chapter.Talking.Balloon?.ResponseCount == 0; i++) { chapter.Talking.Balloon.CompleteTyping(); chapter.Talking.Balloon.Advance(); await Frames(5); }
        chapter.Talking.Balloon.CompleteTyping();
        chapter.Talking.Balloon.ChooseResponse(0);
        await Frames(5);
        Check("Keeping the gear costs 200", chapter.Gold == 300 && chapter.Verbs.Contains("own-gear"), $"{chapter.Gold}");
        for (int i = 0; i < 40 && chapter.Over == null; i++) { if (IsInstanceValid(chapter.Talking)) { chapter.Talking.Balloon?.CompleteTyping(); chapter.Talking.Balloon?.Advance(); } await Frames(5); }
        Check("Then the chapter's end, with the way back to the menu lit", chapter.Over is { Title: "End of chapter 1" } over && over.First.Text == "Main menu" && over.First.HasFocus() && GetTree().Paused);
        GetTree().Paused = false;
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

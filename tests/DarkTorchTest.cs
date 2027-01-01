using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using SceneTuning;

// The counter at the top left, the Developer folder, the graphics page, and the torch in the dark.
// Run: godot --headless --fixed-fps 60 --path . res://tests/dark_torch_test.tscn
public partial class DarkTorchTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private DemoPlayer _player;
    private PauseMenu _menu;
    private int _failures;

    private HeldTorch Torch => _player.Torch;
    private Combatant Self => _player.Classes.Self;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        _menu = scene.GetNode<PauseMenu>("PauseMenu");
        await Frames(5);
        _player.Enemies = false;
        _player.Motor.ClumsyMovement = false;
        try
        {
            await Counter();
            Folder();
            await DrawList();
            await Graphics();
            await TorchInTheDark();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GameMode.Debug = false;
        GraphicsSettings.Reset();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Counter()
    {
        var strip = _player.Strip;
        Check("The counter is on from the start", await Until(() => strip.IsShown && strip.Text.Contains("FPS") && strip.Text.Contains("draws") && strip.Text.Contains("ms")), strip.Text);
        Check("The old block of numbers is off the screen", !_player.Hud.Text.Contains("Agility") && !_player.Hud.Text.Contains("Vault") && strip.Numbers == "", _player.Hud.Text);
        _player.TestNumbers = true;
        Check("Asked for, it is small print under the counter", await Until(() => strip.Numbers.Contains("Agility") && strip.Numbers.Contains("momentum")) && !_player.Hud.Text.Contains("Agility"), strip.Numbers);
        Check("In two lines", strip.Numbers.Count(c => c == '\n') == 1, strip.Numbers);
        _player.TestNumbers = false;
        await Frames(3);
        GameMode.Debug = true;
        Check("Debug mode is marked at its end", await Until(() => strip.Text.EndsWith("DEBUG")) && _player.ShowsDebug, strip.Text);
        GameMode.Debug = false;
        Check("And not otherwise", await Until(() => !strip.Text.Contains("DEBUG")) && !_player.ShowsDebug, strip.Text);
        PerfStrip.Shown = false;
        Check("It can be switched off", await Until(() => !strip.IsShown), "");
        PerfStrip.Shown = true;
        Check("And on again", await Until(() => strip.IsShown), "");
        _player.UiModeSetting = UiMode.Hidden;
        Check("Hidden with the rest of the HUD", await Until(() => !strip.IsShown), "");
        _player.UiModeSetting = UiMode.Full;
        await Until(() => strip.IsShown);
    }

    // Which group a row of the pause menu is in
    private string GroupOf(string row)
    {
        var rows = _menu.FindChildren("*", "CheckButton", true, false).Cast<CheckButton>().Where(b => b.Text.StartsWith(row)).ToArray();
        if (rows.Length != 1) return $"{rows.Length} rows";
        for (Node at = rows[0].GetParent(); at != null; at = at.GetParent())
            if (at is VBoxContainer && at.GetChildCount() > 0 && at.GetChild(0) is Button { Alignment: HorizontalAlignment.Left } header && header.GetThemeFontSize("font_size") == 20) return header.Text;
        return "none";
    }

    private void Folder()
    {
        var entries = _menu.FindChildren("*", "Button", true, false).Cast<Button>().Select(b => b.Text).ToArray();
        Check("Developer is a folder of the options", entries.Contains("Developer") && entries.Contains("System"), "");
        foreach (var row in new[] { "Frame rate and draw call counter", "Test numbers under the counter", "Debug mode: top stats", "Infinite knives", "Infinite health kits", "Infinite nets" })
            Check($"Debugging has: {row}", GroupOf(row) == "Debugging", GroupOf(row));
        Check("Optimization has scene tuning", GroupOf("Scene tuning") == "Optimization", GroupOf("Scene tuning"));
        Check("The stick speed test moved there too", entries.Count(e => e == "Stick speed test") == 1, "");
        var keys = OptionsStore.Keys;
        Check("They are saved under the new folder", keys.Contains("debugging.infinite-knives") && keys.Contains("debugging.debug-mode") && !keys.Contains("combat.infinite-knives") && !keys.Contains("practice.debug-mode"), "");
        Check("So are the graphics", GraphicsSettings.All.All(l => keys.Contains($"graphics.{l.Id}")) && keys.Contains("graphics.brightness"), string.Join(" ", keys.Where(k => k.StartsWith("graphics"))));
        Check("The one resolution slider and the cave switch are gone", !keys.Contains("camera-and-screen.render-resolution") && !keys.Any(k => k.Contains("cave-light")), "");
    }

    private async Task DrawList()
    {
        var strip = _player.Strip;
        Check("The list of draw calls is off until asked for", !strip.ListShown && strip.ListHeight == 0f && GroupOf("Draw calls by name") == "Debugging", GroupOf("Draw calls by name"));
        float top = _player.Hud.OffsetTop;
        PerfStrip.Listed = true;
        Check("Asked for, it names Godot's three kinds and seven groups", await Until(() => strip.ListShown && strip.ListText.Contains("~")) && new[] { "scene", "shadows", "UI", "People", "Buildings", "Trees and plants", "Props", "Vehicles", "Ground", "Effects" }.All(strip.ListText.Contains), strip.ListText);
        await Frames(3);
        Check("The rest of the HUD moves down for it", Mathf.IsEqualApprox(_player.Hud.OffsetTop, top + strip.ListHeight) && strip.ListHeight > 150f, $"{_player.Hud.OffsetTop} {top} {strip.ListHeight}");

        // Sorted by what a thing hangs under and how it is called
        var yard = new Node3D { Name = "Sorting" };
        _player.GetParent().AddChild(yard);
        T Under<T>(string parent, T drawn) where T : Node3D { var holder = new Node3D { Name = parent }; yard.AddChild(holder); holder.AddChild(drawn); return drawn; }
        var tree = Under("TreeB_12", new MeshInstance3D { Mesh = new BoxMesh(), Position = new(0f, 500f, 0f) });
        var wall = Under("Shell", new MeshInstance3D { Name = "CastleWall_3", Mesh = new BoxMesh() });
        var crate = Under("Crate", new MeshInstance3D { Mesh = new BoxMesh() });
        var jeep = Under("SteamJeep", new MeshInstance3D { Mesh = new BoxMesh() });
        var road = Under("Road_2", new MeshInstance3D { Mesh = new PlaneMesh() });
        var sparks = Under("Fire", new GpuParticles3D());
        var body = _player.Weapons.Skeleton.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().First();
        Check("People, buildings, plants, props, vehicles, ground and effects are told apart", DrawGroups.Of(body) == DrawGroups.People && DrawGroups.Of(wall) == DrawGroups.Buildings && DrawGroups.Of(tree) == DrawGroups.Plants
            && DrawGroups.Of(crate) == DrawGroups.Props && DrawGroups.Of(jeep) == DrawGroups.Vehicles && DrawGroups.Of(road) == DrawGroups.Ground && DrawGroups.Of(sparks) == DrawGroups.Effects,
            string.Join(" ", new Node[] { body, wall, tree, crate, jeep, road, sparks }.Select(n => DrawGroups.Names[DrawGroups.Of(n)])));
        var groups = DrawGroups.Sort(GetTree());
        Check("Everything drawn is in exactly one group", groups.Sum(g => g.Count) == GetTree().Root.FindChildren("*", "GeometryInstance3D", true, false).Count && groups[DrawGroups.People].Contains(body), "");

        // Only what the camera has in view is counted
        var camera = new Camera3D { Position = new(0f, 500f, 6f) };
        yard.AddChild(camera);
        camera.LookAtFromPosition(new(0f, 500f, 6f), new(0f, 500f, 0f));
        int ahead = DrawGroups.OnScreen(groups, camera)[DrawGroups.Plants];
        camera.LookAtFromPosition(new(0f, 500f, 6f), new(0f, 500f, 12f));
        int behind = DrawGroups.OnScreen(groups, camera)[DrawGroups.Plants];
        Check("A tree ahead counts, one behind the camera doesn't", ahead >= 1 && behind == ahead - 1, $"{ahead} {behind}");

        // Measuring hides a group at a time and puts everything back
        int shown = groups.Sum(g => g.Count(d => d.Visible));
        var measuring = strip.Measure();
        Check("Measuring runs to its end", await Until(() => measuring.IsCompleted) && strip.Measured is { Length: 7 } && !strip.Measuring, $"{measuring.Status}");
        Check("And leaves everything showing as it was", DrawGroups.Sort(GetTree()).Sum(g => g.Count(d => d.Visible)) == shown && tree.Visible && wall.Visible, "");
        Check("The list then has a measured column", await Until(() => strip.ListText.Contains("measured")), strip.ListText);
        yard.QueueFree();
        PerfStrip.Listed = false;
        Check("Switched off, the HUD is back up", await Until(() => !strip.ListShown) && await Until(() => Mathf.IsEqualApprox(_player.Hud.OffsetTop, top)), $"{_player.Hud.OffsetTop} {top}");
    }

    private async Task Graphics()
    {
        var root = GetTree().Root;
        var director = GraphicsDirector.Now;
        Check("Somebody applies the graphics", director != null && IsInstanceValid(director), "");
        Check("Untouched, it is the High preset, and that is how the game looked", GraphicsSettings.Preset == 2 && Mathf.IsEqualApprox(root.Scaling3DScale, 1f) && root.Msaa3D == Viewport.Msaa.Disabled, GraphicsSettings.PresetNames[GraphicsSettings.Preset]);
        Check("Every effect that costs 8 or more can be switched off", GraphicsSettings.All.Where(l => l.Cost.Max() >= 8f).All(l => l.Cost[0] == 0f), "");
        float high = GraphicsSettings.TotalCost;

        // A place of its own, with everything on
        var air = new Godot.Environment { SsaoEnabled = true, SsrEnabled = true, VolumetricFogEnabled = true, GlowEnabled = true };
        var camera = new Camera3D { Environment = air, Far = 4000f, Position = _player.GlobalPosition + new Vector3(0f, 3f, 6f) };
        AddChild(camera);
        camera.MakeCurrent();
        var sun = root.FindChildren("*", "DirectionalLight3D", true, false).Cast<DirectionalLight3D>().FirstOrDefault(s => s.ShadowEnabled);
        int atlas = root.PositionalShadowAtlasSize;
        Check("The yard has a sun with a shadow", sun != null, "");

        GraphicsSettings.Preset = 0;
        Check("Low costs nothing on the list", GraphicsSettings.TotalCost == 0f && high > 50f, $"{GraphicsSettings.TotalCost} {high}");
        Check("Low: half the pixels", await Until(() => Mathf.IsEqualApprox(root.Scaling3DScale, 0.5f)), $"{root.Scaling3DScale}");
        Check("Low: no shading, reflections, fog beams or glow", await Until(() => !air.SsaoEnabled && !air.SsrEnabled && !air.VolumetricFogEnabled && !air.GlowEnabled), $"{air.SsaoEnabled} {air.SsrEnabled} {air.VolumetricFogEnabled} {air.GlowEnabled}");
        Check("Low: no sun shadow, no lamp shadows", await Until(() => sun is { ShadowEnabled: false } && root.PositionalShadowAtlasSize == 0), $"{sun?.ShadowEnabled} {root.PositionalShadowAtlasSize}");
        Check("Low: nothing drawn past 120 m", await Until(() => Mathf.IsEqualApprox(camera.Far, 120f)), $"{camera.Far}");
        air.SsaoEnabled = true;     // as a place does when it loads
        Check("A place can't switch back on what the player switched off", await Until(() => !air.SsaoEnabled), "");

        GraphicsSettings.Set(GraphicsSettings.Shading, 1);
        Check("One row changed makes it Custom", GraphicsSettings.Preset == GraphicsSettings.Custom && await Until(() => air.SsaoEnabled), GraphicsSettings.PresetNames[GraphicsSettings.Preset]);
        GraphicsSettings.Preset = 2;
        Check("High gives it all back", await Until(() => air.SsaoEnabled && air.SsrEnabled && air.VolumetricFogEnabled && air.GlowEnabled && sun.ShadowEnabled && root.PositionalShadowAtlasSize == atlas
            && Mathf.IsEqualApprox(camera.Far, 4000f) && Mathf.IsEqualApprox(root.Scaling3DScale, 1f)), $"{air.SsaoEnabled} {air.SsrEnabled} {sun.ShadowEnabled} {root.PositionalShadowAtlasSize} {camera.Far} {root.Scaling3DScale}");
        air.SsrEnabled = false;     // the place's own choice
        await Wait(0.6f);
        Check("What a place switches off itself stays off", !air.SsrEnabled, "");

        GraphicsSettings.Set(GraphicsSettings.Smoothing, 1);
        Check("FXAA", await Until(() => root.ScreenSpaceAA == Viewport.ScreenSpaceAAEnum.Fxaa && root.Msaa3D == Viewport.Msaa.Disabled), "");
        GraphicsSettings.Set(GraphicsSettings.Smoothing, 3);
        Check("MSAA 4x", await Until(() => root.ScreenSpaceAA == Viewport.ScreenSpaceAAEnum.Disabled && root.Msaa3D == Viewport.Msaa.Msaa4X), "");
        GraphicsSettings.Set(GraphicsSettings.Limit, 2);
        Check("A frame limit of 60", await Until(() => Engine.MaxFps == 60), $"{Engine.MaxFps}");
        GraphicsSettings.SetBrightness(1.5f);
        Check("Brightness lifts the picture", await Until(() => air.AdjustmentEnabled && Mathf.IsEqualApprox(air.AdjustmentBrightness, 1.5f)), $"{air.AdjustmentBrightness}");

        // Render resolution by itself
        GraphicsSettings.Set(GraphicsSettings.Limit, 0);
        GraphicsSettings.Set(GraphicsSettings.Scale, 0);
        await Until(() => Mathf.IsEqualApprox(director.AutoScale, 1f));
        director.Resolve(30f, 1f);
        director.Resolve(30f, 1f);
        Check("Auto: two seconds of 30 FPS take a tenth off", Mathf.IsEqualApprox(director.AutoScale, 0.9f), $"{director.AutoScale}");
        for (int i = 0; i < 5; i++) director.Resolve(30f, 1f);
        Check("Auto: not again within six seconds", Mathf.IsEqualApprox(director.AutoScale, 0.9f), $"{director.AutoScale}");
        for (int i = 0; i < 4; i++) director.Resolve(30f, 1f);
        Check("Auto: then another tenth", Mathf.IsEqualApprox(director.AutoScale, 0.8f), $"{director.AutoScale}");
        for (int i = 0; i < 40; i++) director.Resolve(30f, 1f);
        Check("Auto: never under half", Mathf.IsEqualApprox(director.AutoScale, 0.5f), $"{director.AutoScale}");
        for (int i = 0; i < 18; i++) director.Resolve(60f, 1f);
        Check("Auto: ten good seconds give a twentieth back", Mathf.IsEqualApprox(director.AutoScale, 0.55f), $"{director.AutoScale}");

        GraphicsSettings.Reset();
        Check("Reset is High again, as it was", GraphicsSettings.Preset == 2 && await Until(() => Mathf.IsEqualApprox(root.Scaling3DScale, 1f) && root.Msaa3D == Viewport.Msaa.Disabled && Engine.MaxFps == 0
            && !air.AdjustmentEnabled && Mathf.IsEqualApprox(air.AdjustmentBrightness, 1f)), $"{root.Scaling3DScale} {root.Msaa3D} {Engine.MaxFps} {air.AdjustmentEnabled} {air.AdjustmentBrightness}");
        camera.QueueFree();
        await Frames(2);
    }

    private async Task TorchInTheDark()
    {
        _player.GoTo(Open, 0f, 8);
        await Frames(20);
        Check("By day no torch, and seen as always", !Torch.Out && Self.Shows == 1f && !Torch.Light.IsVisibleInTree(), $"{Torch.Now} {Self.Shows}");
        _player.Darkness = 1f;
        await Frames(5);
        Check("In the dark without one, seen from half as far", Mathf.IsEqualApprox(Self.Shows, HeldTorch.SeenDark), $"{Self.Shows}");
        Check("It comes out by itself", await Until(() => Torch.Now == HeldTorch.Where.Hand, 120) && Torch.Lit, $"{Torch.Now}");
        await Frames(30);
        var hand = _player.Weapons.Ik.Left;
        Check("The left hand holds it up, its light on", Torch.Light.IsVisibleInTree() && Torch.Light.LightEnergy > 1f && Torch.FlameAt.Y > _player.GlobalPosition.Y + 1.3f
            && Torch.FlameAt.DistanceTo(_player.GlobalPosition + Vector3.Up * 1.5f) < 0.9f, $"energy {Torch.Light.LightEnergy:0.0} flame {Torch.FlameAt - _player.GlobalPosition}");
        Check("Its light shows whoever carries it from further off", Mathf.IsEqualApprox(Self.Shows, HeldTorch.SeenLit), $"{Self.Shows}");

        _player.Classes.HandTaken = true;       // something else in that hand
        Check("Hands full, it hangs on the belt, still alight", await Until(() => Torch.Now == HeldTorch.Where.Belt, 30) && Torch.Lit && Torch.Light.LightEnergy > 1f, $"{Torch.Now}");
        await Frames(30);
        Check("Down at the hip", Torch.GlobalPosition.Y < _player.GlobalPosition.Y + 1.15f, $"{Torch.GlobalPosition - _player.GlobalPosition}");
        _player.Classes.HandTaken = false;
        Check("And back in the hand", await Until(() => Torch.Now == HeldTorch.Where.Hand, 30), $"{Torch.Now}");

        Torch.Burn = 0.5f;
        await Frames(3);
        float half = Torch.Light.OmniRange;
        Torch.Burn = 0f;
        await Frames(3);
        Check("Burnt down it lights less, burnt out nothing, and hides nobody", half < Chapter1Rules.TorchRadius(1f) && Torch.Light.LightEnergy == 0f && !Torch.Lit && Mathf.IsEqualApprox(Self.Shows, HeldTorch.SeenDark), $"{half} {Torch.Light.LightEnergy} {Self.Shows}");
        Torch.Burn = 1f;

        await Frames(20);
        Vector3 from = _player.Classes.ThrowsFrom, to = _player.GlobalPosition + Self.Facing * 6f;
        Check("In the hand it is what gets thrown", _player.Classes.OwnInHand(), "");
        _player.Classes.ThrowOwn(from, Throwables.SpeedTo(from, to));
        Check("Thrown, it flies", Torch.Now == HeldTorch.Where.Air, $"{Torch.Now}");
        Check("And lies where it lands, still burning", await Until(() => Torch.Now == HeldTorch.Where.Ground, 180) && Torch.Lit && Torch.GlobalPosition.DistanceTo(to) < 2.5f && Torch.GlobalPosition.Y < 0.5f,
            $"{Torch.Now} {Torch.GlobalPosition} to {to}");
        await Frames(5);
        Check("Its light no longer shows the player, who is in the dark again", Mathf.IsEqualApprox(Self.Shows, HeldTorch.SeenDark), $"{Self.Shows}");
        Check("No other comes out while that one lies there", !await Until(() => Torch.Carried, 90), $"{Torch.Now}");
        var pick = Torch.GetChildren().OfType<Interactable>().Single();
        Check("Interact picks it up, attack does not", pick.Enabled() && pick.Prompt().Contains("Pick up"), "");
        pick.Act();
        Check("Picked up, it is carried again", await Until(() => Torch.Now == HeldTorch.Where.Hand, 60), $"{Torch.Now}");

        Torch.PutAway();
        Check("Put away by the player it stays away, dark or not", !await Until(() => Torch.Out, 120), $"{Torch.Now}");
        _player.Darkness = 0f;
        await Frames(10);
        _player.Darkness = 1f;
        Check("The next dark place brings it out again", await Until(() => Torch.Carried, 120), $"{Torch.Now}");
        _player.Darkness = 0f;
        Check("Back in the light, what came out by itself goes back", await Until(() => !Torch.Out, 240) && Self.Shows == 1f, $"{Torch.Now}");
        Torch.Raise();
        await Frames(200);
        Check("One taken out by hand stays out in the light", Torch.Carried, $"{Torch.Now}");
        Torch.Owned = false;
        await Frames(3);
        Check("No torch to one who has none", !Torch.Out, $"{Torch.Now}");
        Torch.Owned = true;

        // The sword stays one-handed beside it
        _player.Darkness = 1f;
        await Until(() => Torch.Now == HeldTorch.Where.Hand, 120);
        Check("A sword's other hand is told to stay off the grip", _player.SwordArms.OffHandBusy(), "");
        _player.Darkness = 0f;
        Torch.PutAway(false);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    // Real time: the counter and the graphics look at the clock on the wall
    private async Task Wait(float seconds)
    {
        ulong until = Time.GetTicksMsec() + (ulong)(seconds * 1000f);
        while (Time.GetTicksMsec() < until) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task<bool> Until(Func<bool> done, int frames = 0)
    {
        if (frames > 0) { for (int i = 0; i < frames && !done(); i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); return done(); }
        ulong until = Time.GetTicksMsec() + 3000;
        while (!done() && Time.GetTicksMsec() < until) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        return done();
    }

    private void Check(string what, bool ok, string more)
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}{(ok || more == "" ? "" : $": {more}")}");
    }
}

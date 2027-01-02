using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Seeing to wounds by hand: the winding, what a bandage and a wrap do, and the screen that has you do it.
// Run: godot --headless --fixed-fps 60 --path . res://tests/wound_care_test.tscn
// Pictures of the screen, with a display: ... res://tests/wound_care_test.tscn -- shots=/some/folder
public partial class WoundCareTest : Node
{
    private DemoPlayer _player;
    private int _failures;
    private Combatant Self => _player.Classes.Self;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        string shots = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("shots="))?[6..];
        try { if (shots != null) await Shots(shots); else { Winds(); Cares(); await Screen(); } }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Round the limb `turns` times, each turn taking this long
    private static void Turn(Winding winding, float turns, float secondsATurn, float way = 1f)
    {
        const float dt = 1f / 60f;
        int steps = Mathf.RoundToInt(turns * secondsATurn / dt);
        float angle = 0f;
        winding.Feed(Vector2.Right, dt);
        for (int i = 0; i < steps; i++) { angle += way * turns * Mathf.Tau / steps; winding.Feed(Vector2.Right.Rotated(angle), dt); }
    }

    private void Winds()
    {
        var steady = new Winding(3);
        Turn(steady, 3.05f, 0.6f);
        Check("Three steady turns lay three neat layers", steady.Done && steady.Quality > 0.99f, $"{steady.Layers} {steady.Quality}");
        var rushed = new Winding(3);
        Turn(rushed, 3.05f, 0.15f);
        Check("Rushed, they lie loose", rushed.Done && Mathf.IsEqualApprox(rushed.Quality, Winding.Loose), $"{rushed.Quality}");
        var back = new Winding(3);
        Turn(back, 2.2f, 0.6f);
        Turn(back, 1f, 0.6f, -1f);
        Check("Turning back takes a layer off", back.Layers == 1 && !back.Done, $"{back.Turns}");
        var other = new Winding(2);
        Turn(other, 2.05f, 0.6f, -1f);
        Check("Either way round will do", other.Done, $"{other.Turns}");
        var idle = new Winding(2);
        for (int i = 0; i < 200; i++) idle.Feed(i % 2 == 0 ? Vector2.Zero : null, 1f / 60f);
        Check("A hand at rest winds nothing", idle.Turns == 0f, "");
        var part = new Winding(5);
        Turn(part, 2.05f, 0.6f);
        Check("Given up part of the way, it is worth that part", part.Layers == 2 && Mathf.Abs(part.Quality - 0.4f) < 0.01f, $"{part.Quality}");
    }

    private void Cares()
    {
        var wounds = Self.Wounds;
        wounds.Reset();
        Check("Whole, nothing wants seeing to", Wounds.All.All(z => WoundCare.Wants(wounds, z) == Care.None) && WoundCare.Cure(wounds) == 100, "");
        wounds.Take(30f, [BodyZone.LeftArm], false, false);
        wounds.Open(BodyZone.LeftArm, 2);
        Check("A bleeding part wants a bandage first, five turns for a heavy one", WoundCare.Wants(wounds, BodyZone.LeftArm) == Care.Bandage && WoundCare.Turns(wounds, BodyZone.LeftArm) == WoundCare.HeavyTurns, "");
        float had = wounds.Health(BodyZone.LeftArm);
        wounds.Wrap(BodyZone.LeftArm, 1f);
        Check("There is no wrapping what still bleeds", wounds.Wrapped(BodyZone.LeftArm) == 0f && wounds.Health(BodyZone.LeftArm) == had, "");
        var little = new Winding(WoundCare.HeavyTurns);
        Turn(little, 1.05f, 0.6f);
        WoundCare.Apply(Self, BodyZone.LeftArm, little);
        Check("One turn of five only eases it", wounds.Bleed(BodyZone.LeftArm) == 1, $"{wounds.Bleed(BodyZone.LeftArm)}");
        var enough = new Winding(WoundCare.Turns(wounds, BodyZone.LeftArm));
        Turn(enough, 3.05f, 0.6f);
        Self.Health = 50f;
        WoundCare.Apply(Self, BodyZone.LeftArm, enough);
        Check("Bandaged, it stops, and there is a little health in that", wounds.Bleed(BodyZone.LeftArm) == 0 && wounds.Dressed(BodyZone.LeftArm) > 0.99f && Mathf.IsEqualApprox(Self.Health, 50f + WoundCare.BandageHeals), $"{Self.Health}");
        Check("Then it wants a wrap", WoundCare.Wants(wounds, BodyZone.LeftArm) == Care.Wrap, "");
        had = wounds.Health(BodyZone.LeftArm);
        var wrap = new Winding(WoundCare.WrapTurns);
        Turn(wrap, 4.05f, 0.6f);
        WoundCare.Apply(Self, BodyZone.LeftArm, wrap);
        Check("A firm wrap gives back a third of the part", Mathf.Abs(wounds.Health(BodyZone.LeftArm) - had - Wounds.WrapMends) < 0.01f && Mathf.IsEqualApprox(Self.Health, 50f + WoundCare.BandageHeals + WoundCare.WrapHeals), $"{had} -> {wounds.Health(BodyZone.LeftArm)}, {Self.Health}");
        Check("And once wrapped well it wants no more", WoundCare.Wants(wounds, BodyZone.LeftArm) == Care.None, "");
        wounds.Take(5f, [BodyZone.LeftArm], true, false);
        Check("The next cut there has it off", wounds.Dressed(BodyZone.LeftArm) == 0f && wounds.Wrapped(BodyZone.LeftArm) == 0f, "");
        wounds.Reset();
        Self.Restore();
    }

    private async Task Screen()
    {
        var wounds = Self.Wounds;
        wounds.Reset();
        wounds.Take(20f, [BodyZone.RightLeg], false, false);
        wounds.Open(BodyZone.RightLeg, 1);
        _player.Kits.Count = 2;
        var screen = WoundCareScreen.Open(_player);
        await Frames(3);
        Check("The screen stops the world, on the worst of it", GetTree().Paused && screen.Chosen == BodyZone.RightLeg, $"{screen.Chosen}");
        screen.Choose(BodyZone.Head);
        Check("Nothing is spent on a part that is whole", !screen.Treat() && _player.Kits.Count == 2 && screen.Winding == null, "");
        await Press("ui_down"); await Press("ui_down"); await Press("ui_right");
        Check("The stick goes from part to part", screen.Chosen == BodyZone.RightLeg, $"{screen.Chosen}");
        await Press("ui_accept");
        Check("Treating it takes a bandage and starts the winding", screen.Winding is { Needed: WoundCare.LightTurns } && screen.Doing == Care.Bandage && _player.Kits.Count == 1, $"{_player.Kits.Count}");
        for (int i = 0; i <= 190 && screen.Winding != null; i++) screen.Wind(Vector2.Right.Rotated(i / 60f * Mathf.Tau / 0.6f), 1f / 60f);
        Check("Three turns and it is tied off", screen.Winding == null && wounds.Bleed(BodyZone.RightLeg) == 0 && screen.Note.StartsWith("Bandaged"), screen.Note);
        await Press("ui_accept");
        Check("The same part again is the wrap", screen.Doing == Care.Wrap && screen.Winding != null && _player.Kits.Count == 0, "");
        for (int i = 0; i <= 80; i++) screen.Wind(Vector2.Right.Rotated(i / 60f * Mathf.Tau / 0.6f), 1f / 60f);
        await Press("ui_cancel");
        Check("Tied off early it is a loose wrap, and still on the screen", screen.Winding == null && wounds.Wrapped(BodyZone.RightLeg) is > 0.4f and < 0.6f && IsInstanceValid(screen) && GetTree().Paused, $"{wounds.Wrapped(BodyZone.RightLeg)}");
        await Press("ui_accept");
        Check("With none left there is no treating", screen.Winding == null && screen.Note == "No bandages left", screen.Note);
        await Press("ui_cancel");
        await Frames(5);
        Check("Back closes it and the world goes on", !IsInstanceValid(screen) && !GetTree().Paused, "");
        wounds.Reset();
    }

    private async Task Shots(string folder)
    {
        var wounds = Self.Wounds;
        wounds.Take(30f, [BodyZone.Torso], false, false);
        wounds.Take(25f, [BodyZone.RightLeg], false, false);
        wounds.Take(60f, [BodyZone.LeftArm], false, false);
        wounds.Break(BodyZone.LeftArm);
        wounds.Open(BodyZone.RightLeg, 2);
        wounds.Take(10f, [BodyZone.Head], false, false);
        wounds.Bandage(BodyZone.Head, 1f);
        _player.Kits.Count = 3;
        var screen = WoundCareScreen.Open(_player);
        await Frames(6);
        await Save($"{folder}/wound-care-choose.png");
        screen.Treat();
        for (int i = 0; i <= 112; i++) { screen.Wind(Vector2.Right.Rotated(i / 60f * Mathf.Tau / 0.6f - 1.2f), 1f / 60f); }
        await Frames(3);
        await Save($"{folder}/wound-care-winding.png");
        for (int i = 113; i <= 400 && screen.Winding != null; i++) screen.Wind(Vector2.Right.Rotated(i / 60f * Mathf.Tau / 0.6f - 1.2f), 1f / 60f);
        screen.Choose(BodyZone.LeftArm);
        await Frames(3);
        await Save($"{folder}/wound-care-after.png");
    }

    private async Task Save(string file)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(file);
        GD.Print($"Saved {file}");
    }

    private async Task Press(string action)
    {
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = false });
        await Frames(2);
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    private void Check(string name, bool ok, string detail = "")
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name}{(ok || detail == "" ? "" : $" ({detail})")}");
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Run: godot --headless --fixed-fps 60 --path . res://tests/overlay_test.tscn
// The gamepad and injury overlays: switching them, and that they tell what the game does. With a screen, -- --out=<dir> saves pictures.
public partial class OverlayTest : Node
{
    private DemoPlayer _player;
    private int _failures;
    private string _out;

    public override async void _Ready()
    {
        foreach (string arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--out=")) _out = arg["--out=".Length..];
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(45);
        PadOverlay pad = _player.PadView;
        BodyOverlay body = _player.BodyView;
        var wounds = _player.Classes.Self.Wounds;

        // --- switching
        Check("The gamepad starts on, the injuries off", pad.Visible && !body.Visible && pad.IsProcessing() && !body.IsProcessing() && _player.Pad.FigureShown);
        await Shot("0-start");
        await Tap("hud_controller");
        Check("F1 hides the gamepad", !pad.Visible && !pad.IsProcessing());
        await Tap("hud_controller");
        await Tap(DemoPlayer.InjuryHudAction);
        Check("F1 shows it again, and F2 the injuries in place of the little figure", pad.Visible && body.Visible && !_player.Pad.FigureShown);
        await Tap("hud_all");
        bool gone = !pad.Visible && !body.Visible;
        await Tap("hud_all");
        Check("T hides them and brings them back", gone && pad.Visible && body.Visible);
        _player.Ui.BeginRecording();
        _player.ApplyUiMode();
        gone = !pad.Visible && !body.Visible;
        _player.Ui.EndRecording();
        _player.ApplyUiMode();
        Check("Not in clips", gone && pad.Visible && body.Visible);
        _player.Cinematic(true);
        gone = !pad.Visible && !body.Visible;
        _player.Cinematic(false);
        Check("Nor over a scene or a talk", gone && pad.Visible && body.Visible);

        // --- buttons
        pad.Read();
        await Shot("1-keyboard");
        foreach (float push in new[] { 0.6f, 0f })
        {
            Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = push });
            await Frames(2);
        }
        Check("A push of a stick, and it is the gamepad's", _player.UsingPad);
        pad.Read();
        Check("On foot", pad.TextOf(PadPart.FaceTop) == "Jump" && pad.TextOf(PadPart.FaceBottom).StartsWith("Crouch") && pad.TextOf(PadPart.Up) == "Heal" && pad.TextOf(PadPart.Right).StartsWith("Mode, Weapon") && pad.TextOf(PadPart.Start) == "Menu. Hold: view, longer: shoulder" && pad.TextOf(PadPart.R3) == "", All(pad));
        await Shot("1-on-foot");
        var wrong = new List<string>();
        foreach (string name in DemoPlayer.ClassNames.Skip(1))
        {
            _player.UseClass(name);
            await Tap(ClassController.LockAction);
            await Frames(3);
            pad.Read();
            foreach (var slot in System.Enum.GetValues<PadSlot>())
                if (_player.Pad.TextFor(slot) is { Length: > 0 } says && _player.InteractPrompt == "" && !pad.TextOf(pad.PartOf(slot) ?? PadSheet.Nowhere).Contains(says)) wrong.Add($"{name} {slot}: {says}");
            if (name is "Fighter" or "Bard" or "Boxer") { GD.Print($"      {name}: {All(pad)}"); await Shot($"2-{name}"); }
        }
        Check("Every class: the same words as the panel", wrong.Count == 0, string.Join("; ", wrong));
        _player.UseClass("None");
        await Frames(3);

        // --- injuries
        wounds.Reset();
        await Shot("2-none");
        Check("A whole body has nothing to tell", !body.Told().Any() && BodyOverlay.Costs(wounds) == "");
        var rules = Wounds.Roll;
        Wounds.Roll = () => 0f;
        wounds.Break(BodyZone.LeftLeg);
        wounds.Take(30f, [BodyZone.RightArm], true, false);
        Wounds.Roll = () => 0.99f;
        wounds.Take(12f, [BodyZone.Head], false, false);
        Wounds.Roll = rules;
        var told = body.Told().ToDictionary(t => t.Name, t => t.Said);
        Check("It names each injury", told.Count == 3 && told["left leg"] == "broken" && told["right arm"].Contains("heavy bleed") && told["head"] == "70%", string.Join("; ", told));
        Check("And what they cost", BodyOverlay.Costs(wounds).StartsWith("Speed -30%, no sprint"), BodyOverlay.Costs(wounds));
        await Frames(30);
        await Shot("3-injured");
        if (_out != null)
        {
            Wounds.Roll = () => 0f;
            wounds.Take(90f, Wounds.All, true, false);      // everything at once, for the labels
            Wounds.Roll = rules;
            await Shot("4-everything");
        }
        BodyOverlay.Regions.Add(new("jaw", BodyArt.Head, new(362f, 240f), false, _ => new(0.2f, 0, true, false, "broken")));
        Check("A new region is one line", body.Told().Last() == ("jaw", "broken"));
        BodyOverlay.Regions.RemoveAt(BodyOverlay.Regions.Count - 1);
        _player.BodyParts = false;
        Check("With body parts off it tells none", !body.Told().Any());
        _player.BodyParts = true;

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static string All(PadOverlay pad) => string.Join(" | ", System.Enum.GetValues<PadPart>().Select(p => $"{PadSheet.Name(p)}: {pad.TextOf(p)}"));

    private async Task Tap(string action)
    {
        Input.ActionPress(action);
        await Frames(2);
        Input.ActionRelease(action);
        await Frames(2);
    }

    private async Task Shot(string name)
    {
        if (_out == null) return;
        await Frames(4);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetTree().Root.GetTexture().GetImage().SavePng($"{_out}/{name}.png");
    }

    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

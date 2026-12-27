using System.IO;
using Godot;
using ParkourClasses;

// Manual capture pass for the boxer revision: grounded steps, stance
// switch + indicator, jab/cross flicks, hook roll, uppercut roll,
// head-low body shot + side flash, low dodge vs leg attack, clinch
// torso grab + separation, R3 deselect/reselect.
// Needs a display (xvfb ok), not --headless:
//   xvfb-run godot --path . res://tests/boxer_capture.tscn -- --out=/tmp/boxer-capture
// Frames land as frame_###.png in the out dir; stitch with ffmpeg.
public partial class BoxerCapture : Node
{
    private DemoPlayer _player;
    private ClassEnemy _foe;
    private Label _caption;
    private string _out = "/tmp/boxer-capture";
    private float _t;
    private int _frame, _phase = -1;
    private bool _legThrown;

    public override void _Ready()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--out=")) _out = arg[6..];
        Directory.CreateDirectory(_out);
        Engine.TimeScale = 3.0;
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = FindPlayer(scene);
        var layer = new CanvasLayer { Layer = 50 };
        AddChild(layer);
        _caption = new Label { Position = new Vector2(24, 18) };
        _caption.AddThemeFontSizeOverride("font_size", 34);
        _caption.AddThemeColorOverride("font_shadow_color", Colors.Black);
        layer.AddChild(_caption);
    }

    private static DemoPlayer FindPlayer(Node node)
    {
        if (node is DemoPlayer p) return p;
        foreach (Node child in node.GetChildren())
            if (FindPlayer(child) is { } found) return found;
        return null;
    }

    private void Phase(int phase, string caption)
    {
        if (_phase == phase) return;
        _phase = phase;
        _caption.Text = caption;
        GD.Print($"CAPTURE t={_t:0.0} {caption} lock={_player.Classes.Target != null} headLow={_player.Head.HeadLow} southpaw={_player.Southpaw}");
    }

    private static void Press(string action, bool down, float strength = 1f)
    {
        if (down) Input.ActionPress(action, strength); else Input.ActionRelease(action);
    }

    // Right stick by clock position (x right, y down).
    private static void Stick(float x, float y)
    {
        Press("look_left", x < -0.05f, -x);
        Press("look_right", x > 0.05f, x);
        Press("look_up", y < -0.05f, -y);
        Press("look_down", y > 0.05f, y);
    }
    private static void StickClock(float deg, float mag = 0.95f)
    {
        float r = Mathf.DegToRad(deg);
        Stick(Mathf.Sin(r) * mag, -Mathf.Cos(r) * mag);
    }
    private static void FreeStick() => Stick(0f, 0f);

    public override void _PhysicsProcess(double delta)
    {
        _t += (float)delta;
        if (_player != null && _phase >= 0) _player.Camera.ResetPitch();   // stick grammar must not tilt the capture camera
        float t = _t;
        if (_phase < 0 && t > 0.4f)
        {
            _player.Classes.Use(new BoxerKit());
            _player.FoeKind = "Boxer";
            _player.FoeCount = 1;
            _player.FoesOn = true;
            _foe = _player.Foes[0];
            _foe.Squad.Tuning.Attack = false;   // scripted foe: circles/guards, leg sweep is thrown by hand
            _player.GlobalPosition = DemoPlayer.FoeArena + new Vector3(0f, 0.2f, -9.2f);
            _player.Rotation = new Vector3(0f, Mathf.Pi, 0f);
            _player.Velocity = Vector3.Zero;
            Phase(0, "Boxer revision capture");
        }
        else if (t is > 0.9f and <= 1.0f) { Phase(1, "R3 lock on"); Press(ClassController.LockAction, true); }
        else if (t is > 1.0f and <= 2.4f) { Press(ClassController.LockAction, false); Phase(2, "1. Grounded boxing steps (LS)"); Press("forward", true); }
        else if (t is > 2.4f and <= 2.9f) { Press("forward", false); Phase(3, "2. LS flick sidestep"); Press("right", true); }
        else if (t is > 2.9f and <= 3.6f) { Press("right", false); Phase(4, "3. LB hold: stance switch"); Press("grapple_throw", true); }
        else if (t is > 3.6f and <= 3.9f) { Press("grapple_throw", false); Phase(5, "Southpaw (indicator)"); }
        else if (t is > 3.9f and <= 4.15f) { Phase(6, "4. Jab flick (southpaw 1 o'clock)"); StickClock(30f); }
        else if (t is > 4.15f and <= 4.6f) FreeStick();
        else if (t is > 4.6f and <= 4.85f) { Phase(7, "Cross flick (southpaw 11)"); StickClock(-30f); }
        else if (t is > 4.85f and <= 5.3f) FreeStick();
        else if (t is > 5.3f and <= 6.1f)
        {
            Phase(8, "5. Left hook roll 9-10-11-12");
            float u = (t - 5.3f) / 0.8f;
            StickClock(Mathf.Lerp(-90f, 0f, u));
        }
        else if (t is > 6.1f and <= 6.6f) FreeStick();
        else if (t is > 6.6f and <= 7.7f)
        {
            Phase(9, "6. Right uppercut roll 3-4-5-6-5-4-3");
            float u = (t - 6.6f) / 1.1f;
            float angle = u < 0.5f ? Mathf.Lerp(90f, 180f, u * 2f) : Mathf.Lerp(180f, 90f, (u - 0.5f) * 2f);
            StickClock(angle);
        }
        else if (t is > 7.7f and <= 8.2f) FreeStick();
        else if (t is > 8.2f and <= 8.9f) { Phase(10, "7. RB head low"); Press("lean_dodge", true); StickClock(0f); }
        else if (t is > 8.9f and <= 9.15f) { Press("lean_dodge", false); FreeStick(); Phase(11, "Head low stays set"); }
        else if (t is > 9.15f and <= 9.4f) { Phase(12, "8. Body shot + struck-side flash"); StickClock(30f); }
        else if (t is > 9.4f and <= 10.0f) FreeStick();
        else if (t is > 10.0f and <= 10.7f)
        {
            Phase(13, "9. LT low guard: leg dodge");
            Press("boxing_guard", true); StickClock(180f);
            if (!_legThrown && t > 10.25f && _foe != null)
            {
                _legThrown = true;
                _foe.Striker.Begin(new Strike(2.2f, 1.6f, 10f, 0.18f, 0.3f)
                { Clip = "leg_sweep", On = Wounds.Legs, Weapon = "Fists" });
            }
        }
        else if (t is > 10.7f and <= 11.1f) { Press("boxing_guard", false); FreeStick(); }
        else if (t is > 11.1f and <= 11.9f) { Phase(14, "10. Close in for clinch"); Press("forward", true); }
        else if (t is > 11.9f and <= 12.05f) { Press("forward", false); Phase(15, "LB tap: clinch torso grab"); Press("grapple_throw", true); }
        else if (t is > 12.05f and <= 12.8f) Press("grapple_throw", false);
        else if (t is > 12.8f and <= 12.95f) { Phase(16, "LB tap + back: push away / separation"); Press("backward", true); Press("grapple_throw", true); }
        else if (t is > 12.95f and <= 13.7f) { Press("grapple_throw", false); Press("backward", false); }
        else if (t is > 13.7f and <= 13.85f) { Phase(17, "11. R3 deselect"); Press(ClassController.LockAction, true); }
        else if (t is > 13.85f and <= 14.4f) Press(ClassController.LockAction, false);
        else if (t is > 14.4f and <= 14.55f) { Phase(18, "R3 reselect"); Press(ClassController.LockAction, true); }
        else if (t > 14.55f)
        {
            Press(ClassController.LockAction, false);
            if (t > 15.2f) { GD.Print("CAPTURE DONE frames=" + _frame); GetTree().Quit(0); }
        }

        if (t > 0.8f && Engine.GetPhysicsFrames() % 15 == 0)
        {
            Image img = GetViewport().GetTexture().GetImage();
            if (img != null && !img.IsEmpty()) img.SavePng($"{_out}/frame_{_frame++:D3}.png");
        }
    }
}

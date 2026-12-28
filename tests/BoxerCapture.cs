using System.IO;
using Godot;
using ParkourClasses;

// Manual capture pass for the boxer revision + evening additions:
// minimal transparent clip UI, dojo summon enemy/ally via context X
// with floating prompt, grounded steps, stance switch, jab/cross,
// hook/uppercut rolls, head-low body shot, clinch separation.
// Third-person, foe in frame; captions are the only big text.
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
        Engine.TimeScale = 4.0;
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
        // No pitch reset: RS grammar must not tilt the camera by itself
        // now (playtest fix); pitch is logged in phase captions.
        float t = _t;
        if (_phase < 0 && t > 0.4f)
        {
            _player.Classes.Use(new BoxerKit());
            _player.Enemies = false;
            _player.FoesOn = false;
            _player.AlliesOn = false;
            _player.Camera.View = ParkourMovement.CameraView.ThirdPerson;
            _player.Camera.IndoorDistance = 3.4f;   // close enough to read arms/stance
            _player.UiModeSetting = UiMode.Minimal;   // clip UI default
            // South of the dojo buttons, facing the mat (and the sign).
            _player.GlobalPosition = Dojo.Center + new Vector3(-2.2f, 0.2f, 12.6f);
            _player.Rotation = Vector3.Zero;
            _player.Velocity = Vector3.Zero;
            Phase(0, "Dojo + minimal transparent UI");
        }
        else if (t is > 0.9f and <= 1.3f) { Phase(1, "[X] Summon enemy (floating prompt)"); Press("forward", true); }
        else if (t is > 1.3f and <= 1.45f) { Press("forward", false); Press(DemoPlayer.InteractAction, true); }
        else if (t is > 1.45f and <= 2.0f)
        {
            Press(DemoPlayer.InteractAction, false);
            if (_foe == null && _player.Dojo.Entries.Count > 0)
            {
                _foe = _player.Dojo.Entries[0].Npc;
                _foe.Squad.Tuning.Attack = false;   // scripted foe
            }
            Phase(2, "Enemy summoned: your class, 10 min");
        }
        else if (t is > 2.0f and <= 2.15f) { Phase(3, "[X] Summon ally"); _player.GlobalPosition = Dojo.Center + new Vector3(2.2f, 0.2f, 12.4f); _player.Rotation = Vector3.Zero; }
        else if (t is > 2.15f and <= 2.3f) Press(DemoPlayer.InteractAction, true);
        else if (t is > 2.3f and <= 2.9f) { Press(DemoPlayer.InteractAction, false); Phase(4, "Ally summoned"); }
        else if (t is > 2.90f and <= 3.05f)
        {
            Phase(5, "R3 lock on");
            if (_player.Dojo.Entries.Count > 1) _player.Dojo.Entries[1].Npc.Squad.Tuning.Attack = false;
            _player.GlobalPosition = _foe != null
                ? _foe.GlobalPosition + new Vector3(0f, 0.2f, 2.0f)
                : Dojo.Center + new Vector3(0f, 0.2f, 3.5f);
            _player.Rotation = Vector3.Zero;
            _player.Velocity = Vector3.Zero;
            Press(ClassController.LockAction, true);
        }
        else if (t is > 3.05f and <= 4.40f) { Press(ClassController.LockAction, false); Phase(6, "Grounded boxing steps (LS)"); Press("forward", true); }
        else if (t is > 4.40f and <= 4.90f) { Press("forward", false); Phase(3, "LS flick sidestep"); Press("right", true); }
        else if (t is > 4.90f and <= 5.60f) { Press("right", false); Phase(4, "LB hold: stance switch"); Press("grapple_throw", true); }
        else if (t is > 5.60f and <= 5.90f) { Press("grapple_throw", false); Phase(5, "Southpaw (indicator)"); }
        else if (t is > 5.90f and <= 6.15f) { Phase(6, "Jab flick (southpaw 1 o'clock)"); StickClock(30f); }
        else if (t is > 6.15f and <= 6.60f) FreeStick();
        else if (t is > 6.60f and <= 6.85f) { Phase(7, "Cross flick (southpaw 11)"); StickClock(-30f); }
        else if (t is > 6.85f and <= 7.30f) FreeStick();
        else if (t is > 7.30f and <= 8.10f)
        {
            Phase(8, "Left hook roll 9-10-11-12");
            float u = (t - 7.3f) / 0.8f;
            StickClock(Mathf.Lerp(-90f, 0f, u));
        }
        else if (t is > 8.10f and <= 8.60f) FreeStick();
        else if (t is > 8.60f and <= 9.70f)
        {
            Phase(9, "Right uppercut roll 3-4-5-6-5-4-3");
            float u = (t - 8.6f) / 1.1f;
            float angle = u < 0.5f ? Mathf.Lerp(90f, 180f, u * 2f) : Mathf.Lerp(180f, 90f, (u - 0.5f) * 2f);
            StickClock(angle);
        }
        else if (t is > 9.70f and <= 10.20f) FreeStick();
        else if (t is > 10.20f and <= 10.90f) { Phase(10, "RB head low"); Press("lean_dodge", true); StickClock(0f); }
        else if (t is > 10.90f and <= 11.15f) { Press("lean_dodge", false); FreeStick(); Phase(11, "Head low stays set"); }
        else if (t is > 11.15f and <= 11.40f) { Phase(12, "Body shot + struck-side flash"); StickClock(30f); }
        else if (t is > 11.40f and <= 12.00f) FreeStick();
        else if (t is > 12.00f and <= 12.70f)
        {
            Phase(13, "LT low guard: leg dodge");
            Press("boxing_guard", true); StickClock(180f);
            if (!_legThrown && t > 12.25f && _foe != null)
            {
                _legThrown = true;
                _foe.Striker.Begin(new Strike(2.2f, 1.6f, 10f, 0.18f, 0.3f)
                { Clip = "leg_sweep", On = Wounds.Legs, Weapon = "Fists" });
            }
        }
        else if (t is > 12.70f and <= 13.10f) { Press("boxing_guard", false); FreeStick(); }
        else if (t is > 13.10f and <= 13.90f) { Phase(14, "Close in for clinch"); Press("forward", true); }
        else if (t is > 13.90f and <= 14.05f) { Press("forward", false); Phase(15, "LB tap: clinch torso grab"); Press("grapple_throw", true); }
        else if (t is > 14.05f and <= 14.80f) Press("grapple_throw", false);
        else if (t is > 14.80f and <= 14.95f) { Phase(16, "LB tap + back: push away / separation"); Press("backward", true); Press("grapple_throw", true); }
        else if (t is > 14.95f and <= 15.70f) { Press("grapple_throw", false); Press("backward", false); }
        else if (t is > 15.70f and <= 15.85f) { Phase(17, "R3 deselect"); Press(ClassController.LockAction, true); }
        else if (t is > 15.85f and <= 16.40f) Press(ClassController.LockAction, false);
        else if (t is > 16.40f and <= 16.55f) { Phase(18, "R3 reselect"); Press(ClassController.LockAction, true); }
        else if (t is > 16.55f and <= 17.40f)
        {
            Press(ClassController.LockAction, false);
            Phase(19, "RS up/down locked: camera stays on enemy");
            StickClock(t < 17.0f ? 0f : 180f);
        }
        else if (t is > 17.40f and <= 18.60f)
        {
            FreeStick();
            Phase(20, "LT guard creep (extremely slow move)");
            Press("boxing_guard", true); Press("forward", true);
        }
        else if (t is > 18.60f and <= 19.40f)
        {
            Press("boxing_guard", false); Press("forward", false);
            Phase(21, "LB hold: stance switch back (blade mirror)");
            Press("grapple_throw", true);
        }
        else if (t > 19.40f)
        {
            Press("grapple_throw", false);
            Phase(22, $"Orthodox again pitch={_player.Camera.Pitch:0.00} blade={_player.Animator.BladeYaw:0.00}");
            if (t > 20.2f) { GD.Print("CAPTURE DONE frames=" + _frame); GetTree().Quit(0); }
        }

        if (t > 0.8f && Engine.GetPhysicsFrames() % 10 == 0)
        {
            Image img = GetViewport().GetTexture().GetImage();
            if (img != null && !img.IsEmpty()) img.SavePng($"{_out}/frame_{_frame++:D3}.png");
        }
    }
}

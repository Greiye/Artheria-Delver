using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Clip UI modes, context button X, dojo summons, floating-label layout
// (Michael, 2026-12-26 evening).
// Run: godot --headless --fixed-fps 60 --path . res://tests/dojo_interact_test.tscn
public partial class DojoInteractTest : Node
{
    private DemoPlayer _player;
    private int _failures;
    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async Task Press(string action)
    {
        Input.ActionPress(action);
        await Frames(2);
        Input.ActionRelease(action);
        await Frames(2);
    }

    private async Task Place(Vector3 at, float yaw = 0f)
    {
        _player.GlobalPosition = at;
        _player.Rotation = new Vector3(0f, yaw, 0f);
        _player.Velocity = Vector3.Zero;
        await Frames(3);
    }

    public override async void _Ready()
    {
        try
        {
            Pure();
            var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
            AddChild(scene);
            _player = scene.GetNode<DemoPlayer>("Player");
            await Frames(5);
            _player.Enemies = false;
            _player.Classes.Self.Endless = true;
            await UiModes();
            await DojoFlow();
            await InteractFlow();
        }
        catch (System.Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Pure()
    {
        var ui = new ClipUiState();
        Check("UI default full, opacity 35%", ui.Effective == UiMode.Full && Mathf.IsEqualApprox(ui.Opacity, 0.35f));
        ui.SetMode(UiMode.Hidden);
        ui.BeginRecording();
        Check("Recording forces minimal", ui.Effective == UiMode.Minimal);
        ui.EndRecording();
        Check("Prior mode restored after record", ui.Effective == UiMode.Hidden);
        ui.Opacity = 5f;
        Check("Opacity clamped", ui.Opacity == 1f);

        var targets = new List<(Vector3, float, bool)>
        {
            (new Vector3(0f, 0f, -3f), 2.4f, true),    // out of range
            (new Vector3(0f, 0f, 1.5f), 2.4f, true),   // behind
            (new Vector3(0.4f, 0f, -1.8f), 2.4f, true),// in cone, farther
            (new Vector3(-0.3f, 0f, -1.2f), 2.4f, true),// in cone, nearest
            (new Vector3(0f, 0f, -0.8f), 2.4f, false), // disabled
        };
        Check("Picker nearest in range+cone", InteractPicker.Pick(targets, Vector3.Zero, Vector3.Forward) == 3);
        Check("Picker none behind", InteractPicker.Pick([(new Vector3(0f, 0f, 1.5f), 2.4f, true)], Vector3.Zero, Vector3.Forward) == -1);
        Check("Picker point-blank any facing", InteractPicker.Pick([(new Vector3(0f, 0f, 0.5f), 2.4f, true)], Vector3.Zero, Vector3.Forward) == 0);

        // Clustered anchors: cap 6 of 10, zero overlap, priority wins.
        var items = new List<(Vector2, Vector2, int, float)>();
        for (int i = 0; i < 10; i++)
            items.Add((new Vector2(640f + i * 6f, 360f), new Vector2(150f, 24f), i == 9 ? 0 : i == 8 ? 1 : 4, 5f + i));
        var placed = FloatLayout.Place(items, new Vector2(1280f, 720f));
        int shown = 0;
        bool overlap = false;
        for (int i = 0; i < placed.Length; i++)
        {
            if (placed[i] == null) continue;
            shown++;
            for (int j = i + 1; j < placed.Length; j++)
                if (placed[j] is { } other && placed[i].Value.Intersects(other)) overlap = true;
        }
        Check("Float cap 6", shown == 6, $"{shown} shown");
        Check("Float zero overlap clustered", !overlap);
        Check("Float prompt+locked survive cap", placed[9] != null && placed[8] != null);
    }

    private async Task UiModes()
    {
        _player.UiModeSetting = UiMode.Full;
        await Frames(2);
        Check("Full: debug HUD + pad list", _player.Hud.Visible && !_player.Pad.Minimal && !_player.Pad.UiHidden);
        _player.Capture.ClipUi(true);
        await Frames(2);
        Check("Record: minimal auto", _player.Ui.Effective == UiMode.Minimal && !_player.Hud.Visible && _player.Pad.Minimal);
        Check("Record: pad transparent", Mathf.IsEqualApprox(_player.Pad.Modulate.A, _player.UiOpacity));
        Check("Record: floating reduced", FloatingLabels.Instance.Mode == UiMode.Minimal);
        _player.Capture.ClipUi(false);
        await Frames(2);
        Check("Stop: full restored", _player.Ui.Effective == UiMode.Full && _player.Hud.Visible && !_player.Pad.Minimal);
        _player.UiModeSetting = UiMode.Hidden;
        await Frames(2);
        Check("Hidden: pad+floating gone", _player.Pad.UiHidden && FloatingLabels.Instance.Mode == UiMode.Hidden);
        _player.UiModeSetting = UiMode.Full;
        await Frames(2);
    }

    private async Task DojoFlow()
    {
        var dojo = _player.Dojo;
        Check("Dojo built", dojo != null && dojo.EnemyButton != null && dojo.AllyButton != null && dojo.Lever != null);
        _player.UseClass("Boxer");
        Vector3 button = dojo.EnemyButton.GlobalPosition;
        await Place(button + new Vector3(0f, 0.1f, 2f));
        await Frames(2);
        Check("Prompt over summon button", _player.InteractPrompt.Contains("Summon enemy"), _player.InteractPrompt);
        int dashed = 0;
        _player.Motor.Dashed += () => dashed++;
        Input.ActionPress("dash");
        await Press(DemoPlayer.InteractAction);
        Input.ActionRelease("dash");
        await Frames(3);
        Check("X summons one enemy", dojo.AliveCount(false) == 1, $"{dojo.AliveCount(false)}");
        Check("Summoned as current class", dojo.Entries[0].Npc.Kind == "Boxer", dojo.Entries[0].Npc.Kind);
        Check("Interact beats dash", dashed == 0, $"{dashed} dashes");

        // Lever: enemies passive.
        await Place(dojo.Lever.GlobalPosition + new Vector3(0f, 0.1f, 2f));
        Check("Lever prompt", _player.InteractPrompt.Contains("lever"), _player.InteractPrompt);
        await Press(DemoPlayer.InteractAction);
        Check("Lever pulled", dojo.Lever.On);

        for (int i = 0; i < 7; i++) dojo.Summon(false);
        Check("Cap 8 enemies", dojo.AliveCount(false) == Dojo.Cap);
        Check("9th summon refused at cap", !dojo.Summon(false) && dojo.AliveCount(false) == Dojo.Cap);
        Check("Summon ally", dojo.Summon(true) && dojo.AliveCount(true) == 1);
        Check("Ally is current class", dojo.Entries[^1].Npc.Kind == "Boxer");

        // Lifetime on a simulated clock.
        var ally = dojo.Entries[^1];
        ally.Age = Dojo.Lifetime - 5f;
        dojo.Tick(4.9f);
        Check("Ally alive before 600 s", dojo.Entries.Contains(ally));
        dojo.Tick(0.2f);
        Check("Ally disappears at 600 s", !dojo.Entries.Contains(ally));

        // Death despawn.
        var foe = dojo.Entries[0];
        foe.Npc.Combatant.Suffer(99999f);
        Check("Beaten enemy goes to their knees first", foe.Npc.Combatant.Downed && foe.Npc.Combatant.IsAlive);
        foe.Npc.Combatant.EndDowned(true, new HitInfo { Source = _player.Classes.Self });
        await Frames(3);
        Check("Killed enemy down", !foe.Npc.Combatant.IsAlive);
        dojo.Tick(1f);
        Check("Body still fading at 1 s", dojo.Entries.Contains(foe));
        dojo.Tick(1.1f);
        Check("Body gone by ~2 s", !dojo.Entries.Contains(foe));

        // Leash.
        dojo.Summon(true);
        var stray = dojo.Entries[^1];
        stray.Npc.GlobalPosition = Dojo.Center + new Vector3(60f, 0f, 0f);
        dojo.Tick(0.01f);
        float fromCentre = (stray.Npc.GlobalPosition - Dojo.Center).Length();
        Check("Leash returns stray to training area", fromCentre <= Dojo.BoundsRadius, $"{fromCentre:0.0} m");
        dojo.Clear();
        await Frames(3);
        Check("Dojo cleared", dojo.Entries.Count == 0);
    }

    private async Task InteractFlow()
    {
        // Prop pickup with X, two classes.
        foreach (string kind in new[] { "Fighter", "Boxer" })
        {
            _player.UseClass(kind);
            await Place(new Vector3(50f, 0.1f, 36f));
            var prop = Prop.Spawn(_player.GetParent(), PropKind.Bottle, _player.GlobalPosition + new Vector3(0f, 0f, -1.1f), 0f);
            await Frames(5);
            Check($"{kind}: pickup prompt", _player.InteractPrompt.Contains("Pick up"), _player.InteractPrompt);
            await Press(DemoPlayer.InteractAction);
            await Frames(3);
            Check($"{kind}: X picks up floor item", _player.PropHands.Held == prop);
            _player.PropHands.PutDown();
            await Frames(3);
            prop.QueueFree();
            await Frames(2);
        }

        // Nearest target wins.
        await Place(new Vector3(50f, 0.1f, 36f));
        var far = new Interactable { Position = _player.GlobalPosition + new Vector3(0f, 0f, -2f), Prompt = () => "Far thing", Act = () => { } };
        var near = new Interactable { Position = _player.GlobalPosition + new Vector3(0.3f, 0f, -1.1f), Prompt = () => "Near thing", Act = () => { } };
        _player.GetParent().AddChild(far);
        _player.GetParent().AddChild(near);
        await Frames(3);
        Check("Nearest interactable wins", _player.InteractPrompt.Contains("Near thing"), _player.InteractPrompt);
        far.QueueFree();
        near.QueueFree();
        await Frames(2);

        // No target: dash falls through (no class: dash is parkour's).
        _player.UseClass("None");
        await Place(new Vector3(50f, 0.1f, 36f));
        await Frames(2);
        Check("No prompt in the open", _player.InteractPrompt == "", _player.InteractPrompt);
        _player.Motor.Agility.Rating = 12;
        await Place(new Vector3(20f, 0.1f, 20f));
        await Frames(15);
        Input.ActionPress("dash");
        await Frames(3);
        Input.ActionRelease("dash");
        float speed = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
        Check("No target: dash still fires", speed > 3f, $"{speed:0.0} m/s");
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using CaptureTool;
using Godot;
using ParkourClasses;

// KORI as the player's own Boxer, played through the pad's sticks and buttons by a script that reacts, against an ordinary enemy Boxer who decides for itself.
public partial class FightFilm : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private DemoPlayer _p; private ClassEnemy _foe; private Camera3D _cam; private Vector3 _mid; private float _yaw; private bool _busy, _over;
    private int _tick, _landed, _taken, _iStopped, _theyStopped, _slipped; private readonly RandomNumberGenerator _dice = new();
    private ClassController C => _p.Classes;
    private float Far => (_foe.GlobalPosition - _p.GlobalPosition with { Y = _foe.GlobalPosition.Y }).Length();
    private string Arg(string key, string or) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? or;

    public override async void _Ready()
    {
        ulong seed = ulong.Parse(Arg("seed", "3")); string film = Arg("film", "side");
        GD.Seed(seed); _dice.Seed = seed;
        GetViewport().Disable3D = true;
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>(); AddChild(map);
        _p = map.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _p.Enemies = false; _p.UseFamiliarity = false; _p.Motor.ClumsyMovement = false;
        BoxerKit.RealGloves = true;
        _p.UseClass("Boxer");
        if (_p.Dog != null) (_p.Dog.Visible, _p.Visual.Visible, _p.Dog.ProcessMode) = (false, true, ProcessModeEnum.Disabled);
        _p.GlobalPosition = Open; _p.Rotation = Vector3.Zero; _p.Velocity = Vector3.Zero;
        var squad = new EnemySquad(Arg("show", "fight") == "punches" ? new EnemyTuning { Attack = false, Block = false, Chase = false, Dodge = false, Kneel = false } : new EnemyTuning { Aggression = 0.9f });
        _foe = _p.MakeFoe("Boxer", Open + Vector3.Forward * 2.6f, squad, Mathf.Pi);
        await Frames(10);
        Input.ActionPress("shared_lock"); await Frames(2); Input.ActionRelease("shared_lock");
        _foe.Classes.Engage(C.Self);
        await Frames(20);
        foreach (CanvasLayer l in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) l.Visible = false;
        C.Self.Struck += (hit, r, d) => { Log($"KORI {r} {d:0} {(hit.On is { Length: > 0 } on ? on[0] : "")}"); if (d > 0f) _taken++; if (r == HitResult.Evaded) _slipped++; };
        _foe.Combatant.Struck += (hit, r, d) => { Log($"FOE {r} {d:0} {(hit.On is { Length: > 0 } on ? on[0] : "")}"); if (d > 0f) _landed++; };
        foreach (var l in new[] { C.Limb, C.OffLimb }) l.Met += (k, mine, _) => { Log($"met {k} mine {mine}"); if (mine) _theyStopped++; else _iStopped++; };
        _mid = Middle();
        if (film == "side")
        {
            AddChild(_cam = new Camera3D { Fov = 34f }); GetViewport().Disable3D = false;
        }
        else AngleRig.On(_p, r => (r.Size, r.Focus, r.Depth) = (2.7f, () => _mid, 4f));
        int from = Engine.GetFramesDrawn();
        int most = int.Parse(Arg("ticks", "1500"));
        GloveArms.Captured = Arg("captured", "0") == "1";
        _ = Arg("show", "fight") switch { "moves" => Moves(), "punches" => Punches(), _ => Play() };
        while (_tick < most && C.Self.IsAlive && _foe.Combatant.IsAlive && _foe.Combatant.Health > 1.5f) { await Frames(1); _tick++; if (_tick % 60 == 0) Log($"-- {Far:0.00} m, {C.Self.Health:0} v {_foe.Combatant.Health:0}, foe {_foe.Brain.Doing}, y {_foe.GlobalPosition.Y:0.0}"); }
        _over = true; Free();
        await Frames(_tick < most ? 110 : 20);
        GD.Print($"SUM seed {seed} ticks {_tick} KORI landed {_landed} stopped {_iStopped} slipped {_slipped} taken {_taken}, foe stopped {_theyStopped}; {C.Self.Health:0} v {_foe.Combatant.Health:0}");
        GD.Print($"FILM {from} {Engine.GetFramesDrawn()}");
        GetTree().Quit();
    }
    private void Log(string s) => GD.Print($"T {_tick} {s}");
    private Vector3 Middle() => ((_p.GlobalPosition + _foe.GlobalPosition) * 0.5f) with { Y = 1.15f };

    private Vector3? _pin;
    public override void _PhysicsProcess(double d) { if (_pin is { } at && IsInstanceValid(_foe)) (_foe.GlobalPosition, _foe.Velocity) = (at, Vector3.Zero); }

    public override void _Process(double d)
    {
        if (_foe == null || !IsInstanceValid(_foe)) return;
        foreach (var n in GetTree().CurrentScene.GetChildren()) if (n is MeshInstance3D { Mesh: SphereMesh } ball) ball.Visible = false;    // the marker that covers the side struck
        _mid = _mid.Lerp(Middle(), 1f - Mathf.Exp(-4f * (float)d));
        if (_cam == null) return;
        Vector3 between = (_foe.GlobalPosition - _p.GlobalPosition) with { Y = 0f };
        float want = Mathf.Atan2(between.X, between.Z) + Mathf.DegToRad(72f);     // from KORI's side, a little behind them
        _yaw = _cam.Current ? Mathf.LerpAngle(_yaw, want, 1f - Mathf.Exp(-1.6f * (float)d)) : want;
        _cam.LookAtFromPosition(_mid + new Vector3(Mathf.Sin(_yaw), 0.12f, Mathf.Cos(_yaw)) * 4.1f, _mid);
        _cam.MakeCurrent();
    }

    // --- the one with the pad

    private (GlovePath Path, bool Left)? Coming()
    {
        foreach (bool left in new[] { true, false })
            if (_foe.Classes.LimbOn(left) is { State: SwordState.WindUp or SwordState.Swing } hand && hand.Work.Path is GlovePath path) return (path, left);
        return null;
    }

    private async Task Play()
    {
        int rest = 20;
        while (!_over)
        {
            if (Coming() is { } blow && Far < 1.6f && !C.LimbsBusy)
            {
                Walk(0f);
                await Frames(5);
                if (_dice.Randf() < 0.75f) { await Answer(blow.Path, blow.Left); if (_p.CounterOpen) { await Combo(_dice.RandiRange(0, 3)); rest = 14; } }
                else await Frames(14);
                continue;
            }
            float far = Far;
            // Gives someone on the floor room, as a boxer goes to a corner
            if (_foe.Combatant.Floored > 0f || _foe.Combatant.Rising > 0f) { Walk(far < 1.9f ? -0.7f : 0f); await Frames(1); continue; }
            Walk(far > 1.2f ? 0.9f : far < 0.8f ? -0.7f : 0f);
            if (far < 1.35f && rest-- <= 0 && C.CanAct) { Walk(0f); await Combo(_dice.RandiRange(0, 6)); rest = _dice.RandiRange(12, 40); }
            await Frames(1);
        }
        Free();
    }

    // A jab and a hook, twice, at someone who stands there
    private async Task Punches()
    {
        _pin = _p.GlobalPosition + (_foe.GlobalPosition - _p.GlobalPosition).Normalized() * 0.95f;      // stands where it is put
        await Frames(40);
        for (int i = 0; i < 2; i++)
        {
            await Jab(); await Frames(50);
            await Hook(); await Frames(60);
        }
        _over = true; _tick = 100000;
    }

    // One of each: a slip and the counter, a feint and what follows it, a clinch and the push away
    private async Task Moves()
    {
        string Did() => $"{_p.LastCombatMove}, counter {_p.CounterOpen}, {C.Self.Stamina:0} v {_foe.Combatant.Stamina:0} breath, {Far:0.00} m";
        for (int tries = 0; tries < 6 && !_over; tries++)
        {
            while (!_over && !(Coming() is { } blow && !blow.Path.IsLow && blow.Path.Punch is PunchKind.Jab or PunchKind.Cross && Far < 1.6f)) { Walk(Far > 1.25f ? 0.9f : Far < 0.9f ? -0.7f : 0f); await Frames(1); }
            Walk(0f); int before = _slipped; bool theirLeft = Coming()?.Left ?? false;
            Input.ActionPress("lean_dodge"); Stick(theirLeft ? -90f : 90f);
            for (int i = 0; i < 40 && _slipped == before && !_over; i++) await Frames(1);
            Free(); await Frames(2);
            if (_slipped == before) { Log("SHOW slip missed"); await Frames(30); continue; }
            Log($"SHOW slipped: {Did()}");
            await (theirLeft ? Cross() : Jab()); await Frames(1); Log($"SHOW after the slip: {Did()}");      // into the side of the arm that is still out
            for (int i = 0; i < 50 && C.LimbsBusy; i++) await Frames(1);
            break;
        }
        await Frames(50);
        while (!_over && (Far > 1.3f || !C.CanAct)) { Walk(Far > 1.3f ? 0.9f : 0f); await Frames(1); }
        Walk(0f);
        await Hook(); await Frames(3);
        Input.ActionPress("boxing_guard"); await Frames(2); Input.ActionRelease("boxing_guard"); await Frames(1);
        Log($"SHOW feint: {Did()}, foe fooled {_foe.Combatant.Fooled:0.00}");
        await Cross(); await Frames(1); Log($"SHOW after the feint: {Did()}");
        for (int i = 0; i < 50 && C.LimbsBusy; i++) await Frames(1);
        await Frames(50);
        for (int tries = 0; tries < 5 && !_over; tries++)
        {
            while (!_over && (Far > 0.95f || !C.CanAct)) { Walk(Far > 0.95f ? 0.9f : 0f); await Frames(1); }
            Walk(0f);
            Input.ActionPress("grapple_throw"); await Frames(3); Input.ActionRelease("grapple_throw"); await Frames(2);
            Log($"SHOW clinch asked: {Did()}");
            for (int i = 0; i < 30 && ((BoxerKit)C.Kit).ClinchVictim == null; i++) await Frames(1);
            if (((BoxerKit)C.Kit).ClinchVictim == null) { Log("SHOW no clinch"); continue; }
            Log($"SHOW clinched: {Did()}");
            await Frames(36); Log($"SHOW held: {Did()}");
            Walk(-1f); await Frames(2);
            Input.ActionPress("grapple_throw"); await Frames(3); Input.ActionRelease("grapple_throw"); await Frames(3);
            Log($"SHOW let go: {Did()}"); Walk(0f);
            break;
        }
        await Frames(70);
        _over = true; _tick = 100000;
    }

    private async Task Answer(GlovePath path, bool left)
    {
        bool under = path.IsLow || path.Punch == PunchKind.Uppercut, round = path.Punch == PunchKind.Hook;
        if (!round && !under && _dice.Randf() < 0.6f) { Input.ActionPress("lean_dodge"); Stick(_dice.Randf() < 0.5f ? -90f : 90f); }
        else { Input.ActionPress("boxing_guard"); Stick(under ? 180f : round ? left ? 90f : -90f : 0f, round || under ? 1f : 0.3f); }
        for (int i = 0; i < 40 && Coming() != null && !_over; i++) await Frames(1);
        await Frames(3);
        Free(); await Frames(3);
    }

    private async Task Combo(int which)
    {
        Func<Task>[] punches = which switch
        {
            0 => [Jab, Cross], 1 => [Jab, Cross, Hook], 2 => [Hook, Cross], 3 => [Cross, Hook], 4 => [Jab], 5 => [Jab, Upper], _ => [Jab, Low, Hook, High],
        };
        foreach (var punch in punches)
        {
            if (_over) return;
            await punch();
            for (int i = 0; i < 50 && C.LimbsBusy && !_over; i++) await Frames(1);
            if (Far > 1.5f) return;
        }
    }
    private Task Jab() => Draw(1, 3, -30f);
    private Task Cross() => Draw(1, 3, 30f);
    private Task Hook() => Draw(2, 2, -90f, -75f, -60f, -45f, -30f, -15f, 0f);
    private Task Upper() => Draw(2, 2, 90f, 110f, 130f, 150f, 180f, 150f, 120f, 90f);
    private async Task Draw(int gap, int each, params float[] clock) { Centre(); await Frames(gap); foreach (float a in clock) { Stick(a); await Frames(each); } Centre(); await Frames(2); }
    private Task Low() => Head(0f);
    private Task High() => Head(180f);
    private async Task Head(float way) { Input.ActionPress("lean_dodge"); Stick(way); await Frames(4); Centre(); await Frames(1); Input.ActionRelease("lean_dodge"); await Frames(2); }
    private void Walk(float ahead) { if (ahead > 0f) Input.ActionPress("forward", ahead); else Input.ActionRelease("forward"); if (ahead < 0f) Input.ActionPress("backward", -ahead); else Input.ActionRelease("backward"); }
    private void Stick(float clock, float far = 1f)
    {
        float r = Mathf.DegToRad(clock); var v = new Vector2(Mathf.Sin(r), -Mathf.Cos(r)) * far;
        Input.ActionPress(v.X >= 0f ? "look_right" : "look_left", Mathf.Abs(v.X)); Input.ActionRelease(v.X >= 0f ? "look_left" : "look_right");
        Input.ActionPress(v.Y >= 0f ? "look_down" : "look_up", Mathf.Abs(v.Y)); Input.ActionRelease(v.Y >= 0f ? "look_up" : "look_down");
    }
    private static void Centre() { foreach (var a in new[] { "look_left", "look_right", "look_up", "look_down" }) Input.ActionRelease(a); }
    private static void Free() { Centre(); foreach (var a in new[] { "boxing_guard", "lean_dodge", "forward", "backward" }) Input.ActionRelease(a); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}

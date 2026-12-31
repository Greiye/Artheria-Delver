using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SteamWagon;

namespace SteamGarage;

// Looks into a steam wagon and works on it, wherever it stands. Open it on a parked wagon; the host holds its player still meanwhile.
// Mouse: click a part, then hold to unbolt or fit it, right-drag to look round. Pad and keys: see Hints.
public partial class Garage : Node3D
{
    [Export] public float BoltTime { get; set; } = 0.25f;           // s to turn one
    [Export] public float LiftHeight { get; set; } = 0.95f;
    [Export] public float ViewRadius { get; set; } = 3.35f;         // in the X-ray, what is farther from the wagon than this is dark
    public Func<string> Money { get; set; }                         // shown in the panel, if set

    public Wagon Wagon { get; private set; }
    public WagonCondition Parts { get; private set; }
    public WagonXray Xray { get; private set; }
    public bool IsOpen => Wagon != null;
    public string Selected { get; private set; }
    public bool Lifted { get; private set; }
    public int Choice { get; private set; }                         // what a new part is made of
    public bool Turning => Wagon?.Idling > 0f;
    public event Action Opened, Closed;
    public event Action<string, bool> Worked;                       // a part came off, or went on (true)
    public event Action Bolted;                                     // one bolt. For a sound

    private const float Slide = 0.4f, Away = 0.8f;
    private readonly List<(string Id, bool Fits)> _jobs = [];
    private readonly Dictionary<Mesh, TriangleMesh> _shapes = new();
    private readonly List<MeshInstance3D> _bolts = [];
    private Node3D _sliding;
    private float _bolted, _slid, _height, _yaw = 2.5f, _pitch = 0.3f, _distance = 6.2f;
    private float? _swings;                                         // the camera, round to the side the part is on
    private bool _holding, _fromHold;
    private Vector3 _look;
    private Transform3D _home;
    private SteamPower.Boiler.State _steam;
    private Camera3D _camera, _before;
    private MeshInstance3D _dark;
    private Node3D _jacks;
    private GaragePanel _panel;
    private Input.MouseModeEnum _mouse;
    private readonly Mesh Bolt = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.03f, RadialSegments = 6, Rings = 1, Material = new StandardMaterial3D { AlbedoColor = new(0.75f, 0.72f, 0.6f), Metallic = 0.4f, Roughness = 0.4f } };

    public override void _Ready()
    {
        AddChild(_camera = new Camera3D { TopLevel = true, Fov = 50f, PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off });
        _camera.AddChild(new OmniLight3D { Name = "Lamp", Position = new(0.6f, 0.6f, 0f), LightEnergy = 0.7f, OmniRange = 8f, LightSpecular = 0.3f, Visible = false });
        // A drum round the wagon, seen from within, and the ground about it
        MeshInstance3D Dark(Mesh mesh) => new() { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://addons/steam_garage/xray/xray_backdrop.gdshader"), RenderPriority = -10 } };
        AddChild(_dark = Dark(new CylinderMesh { TopRadius = ViewRadius, BottomRadius = ViewRadius, Height = 6f, CapBottom = false }));
        (_dark.TopLevel, _dark.Visible) = (true, false);
        var ground = Dark(new PlaneMesh { Size = new(40f, 40f) });
        (ground.Position, ground.RotationDegrees) = (Vector3.Down * 2.92f, new(180f, 0f, 0f));
        _dark.AddChild(ground);
        AddChild(_jacks = new Node3D { TopLevel = true, Visible = false });
        var wood = new StandardMaterial3D { AlbedoColor = new(0.36f, 0.25f, 0.15f) };
        foreach (float x in new[] { -0.34f, 0.34f })
            foreach (float z in new[] { -0.95f, 0.95f })
            {
                _jacks.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.34f, 0.12f, 0.34f), Material = wood }, Position = new(x, 0.06f, z) });
                _jacks.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.16f, 1f, 0.16f), Material = wood }, Position = new(x, 0.5f, z) });
            }
        AddChild(_panel = new GaragePanel { Garage = this, Visible = false });
    }

    // ---------- in and out ----------
    public bool Open(Wagon wagon)
    {
        if (IsOpen || wagon == null || wagon.Occupied || wagon.Fallen || wagon.LinearVelocity.Length() > 0.2f) return false;
        Wagon = wagon;
        Parts = WagonCondition.Of(wagon);
        if (Parts == null) wagon.AddChild(Parts = new WagonCondition { Name = "Condition" });
        (wagon.Pull, wagon.Freeze, _home, _steam) = (0f, true, wagon.GlobalTransform, wagon.Boiler.Save());
        Xray = new(wagon, Parts);
        Parts.Changed += Redraw;
        (_before, _mouse) = (GetViewport().GetCamera3D(), Input.MouseMode);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        (_height, Lifted, Selected, _distance) = (0f, false, null, 6.2f);
        _look = Middle;
        _dark.GlobalPosition = _home.Origin + Vector3.Up * 3.01f;
        _jacks.GlobalTransform = _home;
        _camera.MakeCurrent();
        _camera.GetNode<OmniLight3D>("Lamp").Visible = true;
        PlaceCamera(1f);
        _panel.Visible = true;
        _panel.Refresh();
        Opened?.Invoke();
        return true;
    }

    // Gives the wagon back. Not while it can't stand on its wheels, unless forced: then those are put back on
    public bool Close(bool force = false)
    {
        if (!IsOpen) return true;
        bool there = IsInstanceValid(Wagon) && Wagon.IsInsideTree();
        if (there && Parts.WhyNoRoll is { Count: > 0 } missing)
        {
            if (!force) { _panel.Say($"Fit these before you leave: {Names(missing)}"); return false; }
            StopWork(true);
            foreach (string id in Parts.FittingPlan(missing.Contains)) Parts.Fit(id);
        }
        if (there) { StopWork(true); Xray.Done(); }
        else
        {
            // All that hung on the wagon went with it
            _jobs.Clear(); _bolts.Clear();
            (_sliding, _bolted, _fromHold) = (null, 0f, false);
        }
        if (IsInstanceValid(Parts)) Parts.Changed -= Redraw;
        if (there)
        {
            Wagon.Idling = 0f;
            if (_height > 0f) Wagon.PutAt(_home.Origin, _home.Basis.GetEuler().Y);
            // The fire is made up again before one leaves
            if (_steam.Fire > 0f && Parts.HoldsFire) { Wagon.Boiler.Load(_steam); Wagon.Boiler.TakeWater(0f); }
        }
        (Wagon, Parts, Xray, Selected, _holding) = (null, null, null, null, false);
        _panel.Visible = _dark.Visible = _jacks.Visible = _camera.GetNode<OmniLight3D>("Lamp").Visible = false;
        if (IsInstanceValid(_before) && _before.IsInsideTree()) _before.MakeCurrent(); else _camera.ClearCurrent();
        Input.MouseMode = _mouse;
        Closed?.Invoke();
        return true;
    }

    public override void _ExitTree() => Close(true);

    public static string Names(IEnumerable<string> ids) => string.Join(", ", ids.Select(id => WagonParts.All[id].Label.ToLower()));

    // ---------- work ----------
    public void Select(string id)
    {
        if (!IsOpen || id == Selected) return;
        if (_fromHold) StopWork();
        Selected = Xray.Selected = id;
        if (id != null)
        {
            _distance = Mathf.Min(_distance, 3.4f);
            Vector3 way = WayOut(id), from = new(Mathf.Sin(_yaw), 0f, Mathf.Cos(_yaw));
            if (way.Y == 0f && from.Dot(way) < 0.35f) _swings = Mathf.Atan2(way.X + (way.X == 0f ? Mathf.Sign(from.X) * 0.7f : 0f), way.Z - 0.4f);
        }
        Redraw();
        _panel.Reveal(id);
    }

    // The next part down the list, or up it
    public void Step(int by)
    {
        var ids = WagonParts.All.Keys.ToList();
        int at = Selected == null ? by > 0 ? -1 : 0 : ids.IndexOf(Selected);
        Select(ids[Mathf.PosMod(at + by, ids.Count)]);
    }

    // Off, with everything in its way
    public void TakeOff(string id) { StopWork(); foreach (string one in Parts.RemovalPlan(id)) _jobs.Add((one, false)); _panel.Refresh(); }

    public bool PutOn(string id)
    {
        StopWork();
        if (Parts.BlocksFitting(id) is { Count: > 0 } blocked) _panel.Say($"Take off first: {Names(blocked)}");
        else if (Parts.MissingMounts(id) is { Count: > 0 } needed) _panel.Say($"Fit first: {Names(needed)}");
        else _jobs.Add((id, true));
        _panel.Refresh();
        return _jobs.Count > 0;
    }

    public void PutAllOn() { StopWork(); foreach (string id in Parts.FittingPlan()) _jobs.Add((id, true)); _panel.Refresh(); }

    public bool IsWorking => _jobs.Count > 0;
    public (string Id, bool Fits, int Left, float Share) Work => IsWorking ? (_jobs[0].Id, _jobs[0].Fits, _jobs.Count, _bolted / WagonParts.All[_jobs[0].Id].Bolts) : default;

    // Half turned bolts go back. A part on its way arrives, unless there is no time for it
    public void StopWork(bool now = false)
    {
        if (_sliding != null && !now) { if (_jobs.Count > 1) _jobs.RemoveRange(1, _jobs.Count - 1); return; }
        _sliding?.QueueFree();
        _sliding = null;
        _jobs.Clear();
        ShowBolts(null, 0f);
        (_bolted, _fromHold) = (0f, false);
        if (Xray != null) { Xray.Handling = Xray.Sliding = null; Redraw(); }
    }

    // Work goes on for as long as it is held, on the selected part alone
    public void Hold(bool on)
    {
        if (!on) { _holding = false; if (_fromHold) StopWork(); return; }
        if (_holding || Selected == null || IsWorking) return;
        _holding = true;
        if (!Parts.Fitted(Selected)) _fromHold = PutOn(Selected);
        else if (Parts.BlocksRemoval(Selected) is { Count: > 0 } blocked) _panel.Say($"Take off first: {Names(blocked)}");
        else { TakeOff(Selected); _fromHold = true; }
    }

    public void Mend(string id)
    {
        if (id == null || !IsOpen) return;
        if (Parts.Fitted(id)) _panel.Say("Take it off first");
        else if (!Parts.Repair(id)) _panel.Say(Parts.CanRepair(id) ? "Not enough money" : Parts.Now(id) > 0.9f ? "It needs no mending" : "Past mending. Fit a new one");
        Redraw();
    }

    public void MakeNew(string id)
    {
        if (id == null || !IsOpen) return;
        if (Parts.Fitted(id)) _panel.Say("Take it off first");
        else if (!Parts.Replace(id, Choice)) _panel.Say("Not enough money");
        Redraw();
    }

    public void Choose(int tier) { Choice = Mathf.Clamp(tier, 0, PartTier.All.Count - 1); _panel.Refresh(); }
    public void Lift(bool up) { Lifted = up; _panel.Refresh(); }
    public void Look(WagonXray.Mode mode) { Xray.Look(mode); _dark.Visible = mode != WagonXray.Mode.Off; _panel.Refresh(); }

    // Turns it over by hand, to watch it move
    public void TurnOver()
    {
        if (Wagon.Idling == 0f && !Parts.Fitted("crank")) { _panel.Say("The crankshaft is off"); return; }
        Wagon.Idling = Wagon.Idling > 0f ? 0f : 3f;
        _panel.Refresh();
    }

    private void Redraw(string _) => Redraw();
    private void Redraw() { if (!IsOpen) return; Xray.Refresh(); _panel.Refresh(); }

    public override void _Process(double delta)
    {
        if (!IsOpen) return;
        if (!IsInstanceValid(Wagon) || !Wagon.IsInsideTree()) { Close(true); return; }
        float dt = (float)delta;
        if (Input.MouseMode != Input.MouseModeEnum.Visible) Input.MouseMode = Input.MouseModeEnum.Visible;     // a menu on top gave it back wrongly
        MoveLift(dt);
        DoWork(dt);
        PadLook(dt);
        Xray.Tick(dt);
        PlaceCamera(1f - Mathf.Exp(-7f * dt));
    }

    private void DoWork(float dt)
    {
        if (!IsWorking) return;
        var (id, fits) = _jobs[0];
        var info = WagonParts.All[id];
        // Wheels and what drops out from below need it up in the air
        if (info.NeededToRoll && id != "steering" || info.Out.Y < 0f) { if (!Lifted) Lift(true); if (_height < LiftHeight) return; }
        if (_sliding != null || (fits && Xray.Handling != id)) { SlideOn(id, fits, dt); return; }
        float was = _bolted;
        _bolted = Mathf.Min(info.Bolts, _bolted + dt / BoltTime);
        if ((int)_bolted != (int)was) Bolted?.Invoke();
        ShowBolts(id, fits ? 1f - _bolted / info.Bolts : _bolted / info.Bolts);
        _panel.Progress();
        if (_bolted < info.Bolts) return;
        if (fits) Finish(id, true); else SlideOn(id, false, 0f);
    }

    // A likeness of the part moves, so that it doesn't matter who else is moving the part itself
    private void SlideOn(string id, bool fits, float dt)
    {
        if (_sliding == null)
        {
            Wagon.AddChild(_sliding = new Node3D());
            foreach (var mesh in Parts.Meshes[id])
            {
                var like = new MeshInstance3D { Mesh = mesh.Mesh, MaterialOverride = Parts.Look(id) };
                _sliding.AddChild(like);
                like.GlobalTransform = mesh.GlobalTransform;
            }
            _slid = 0f;
            Xray.Sliding = id;
            Xray.Refresh();
            ShowBolts(null, 0f);
        }
        _slid = Mathf.Min(1f, _slid + dt / Slide);
        float share = fits ? 1f - _slid : _slid;
        _sliding.Position = WayOut(id) * Away * share * share * (3f - 2f * share);
        if (_slid < 1f) return;
        _sliding.QueueFree();
        (_sliding, Xray.Sliding) = (null, null);
        if (!fits) { Finish(id, false); return; }
        Xray.Handling = id;
        Redraw();
    }

    private void Finish(string id, bool fits)
    {
        _jobs.RemoveAt(0);
        _bolted = 0f;
        if (!fits && id == "crank") Wagon.Idling = 0f;
        Xray.Handling = null;
        if (fits) Parts.Fit(id); else Parts.Remove(id);
        ShowBolts(null, 0f);
        if (!IsWorking) _fromHold = false;
        Worked?.Invoke(id, fits);
        Redraw();
    }

    // In the wagon's own space. Sideways is away from its middle
    private Vector3 WayOut(string id)
    {
        Vector3 way = WagonParts.All[id].Out;
        return way.X == 0f ? way : way * (Parts.Middle(id).X < 0f ? -1f : 1f);
    }

    // Bolts in a ring on the face the part comes away from, each turned out in its time
    private void ShowBolts(string id, float out_)
    {
        int count = id == null ? 0 : WagonParts.All[id].Bolts;
        while (_bolts.Count > count) { _bolts[^1].QueueFree(); _bolts.RemoveAt(_bolts.Count - 1); }
        if (count == 0) return;
        Vector3 way = WayOut(id), middle = Parts.Middle(id), across = Mathf.Abs(way.Y) > 0.5f ? Vector3.Right : Vector3.Up, along = way.Cross(across);
        var inverse = Wagon.GlobalTransform.AffineInverse();
        Vector3 half = Vector3.Zero;
        foreach (var mesh in Parts.Meshes[id])
            for (int i = 0; i < 8; i++) half = half.Max((inverse * mesh.GlobalTransform * mesh.GetAabb().GetEndpoint(i) - middle).Abs());
        for (int i = 0; i < count; i++)
        {
            if (_bolts.Count <= i) { var one = new MeshInstance3D { Mesh = Bolt }; Wagon.AddChild(one); _bolts.Add(one); }
            float turned = Mathf.Clamp(out_ * count - i, 0f, 1f), a = Mathf.Tau * (i + 0.5f) / count;
            Vector3 at = middle + way * (half.Dot(way.Abs()) + 0.01f + turned * 0.09f) + across * half.Dot(across.Abs()) * 0.75f * Mathf.Cos(a) + along * half.Dot(along.Abs()) * 0.75f * Mathf.Sin(a);
            _bolts[i].Transform = new(Upright(way) * new Basis(Vector3.Up, turned * 14f), at);
            _bolts[i].Visible = turned < 1f;
        }
    }

    private static Basis Upright(Vector3 way) => Mathf.Abs(way.Y) > 0.5f ? Basis.Identity : new Basis(new Quaternion(Vector3.Up, way));

    // ---------- the wagon and the camera ----------
    private Vector3 Middle => Wagon.GlobalTransform * new Vector3(0f, 1.3f, 0f);

    private void MoveLift(float dt)
    {
        float goal = Lifted ? LiftHeight : 0f;
        if (!Lifted && _height > 0f && Parts.WhyNoRoll.Count > 0) { Lifted = true; _panel.Say($"Fit these before it comes down: {Names(Parts.WhyNoRoll)}"); _panel.Refresh(); return; }
        if (_height == goal) return;
        _height = Mathf.MoveToward(_height, goal, dt * 0.9f);
        Wagon.GlobalTransform = _home.Translated(Vector3.Up * _height);
        _jacks.Visible = _height > 0f;
        _jacks.Scale = new(1f, (0.68f + _height) / 1f, 1f);
    }

    private void PadLook(float dt)
    {
        Vector2 stick = new(Input.GetJoyAxis(0, JoyAxis.RightX), Input.GetJoyAxis(0, JoyAxis.RightY));
        if (stick.Length() > 0.15f) Orbit(stick * dt * 2.4f);
        float zoom = Input.GetJoyAxis(0, JoyAxis.TriggerRight) - Input.GetJoyAxis(0, JoyAxis.TriggerLeft);
        if (Mathf.Abs(zoom) > 0.1f) Zoom(Mathf.Exp(-zoom * dt * 1.2f));
    }

    public void Orbit(Vector2 by) => (_yaw, _pitch, _swings) = (_yaw + by.X, Mathf.Clamp(_pitch + by.Y, -0.5f, 1.45f), null);
    public void Zoom(float by) => _distance = Mathf.Clamp(_distance * by, 1f, 9f);

    private void PlaceCamera(float weight)
    {
        if (_swings is { } to) { _yaw = Mathf.LerpAngle(_yaw, to, weight * 0.6f); if (Mathf.Abs(Mathf.AngleDifference(_yaw, to)) < 0.01f) _swings = null; }
        _look = _look.Lerp(Selected == null ? Middle : Wagon.GlobalTransform * Parts.Middle(Selected), weight);
        Vector3 way = _home.Basis * new Vector3(Mathf.Sin(_yaw) * Mathf.Cos(_pitch), Mathf.Sin(_pitch), Mathf.Cos(_yaw) * Mathf.Cos(_pitch)), at = _look + way * _distance;
        at.Y = Mathf.Max(at.Y, _home.Origin.Y + 0.15f);
        using var sight = PhysicsRayQueryParameters3D.Create(_look, at + way * 0.3f, Wagon.World, [Wagon.GetRid()]);
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(sight);
        if (hit.Count > 0) at = hit["position"].AsVector3() - way * 0.3f;
        if (at.DistanceTo(_look) > 0.05f) _camera.LookAtFromPosition(at, _look);
        _camera.HOffset = -0.13f * _distance;           // clear of the list on the left
    }

    // The part under a point of the screen, or null
    public string Pick(Vector2 at)
    {
        Vector3 from = _camera.ProjectRayOrigin(at), way = _camera.ProjectRayNormal(at);
        (string best, string glass) = (null, null);
        float near = float.MaxValue, nearGlass = float.MaxValue;
        foreach (var (id, meshes) in Parts.Meshes)
            foreach (var mesh in meshes)
            {
                float away = Hit(mesh, from, way);
                if (Xray.IsGlass(id)) { if (away < nearGlass) (nearGlass, glass) = (away, id); }
                else if (away < near) (near, best) = (away, id);
            }
        if (Xray.View != WagonXray.Mode.Off) return best ?? glass;
        // The cab hides what is behind it
        if (Xray.Body.Any(mesh => Hit(mesh, from, way) < Mathf.Min(near, nearGlass))) return null;
        return near < nearGlass ? best : glass;
    }

    private float Hit(MeshInstance3D mesh, Vector3 from, Vector3 way)
    {
        if (!mesh.IsVisibleInTree() || mesh.Mesh == null) return float.MaxValue;
        if (!_shapes.TryGetValue(mesh.Mesh, out var shape)) _shapes[mesh.Mesh] = shape = mesh.Mesh.GenerateTriangleMesh();
        var inverse = mesh.GlobalTransform.AffineInverse();
        using var hit = shape.IntersectRay(inverse * from, inverse.Basis * way);
        return hit.Count == 0 ? float.MaxValue : (mesh.GlobalTransform * hit["position"].AsVector3()).DistanceTo(from);
    }

    // ---------- hands ----------
    public bool OnPad { get; private set; }
    public string Hints => OnPad ? "D-pad choose    Hold A take off or fit    X X-ray    Y lift    LB mend    D-pad left, right tier    RB new part    L3 refit all    R3 turn over    B leave"
        : "Click a part, then hold to take it off or fit it    Right-drag look round    Wheel zoom    X X-ray    L lift    T turn over    Esc leave";

    public void Pointer(InputEvent e)
    {
        if (!IsOpen) return;
        switch (e)
        {
            case InputEventMouseMotion move when (move.ButtonMask & (MouseButtonMask.Right | MouseButtonMask.Middle)) != 0: Orbit(new(-move.Relative.X * 0.006f, move.Relative.Y * 0.006f)); break;
            case InputEventMouseMotion move when !_holding: Hover(Pick(move.Position)); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }: Zoom(0.9f); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }: Zoom(1.1f); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } click:
                if (!click.Pressed) { Hold(false); break; }
                string id = Pick(click.Position);
                if (id == null || id != Selected) Select(id); else Hold(true);
                break;
        }
    }

    public void Hover(string id) { if (Xray == null || Xray.Hovered == id) return; Xray.Hovered = id; Xray.Refresh(); }

    public override void _Input(InputEvent e)
    {
        if (!IsOpen || GetTree().Paused) return;
        bool pad = e is InputEventJoypadButton or InputEventJoypadMotion { AxisValue: > 0.3f or < -0.3f };
        if ((pad || e is InputEventKey or InputEventMouse) && pad != OnPad) { OnPad = pad; _panel.Refresh(); }
        bool mine = true;
        switch (e)
        {
            case InputEventKey { Echo: false, PhysicalKeycode: Key.Space or Key.Enter } key: Hold(key.Pressed); break;
            case InputEventJoypadButton { ButtonIndex: JoyButton.A } a: Hold(a.Pressed); break;
            case InputEventKey { Pressed: true, PhysicalKeycode: Key.Down }: Step(1); break;
            case InputEventKey { Pressed: true, PhysicalKeycode: Key.Up }: Step(-1); break;
            case InputEventKey { Pressed: true, Echo: false } key: mine = Press(key.PhysicalKeycode switch { Key.X => JoyButton.X, Key.L => JoyButton.Y, Key.M => JoyButton.LeftShoulder, Key.N => JoyButton.RightShoulder, Key.R => JoyButton.LeftStick, Key.T => JoyButton.RightStick, Key.Left => JoyButton.DpadLeft, Key.Right => JoyButton.DpadRight, Key.Escape => JoyButton.B, _ => JoyButton.Invalid }); break;
            case InputEventJoypadButton { Pressed: true } button: mine = Press(button.ButtonIndex); break;
            default: mine = false; break;
        }
        if (mine) GetViewport().SetInputAsHandled();
    }

    private bool Press(JoyButton button)
    {
        switch (button)
        {
            case JoyButton.DpadDown: Step(1); break;
            case JoyButton.DpadUp: Step(-1); break;
            case JoyButton.DpadLeft: Choose(Choice - 1); break;
            case JoyButton.DpadRight: Choose(Choice + 1); break;
            case JoyButton.X: Look((WagonXray.Mode)(((int)Xray.View + 1) % 3)); break;
            case JoyButton.Y: Lift(!Lifted); break;
            case JoyButton.LeftShoulder: Mend(Selected); break;
            case JoyButton.RightShoulder: MakeNew(Selected); break;
            case JoyButton.LeftStick: PutAllOn(); break;
            case JoyButton.RightStick: TurnOver(); break;
            case JoyButton.B: if (Selected != null) Select(null); else Close(); break;
            default: return false;
        }
        return true;
    }
}

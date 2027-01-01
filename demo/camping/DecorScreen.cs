using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

// Furnishing the tent or the ground around it, seen from above: a list of props on the left, and the one picked moves about, green where it fits. The
// world goes on, so a fight that comes near ends it.
public partial class DecorScreen : CanvasLayer
{
    public Camp Camp { get; init; }
    public DemoPlayer Player { get; init; }

    public DecorKind Holding { get; private set; }
    public Vector2 At { get; private set; }
    public int Turn { get; private set; }
    public string Trouble { get; private set; } = "";

    private const float Again = 0.14f, First = 0.3f;     // s between steps while a direction is held

    public TentDecor Decor { get; init; }
    private bool Outside => Decor.Many;
    private TentDecor.Placed _was;                       // where it stood, when it is being moved
    private readonly Dictionary<string, Button> _rows = new();
    private VBoxContainer _list;
    private Label _places, _morning, _say, _keys;
    private Node3D _ghost;
    private StandardMaterial3D _tint;
    private Camera3D _camera;
    private Stillness _still;
    private Input.MouseModeEnum _mouse;
    private Vector2I _pushed;
    private float _wait, _check;
    private bool _leaving, _seen;

    public override void _Ready()
    {
        Layer = 50;
        PauseMenu.UsePad();
        _mouse = Input.MouseMode;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _still = Stillness.Of(Player);
        (_seen, Player.Visual.Visible) = (Player.Visual.Visible, false);      // or they stand in the way of it
        var tent = Camp.Tent;
        tent.CutAway(true);
        float size = Outside ? Mathf.Max(tent.Kind.Out.X, tent.Kind.Out.Y) * 2f + CampYard.Reach : Mathf.Max(tent.Kind.Out.X, tent.Kind.Out.Y) * 2f;
        AddChild(_camera = new Camera3D { Fov = 45f, Far = Player.Camera.Camera.Far, Environment = Player.Camera.Camera.Environment });
        // The tent is right of the list
        Vector3 look = new(-size * 0.28f, 0f, 0f);
        _camera.LookAtFromPosition(tent.ToGlobal(look + new Vector3(0f, size * 1.45f + 0.9f, size * 0.75f)), tent.ToGlobal(look), Vector3.Up);
        _camera.MakeCurrent();
        _tint = new() { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };

        var panel = new PanelContainer { Name = "Panel" };
        AddChild(panel);
        panel.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        (panel.OffsetRight, panel.OffsetLeft, panel.OffsetTop, panel.OffsetBottom) = (380f, 16f, 16f, -16f);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 12);
        panel.AddChild(margin);
        margin.AddChild(column);
        Label Line(string text, int size, Color? color = null)
        {
            var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
            label.AddThemeFontSizeOverride("font_size", size);
            if (color is { } c) label.AddThemeColorOverride("font_color", c);
            column.AddChild(label);
            return label;
        }
        Line(Outside ? "Decorate the camp" : $"Furnish the {tent.Kind.Name.ToLower()}", 24);
        _places = Line("", 15);
        _morning = Line("", 15, new(1f, 0.85f, 0.45f));
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        scroll.AddChild(_list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _list.AddThemeConstantOverride("separation", 2);
        foreach (var kind in Decor.Kinds)
        {
            var row = new Button { Name = kind.Id, Alignment = HorizontalAlignment.Left };
            row.AddThemeFontSizeOverride("font_size", 16);
            row.Pressed += () => Pick(kind);
            row.FocusEntered += () => { if (Holding == null) Say(Hint(kind)); };
            _list.AddChild(row);
            _rows[kind.Id] = row;
        }
        _say = Line("", 16);
        _say.CustomMinimumSize = new(0f, 46f);
        _keys = Line("", 14, new(0.75f, 0.78f, 0.82f));
        Write();
        _rows.Values.First().GrabFocus();
        MenuSounds.Hear(this);
    }

    private static bool OnPad => Input.GetConnectedJoypads().Count > 0;
    private TentDecor.Placed Standing(DecorKind kind) => Decor.All.FirstOrDefault(p => p.Kind == kind);

    private string Hint(DecorKind kind) => Outside ? Decor.Refuses(kind) is { Length: > 0 } full ? char.ToUpper(full[0]) + full[1..] + "." : kind.Sits ? "To sit on." : kind.Light != 0f ? "Gives light." : "For looks."
        : Standing(kind) != null ? "Stands in the tent. Pick it to move it or put it away."
        : Decor.Refuses(kind) is { Length: > 0 } no ? char.ToUpper(no[0]) + no[1..] + "." : kind.Stat != null ? $"{kind.Gives} for the day after sleeping here." : "For looks.";

    private void Say(string what) => _say.Text = what;

    private void Write()
    {
        _places.Text = Outside ? $"Places: {Decor.OthersUsed} of {Decor.OtherPlaces}   Up to {CampYard.Reach:0} m from the tent" : $"Places for stat props: {Decor.StatsUsed} of {Decor.StatPlaces}   Others: {Decor.OthersUsed} of {Decor.OtherPlaces}";
        _morning.Visible = !Outside;
        _morning.Text = "Next morning: " + (Decor.Worth.Count == 0 ? "nothing yet" : Camp.Told(Decor.Worth));
        foreach (var (id, row) in _rows)
        {
            var kind = DecorKind.Named(id);
            bool stands = Standing(kind) != null;
            int many = Decor.All.Count(p => p.Kind == kind);
            row.Text = Outside ? $"{(stands ? "✓ " : "   ")}{kind.Name}{(many > 1 ? $"   {many}" : "")}" : $"{(stands ? "✓ " : "   ")}{kind.Name}{(kind.Stat != null ? $"   {kind.Gives}" : "")}";
            row.Modulate = stands || Decor.Refuses(kind) == "" ? Colors.White : new(1f, 1f, 1f, 0.45f);
            row.FocusMode = Holding == null ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
        }
        _keys.Text = (Holding, OnPad) switch
        {
            (null, true) => Outside ? "A: another one   X: move one that stands   B: done" : "A: pick   B: done",
            (null, false) => Outside ? "Enter or click: another one   M, or click it on the ground: move one that stands   Backspace or Esc: done" : "Enter or click: pick   Backspace or Esc: done",
            (_, true) => "Stick: move   X: turn   A: put down   Y: put away   B: back",
            _ => "Arrows or mouse: move   R: turn   Enter or click: put down   F: put away   Esc: back",
        };
    }

    // ---------- one in the hands ----------
    public void Pick(DecorKind kind) => Pick(kind, Outside ? null : Standing(kind));

    // Move: one that stands already, or null for another one
    public void Pick(DecorKind kind, TentDecor.Placed move)
    {
        if (Holding != null) return;
        _was = move;
        if (_was == null && Decor.Refuses(kind) is { Length: > 0 }) { Say(Hint(kind)); return; }
        if (_was != null) { (At, Turn) = (_was.At, _was.Turn); Decor.NodeOf(_was).Visible = false; }
        else if (Decor.FreePlace(kind, Vector2.Zero) is { } spot) (At, Turn) = spot;
        else { Say("There is no room for it."); return; }
        Holding = kind;
        Camp.AddGhost(_ghost = kind.Make());
        foreach (var mesh in _ghost.FindChildren("*", "MeshInstance3D", true, false)) ((MeshInstance3D)mesh).MaterialOverlay = _tint;
        GetViewport().GuiReleaseFocus();
        _wait = First;
        Shift(Vector2.Zero);
        Write();
    }

    public void PickNamed(string id) => Pick(DecorKind.Named(id));

    public void Shift(Vector2 by) => Put(At + by);

    private void Put(Vector2 at)
    {
        (At, Turn) = Decor.Snap(Holding, at, Turn);
        _ghost.Transform = Decor.Where(Holding, At, Turn);
        Trouble = Decor.WhyNot(Holding, At, Turn, _was);
        _tint.AlbedoColor = Trouble == "" ? new(0.25f, 1f, 0.45f, 0.45f) : new(1f, 0.2f, 0.15f, 0.55f);
        Say(Trouble == "" ? Holding.Name : $"{Holding.Name}: {Trouble}.");
    }

    public void TurnIt() { Turn = (Turn + 1) % Decor.Turns; Put(At); }

    public bool PutDown()
    {
        if (Holding == null || Trouble != "") return false;
        if (_was != null) Decor.Remove(_was);
        Decor.Add(Holding, At, Turn);
        Player.HitSounds.Play("bench_put", Camp.Tent.GlobalPosition, -6f);
        LetGo();
        return true;
    }

    public void PutAway()
    {
        if (_was != null) Decor.Remove(_was);
        LetGo();
    }

    // Back to the list. What was being moved stays where it stood
    private void LetGo()
    {
        if (_was != null && Decor.All.Contains(_was)) Decor.NodeOf(_was).Visible = true;
        string id = Holding.Id;
        (Holding, _was) = (null, null);
        _ghost.QueueFree();
        _ghost = null;
        Write();
        _rows[id].GrabFocus();
        Camp.Furnished();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        // On letting go of the button, so the game doesn't take the press
        if (_leaving && !Input.IsActionPressed("ui_cancel") && !Input.IsActionPressed("ui_accept")) { Close(); return; }
        if ((_check -= dt) < 0f) { _check = 0.5f; if (Camp.InFight()) { Close(); return; } }
        if (Holding == null) return;
        var push = (Vector2I)Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down", 0.4f).Normalized().Round();
        if (push == Vector2I.Zero) { _pushed = push; return; }
        if (push != _pushed) _wait = First; else if ((_wait -= dt) > 0f) return; else _wait = Again;
        _pushed = push;
        Shift((Vector2)push * TentDecor.Grid);
    }

    public override void _Input(InputEvent e)
    {
        if (_leaving) return;
        bool Key(Key key) => e is InputEventKey { Pressed: true, Echo: false } k && k.PhysicalKeycode == key;
        bool Pad(JoyButton button) => e is InputEventJoypadButton { Pressed: true } b && b.ButtonIndex == button;
        if (e.IsActionPressed("ui_cancel") || e.IsActionPressed("pause") || Key(Godot.Key.Backspace)) { if (Holding != null) LetGo(); else _leaving = true; }
        else if (Holding == null)
        {
            // The rest is the list's own. Outside, what stands is picked up where it stands or by its row
            if (!Outside) return;
            var on = e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } press && press.Position.X > 400f && Floor(press.Position) is { } spot ? ((CampYard)Decor).StandingAt(spot)
                : (Key(Godot.Key.M) || Pad(JoyButton.X)) && _rows.FirstOrDefault(r => r.Value.HasFocus()).Key is { } id ? Standing(DecorKind.Named(id)) : null;
            if (on == null) return;
            Pick(on.Kind, on);
        }
        else if (e.IsActionPressed("ui_accept")) PutDown();
        else if (Key(Godot.Key.R) || Pad(JoyButton.X)) TurnIt();
        else if (Key(Godot.Key.F) || Pad(JoyButton.Y)) PutAway();
        else if (e is InputEventMouseMotion motion) { if (Floor(motion.Position) is { } at) Put(at); }
        else if (e is InputEventMouseButton { Pressed: true } click)
        {
            if (click.ButtonIndex == MouseButton.Left) PutDown();
            else if (click.ButtonIndex == MouseButton.Right) TurnIt();
            else return;
        }
        else return;
        GetViewport().SetInputAsHandled();
    }

    // What the mouse points at on the tent's floor
    private Vector2? Floor(Vector2 mouse)
    {
        if (new Plane(Vector3.Up, Camp.Tent.GlobalPosition.Y).IntersectsRay(_camera.ProjectRayOrigin(mouse), _camera.ProjectRayNormal(mouse)) is not { } hit) return null;
        Vector3 at = Camp.Tent.ToLocal(hit);
        return new(at.X, at.Z);
    }

    public void Close()
    {
        if (IsQueuedForDeletion()) return;
        if (Holding != null) LetGo();
        QueueFree();
    }

    public override void _ExitTree()
    {
        Input.MouseMode = _mouse;
        if (_ghost != null && IsInstanceValid(_ghost)) _ghost.QueueFree();
        if (IsInstanceValid(Player)) Player.Visual.Visible = _seen;
        _still.Release();
        Camp.DecorClosed();
    }
}

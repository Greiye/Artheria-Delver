using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using SkillTree;

// The skill tree on a wheel to zoom in and out of: the wheel or the triggers zoom, dragging or the right stick moves it, and every skill
// has a tooltip. By itself, from the start menu, it is for trying things out, with free lessons and its own save. From the pause menu it is
// the campaign's (Player.Learning), or shows everything open in the training hall. SkillTreeData has the rules.
public partial class SkillTreeScreen : Control
{
    private const string SavePath = "user://skill_tree_2.json";
    public const float Nearest = 2.2f;
    private const float Bar = 64f, Top = 58f;

    public DemoPlayer Player { get; init; }                 // null by itself
    public SkillTreeState State { get; private set; }
    public string Selected { get; private set; }            // a node's id
    public string Hovered { get; private set; }             // under the mouse
    public float Zoom { get; private set; } = 1f;
    public string TooltipText { get; private set; } = "";
    public bool Planner { get; private set; }

    private static readonly Dictionary<string, Color> TypeColors = new()
    {
        [SkillTreeData.Movement] = new(0.35f, 0.78f, 0.88f), ["Strikers"] = new(0.92f, 0.48f, 0.36f), ["Grapplers"] = new(0.9f, 0.66f, 0.3f), ["Weapons"] = new(0.78f, 0.8f, 0.9f),
        ["Ranged and gadgets"] = new(0.5f, 0.82f, 0.45f), ["Magic"] = new(0.7f, 0.55f, 0.95f), [SkillTreeData.Core.Type] = new(0.95f, 0.8f, 0.35f),
    };
    private static readonly Color Gold = new(0.95f, 0.8f, 0.35f), Pale = new(0.75f, 0.78f, 0.85f), Dark = new(0.07f, 0.08f, 0.11f), Good = new(0.5f, 0.95f, 0.55f), Bad = new(0.98f, 0.6f, 0.5f);
    private static Color ColorOf(string type) => TypeColors.GetValueOrDefault(type, new(0.8f, 0.6f, 0.75f));

    private Vector2 _middle;                                // what of the wheel is in the middle of the view
    private Vector2? _dragFrom;
    private bool _dragged, _pad, _leaving, _wasPaused;
    private int _filter;                                    // 0 all, 1 what can be learned now, then the types
    private Input.MouseModeEnum _mouse;
    private double _time;
    private Font _font;
    private CanvasLayer _layer;
    private readonly List<(Button Button, string Key, string Pad)> _buttons = new();

    // Over the game, which waits
    public static SkillTreeScreen Open(DemoPlayer player)
    {
        var root = player.GetTree().Root;
        if (root.GetNodeOrNull<SkillTreeScreen>("SkillTree/Screen") is { } on) return on;
        var layer = new CanvasLayer { Name = "SkillTree", Layer = 60, ProcessMode = ProcessModeEnum.Always };
        var screen = new SkillTreeScreen { Name = "Screen", Player = player, _layer = layer };
        layer.AddChild(screen);
        root.AddChild(layer);
        return screen;
    }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        ClipContents = true;
        _font = ThemeDB.FallbackFont;
        ClassController.BindSword();                    // from the start menu nobody has yet, and the tooltips name its buttons
        (_wasPaused, _mouse) = (GetTree().Paused, Input.MouseMode);
        if (Player != null)
        {
            _pad = Player.UsingPad;
            GetTree().Paused = true;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            State = Player.Learning?.State ?? new SkillTreeState { Open = true };
            State.Agility = Player.Motor.Agility.Rating;
            State.LastMessage = State.Open ? "Everything is open here. In the campaign it is learned with points." : "Milestones give points. Whoever knows a discipline has to teach it first.";
        }
        else
        {
            State = SkillTreeData.Load(ProjectSettings.GlobalizePath(SavePath));
            State.LastMessage = "Here lessons are free, to try out what to learn first.";
            Planner = true;
        }
        MakeButtons();
        // On what is being learned, close enough to read
        var start = Player?.Loadout is { } loadout ? SkillTreeData.Discipline(loadout.Class) : null;
        start ??= SkillTreeData.Disciplines[0];
        Selected = start.Root.Id;
        Resized += QueueRedraw;
        Callable.From(() => { if (Player != null) Look(At(start.Root), 0.9f); else Fit(); }).CallDeferred();
    }

    private void MakeButtons()
    {
        var bar = new HFlowContainer { AnchorRight = 1f, AnchorTop = 1f, AnchorBottom = 1f, OffsetLeft = 16f, OffsetTop = -48f, OffsetRight = -16f, OffsetBottom = -10f };
        AddChild(bar);
        void Add(string text, string key, string pad, Action act)
        {
            var b = new Button { Name = text, Text = text, FocusMode = FocusModeEnum.None };
            b.Pressed += () => { act(); QueueRedraw(); };
            bar.AddChild(b);
            _buttons.Add((b, key, pad));
        }
        if (!State.Open)
        {
            Add("Learn", "Enter", "A", Buy);
            if (Player == null) Add("Free lesson", "T", "X", Train);
            Add("Take back the last", "R", "Y", Refund);
        }
        Add("Find", "F", "RB", () => _filter = (_filter + 1) % (SkillTreeData.Types.Length + 2));
        if (Player != null && !State.Open) Add("Show unknown", "P", "Start", () => Planner = !Planner);
        Add("Zoom in", "+", "RT", () => ZoomAt(Size / 2f, 1.25f));
        Add("Zoom out", "-", "LT", () => ZoomAt(Size / 2f, 0.8f));
        Add("Whole tree", "0", "R3", Fit);
        if (Player == null) Add("Try in the dojo", "", "", () => { Save(); StartMenu.Go(GetTree(), StartMenu.Modules.First(m => m.Id == "arena")); });
        Add("Back", "Esc", "B", Leave);
        NameButtons();
    }

    private void NameButtons()
    {
        foreach (var (button, key, pad) in _buttons) button.Text = (_pad ? pad : key) is { Length: > 0 } name ? $"{button.Name} ({name})" : button.Name;
    }

    // --- What can be done ---
    private NodeDef Shown => SkillTreeData.Node(Hovered ?? Selected);

    public void Buy() { if (!State.Open && SkillTreeData.Buy(State, Selected)) MenuSounds.Play(this, "open"); Changed(); }
    private void Refund() { SkillTreeData.RefundLast(State); Changed(); }
    private void Train() { SkillTreeData.Teach(State, SkillTreeData.Node(Selected).Discipline); Changed(); }

    private void Changed()
    {
        if (Player?.Learning is { } learning) { learning.Refresh(); Player.Relearn(); }
        Save();
        QueueRedraw();
    }

    private void Save() { if (Player == null) SkillTreeData.Save(State, ProjectSettings.GlobalizePath(SavePath)); }

    private void Leave()
    {
        if (Player == null) GetTree().ChangeSceneToFile(StartMenu.Scene);
        else _leaving = true;
    }

    public override void _ExitTree()
    {
        if (Player == null || !_leaving) return;
        GetTree().Paused = _wasPaused;
        Input.MouseMode = _mouse;
    }

    // --- Where things are ---
    private static Vector2 At(NodeDef n) => new(n.X, n.Y);
    public Vector2 OnScreen(NodeDef n) => Place(At(n));
    private Vector2 Place(Vector2 tree) => (tree - _middle) * Zoom + Centre;
    private Vector2 Centre => new(Size.X / 2f, Top + (Size.Y - Top - Bar) / 2f);

    private static readonly float Reach = SkillTreeData.Nodes.Max(n => At(n).Length()) + 130f;
    private Vector2 Area => Size.X > 2f && Size.Y > 2f ? Size : GetViewportRect().Size;
    public float Furthest => Mathf.Max(0.05f, Mathf.Min(Area.X, Area.Y - Top - Bar) / (Reach * 2f));

    public void Fit() { Zoom = Furthest; _middle = Vector2.Zero; QueueRedraw(); }
    public void Look(Vector2 at, float zoom) { Zoom = Mathf.Clamp(zoom, Furthest, Nearest); _middle = at; QueueRedraw(); }

    // What is at this point of the screen stays there
    public void ZoomAt(Vector2 screen, float by)
    {
        Vector2 held = (screen - Centre) / Zoom + _middle;
        Zoom = Mathf.Clamp(Zoom * by, Furthest, Nearest);
        Pan(held - (screen - Centre) / Zoom);
    }

    private void Pan(Vector2 to) { _middle = to.LimitLength(Reach); QueueRedraw(); }

    private static float Radius(NodeDef n) => n == SkillTreeData.Core.Root ? 90f : n.Kind switch { NodeKind.Root => 26f, NodeKind.Major => 22f, _ => 17f };
    private bool Known(NodeDef n) => SkillTreeData.IsRevealed(State, SkillTreeData.Of(n), Planner);

    // A little beside it counts too, however far out the view is
    private string NodeAt(Vector2 p)
    {
        if (p.Y < Top || p.Y > Size.Y - Bar) return null;
        var near = SkillTreeData.Nodes.MinBy(n => OnScreen(n).DistanceSquaredTo(p));
        return OnScreen(near).DistanceTo(p) <= Mathf.Max(Radius(near) * Zoom + 4f, 9f) ? near.Id : null;
    }

    // --- Input ---
    public override void _GuiInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true } up: ZoomAt(up.Position, 1.15f); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true } down: ZoomAt(down.Position, 1f / 1.15f); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Middle, Pressed: true } press: (_dragFrom, _dragged) = (press.Position, false); break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Middle, Pressed: false } let:
                if (!_dragged && let.ButtonIndex == MouseButton.Left && NodeAt(let.Position) is { } hit) Selected = hit;
                _dragFrom = null;
                QueueRedraw();
                break;
            case InputEventMouseMotion move:
                UsePad(false);
                if (_dragFrom is { } from && (_dragged || move.Position.DistanceTo(from) > 5f)) { _dragged = true; Pan(_middle - move.Relative / Zoom); }
                string over = _dragged && _dragFrom != null ? null : NodeAt(move.Position);
                if (over != Hovered) { Hovered = over; QueueRedraw(); }
                break;
            case InputEventMagnifyGesture pinch: ZoomAt(pinch.Position, pinch.Factor); break;
            case InputEventPanGesture pan: Pan(_middle + pan.Delta * 20f / Zoom); break;
            default: return;
        }
        AcceptEvent();
    }

    public override void _Input(InputEvent e)
    {
        if (_leaving) { GetViewport().SetInputAsHandled(); return; }
        if (e is InputEventJoypadButton { Pressed: true } pad)
        {
            UsePad(true);
            switch (pad.ButtonIndex)
            {
                case JoyButton.A: Buy(); break;
                case JoyButton.X when Player == null: Train(); break;
                case JoyButton.Y when !State.Open: Refund(); break;
                case JoyButton.B: Leave(); break;
                case JoyButton.RightShoulder: _filter = (_filter + 1) % (SkillTreeData.Types.Length + 2); break;
                case JoyButton.Start when Player?.Learning != null: Planner = !Planner; break;
                case JoyButton.RightStick: Fit(); break;
                case JoyButton.DpadLeft: Step(Vector2.Left); break;
                case JoyButton.DpadRight: Step(Vector2.Right); break;
                case JoyButton.DpadUp: Step(Vector2.Up); break;
                case JoyButton.DpadDown: Step(Vector2.Down); break;
            }
        }
        else if (e is InputEventKey { Pressed: true } key)
        {
            UsePad(false);
            switch (key.Keycode)
            {
                case Key.Enter or Key.KpEnter when !key.Echo: Buy(); break;
                case Key.T when Player == null: Train(); break;
                case Key.R when !State.Open && !key.Echo: Refund(); break;
                case Key.Escape: Leave(); break;
                case Key.F: _filter = (_filter + 1) % (SkillTreeData.Types.Length + 2); break;
                case Key.P when Player?.Learning != null: Planner = !Planner; break;
                case Key.Equal or Key.Plus or Key.KpAdd: ZoomAt(Centre, 1.15f); break;
                case Key.Minus or Key.KpSubtract: ZoomAt(Centre, 1f / 1.15f); break;
                case Key.Key0 or Key.Kp0: Fit(); break;
                case Key.Left: Step(Vector2.Left); break;
                case Key.Right: Step(Vector2.Right); break;
                case Key.Up: Step(Vector2.Up); break;
                case Key.Down: Step(Vector2.Down); break;
                default: return;
            }
        }
        else return;
        GetViewport().SetInputAsHandled();
        QueueRedraw();
    }

    private void UsePad(bool on)
    {
        if (on) Hovered = null;
        if (_pad == on) return;
        _pad = on;
        NameButtons();
        QueueRedraw();
    }

    // To the nearest skill that way, and the view goes along when it would leave it
    private void Step(Vector2 way)
    {
        Hovered = null;
        Vector2 here = At(SkillTreeData.Node(Selected));
        var next = SkillTreeData.Nodes.Where(n => n.Id != Selected && (At(n) - here).Normalized().Dot(way) > 0.5f)
            .MinBy(n => { Vector2 d = At(n) - here; float along = d.Dot(way); return along + 2.2f * (d - way * along).Length(); });
        if (next == null) return;
        Selected = next.Id;
        if (!new Rect2(0f, Top, Size.X, Size.Y - Top - Bar).Grow(-110f).HasPoint(OnScreen(next))) Pan(At(next));
    }

    public override void _Process(double delta)
    {
        // On letting go, so the game doesn't take the press
        if (_leaving)
        {
            if (!Input.IsActionPressed("ui_cancel") && !Input.IsActionPressed("pause")) _layer.QueueFree();
            return;
        }
        float dt = (float)delta;
        float Axis(JoyAxis axis) => Input.GetJoyAxis(0, axis) is var v && Mathf.Abs(v) > 0.2f ? v : 0f;
        float zoom = Axis(JoyAxis.TriggerRight) - Axis(JoyAxis.TriggerLeft);
        if (zoom != 0f) { UsePad(true); ZoomAt(Centre, Mathf.Pow(3.2f, zoom * dt)); }
        var stick = new Vector2(Axis(JoyAxis.RightX), Axis(JoyAxis.RightY));
        if (stick != Vector2.Zero) { UsePad(true); Pan(_middle + stick * 900f * dt / Zoom); }
        _time += delta;
        if (Hint(Shown) != null && Known(Shown)) QueueRedraw();     // the figure in its tooltip moves
    }

    // --- Drawing ---
    private void Text(string t, Vector2 p, int size, Color c, HorizontalAlignment align = HorizontalAlignment.Left, float width = -1f) => DrawString(_font, p, t, align, width, size, c);
    private void Middle(string t, Vector2 p, int size, Color c)
    {
        DrawStringOutline(_font, p + new Vector2(-150f, 0f), t, HorizontalAlignment.Center, 300f, size, 6, Dark);
        Text(t, p + new Vector2(-150f, 0f), size, c, HorizontalAlignment.Center, 300f);
    }

    private string FilterName => _filter switch { 0 => "", 1 => "Can be learned now", _ => SkillTreeData.Types[_filter - 2] };
    private bool Found(NodeDef n) => _filter == 1 ? !State.Open && SkillTreeData.CanBuy(State, n, out _) : _filter > 1 && SkillTreeData.Of(n).Type == SkillTreeData.Types[_filter - 2];

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Dark);
        DrawTree();
        DrawRect(new Rect2(0f, 0f, Size.X, Top), new Color(0.05f, 0.06f, 0.08f, 0.94f));
        DrawRect(new Rect2(0f, Size.Y - Bar, Size.X, Bar), new Color(0.05f, 0.06f, 0.08f, 0.94f));
        Text("Skill tree", new Vector2(20f, 38f), 28, new Color(0.92f, 0.85f, 0.6f));
        string points = State.Open ? "Everything open" : $"{State.Points} point{(State.Points == 1 ? "" : "s")} to spend";
        Text(points, new Vector2(170f, 38f), 20, Gold);
        Text(State.LastMessage, new Vector2(390f, 38f), 17, Pale);
        Text(_filter > 0 ? $"Find: {FilterName}" : $"{SkillTreeData.Nodes.Count(State.Has)} of {SkillTreeData.Nodes.Length} known", new Vector2(Size.X - 320f, 38f), 17, Colors.White, HorizontalAlignment.Right, 300f);
        DrawTooltip();
    }

    private void DrawTree()
    {
        var view = new Rect2(0f, Top, Size.X, Size.Y - Top - Bar).Grow(60f);
        var hub = Place(Vector2.Zero);
        float hubSize = 90f * Zoom;
        foreach (var d in SkillTreeData.Disciplines)
        {
            var col = ColorOf(d.Type);
            bool taught = State.Knows(d), known = SkillTreeData.IsRevealed(State, d, Planner);
            var spot = Place(new(d.X, d.Y));
            var faint = new Color(col, taught ? 0.5f : 0.22f);
            DrawLine(hub, spot, faint, Mathf.Max(1f, 3f * Zoom), true);
            DrawLine(spot, OnScreen(d.Root), faint, Mathf.Max(1f, 3f * Zoom), true);
            foreach (var n in d.Nodes)
                foreach (string need in n.Needs)
                {
                    var from = SkillTreeData.Node(need);
                    if (!view.HasPoint(OnScreen(n)) && !view.HasPoint(OnScreen(from))) continue;
                    DrawLine(OnScreen(from), OnScreen(n), State.Has(n) ? col : State.Has(from) ? new Color(col, 0.6f) : new Color(0.4f, 0.43f, 0.5f, need == n.Needs[0] ? 0.6f : 0.25f), Mathf.Max(1f, 2.5f * Zoom), true);
                }
            foreach (var n in d.Nodes) if (view.HasPoint(OnScreen(n))) DrawNode(n, col, taught, known);
            if (Zoom > 0.3f && view.HasPoint(spot))
            {
                DrawCircle(spot, 9f * Zoom, new Color(col, taught ? 1f : 0.5f), antialiased: true);
                Middle(known ? SkillTreeData.Label(d) : "?", spot + new Vector2(0f, -16f * Zoom), Mathf.Clamp((int)(30f * Zoom), 12, 30), new Color(col, taught ? 1f : 0.7f));
            }
        }
        // The middle: the directional attack
        var core = SkillTreeData.Core.Root;
        DrawCircle(hub, hubSize, new Color(0.24f, 0.2f, 0.1f), antialiased: true);
        DrawArc(hub, hubSize, 0f, Mathf.Tau, 48, Gold, 3f, true);
        if (core.Id == Selected || core.Id == Hovered) DrawArc(hub, hubSize + 5f, 0f, Mathf.Tau, 48, Colors.White, core.Id == Selected ? 3f : 1.5f, true);
        Middle(core.Name, hub + new Vector2(0f, hubSize + 18f), Mathf.Clamp((int)(32f * Zoom), 14, 30), Gold);
        foreach (string type in SkillTreeData.Types)
        {
            var all = SkillTreeData.Disciplines.Where(d => d.Type == type).ToArray();
            var way = new Vector2(all.Sum(d => d.X), all.Sum(d => d.Y)).Normalized();
            Middle(type, Place(way * SkillTreeData.Inner * 1.05f), Mathf.Clamp((int)(46f * Zoom), 15, 46), ColorOf(type));
        }
    }

    private void DrawNode(NodeDef n, Color col, bool taught, bool known)
    {
        var p = OnScreen(n);
        float r = Mathf.Max(Radius(n) * Zoom, 3f);
        bool has = State.Has(n), can = !has && SkillTreeData.CanBuy(State, n, out _);
        if (!known) { DrawCircle(p, r, new Color(col, 0.14f), antialiased: true); if (Zoom > 0.3f) DrawArc(p, r, 0f, Mathf.Tau, 24, new Color(col, 0.35f), 1.5f, true); }
        else
        {
            DrawCircle(p, r, has ? col : new Color(0.16f, 0.17f, 0.22f), antialiased: true);
            DrawArc(p, r, 0f, Mathf.Tau, 28, new Color(col, has || can ? 1f : taught ? 0.8f : 0.6f), can ? 3.5f : 2f, true);
            if (n.Kind != NodeKind.Skill) DrawArc(p, r + 5f * Zoom, 0f, Mathf.Tau, 28, new Color(Gold, has || can ? 0.9f : 0.35f), 1.5f, true);
            if (Zoom > 0.55f)
            {
                string mark = n.Slot?.ToString() ?? string.Concat(n.Name.Split(' ', '-').Where(w => w != "").Take(2).Select(w => char.ToUpper(w[0])));
                int size = (int)(15f * Zoom);
                Text(mark, p + new Vector2(-40f, size * 0.36f), size, has ? Dark : Colors.White, HorizontalAlignment.Center, 80f);
            }
            if (Zoom > 0.8f) Middle(n.Name, p + new Vector2(0f, r + 17f), Mathf.Clamp((int)(12f * Zoom), 11, 18), has ? Colors.White : Pale);
        }
        if (Found(n)) DrawArc(p, r + 8f * Mathf.Max(Zoom, 0.4f), 0f, Mathf.Tau, 28, Gold, 3f, true);
        if (n.Id == Selected || n.Id == Hovered) DrawArc(p, r + 5f, 0f, Mathf.Tau, 28, Colors.White, n.Id == Selected ? 3f : 1.5f, true);
    }

    // Everything about a skill, line by line
    private IEnumerable<(string Text, int Size, Color Color)> Lines(NodeDef n)
    {
        var d = SkillTreeData.Of(n);
        if (!Known(n))
        {
            yield return ("Unknown skill", 20, Pale);
            yield return ($"{d.Type}. Nobody has shown you anything like it yet: look for {d.Trainer}.", 15, Pale);
            yield break;
        }
        yield return (n.Name, 21, new Color(0.92f, 0.85f, 0.6f));
        yield return ($"{SkillTreeData.Label(d)}, {d.Type.ToLower()}", 14, ColorOf(d.Type));
        if (n.Slot is { } slot) yield return ($"Button: {PadLayout.Name(slot, _pad)}" + (Player?.Classes.Fighting == true && Player.Loadout?.Class == n.Discipline ? " in the specialized layout" : ""), 15, Colors.White);
        if (n.Text != "") yield return (MoveList.Fill(n.Text, _pad), 15, Colors.White);
        if (n.Agility > 0) yield return ($"Agility {n.Agility}", 14, n.Agility > State.Agility ? Bad : Pale);
        if (State.Has(n)) { yield return (State.Open ? "Open" : n == SkillTreeData.Core.Root ? "Known from the start, never locked" : "Learned", 15, Good); yield break; }
        if (n.Needs.Length > 0) yield return ($"After {string.Join(" or ", n.Needs.Select(id => SkillTreeData.Node(id).Name))}", 14, n.Needs.Any(State.Owned.Contains) ? Pale : Bad);
        yield return ($"Cost: {n.Cost} point{(n.Cost == 1 ? "" : "s")}", 14, State.Points < n.Cost ? Bad : Pale);
        yield return SkillTreeData.CanBuy(State, n, out string why) ? ($"{(_pad ? "A" : "Enter")} to learn it", 15, Good) : (why, 15, Bad);
    }

    private const float TipWidth = 330f, TipPad = 14f, FigureHeight = 130f;

    private void DrawTooltip()
    {
        if (Shown is not { } n) { TooltipText = ""; return; }
        var p = OnScreen(n);
        var view = new Rect2(0f, Top, Size.X, Size.Y - Top - Bar);
        if (!view.HasPoint(p)) { TooltipText = ""; return; }       // moved out of sight
        var lines = Lines(n).ToArray();
        TooltipText = string.Join("\n", lines.Select(l => l.Text));
        float wide = TipWidth - TipPad * 2f;
        float High((string Text, int Size, Color Color) l) => _font.GetMultilineStringSize(l.Text, HorizontalAlignment.Left, wide, l.Size).Y + 5f;
        AnimKind? figure = Known(n) ? Hint(n) : null;
        float high = lines.Sum(High) + TipPad * 2f + (figure != null ? FigureHeight : 0f), beside = Mathf.Max(Radius(n) * Zoom, 3f) + 18f;
        // Beside it, on the side with room
        var at = new Vector2(p.X + beside + TipWidth < Size.X - 8f ? p.X + beside : p.X - beside - TipWidth, Mathf.Clamp(p.Y - high / 3f, view.Position.Y + 8f, Mathf.Max(view.Position.Y + 8f, view.End.Y - high - 8f)));
        DrawStyleBox(new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.11f, 0.15f, 0.97f), BorderColor = new Color(ColorOf(SkillTreeData.Of(n).Type), 0.8f), BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
        }, new Rect2(at, new Vector2(TipWidth, high)));
        float y = at.Y + TipPad;
        foreach (var l in lines)
        {
            DrawMultilineString(_font, new Vector2(at.X + TipPad, y + _font.GetAscent(l.Size)), l.Text, HorizontalAlignment.Left, wide, l.Size, -1, l.Color);
            y += High(l);
        }
        if (figure is { } kind) DrawFigure(new Rect2(at.X + TipPad, y, wide, FigureHeight), kind);
    }

    // --- The little figure that shows the move ---
    private enum AnimKind { Block, Jab, Cross, Hook, Uppercut, FrontKick, Roundhouse, ClinchThrow, StaffSweep, SwordSlash, Vault, WallRun, Parry, Avoid }

    // Which of its moves is this one? By the skill's name, and none when nothing fits
    private static readonly (string Word, AnimKind Kind)[] Hints =
    [
        ("sweep", AnimKind.StaffSweep), ("whirl", AnimKind.StaffSweep), ("round kick", AnimKind.Roundhouse), ("crescent", AnimKind.Roundhouse), ("back kick", AnimKind.Roundhouse), ("quick kick", AnimKind.Roundhouse),
        ("kick", AnimKind.FrontKick), ("boot", AnimKind.FrontKick), ("vault", AnimKind.Vault), ("wall run", AnimKind.WallRun), ("guard (", AnimKind.Block), ("block", AnimKind.Block), ("raise shield", AnimKind.Block),
        ("parry", AnimKind.Parry), ("dodge", AnimKind.Avoid), ("sidestep", AnimKind.Avoid), ("side step", AnimKind.Avoid), ("slip", AnimKind.Avoid), ("step in or", AnimKind.Avoid), ("shove", AnimKind.ClinchThrow),
        ("push", AnimKind.ClinchThrow), ("grab", AnimKind.ClinchThrow), ("left hand", AnimKind.Jab), ("palm", AnimKind.Jab), ("lunge punch", AnimKind.Jab), ("right hand", AnimKind.Cross), ("reverse punch", AnimKind.Cross),
        ("wild swing", AnimKind.Hook), ("haymaker", AnimKind.Hook), ("attack", AnimKind.SwordSlash), ("blade is", AnimKind.SwordSlash), ("hatchet", AnimKind.SwordSlash), ("step-in cut", AnimKind.SwordSlash),
    ];
    private static AnimKind? Hint(NodeDef n)
    {
        if (n == null || n.Move is { } m && m is not (Maneuver.Vault or Maneuver.WallRun)) return null;
        foreach (var (word, kind) in Hints) if (n.Name.Contains(word, StringComparison.OrdinalIgnoreCase)) return kind;
        return null;
    }

    // Poses by numbers: e is the move, 0 at guard and 1 at full stretch
    private void DrawFigure(Rect2 r, AnimKind kind)
    {
        float groundY = r.End.Y - 8f, scale = r.Size.Y / 350f;
        DrawLine(new Vector2(r.Position.X, groundY), new Vector2(r.End.X, groundY), new Color(0.4f, 0.43f, 0.5f), 2f);
        float e = Mathf.SmoothStep(0f, 1f, Mathf.Sin(Mathf.Pi * Mathf.Min(1f, (float)(_time % 1.4 / 1.4) * 1.35f)));
        var hip = new Vector2(r.Position.X + r.Size.X * 0.42f, groundY - 150f * scale);
        float lean = 0.12f, armL = 0.3f, armR = 0.3f, armLift = 0f, kick = 0f, kickLift = 0f, crouch = 0f, shift = 0f, weapon = 0f, spin = 0f;
        switch (kind)
        {
            case AnimKind.Jab: armL = 0.3f + e * 1.5f; shift = e * 14f; break;
            case AnimKind.Cross: armR = 0.3f + e * 1.7f; lean += e * 0.25f; shift = e * 20f; break;
            case AnimKind.Hook: armL = 0.3f + e * 1.1f; armLift = e * 40f; lean += e * 0.15f; break;
            case AnimKind.Uppercut: armR = 0.3f + e; armLift = e * 85f; crouch = (1f - e) * 26f; break;
            case AnimKind.FrontKick: kick = e * 1.5f; kickLift = e * 70f; lean -= e * 0.12f; break;
            case AnimKind.Roundhouse: kick = e * 1.6f; kickLift = e * 40f; spin = e * 0.5f; break;
            case AnimKind.ClinchThrow: armL = armR = 0.3f + e * 1.2f; shift = e * 34f; lean += e * 0.3f; break;
            case AnimKind.StaffSweep: armL = armR = 0.3f + e; weapon = 210f; crouch = e * 30f; spin = e * 0.7f; break;
            case AnimKind.SwordSlash: armR = 0.3f + e * 1.5f; armLift = 70f - e * 90f; weapon = 130f; lean += e * 0.2f; break;
            case AnimKind.Vault: hip.Y -= e * 95f * scale; shift = e * 70f; armL = armR = 0.3f + e * 0.9f; kick = e * 0.9f; break;
            case AnimKind.WallRun: hip.Y -= e * 120f * scale; shift = e * 55f; lean = 0.55f; kick = 0.6f + e * 0.7f; break;
            case AnimKind.Block: armL = armR = 0.55f; crouch = 8f; break;
            case AnimKind.Parry: armL = 0.55f + e * 0.75f; armLift = e * 34f; shift = e * 8f; break;
            case AnimKind.Avoid: shift = -e * 42f; lean = -e * 0.35f; crouch = e * 18f; break;
        }
        hip += new Vector2(shift, crouch) * scale;
        Vector2 Limb(Vector2 from, float angle, float length) => from + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * length * scale;
        var shoulder = hip + new Vector2(Mathf.Sin(lean), -Mathf.Cos(lean)) * 105f * scale;
        var ink = new Color(0.93f, 0.94f, 0.97f);
        void Bone(Vector2 a, Vector2 b, float thick) => DrawLine(a, b, ink, thick * scale * 1.3f, true);
        var kneeF = Limb(hip, 0.35f - spin * 0.4f, 78f);
        var footF = kind is AnimKind.Vault or AnimKind.WallRun ? Limb(kneeF, 0.9f, 78f) : new Vector2(hip.X + 42f * scale, groundY);
        var kneeR = Limb(hip, -0.3f + kick * 0.8f, 78f);
        var footR = kick > 0.05f ? hip + new Vector2(46f + kick * 95f, -kickLift + 60f - kick * 55f) * scale : new Vector2(hip.X - 46f * scale, groundY);
        Bone(hip, kneeF, 9f); Bone(kneeF, footF, 8f); Bone(hip, kneeR, 9f); Bone(kneeR, footR, 8f); Bone(hip, shoulder, 11f);
        DrawCircle(shoulder + new Vector2(Mathf.Sin(lean) * 34f, -38f) * scale, 21f * scale, ink, antialiased: true);
        var elbowL = Limb(shoulder, 0.5f + armL * 0.55f, 62f); var handL = elbowL + new Vector2(armL * 44f, -armLift - armL * 26f) * scale;
        var elbowR = Limb(shoulder, 0.2f + armR * 0.55f, 62f); var handR = elbowR + new Vector2(armR * 44f, -armLift * 0.7f - armR * 26f) * scale;
        Bone(shoulder, elbowL, 8f); Bone(elbowL, handL, 7f); Bone(shoulder, elbowR, 8f); Bone(elbowR, handR, 7f);
        if (weapon <= 0f) return;
        var grip = kind == AnimKind.SwordSlash ? handR : handL;
        DrawLine(grip - new Vector2(weapon * 0.25f, 0f) * scale, grip + new Vector2(weapon * (0.55f + e * 0.45f), kind == AnimKind.StaffSweep ? 46f : -14f) * scale, new Color(0.85f, 0.72f, 0.35f), 4f, true);
    }
}

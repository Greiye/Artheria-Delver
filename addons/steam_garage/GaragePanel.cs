using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SteamGarage;

// The garage's screen: every part on the left, the chosen one on the right. Whatever is between them is the wagon, for the mouse
public partial class GaragePanel : CanvasLayer
{
    private static readonly Color Ink = new(0.93f, 0.89f, 0.81f), Dim = new(0.68f, 0.62f, 0.53f), Back = new(0.1f, 0.075f, 0.055f, 0.93f), Line = new(0.32f, 0.23f, 0.15f), Lit = new("f08a3c"), Plain = new(0.2f, 0.145f, 0.1f);

    public Garage Garage { get; init; }

    private readonly Dictionary<string, (Button Row, Label Mark)> _rows = new();
    private readonly List<Button> _views = [], _tiers = [];
    private ScrollContainer _scroll;
    private VBoxContainer _list;
    private Label _overall, _money, _title, _state, _about, _note, _hints, _made, _gains;
    private Button _lift, _turn, _refit, _work, _mend, _new;
    private Control _choice;
    private ProgressBar _bar;
    private PanelContainer _card;
    private float _noteLeft;

    public override void _Ready()
    {
        Layer = 28;
        var root = new Control { Theme = Look() };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.GuiInput += e => Garage.Pointer(e);
        AddChild(root);

        var side = new PanelContainer { CustomMinimumSize = new(300f, 0f) };
        root.AddChild(side);
        side.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.LeftWide);
        (side.OffsetLeft, side.OffsetTop, side.OffsetBottom) = (16f, 16f, -16f);
        var box = Column(side, 8);
        var head = new HBoxContainer();
        box.AddChild(head);
        (_overall = Text(head, 18, Ink)).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _money = Text(head, 18, Lit);
        var views = new HBoxContainer();
        box.AddChild(views);
        foreach (string name in new[] { "Normal", "X-ray", "Deep X-ray" })
        {
            var mode = (WagonXray.Mode)_views.Count;
            var button = Press(views, name, () => Garage.Look(mode));
            button.ToggleMode = true;
            _views.Add(button);
        }
        var tools = new HBoxContainer();
        box.AddChild(tools);
        _lift = Press(tools, "Lift", () => Garage.Lift(!Garage.Lifted));
        _turn = Press(tools, "Turn over", () => Garage.TurnOver());
        box.AddChild(_scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled });
        _list = Column(_scroll, 1);
        _list.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _refit = Press(box, "", () => Garage.PutAllOn());
        Press(box, "Leave", () => Garage.Close());

        root.AddChild(_card = new PanelContainer { CustomMinimumSize = new(300f, 0f) });
        _card.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        (_card.GrowHorizontal, _card.OffsetTop, _card.OffsetRight) = (Control.GrowDirection.Begin, 16f, -16f);
        var card = Column(_card, 8);
        _title = Text(card, 20, Ink);
        _state = Text(card, 15, Lit);
        card.AddChild(_bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new(0f, 6f) });
        _made = Text(card, 15, Ink);
        _about = Text(card, 15, Dim);
        foreach (var label in new[] { _title, _state, _made, _about }) (label.AutowrapMode, label.CustomMinimumSize) = (TextServer.AutowrapMode.WordSmart, new(270f, 0f));
        _work = Press(card, "", Work);
        _mend = Press(card, "", () => Garage.Mend(Garage.Selected));
        var choice = Column(card, 6);
        _choice = choice;
        Text(choice, 13, Dim).Text = "A new part of";
        var tiers = new HBoxContainer();
        choice.AddChild(tiers);
        for (int i = 0; i < PartTier.All.Count; i++)
        {
            int tier = i;
            var button = Press(tiers, PartTier.All[i].Name, () => Garage.Choose(tier));
            button.ToggleMode = true;
            button.AddThemeColorOverride("font_color", PartTier.All[i].Ink);
            _tiers.Add(button);
        }
        _gains = Text(choice, 14, Dim);
        (_gains.AutowrapMode, _gains.CustomMinimumSize) = (TextServer.AutowrapMode.WordSmart, new(270f, 0f));
        _new = Press(card, "", () => Garage.MakeNew(Garage.Selected));

        var foot = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, GrowVertical = Control.GrowDirection.Begin };
        root.AddChild(foot);
        foot.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomWide);
        (foot.OffsetLeft, foot.OffsetRight, foot.OffsetBottom) = (336f, -16f, -14f);
        _note = Text(foot, 17, Lit);
        _hints = Text(foot, 14, Ink);
        foreach (var label in new[] { _note, _hints })
        {
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.AddThemeColorOverride("font_outline_color", new(0f, 0f, 0f, 0.8f));
            label.AddThemeConstantOverride("outline_size", 5);
        }
    }

    // The rows of one vehicle's parts. Made again only for another kind
    private System.Type _listed;
    public void List(WagonCondition parts)
    {
        if (_listed == parts.GetType()) return;
        _listed = parts.GetType();
        foreach (var child in _list.GetChildren()) child.Free();
        _rows.Clear();
        string group = "";
        foreach (var part in parts.All.Values)
        {
            if (part.Group != group) Text(_list, 13, Dim).Text = group = part.Group;
            var row = Press(_list, part.Label, () => Garage.Select(part.Id));
            (row.ToggleMode, row.Alignment) = (true, HorizontalAlignment.Left);
            row.AddThemeStyleboxOverride("normal", Plate(Colors.Transparent, Colors.Transparent, 8, 3));
            row.MouseEntered += () => { if (Garage.IsOpen) Garage.Hover(part.Id); };
            row.MouseExited += () => { if (Garage.IsOpen) Garage.Hover(null); };
            var mark = Text(row, 15, Colors.White);
            mark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            (mark.OffsetRight, mark.HorizontalAlignment, mark.VerticalAlignment) = (-12f, HorizontalAlignment.Right, VerticalAlignment.Center);
            _rows[part.Id] = (row, mark);
        }
    }

    public string Note => _note.Text;
    public void Say(string text) => (_note.Text, _noteLeft) = (text, 5f);
    public override void _Process(double delta) { if (_noteLeft > 0f && (_noteLeft -= (float)delta) <= 0f) _note.Text = ""; }
    public void Reveal(string id) { if (id != null) _scroll.EnsureControlVisible(_rows[id].Row); }

    private void Work()
    {
        if (Garage.IsWorking) Garage.StopWork();
        else if (Garage.Parts.Fitted(Garage.Selected)) Garage.TakeOff(Garage.Selected);
        else Garage.PutOn(Garage.Selected);
        Refresh();
    }

    public void Refresh()
    {
        if (!Garage.IsOpen) return;
        var parts = Garage.Parts;
        _overall.Text = $"{parts.Called} {parts.Overall * 100f:0}%";
        _money.Text = Garage.Money?.Invoke() ?? "";
        for (int i = 0; i < _views.Count; i++) _views[i].SetPressedNoSignal((int)Garage.Xray.View == i);
        _lift.Text = Garage.Lifted ? "Lower" : "Lift";
        _turn.Text = Garage.Turning ? "Stop" : "Turn over";
        _hints.Text = Garage.Hints;
        foreach (var (id, (row, mark)) in _rows)
        {
            bool on = parts.Fitted(id), chosen = id == Garage.Selected;
            mark.Text = on ? $"{parts.Now(id) * 100f:0}%" : "Off";
            mark.Modulate = chosen ? new(0.1f, 0.06f, 0.03f) : on ? WagonXray.ColorOf(parts.Now(id)) : new(0.45f, 0.75f, 1f);
            row.SetPressedNoSignal(chosen);
            row.AddThemeColorOverride("font_color", PartTier.All[parts.Tier(id)].Ink);
        }
        int missing = parts.Missing.Count();
        (_refit.Visible, _refit.Text) = (missing > 0, missing == 1 ? "Refit the missing part" : $"Refit all {missing} parts");
        string id_ = Garage.Selected;
        _card.Visible = id_ != null;
        if (id_ == null) { if (Garage.IsWorking) Progress(); return; }
        bool fitted = parts.Fitted(id_), prices = parts.Charge != null;
        var info = parts.All[id_];
        (_title.Text, _about.Text, _state.Text) = (info.Label, info.About, $"{parts.Now(id_) * 100f:0}%, {(fitted ? "fitted" : "on the bench")}");
        int tier = parts.Tier(id_);
        (_made.Text, _made.Modulate) = ($"{PartTier.All[tier].Name}. {WagonParts.Says(id_, tier)}", PartTier.All[tier].Ink);
        _mend.Visible = _new.Visible = _choice.Visible = !fitted;
        for (int i = 0; i < _tiers.Count; i++) _tiers[i].SetPressedNoSignal(i == Garage.Choice);
        _gains.Text = WagonParts.Says(id_, Garage.Choice);
        _mend.Disabled = !parts.CanRepair(id_);
        _mend.Text = !_mend.Disabled ? $"Mend to {parts.RepairLimit(id_) * 100f:0}%{(prices ? $"   {parts.RepairCost(id_)} gold" : "")}" : parts.Now(id_) > 0.9f ? "Needs no mending" : "Past mending";
        _new.Text = $"New {PartTier.All[Garage.Choice].Name.ToLower()} part{(prices ? $"   {parts.Price(id_, Garage.Choice)} gold" : "")}";
        int others = fitted ? parts.RemovalPlan(id_).Count - 1 : 0;
        _work.Text = Garage.IsWorking ? "Stop" : !fitted ? "Fit" : others == 0 ? "Take off" : $"Take off, with {others} in the way";
        Progress();
    }

    public void Progress()
    {
        _bar.Visible = Garage.IsWorking;
        if (!Garage.IsWorking) return;
        var (id, fits, left, share) = Garage.Work;
        _bar.Value = share * 100f;
        _state.Text = $"{(fits ? "Fitting" : "Taking off")} the {Garage.Parts.All[id].Label.ToLower()}{(left > 1 ? $", {left - 1} more after it" : "")}";
    }

    // ---------- the look ----------
    private static VBoxContainer Column(Control under, int gap)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", gap);
        under.AddChild(box);
        return box;
    }

    private static Label Text(Control under, int size, Color color)
    {
        var label = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        under.AddChild(label);
        return label;
    }

    // Never keeps the keyboard: the garage has the keys
    private static Button Press(Control under, string text, System.Action does)
    {
        var button = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        button.Pressed += does;
        under.AddChild(button);
        return button;
    }

    private static Theme Look()
    {
        var theme = new Theme { DefaultFontSize = 15 };
        theme.SetStylebox("panel", "PanelContainer", Plate(Back, Line, 14, 14));
        foreach (var (state, fill) in new[] { ("normal", Plain), ("hover", new Color(0.29f, 0.21f, 0.14f)), ("pressed", Lit), ("hover_pressed", Lit), ("disabled", new Color(0.13f, 0.1f, 0.075f)) }) theme.SetStylebox(state, "Button", Plate(fill, fill == Lit ? Lit : Line, 10, 5));
        foreach (var (state, ink) in new[] { ("font_color", Ink), ("font_hover_color", Colors.White), ("font_pressed_color", new Color(0.1f, 0.06f, 0.03f)), ("font_hover_pressed_color", new Color(0.1f, 0.06f, 0.03f)), ("font_disabled_color", Dim) }) theme.SetColor(state, "Button", ink);
        theme.SetStylebox("background", "ProgressBar", Plate(Plain, Colors.Transparent, 0, 0));
        theme.SetStylebox("fill", "ProgressBar", Plate(Lit, Colors.Transparent, 0, 0));
        return theme;
    }

    private static StyleBoxFlat Plate(Color fill, Color edge, int side, int top)
    {
        var plate = new StyleBoxFlat { BgColor = fill, BorderColor = edge, ContentMarginLeft = side, ContentMarginRight = side, ContentMarginTop = top, ContentMarginBottom = top };
        plate.SetBorderWidthAll(1);
        plate.SetCornerRadiusAll(3);
        return plate;
    }
}

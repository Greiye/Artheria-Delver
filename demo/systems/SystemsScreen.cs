using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The Systems screen: every system with a switch, its ID card on the right,
// presets on top, and a plain banner when a restart is owed. Opened from the
// start menu (before entering the game) and from the pause menu.
public partial class SystemsScreen : PanelContainer
{
    public Action Closed;
    public Action LiveChanged;      // a live system flipped; the pause menu re-gates the player

    private VBoxContainer _list;
    private Label _banner, _message, _detail;
    private VBoxContainer _settings;
    private Button _close, _useProfile;
    private string _selected = "chapter1";
    private readonly Dictionary<string, CheckButton> _switches = new();

    public SystemsScreen()
    {
        Name = "SystemsScreen";
        Visible = false;
        AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.11f, 0.97f),
            BorderColor = new Color("f08a3c"),
            BorderWidthLeft = 2, BorderWidthTop = 2, BorderWidthRight = 2, BorderWidthBottom = 2,
            ContentMarginLeft = 20, ContentMarginRight = 20, ContentMarginTop = 16, ContentMarginBottom = 16,
        });
        CustomMinimumSize = new Vector2(1020f, 580f);
    }

    public override void _Ready()
    {
        SystemRegistry.EnsureLoaded();
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 8);
        AddChild(box);

        var head = new HBoxContainer();
        box.AddChild(head);
        var title = new Label { Text = "Systems", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 26);
        head.AddChild(title);
        foreach (var (name, blurb, _) in SystemRegistry.Presets)
        {
            var preset = new Button { Text = name, TooltipText = blurb, Name = "Preset" + name.Replace(" ", "") };
            preset.Pressed += () => { SystemRegistry.ApplyPreset(name); LiveChanged?.Invoke(); Refresh(); };
            head.AddChild(preset);
        }
        _close = new Button { Text = "Close", Name = "SystemsClose" };
        _close.Pressed += Hide2;
        head.AddChild(_close);

        _banner = new Label { Name = "SystemsBanner", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _banner.AddThemeColorOverride("font_color", new Color("ffb35c"));
        box.AddChild(_banner);

        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 24);
        box.AddChild(columns);

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(430f, 400f), SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddChild(scroll);
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 2);
        scroll.AddChild(_list);
        foreach (var card in SystemCards.All)
        {
            var toggle = new CheckButton { Name = "Switch" + card.Id };
            toggle.Toggled += on =>
            {
                if (!SystemRegistry.SetPending(card.Id, on)) toggle.SetPressedNoSignal(SystemRegistry.PendingOn(card.Id));
                _selected = card.Id;
                if (card.Live) LiveChanged?.Invoke();
                Refresh();
            };
            toggle.FocusEntered += () => { _selected = card.Id; RefreshDetail(); };
            _switches[card.Id] = toggle;
            _list.AddChild(toggle);
        }

        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        columns.AddChild(right);
        _detail = new Label { Name = "SystemsDetail", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        right.AddChild(_detail);
        right.AddChild(new HSeparator());
        _settings = new VBoxContainer();
        right.AddChild(_settings);
        right.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        _useProfile = new Button { Text = "Use the set this profile was played with", Name = "UseProfileSet" };
        _useProfile.Pressed += () => { SystemRegistry.UseProfileSet(); LiveChanged?.Invoke(); Refresh(); };
        right.AddChild(_useProfile);
        _message = new Label { Name = "SystemsMessage", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _message.AddThemeColorOverride("font_color", new Color("8fd0dc"));
        right.AddChild(_message);
        Refresh();
    }

    public void Open()
    {
        // Fixed size, centred: the switch list is taller than the screen and
        // must scroll inside it, not stretch the panel off-screen.
        AnchorLeft = AnchorRight = AnchorTop = AnchorBottom = 0.5f;
        OffsetLeft = -510f; OffsetRight = 510f; OffsetTop = -290f; OffsetBottom = 290f;
        Visible = true;
        Refresh();
        _close.GrabFocus();
    }

    private void Hide2()
    {
        Visible = false;
        Closed?.Invoke();
    }

    public override void _Input(InputEvent e)
    {
        if (Visible && e.IsActionPressed("ui_cancel"))
        {
            Hide2();
            GetViewport().SetInputAsHandled();
        }
    }

    private void Refresh()
    {
        foreach (var card in SystemCards.All)
        {
            var toggle = _switches[card.Id];
            bool pending = SystemRegistry.PendingOn(card.Id), active = SystemRegistry.IsOn(card.Id);
            string blocked = SystemRegistry.BlockedBy(card.Id);
            string tags = card.Locked ? "core, always on"
                : card.Restart ? (pending != active ? "restart to apply" : "applies on restart")
                : "applies at once";
            toggle.Text = $"{card.Name}  ({tags})" + (blocked != "" && !pending ? $"  — {blocked}" : "");
            toggle.SetPressedNoSignal(pending);
            // Core is not Disabled: a disabled switch looks off. It refuses instead.
            toggle.Modulate = blocked != "" && !pending ? new Color(1f, 1f, 1f, 0.45f) : Colors.White;
        }
        var diff = SystemRegistry.ProfileDiff();
        _banner.Text = string.Join("\n", new[]
        {
            SystemRegistry.NeedsRestart ? "Restart the game to apply the big systems. Live systems already applied." : "",
            diff.Count > 0 ? "This profile was last played with a different set: " + string.Join("; ", diff) + "." : "",
        }.Where(s => s != ""));
        _useProfile.Visible = diff.Count > 0;
        _message.Text = SystemRegistry.LastMessage;
        RefreshDetail();
    }

    private void RefreshDetail()
    {
        var card = SystemCards.Of(_selected);
        string Names(string[] ids) => ids.Length == 0 ? "nothing" : string.Join(", ", ids.Select(i => SystemCards.Of(i).Name));
        _detail.Text = $"{card.Name}\n{card.Blurb}\nNeeds: {Names(card.Deps)}.  Cannot run with: {Names(card.Conflicts)}.\n"
            + (card.Locked ? "Core system: shown so the list is whole, it cannot be turned off."
                : card.Restart ? "Big system: flipping it applies on restart."
                : "Live system: flipping it applies at once.");
        foreach (var child in _settings.GetChildren()) child.QueueFree();
        if (card.Settings.Length == 0)
        {
            _settings.AddChild(new Label { Text = "Its fine settings live in the pause menu." });
            return;
        }
        _settings.AddChild(new Label { Text = "Settings" });
        foreach (var setting in card.Settings)
        {
            var row = new HBoxContainer();
            var label = new Label { CustomMinimumSize = new Vector2(230f, 0f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
            var slider = new HSlider
            {
                MinValue = setting.Min, MaxValue = setting.Max, Step = setting.Step,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Setting" + setting.Key,
            };
            void Show() => label.Text = $"{setting.Label}: {setting.Get():0.##}{setting.Unit}";
            slider.SetValueNoSignal(setting.Get());
            Show();
            slider.ValueChanged += value =>
            {
                SystemRegistry.Run(card.Id, () => setting.Set(value));
                SystemRegistry.SaveSetting(card, setting);
                Show();
            };
            row.AddChild(label);
            row.AddChild(slider);
            _settings.AddChild(row);
        }
    }
}

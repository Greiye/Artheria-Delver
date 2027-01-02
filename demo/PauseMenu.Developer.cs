using System.Linq;
using Godot;
using SceneTuning;

// The Developer folder (debugging, optimization) and the Graphics page under System
public partial class PauseMenu
{
    private Label _renderNow, _graphicsNote;
    private float _renderNext;

    private void AddDeveloper(Container left)
    {
        var debugging = Group(left, "Debugging");
        Toggle(debugging, "Frame rate and draw call counter (top left)", () => PerfStrip.Shown, on => PerfStrip.Shown = on);
        Toggle(debugging, "Test numbers under the counter (agility, speed, move limits)", () => Player.TestNumbers, on => Player.TestNumbers = on);
        Toggle(debugging, "Draw calls by name under the counter", () => PerfStrip.Listed, on => PerfStrip.Listed = on);
        Press(debugging, "Measure draw calls by group (the picture flickers)", () => { PerfStrip.Listed = true; OptionsStore.Save("debugging.draw-calls-by-name-under-the-counter"); Close(); _ = Player.Strip.Measure(); });
        Toggle(debugging, "Debug mode: top stats, nothing runs out", () => GameMode.Debug, on => { GameMode.Debug = on; Refresh(); });
        Toggle(debugging, "Infinite knives", () => Player.Weapons.InfiniteKnives, on => Player.Weapons.InfiniteKnives = on);
        Toggle(debugging, "Infinite health kits", () => Player.Kits.Infinite, on => Player.Kits.Infinite = on);
        Toggle(debugging, "Infinite nets and smoke grenades", () => Player.Classes.Items.Infinite, on => Player.Classes.Items.Infinite = on);
        Press(debugging, "Stick speed test", () => StickTest.Begin(this).TreeExited += Refresh);

        var tuning = Group(left, "Optimization");
        tuning.AddChild(_renderNow = Note("", new Color("#e8e2cf")));
        Slide(tuning, () => $"Frame rate goal: {PerfStrip.FpsGoal}", 30, 144, 6, () => PerfStrip.FpsGoal, v => PerfStrip.FpsGoal = (int)v);
        Slide(tuning, () => $"Draw call limit: {PerfStrip.DrawLimit}", 50, 2000, 50, () => PerfStrip.DrawLimit, v => PerfStrip.DrawLimit = (int)v);
        Toggle(tuning, "Scene tuning: hide what is far, small or behind a wall", () => SceneTuner.Enabled, on => SceneTuner.Enabled = on);
        tuning.AddChild(Note("The counter turns yellow under the goal or over the limit, red at half the goal or twice the limit. Scene tuning counts for places loaded after it is switched.", new Color(1f, 1f, 1f, 0.6f)));
    }

    private void AddGraphics(Container left)
    {
        var graphics = Group(left, "Graphics");
        var total = Note("", new Color("#e8e2cf"));
        graphics.AddChild(total);
        _sync.Add(() => total.Text = $"Cost of these choices: up to {GraphicsSettings.TotalCost:0} of 100, where 100 is a whole frame at 60 FPS on a mid-range laptop. Estimates, not measurements.");

        var preset = Choice(graphics, () => "Preset", GraphicsSettings.PresetNames, () => GraphicsSettings.Preset, i =>
        {
            if (i == GraphicsSettings.Custom) return;       // Custom is what the rows below make it
            GraphicsSettings.Preset = i;
            foreach (var lever in GraphicsSettings.All) OptionsStore.Save(LeverKey(lever));
        }, persist: false);
        Describe(preset, "Low is for a weak graphics card, High is how the game looked before this page, Ultra adds the sharpest shadows. Changing any row below makes it Custom.");

        foreach (var lever in GraphicsSettings.All)
        {
            var mine = lever;
            string key = LeverKey(mine);
            var choice = new OptionButton();
            foreach (var option in mine.Options) choice.AddItem(option);
            choice.ItemSelected += i => { GraphicsSettings.Set(mine, (int)i); OptionsStore.Save(key); Refresh(); };
            OptionsStore.Register(key, () => mine.Now, v => GraphicsSettings.Set(mine, v.AsInt32()));
            _sync.Add(() => choice.Select(mine.Now));
            Row(graphics, () => mine.Name, choice);
            var cost = new Label { CustomMinimumSize = new Vector2(34f, 0f), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            choice.GetParent().AddChild(cost);
            _sync.Add(() =>
            {
                float most = mine.Cost.Max();
                cost.Text = most <= 0f ? "" : $"{mine.CostNow:0}";
                cost.Modulate = mine.CostNow >= 15f ? new Color(1f, 0.5f, 0.4f) : mine.CostNow >= 8f ? new Color(1f, 0.8f, 0.3f) : new Color(0.7f, 0.9f, 0.7f);
                cost.TooltipText = $"Up to {most:0}";
            });
            Describe(choice, mine.Note);
        }

        var bright = Slide(graphics, () => $"Brightness: {GraphicsSettings.Brightness * 100f:0}%", 50, 200, 5, () => Mathf.Round(GraphicsSettings.Brightness * 100f), v => GraphicsSettings.SetBrightness((float)v / 100f));
        Describe(bright, "Lifts or lowers the whole picture. Dark places are meant to need a torch: raise this only if your screen is dim.");
        Toggle(graphics, "Fullscreen", () => GraphicsSettings.Fullscreen, GraphicsSettings.SetFullscreen);
        Describe(Press(graphics, "Graphics back to how they were", () =>
        {
            GraphicsSettings.Reset();
            foreach (var lever in GraphicsSettings.All) OptionsStore.Save(LeverKey(lever));
            OptionsStore.Save("graphics.brightness");
            OptionsStore.Save("graphics.fullscreen");
            Refresh();
        }), "Every row here back to the High preset, brightness to 100%, and out of fullscreen.");
        // What the picked row does, beside the page where it is read whatever the page has scrolled to
        AddChild(_graphicsNote = Note("", new Color("#e8e2cf")));
        (_graphicsNote.Position, _graphicsNote.CustomMinimumSize, _graphicsNote.Size, _graphicsNote.Visible) = (new Vector2(896f, 132f), new Vector2(340f, 0f), new Vector2(340f, 0f), false);
        _graphicsNote.AddThemeFontSizeOverride("font_size", 15);
        GraphicsDirector.Ensure(this);
    }

    private static string LeverKey(GraphicsLever lever) => $"graphics.{lever.Id}";

    private void Describe(Control row, string what)
    {
        row.SetMeta("says", what);      // the book reads it there
        row.FocusEntered += () => (_graphicsNote.Text, _graphicsNote.Visible) = (what, true);
        row.MouseEntered += () => (_graphicsNote.Text, _graphicsNote.Visible) = (what, true);
        row.FocusExited += () => _graphicsNote.Visible = false;
    }

    private static Label Note(string text, Color colour)
    {
        var note = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(PageWidth - 12f, 0f), Modulate = colour };
        note.AddThemeFontSizeOverride("font_size", 13);
        return note;
    }

    // What the renderer did in the last frame, twice a second while the menu is open
    private void ReadRender(float dt)
    {
        if (_renderNow == null || !_renderNow.IsVisibleInTree() || (_renderNext -= dt) > 0f) return;
        _renderNext = 0.5f;
        long Info(RenderingServer.RenderingInfo what) => (long)RenderingServer.GetRenderingInfo(what);
        _renderNow.Text = $"Now: {Info(RenderingServer.RenderingInfo.TotalDrawCallsInFrame):N0} draw calls, {Info(RenderingServer.RenderingInfo.TotalPrimitivesInFrame):N0} triangles, " +
            $"{Info(RenderingServer.RenderingInfo.TotalObjectsInFrame):N0} objects, {Info(RenderingServer.RenderingInfo.VideoMemUsed) / 1048576f:0} MB of video memory, render resolution {GetTree().Root.Scaling3DScale * 100f:0}%";
    }
}

using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Godot;

// One fixed line at the top left: frames a second, the longest frame of the last moment, draw calls, and whether debug mode is on.
// Every number has a place of its own, so nothing moves when one grows. Under it, when asked for, the test numbers in small print.
// It counts real time, so it also runs while the game is paused or slowed.
public partial class PerfStrip : CanvasLayer
{
    public static bool Shown { get; set; } = true;      // Developer > Debugging
    public static int FpsGoal { get; set; } = 60;       // under it the count turns yellow, under half of it red
    public static int DrawLimit { get; set; } = 200;    // over it the draw calls turn yellow, over twice it red
    public static bool Listed { get; set; }             // the draw calls by name, down the left under the counter

    public bool Debug { get; set; }
    public bool Allowed { get; set; } = true;           // the host's: not in clips, not with the HUD hidden
    public string Numbers { get; set; } = "";
    public bool IsShown => _line.Visible;
    public string Text => $"{_fps.Text} {_worst.Text} {_draws.Text}{(_debug.Visible ? " DEBUG" : "")}";
    public const float Height = 24f, NumbersHeight = 18f, ListLine = 16f;
    public const int ListLines = 4 + 7;                 // the heading, Godot's three, the groups
    public bool ListShown => _names.Visible;
    public float ListHeight => ListShown ? ListLines * ListLine + 6f : 0f;
    public string ListText => ListShown ? $"{_names.Text}\n{_now.Text}\n{_fell.Text}" : "";
    public int[] Measured { get; private set; }         // how far the count fell with each group hidden, once Measure has run
    public bool Measuring { get; private set; }

    private static readonly Color Fine = new(0.82f, 0.9f, 0.82f), Warn = new(1f, 0.78f, 0.2f), Bad = new(1f, 0.38f, 0.3f);
    private const float Every = 0.25f;
    private HBoxContainer _line;
    private Label _fps, _worst, _draws, _debug, _numbers, _names, _now, _fell;
    private List<GeometryInstance3D>[] _groups;
    private float _listNext, _sortNext;
    private readonly StringBuilder _text = new();
    private ulong _last;
    private float _since, _longest;
    private int _frames, _fpsWas = -1, _worstWas = -1, _drawsWas = -1;

    public override void _Ready()
    {
        Layer = 5;
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_line = new HBoxContainer { Position = new(16f, 10f), MouseFilter = Control.MouseFilterEnum.Ignore });
        _line.AddThemeConstantOverride("separation", 12);
        _fps = Part(64f, 15);
        _worst = Part(92f, 15);
        _draws = Part(88f, 15);
        _debug = Part(0f, 15);
        (_debug.Text, _debug.Modulate) = ("DEBUG", Warn);
        AddChild(_numbers = Small(new Label { Position = new(16f, 10f + Height), MouseFilter = Control.MouseFilterEnum.Ignore }, 12));
        _numbers.Modulate = new(0.86f, 0.88f, 0.9f);
        // Three columns, so that the numbers stand under each other
        _names = Column(16f, 124f, HorizontalAlignment.Left);
        _now = Column(140f, 52f, HorizontalAlignment.Right);
        _fell = Column(196f, 74f, HorizontalAlignment.Right);
        _names.Text = "Draw calls\n  scene\n  shadows\n  UI\n" + string.Join("\n", DrawGroups.Names);
    }

    private Label Column(float left, float width, HorizontalAlignment align)
    {
        var label = Small(new Label { Position = new(left, 0f), CustomMinimumSize = new(width, 0f), Size = new(width, 0f), HorizontalAlignment = align, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore }, 12);
        label.AddThemeConstantOverride("line_spacing", 0);
        label.Modulate = new(0.86f, 0.88f, 0.9f);
        AddChild(label);
        return label;
    }

    // Godot's own three kinds are exact. The groups are what is in view, a surface counted as one draw call; after Measure, also how far the whole count fell without each
    private void List()
    {
        var tree = GetTree();
        if (_groups == null || _sortNext <= 0f) { _groups = DrawGroups.Sort(tree); _sortNext = 3f; }
        var view = tree.Root.GetViewportRid();
        long Kind(RenderingServer.ViewportRenderInfoType kind) => RenderingServer.ViewportGetRenderInfo(view, kind, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
        var counts = DrawGroups.OnScreen(_groups, tree.Root.GetCamera3D());
        _text.Clear().Append("now\n").Append(Kind(RenderingServer.ViewportRenderInfoType.Visible)).Append('\n').Append(Kind(RenderingServer.ViewportRenderInfoType.Shadow)).Append('\n').Append(Kind(RenderingServer.ViewportRenderInfoType.Canvas));
        foreach (int count in counts) _text.Append('\n').Append('~').Append(count);
        _now.Text = _text.ToString();
        _text.Clear().Append(Measuring ? "measuring" : Measured == null ? "" : "measured").Append("\n\n\n");
        if (Measured != null) foreach (int fall in Measured) _text.Append('\n').Append(fall);
        _fell.Text = _text.ToString();
    }

    // Hides one group at a time and notes how far the whole count falls, shadows and all. The picture flickers for about half a second
    public async Task Measure()
    {
        if (Measuring) return;
        Measuring = true;
        _groups = DrawGroups.Sort(GetTree());
        Measured = await DrawGroups.Measure(this, _groups);
        (Measuring, _listNext) = (false, 0f);
    }

    private Label Part(float width, int size)
    {
        var label = Small(new Label { CustomMinimumSize = new(width, 0f), HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = Control.MouseFilterEnum.Ignore }, size);
        _line.AddChild(label);
        return label;
    }

    private static Label Small(Label label, int size)
    {
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 5);
        return label;
    }

    public override void _Process(double delta)
    {
        bool shown = Shown && Allowed;
        if (_line.Visible != shown) _line.Visible = shown;
        if (_debug.Visible != Debug) _debug.Visible = Debug;
        bool numbers = shown && Numbers != "";
        if (_numbers.Visible != numbers) _numbers.Visible = numbers;
        if (numbers && _numbers.Text != Numbers) _numbers.Text = Numbers;
        bool list = shown && Listed;
        if (_names.Visible != list) _names.Visible = _now.Visible = _fell.Visible = list;
        float top = 10f + Height + (numbers ? NumbersHeight * 2f : 0f);
        if (list && _names.Position.Y != top) foreach (var column in (Label[])[_names, _now, _fell]) column.Position = new(column.Position.X, top);

        ulong now = Time.GetTicksUsec();
        float frame = _last == 0 ? 0f : (now - _last) / 1e6f;
        _last = now;
        _sortNext -= frame;
        if (list && !Measuring && (_listNext -= frame) <= 0f) { _listNext = 1f; List(); }
        _frames++;
        _longest = Mathf.Max(_longest, frame);
        if ((_since += frame) < Every) return;
        int fps = Mathf.RoundToInt(_frames / _since), worst = Mathf.RoundToInt(_longest * 1000f);
        int draws = (int)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
        (_frames, _since, _longest) = (0, 0f, 0f);
        if (!shown) return;
        // Only what changed is written: a label that is set is laid out and drawn again
        if (fps != _fpsWas) { _fps.Text = $"{_fpsWas = fps} FPS"; _fps.Modulate = fps >= FpsGoal * 0.92f ? Fine : fps >= FpsGoal * 0.5f ? Warn : Bad; }
        if (worst != _worstWas) { _worst.Text = $"max {_worstWas = worst} ms"; _worst.Modulate = worst <= 1500f / FpsGoal ? Fine : worst <= 3000f / FpsGoal ? Warn : Bad; }
        if (draws != _drawsWas) { _draws.Text = $"{_drawsWas = draws} draws"; _draws.Modulate = draws <= DrawLimit ? Fine : draws <= DrawLimit * 2 ? Warn : Bad; }
    }
}

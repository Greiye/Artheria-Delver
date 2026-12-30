using System;
using Godot;

namespace PaperJournal;

// A bound book of blank paper to draw in by hand, over the lower part of the picture so that one can look up at what one draws. It only
// takes the marks: nothing is ever drawn, named or read by the game. Pages are pictures in Folder, one file each.
// Mouse: left draws, right rubs out. Pad: left stick moves the hand, right trigger draws, left trigger rubs out.
public partial class Journal : CanvasLayer
{
    public const int Pages = 12;

    [Export] public string Folder { get; set; } = "user://journal";         // the host gives each save its own
    [Export] public float Charcoal { get; set; } = 7f;                      // points across
    [Export] public float Eraser { get; set; } = 44f;
    [Export] public float HandSpeed { get; set; } = 620f;                   // points a second with the stick all the way over
    [Export] public float Height { get; set; } = 0.74f;                     // of the screen

    public bool IsOpen { get; private set; }
    public int Page { get; private set; }
    public Vector2 Hand { get; private set; } = new(SketchPage.Wide * 0.5f, SketchPage.High * 0.5f);
    public SketchPage Sheet => _sheets[Page] ??= new(FileAccess.FileExists(FileOf(Page)) ? FileAccess.GetFileAsBytes(FileOf(Page)) : null);
    public event Action Opened, Closed, Turned;
    public event Action<bool> Drawing;                                      // the charcoal comes down or goes up. For a sound

    private readonly SketchPage[] _sheets = new SketchPage[Pages];
    private Control _book;
    private TextureRect _paper;
    private Label _number, _keys;
    private Control _hand;
    private bool _down, _pad, _rubs, _drawing;
    private Input.MouseModeEnum _mouse;

    private string FileOf(int page) => Folder.PathJoin($"page_{page + 1:00}.png");

    public override void _Ready()
    {
        Layer = 30;
        AddChild(_book = new Control { MouseFilter = Control.MouseFilterEnum.Ignore });
        _book.AddChild(Plate(new(0.2f, 0.12f, 0.07f), -26f, 10));           // leather
        for (int i = 3; i > 0; i--) _book.AddChild(Plate(new(0.72f - i * 0.05f, 0.65f - i * 0.05f, 0.52f - i * 0.05f), -4f - i * 4f, 2));     // the pages beneath
        _book.AddChild(_paper = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore, Material = new ShaderMaterial { Shader = new Shader { Code = PaperShader } } });
        _paper.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _book.AddChild(_number = new Label { Modulate = new(0.25f, 0.2f, 0.15f, 0.7f) });
        _book.AddChild(_keys = new Label { HorizontalAlignment = HorizontalAlignment.Center, Modulate = new(0.95f, 0.9f, 0.8f) });
        _keys.AddThemeConstantOverride("outline_size", 6);
        _keys.AddThemeColorOverride("font_outline_color", Colors.Black);
        _book.AddChild(_hand = new Control { MouseFilter = Control.MouseFilterEnum.Ignore });
        _hand.Draw += DrawHand;
        Visible = false;
    }

    private static Panel Plate(Color color, float grow, int round)
    {
        var box = new StyleBoxFlat { BgColor = color, ShadowColor = new(0f, 0f, 0f, 0.35f), ShadowSize = 6 };
        box.SetCornerRadiusAll(round);
        var plate = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", box);
        plate.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        (plate.OffsetLeft, plate.OffsetTop, plate.OffsetRight, plate.OffsetBottom) = (grow, grow, -grow, -grow);
        return plate;
    }

    // Old paper, darker at the edges and toward the spine, with the charcoal on it
    private const string PaperShader = """
        shader_type canvas_item;
        float hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }
        float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
        void fragment() {
            float ink = texture(TEXTURE, UV).r;
            vec2 edge = min(UV, 1.0 - UV);
            float worn = smoothstep(0.0, 0.09, min(edge.x, edge.y * 0.75) + noise(UV * 14.0) * 0.03);
            vec3 paper = vec3(0.90, 0.84, 0.70) * (0.94 + 0.06 * noise(UV * vec2(180.0, 130.0))) * (0.96 + 0.05 * noise(UV * 6.0));
            paper *= mix(0.80, 1.0, worn) * mix(0.72, 1.0, smoothstep(0.0, 0.06, UV.x));
            COLOR = vec4(mix(paper, vec3(0.11, 0.10, 0.10), ink * 0.92), 1.0);
        }
        """;

    private void DrawHand()
    {
        float scale = _paper.Size.X / SketchPage.Wide;
        if (_rubs) _hand.DrawArc(Vector2.Zero, Eraser * 0.5f * scale, 0f, Mathf.Tau, 24, new(0.3f, 0.25f, 0.2f, 0.7f), 1.5f);
        // A stick of charcoal, its tip at the point
        _hand.DrawLine(new(3f, -4f), new(26f, -34f), new(0.08f, 0.08f, 0.08f), 9f);
        _hand.DrawLine(new(0f, 0f), new(5f, -7f), new(0.16f, 0.16f, 0.16f), 4f);
    }

    public void Open()
    {
        if (IsOpen) return;
        (IsOpen, Visible, _mouse) = (true, true, Input.MouseMode);
        Input.MouseMode = Input.MouseModeEnum.Hidden;
        Lay();
        ShowPage();
        Opened?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen) return;
        Lift();
        SaveAll();
        (IsOpen, Visible) = (false, false);
        Input.MouseMode = _mouse;
        Closed?.Invoke();
    }

    public void Turn(int by)
    {
        int to = Mathf.Clamp(Page + by, 0, Pages - 1);
        if (to == Page) return;
        Lift();
        SaveAll();
        Page = to;
        ShowPage();
        Turned?.Invoke();
    }

    public void Undo() { Lift(); Sheet.Undo(); }

    private void ShowPage()
    {
        _paper.Texture = Sheet.Picture;
        _number.Text = $"{Page + 1}";
    }

    public void SaveAll()
    {
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        for (int i = 0; i < Pages; i++)
        {
            if (_sheets[i] is not { Changed: true } sheet) continue;
            using var file = FileAccess.Open(FileOf(i), FileAccess.ModeFlags.Write);
            if (file == null) { GD.PushWarning($"Journal: can't write {FileOf(i)}: {FileAccess.GetOpenError()}"); continue; }
            file.StoreBuffer(sheet.Save());
        }
    }

    private void Lay()
    {
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        float high = screen.Y * Height, wide = high * SketchPage.Wide / SketchPage.High;
        (_book.Position, _book.Size) = (new((screen.X - wide) * 0.5f, screen.Y - high - 46f), new(wide, high));
        _number.Position = new(wide - 34f, high - 32f);
        (_keys.Position, _keys.Size) = (new(-200f, high + 14f), new(wide + 400f, 28f));
    }

    // The charcoal is put to the page there and drawn along, or only moved
    public void MoveTo(Vector2 to, bool draw, bool rub, float press = 0.75f)
    {
        to = to.Clamp(Vector2.Zero, new(SketchPage.Wide - 1, SketchPage.High - 1));
        bool down = draw || rub;
        if (down && !_down) { Sheet.Begin(); Sheet.Line(to, to, rub ? Eraser : Charcoal, press, rub); }
        else if (down && to != Hand) Sheet.Line(Hand, to, rub ? Eraser : Charcoal, press, rub);
        if (!down) Lift();
        (Hand, _down, _rubs) = (to, down, rub);
        bool drawing = draw && !rub;
        if (drawing != _drawing) Drawing?.Invoke(_drawing = drawing);
    }

    private void Lift()
    {
        if (_down) Sheet.End();
        _down = false;
        if (_drawing) Drawing?.Invoke(_drawing = false);
    }

    private Vector2 OnPage(Vector2 screen) => (screen - _book.Position) * (SketchPage.Wide / _book.Size.X);

    public override void _Input(InputEvent e)
    {
        if (!IsOpen) return;
        bool mine = true;
        switch (e)
        {
            case InputEventMouseMotion move:
                _pad = false;
                MoveTo(OnPage(move.Position), move.ButtonMask.HasFlag(MouseButtonMask.Left), move.ButtonMask.HasFlag(MouseButtonMask.Right), move.Pressure > 0f ? move.Pressure : 0.75f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } click:
                _pad = false;
                MoveTo(OnPage(click.Position), click.Pressed && click.ButtonIndex == MouseButton.Left, click.Pressed && click.ButtonIndex == MouseButton.Right);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }: Turn(1); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }: Turn(-1); break;
            case InputEventKey { Pressed: true, Echo: false } key when key.PhysicalKeycode == Key.Z: Undo(); break;
            case InputEventKey { Pressed: true, Echo: false } key when key.PhysicalKeycode is Key.D or Key.Right: Turn(1); break;
            case InputEventKey { Pressed: true, Echo: false } key when key.PhysicalKeycode is Key.A or Key.Left: Turn(-1); break;
            case InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape }: Close(); break;
            case InputEventJoypadButton { Pressed: true } pad:
                _pad = true;
                switch (pad.ButtonIndex)
                {
                    case JoyButton.X: Undo(); break;
                    case JoyButton.RightShoulder: Turn(1); break;
                    case JoyButton.LeftShoulder: Turn(-1); break;
                    case JoyButton.B: Close(); break;
                    default: mine = false; break;
                }
                break;
            case InputEventJoypadMotion { AxisValue: > 0.3f or < -0.3f }: _pad = true; mine = false; break;
            default: mine = false; break;
        }
        if (mine) GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (!IsOpen) return;
        Lay();
        if (_pad)
        {
            Vector2 stick = new(Input.GetJoyAxis(0, JoyAxis.LeftX), Input.GetJoyAxis(0, JoyAxis.LeftY));
            float draw = Input.GetJoyAxis(0, JoyAxis.TriggerRight), rub = Input.GetJoyAxis(0, JoyAxis.TriggerLeft);
            float push = Mathf.Clamp((stick.Length() - 0.12f) / 0.88f, 0f, 1f);
            // Slowly for small marks, and slower with the charcoal down
            Vector2 go = push > 0f ? stick.Normalized() * push * push * HandSpeed * (draw > 0.15f ? 0.7f : 1f) * (float)delta : Vector2.Zero;
            MoveTo(Hand + go, draw > 0.15f, rub > 0.15f, Mathf.Lerp(0.45f, 0.95f, draw));
        }
        Sheet.Show();
        _hand.Position = Hand * (_book.Size.X / SketchPage.Wide);
        _hand.QueueRedraw();
        _keys.Text = _pad ? "RT draw    LT rub out    X undo    LB / RB turn page    B close" : "Left button draw    Right button rub out    Z undo    A / D turn page    Esc close";
    }

    public override void _ExitTree() { if (IsOpen) { SaveAll(); Input.MouseMode = _mouse; } }
}

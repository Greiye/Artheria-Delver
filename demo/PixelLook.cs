using Godot;

// The whole picture in big pixels: 3D drawn about 270 lines high, its colours cut to steps with a dither, and enlarged by a whole number with
// hard edges. Cheaper than full size. Menus and the HUD stay sharp, as they are drawn after it.
public partial class PixelLook : CanvasLayer
{
    public const int Lines = 270;
    private static PixelLook _now;
    private static (float Scale, Viewport.Scaling3DModeEnum Mode) _was;
    private readonly ShaderMaterial _steps = new() { Shader = GD.Load<Shader>("res://demo/pixel_look.gdshader") };

    public static bool On
    {
        get => _now != null;
        set
        {
            var root = ((SceneTree)Engine.GetMainLoop()).Root;
            if (value == On) return;
            if (value)
            {
                _was = (root.Scaling3DScale, root.Scaling3DMode);
                root.AddChild(_now = new PixelLook { Name = "PixelLook", Layer = -100 });
                return;
            }
            (root.Scaling3DScale, root.Scaling3DMode) = _was;
            _now.QueueFree();
            _now = null;
        }
    }

    public override void _Ready()
    {
        var all = new ColorRect { Material = _steps, MouseFilter = Control.MouseFilterEnum.Ignore };
        all.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(all);
        GetTree().Root.SizeChanged += Fit;
        Fit();
    }

    public override void _ExitTree() => GetTree().Root.SizeChanged -= Fit;

    private void Fit()
    {
        var root = GetTree().Root;
        int big = Mathf.Max(1, Mathf.RoundToInt(root.Size.Y / (float)Lines));
        (root.Scaling3DScale, root.Scaling3DMode) = (1f / big, Viewport.Scaling3DModeEnum.Nearest);
        _steps.SetShaderParameter("big", (float)big);
    }
}

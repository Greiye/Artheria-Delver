using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace CaptureTool;

// Model-sheet camera: eight views of one subject drawn from the same frame, laid out as a grid
// over the window, so --write-movie or CaptureTool records them in step.
// Left and right are the SUBJECT'S own. The top row turns from the front round its right side to
// the back 3/4, the bottom row carries on round from the back.
//   var rig = AngleRig.On(player); ... await rig.Still("/tmp/out", "guard");
public partial class AngleRig : CanvasLayer
{
    // Degrees round the subject, from its front towards its right.
    public static readonly (string Name, float Degrees)[] Views =
    {
        ("front", 0f), ("front 3/4 right", 45f), ("right", 90f), ("back 3/4 right", 135f),
        ("back", 180f), ("back 3/4 left", 225f), ("left", 270f), ("front 3/4 left", 315f),
    };
    public const int Columns = 4, Rows = 2;
    private const float Away = 20f;

    public Node3D Subject { get; set; }
    public Func<Vector3> Focus { get; set; }        // what to centre on; default Height above the subject's origin
    public float Height { get; set; } = 0.95f;
    public float Size { get; set; } = 2.5f;         // metres from the top of a view to its bottom
    public bool Orthographic { get; set; } = true;  // no perspective, as modelling reference needs
    public bool Turn { get; set; }                  // true: turn with the subject. false: keep the heading it had at Aim()
    public float Depth { get; set; } = 3f;          // draw only this far in front of and behind the subject, so walls don't hide it. 0 = everything
    public Color? Backdrop { get; set; } = new Color("5b6068");     // null = the scene's own sky and light
    public bool Labels { get; set; } = true;

    public float Yaw { get; private set; }
    public IReadOnlyList<Camera3D> Cameras => _cameras;
    private readonly List<Camera3D> _cameras = new();
    private readonly List<SubViewport> _screens = new();
    private bool _was3DOff;

    public static AngleRig On(Node3D subject, Action<AngleRig> setup = null)
    {
        var rig = new AngleRig { Subject = subject };
        setup?.Invoke(rig);
        subject.GetTree().Root.AddChild(rig);
        return rig;
    }

    public override void _Ready()
    {
        Layer = 90;
        ProcessPriority = 1000;     // after everything that moves the subject
        ProcessMode = ProcessModeEnum.Always;
        Vector2I window = (Vector2I)GetViewport().GetVisibleRect().Size;
        var cell = new Vector2I(window.X / Columns, window.Y / Rows);
        var light = Backdrop is { } c ? new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = c,
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.55f,
        } : null;
        for (int i = 0; i < Views.Length; i++)
        {
            var screen = new SubViewport
            {
                Size = cell, World3D = GetViewport().FindWorld3D(), Msaa3D = Viewport.Msaa.Msaa4X,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            };
            AddChild(screen);
            var camera = new Camera3D { Environment = light };
            screen.AddChild(camera);
            camera.MakeCurrent();
            var at = new Vector2(i % Columns * cell.X, i / Columns * cell.Y);
            AddChild(new TextureRect
            {
                Texture = screen.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                Position = at, Size = cell - Vector2I.One * 2, MouseFilter = Control.MouseFilterEnum.Ignore,
            });
            var label = new Label { Text = Views[i].Name, Position = at + new Vector2(10f, 6f), Visible = Labels };
            label.AddThemeFontSizeOverride("font_size", Math.Max(12, cell.Y / 26));
            label.AddThemeConstantOverride("outline_size", 6);
            label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.7f));
            AddChild(label);
            _screens.Add(screen); _cameras.Add(camera);
        }
        _was3DOff = GetViewport().Disable3D;
        GetViewport().Disable3D = true;     // the grid covers the window: don't draw the scene a ninth time
        Aim();
    }

    public override void _ExitTree() => GetViewport().Disable3D = _was3DOff;

    // Make the way the subject faces now the front.
    public void Aim()
    {
        Vector3 ahead = -Subject.GlobalBasis.Z;
        Yaw = Mathf.Atan2(-ahead.X, -ahead.Z);
        Place();
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(Subject)) return;
        if (Turn) Aim(); else Place();
    }

    private void Place()
    {
        Vector3 at = Focus?.Invoke() ?? Subject.GlobalPosition + Vector3.Up * Height;
        for (int i = 0; i < _cameras.Count; i++)
        {
            Camera3D camera = _cameras[i];
            // Without perspective the distance changes nothing; with it, 30 degrees frames the same height.
            float away = Orthographic ? Away : Size * 0.5f / Mathf.Tan(Mathf.DegToRad(15f));
            Vector3 from = Vector3.Forward.Rotated(Vector3.Up, Yaw - Mathf.DegToRad(Views[i].Degrees));
            camera.LookAtFromPosition(at + from * away, at);
            (float near, float far) = Depth > 0f ? (Mathf.Max(0.05f, away - Depth), away + Depth) : (0.05f, 300f);
            if (Orthographic) camera.SetOrthogonal(Size, near, far); else camera.SetPerspective(30f, near, far);
        }
    }

    // Saves the views of one frame: <name>.png is the sheet, <name>-front.png and so on each view, both at `detail` times the size on screen.
    public async Task Still(string folder, string name, int detail = 2)
    {
        Directory.CreateDirectory(folder);
        Vector2I cell = _screens[0].Size;
        foreach (var s in _screens) s.Size = cell * detail;
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServerInstance.SignalName.FramePostDraw);
        var images = _screens.ConvertAll(s => s.GetTexture().GetImage());
        foreach (var s in _screens) s.Size = cell;
        Vector2I big = cell * detail;
        var sheet = Image.CreateEmpty(big.X * Columns, big.Y * Rows, false, Image.Format.Rgb8);
        for (int i = 0; i < images.Count; i++)
        {
            images[i].Convert(Image.Format.Rgb8);
            images[i].SavePng(Path.Combine(folder, $"{name}-{FileName(i)}.png"));
            sheet.BlitRect(images[i], new Rect2I(Vector2I.Zero, big), new Vector2I(i % Columns * big.X, i / Columns * big.Y));
        }
        sheet.SavePng(Path.Combine(folder, name + ".png"));
    }

    public static string FileName(int view) => Views[view].Name.Replace("3/4", "34").Replace(' ', '-');
}

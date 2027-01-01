using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace SceneTuning;

// Makes GraphicsSettings so, whatever place is loaded. Places go on setting their own lights and air as before: this only ever
// takes away what the player switched off, and gives it back. One for the whole game: GraphicsDirector.Ensure(anyNode).
public partial class GraphicsDirector : Node
{
    public static GraphicsDirector Now { get; private set; }

    public static GraphicsDirector Ensure(Node from)
    {
        if (Now != null && IsInstanceValid(Now)) return Now;
        Now = new GraphicsDirector { Name = "GraphicsDirector", ProcessMode = ProcessModeEnum.Always };
        from.GetTree().Root.CallDeferred(Node.MethodName.AddChild, Now);
        return Now;
    }

    // What a place set itself, and what was last written over it. Whatever is found changed since was set by the place
    private sealed class Air { public Kept Shading, Reflections, Beams, Glow; public float Bright = 1f, BrightSet = 1f; public bool Adjusts, AdjustsSet; }
    private struct Kept { public bool Own, Set; }
    private sealed class Lens { public float Own, Set; }
    private readonly ConditionalWeakTable<Environment, Air> _airs = new();
    private readonly ConditionalWeakTable<Camera3D, Lens> _lenses = new();
    private readonly Dictionary<ulong, bool> _suns = new();         // whether each sun cast a shadow by itself

    private const float Look = 0.25f;       // seconds between looks at the air and the camera
    private float _next, _sunNext;
    private int _atlas = -1;                // the place's own size for lamp shadows
    private bool _dirty = true, _full;

    // Render resolution by itself, as in Iron Sparrow: down after a while of long frames, slowly up again, never twice within a few seconds
    public float AutoScale { get; private set; } = 1f;
    private float _low, _high, _cool, _frames, _since;
    private ulong _last;

    public override void _EnterTree() => GraphicsSettings.Changed += Mark;
    public override void _ExitTree() { GraphicsSettings.Changed -= Mark; if (Now == this) Now = null; }
    private void Mark() => _dirty = true;

    public override void _Process(double delta)
    {
        ulong now = Time.GetTicksUsec();
        float real = _last == 0 ? 0f : (now - _last) / 1e6f;        // not the game's clock: slow motion and pauses don't count
        _last = now;
        if (_dirty) Apply();
        _frames++;
        _since += real;
        if ((_next -= real) > 0f) return;
        _next = Look;
        Gates();
        if (GraphicsSettings.Dynamic) Resolve(_frames / Mathf.Max(_since, 0.001f), _since);
        (_frames, _since) = (0f, 0f);
    }

    // The settings of the window and the renderer. Those of a place are in Gates
    private void Apply()
    {
        _dirty = false;
        var root = GetTree().Root;
        root.Msaa3D = GraphicsSettings.Smoothing.Now switch { 2 => Viewport.Msaa.Msaa2X, 3 => Viewport.Msaa.Msaa4X, _ => Viewport.Msaa.Disabled };
        root.ScreenSpaceAA = GraphicsSettings.Smoothing.Now == 1 ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        if (!GraphicsSettings.Dynamic) { AutoScale = 1f; Scale(root, GraphicsSettings.FixedScale); }
        else Scale(root, AutoScale);
        if (_atlas < 0) _atlas = root.PositionalShadowAtlasSize;
        root.PositionalShadowAtlasSize = GraphicsSettings.Lamps.Now == 1 ? _atlas : 0;      // at nothing, no lamp's shadow is drawn
        RenderingServer.DirectionalShadowAtlasSetSize(GraphicsSettings.ShadowSize, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(GraphicsSettings.ShadowFilter);
        RenderingServer.PositionalSoftShadowFilterSetQuality(GraphicsSettings.ShadowFilter);
        if (Engine.MaxFps != GraphicsSettings.FrameLimit) Engine.MaxFps = GraphicsSettings.FrameLimit;
        var sync = GraphicsSettings.Sync.Now == 1 ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled;
        if (DisplayServer.GetName() != "headless" && DisplayServer.WindowGetVsyncMode() != sync) DisplayServer.WindowSetVsyncMode(sync);
        // The window only when the choice changes, so that a window the player resized is left alone
        if (_full != GraphicsSettings.Fullscreen && DisplayServer.GetName() != "headless")
            DisplayServer.WindowSetMode(GraphicsSettings.Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        _full = GraphicsSettings.Fullscreen;
        Suns();
        Gates();
    }

    private static void Scale(Viewport root, float scale)
    {
        if (Mathf.IsEqualApprox(root.Scaling3DScale, scale)) return;
        (root.Scaling3DScale, root.Scaling3DMode) = (scale, scale < 1f ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear);
    }

    // The sun's shadow is a switch on each sun. With shadows on, every sun has its own back and nothing is looked for again
    private void Suns()
    {
        bool allowed = GraphicsSettings.Shadows.Now > 0;
        if (allowed && _suns.Count == 0) return;
        foreach (var node in GetTree().Root.FindChildren("*", "DirectionalLight3D", true, false))
        {
            var sun = (DirectionalLight3D)node;
            ulong id = sun.GetInstanceId();
            if (!_suns.TryGetValue(id, out bool own) || sun.ShadowEnabled) _suns[id] = own = sun.ShadowEnabled || (own && !allowed);
            if (sun.ShadowEnabled != (own && allowed)) sun.ShadowEnabled = own && allowed;
        }
        if (allowed) _suns.Clear();
    }

    private void Gates()
    {
        var root = GetTree().Root;
        if (GraphicsSettings.Shadows.Now == 0 && (_sunNext -= Look) <= 0f) { _sunNext = 1f; Suns(); }      // suns of places loaded since
        var camera = root.GetCamera3D();
        if (root.World3D?.Environment is { } world) Gate(world);
        if (camera?.Environment is { } own) Gate(own);
        if (camera == null) return;
        var lens = _lenses.GetValue(camera, c => new Lens { Own = c.Far, Set = c.Far });
        if (!Mathf.IsEqualApprox(camera.Far, lens.Set)) lens.Own = camera.Far;
        float far = Mathf.Min(lens.Own, GraphicsSettings.Far);
        if (!Mathf.IsEqualApprox(camera.Far, far)) camera.Far = far;
        lens.Set = far;
    }

    private void Gate(Environment air)
    {
        var was = _airs.GetValue(air, a => new Air
        {
            Shading = new() { Own = a.SsaoEnabled, Set = a.SsaoEnabled }, Reflections = new() { Own = a.SsrEnabled, Set = a.SsrEnabled },
            Beams = new() { Own = a.VolumetricFogEnabled, Set = a.VolumetricFogEnabled }, Glow = new() { Own = a.GlowEnabled, Set = a.GlowEnabled },
            Adjusts = a.AdjustmentEnabled, AdjustsSet = a.AdjustmentEnabled, Bright = a.AdjustmentBrightness, BrightSet = a.AdjustmentBrightness,
        });
        bool on;
        if (Pass(ref was.Shading, air.SsaoEnabled, GraphicsSettings.Shading, out on)) air.SsaoEnabled = on;
        if (Pass(ref was.Reflections, air.SsrEnabled, GraphicsSettings.Reflections, out on)) air.SsrEnabled = on;
        if (Pass(ref was.Beams, air.VolumetricFogEnabled, GraphicsSettings.Beams, out on)) air.VolumetricFogEnabled = on;
        if (Pass(ref was.Glow, air.GlowEnabled, GraphicsSettings.Glow, out on)) air.GlowEnabled = on;

        if (air.AdjustmentEnabled != was.AdjustsSet) was.Adjusts = air.AdjustmentEnabled;
        if (!Mathf.IsEqualApprox(air.AdjustmentBrightness, was.BrightSet)) was.Bright = air.AdjustmentBrightness;
        bool plain = Mathf.IsEqualApprox(GraphicsSettings.Brightness, 1f);
        (was.AdjustsSet, was.BrightSet) = (was.Adjusts || !plain, was.Bright * GraphicsSettings.Brightness);
        if (air.AdjustmentEnabled != was.AdjustsSet) air.AdjustmentEnabled = was.AdjustsSet;
        if (!Mathf.IsEqualApprox(air.AdjustmentBrightness, was.BrightSet)) air.AdjustmentBrightness = was.BrightSet;
    }

    // True when the air has to be set, to `on`
    private static bool Pass(ref Kept gate, bool now, GraphicsLever lever, out bool on)
    {
        if (now != gate.Set) gate.Own = now;
        gate.Set = on = gate.Own && lever.Now == 1;
        return now != on;
    }

    public void Resolve(float fps, float dt)
    {
        float goal = GraphicsSettings.FrameLimit > 0 ? GraphicsSettings.FrameLimit : 60f;       // a limit of 30 is not a frame rate that sags
        _low = fps < Mathf.Min(45f, goal * 0.75f) ? _low + dt : 0f;
        _high = fps > Mathf.Min(58f, goal * 0.95f) ? _high + dt : 0f;
        if ((_cool -= dt) > 0f) return;
        float scale = AutoScale;
        if (_low > 1.5f) scale = Mathf.Max(0.5f, scale - 0.1f);
        else if (_high > 10f && scale < 1f) scale = Mathf.Min(1f, scale + 0.05f);
        if (Mathf.IsEqualApprox(scale, AutoScale)) return;
        (_cool, _low, _high, AutoScale) = (6f, 0f, 0f, scale);
        Scale(GetTree().Root, scale);
    }
}

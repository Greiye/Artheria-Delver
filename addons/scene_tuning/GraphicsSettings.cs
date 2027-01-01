using System;
using System.Linq;
using Godot;

namespace SceneTuning;

// One thing to choose on a graphics page: its choices, what each costs, and which one each preset takes.
// Cost is the share of a 60 FPS frame on a mid-range laptop, 0 to 100, as the Cheap Game Techniques list counts it: estimates, not measurements.
public sealed class GraphicsLever(string id, string name, string[] options, float[] cost, int usual, string note, int[] presets = null)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string[] Options { get; } = options;
    public float[] Cost { get; } = cost;
    public int Usual { get; } = usual;                  // how the game looks without this page
    public string Note { get; } = note;
    public int[] Presets { get; } = presets;            // for Low, Medium, High, Ultra. Null: no preset touches it
    public bool IsSwitch => Options.Length == 2;
    public int Now { get; internal set; } = usual;
    public float CostNow => Cost[Now];
}

// What the player chose on the graphics page. GraphicsDirector makes it so. After Iron Sparrow's presets and cost bars.
// Every effect that costs 8 or more is here, so that it can be switched off.
public static class GraphicsSettings
{
    public static readonly string[] PresetNames = ["Low", "Medium", "High", "Ultra", "Custom"];
    public const int Custom = 4;
    private static readonly string[] Switch = ["Off", "On"];

    public static readonly GraphicsLever Scale = new("scale", "Render resolution", ["Auto", "50%", "67%", "75%", "85%", "100%"], [0f, 0f, 0f, 0f, 0f, 0f], 5,
        "How many pixels the world is drawn with; the menus stay sharp. The biggest single dial on a weak graphics card: everything below that is drawn per pixel costs less with it. Auto lowers it while frames run long.", [1, 0, 5, 5]);
    public static readonly GraphicsLever Shadows = new("shadows", "Sun shadows", ["Off", "Low", "Medium", "High", "Ultra"], [0f, 5f, 8f, 10f, 15f], 3,
        "Off, nothing is drawn a second time for the sun, which also saves the most draw calls. Higher is a sharper map with softer edges.", [0, 2, 3, 4]);
    public static readonly GraphicsLever Lamps = new("lamps", "Torch and lamp shadows", Switch, [0f, 8f], 1,
        "Shadows that move with a torch or a lamp. Each such light draws what is around it again.", [0, 0, 1, 1]);
    public static readonly GraphicsLever Shading = new("shading", "Ambient shading", Switch, [0f, 9f], 1,
        "Darkens corners and where things touch. Only where a place has it: the caves and the overgrown city.", [0, 0, 1, 1]);
    public static readonly GraphicsLever Reflections = new("reflections", "Reflections", Switch, [0f, 20f], 1,
        "Reflections on water and wet stone, from what is on screen. Only where a place has them: the temple pool.", [0, 0, 1, 1]);
    public static readonly GraphicsLever Beams = new("beams", "Fog beams", Switch, [0f, 15f], 1,
        "Light shafts and lit fog. Only where a place has them: the caves and the overgrown city.", [0, 0, 1, 1]);
    public static readonly GraphicsLever Glow = new("glow", "Glow", Switch, [0f, 6f], 1,
        "A soft halo round fire, lamps and magic.", [0, 1, 1, 1]);
    public static readonly GraphicsLever Distance = new("distance", "View distance", ["Near", "Medium", "Far"], [0f, 5f, 9f], 2,
        "How far off things are still drawn: 120 m, 300 m, or as far as the place allows. Nearer means fewer draw calls.", [0, 1, 2, 2]);
    public static readonly GraphicsLever Smoothing = new("smoothing", "Antialiasing", ["Off", "FXAA", "MSAA 2x", "MSAA 4x"], [0f, 3f, 6f, 10f], 0,
        "Smooths jagged edges. FXAA is cheap and a little soft; MSAA is sharp and dearer.");
    public static readonly GraphicsLever Limit = new("limit", "Frame limit", ["Off", "30", "60", "90", "120", "144"], [0f, 0f, 0f, 0f, 0f, 0f], 0,
        "The most frames drawn in a second. A limit keeps a laptop cool and quiet.");
    public static readonly GraphicsLever Sync = new("sync", "V-Sync", Switch, [0f, 0f], 1,
        "Waits for the screen before showing a frame, so that no frame is torn.");

    public static readonly GraphicsLever[] All = [Scale, Shadows, Lamps, Shading, Reflections, Beams, Glow, Distance, Smoothing, Limit, Sync];

    public static float Brightness { get; private set; } = 1f;     // 0.5 to 2: so that dark never means unreadable on a dim screen
    public static bool Fullscreen { get; private set; }
    public static event Action Changed;

    public static float TotalCost => All.Sum(l => l.CostNow);
    // The preset all its levers agree with, or Custom
    public static int Preset
    {
        get { for (int p = 0; p < Custom; p++) if (All.All(l => l.Presets == null || l.Presets[p] == l.Now)) return p; return Custom; }
        set { if (value is < 0 or >= Custom) return; foreach (var lever in All) if (lever.Presets != null) lever.Now = lever.Presets[value]; Changed?.Invoke(); }
    }

    public static void Set(GraphicsLever lever, int option)
    {
        option = Mathf.Clamp(option, 0, lever.Options.Length - 1);
        if (lever.Now == option) return;
        lever.Now = option;
        Changed?.Invoke();
    }

    public static void SetBrightness(float share)
    {
        share = Mathf.Clamp(share, 0.5f, 2f);
        if (Mathf.IsEqualApprox(share, Brightness)) return;
        Brightness = share;
        Changed?.Invoke();
    }

    public static void SetFullscreen(bool on)
    {
        if (Fullscreen == on) return;
        Fullscreen = on;
        Changed?.Invoke();
    }

    public static void Reset()
    {
        foreach (var lever in All) lever.Now = lever.Usual;
        (Brightness, Fullscreen) = (1f, false);
        Changed?.Invoke();
    }

    // --- what the choices mean

    public static bool Dynamic => Scale.Now == 0;
    public static float FixedScale => Scale.Now switch { 1 => 0.5f, 2 => 0.67f, 3 => 0.75f, 4 => 0.85f, _ => 1f };
    public static int ShadowSize => Shadows.Now switch { 1 => 1024, 2 => 2048, 4 => 8192, _ => 4096 };
    public static RenderingServer.ShadowQuality ShadowFilter => Shadows.Now switch
    {
        1 => RenderingServer.ShadowQuality.Hard, 4 => RenderingServer.ShadowQuality.SoftHigh, _ => RenderingServer.ShadowQuality.SoftLow,
    };
    public static float Far => Distance.Now switch { 0 => 120f, 1 => 300f, _ => float.MaxValue };
    public static float Within(float far) => Mathf.Min(far, Far);       // for a place that sets its camera's reach every frame
    public static int FrameLimit => Limit.Now == 0 ? 0 : int.Parse(Limit.Options[Limit.Now]);
}

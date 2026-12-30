using System;
using Godot;

// A visual novel screen to use anywhere: a set in a viewport of its own with somebody standing on the left, a stitched dialogue box with a
// name on it at the bottom, and up to three cards to pick from on the right. Open it, Say something, add Cards.
public partial class VisualNovel : CanvasLayer
{
    public static float TextScale => Chapter1Rules.TextScale;
    private Control _root;

    public static readonly Color Cream = new(0.98f, 0.94f, 0.86f);
    public static readonly Color Ink = new(0.23f, 0.16f, 0.10f);
    private static readonly Color VnGreen = new(0.55f, 0.85f, 0.45f);

    // Cream panel with a dashed "stitched" inner border, like the ref dialogue box.
    private sealed partial class DashedPanel : Panel
    {
        public override void _Draw()
        {
            float inset = 7f, r = 12f;
            var rect = new Rect2(inset, inset, Size.X - inset * 2, Size.Y - inset * 2);
            var pts = new System.Collections.Generic.List<Vector2>();
            foreach (var (cx, cy, a0) in new[] { (rect.End.X - r, rect.Position.Y + r, -90f), (rect.End.X - r, rect.End.Y - r, 0f),
                                                 (rect.Position.X + r, rect.End.Y - r, 90f), (rect.Position.X + r, rect.Position.Y + r, 180f) })
                for (int i = 0; i <= 8; i++)
                {
                    float a = Mathf.DegToRad(a0 + i * 90f / 8f);
                    pts.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
                }
            var col = new Color(0.45f, 0.32f, 0.20f, 0.85f);
            float dash = 7f, gap = 5f, carry = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % pts.Count];
                float len = a.DistanceTo(b), t = -carry;
                while (t < len)
                {
                    float t0 = Mathf.Max(t, 0f), t1 = Mathf.Min(t + dash, len);
                    if (t1 > t0) DrawLine(a.Lerp(b, t0 / len), a.Lerp(b, t1 / len), col, 1.6f);
                    t += dash + gap;
                }
                carry = t - len;
            }
        }
    }

    private static void Place(Control c, float l, float t, float r, float b)
    {
        c.AnchorLeft = l; c.AnchorTop = t; c.AnchorRight = r; c.AnchorBottom = b;
        c.OffsetLeft = c.OffsetTop = c.OffsetRight = c.OffsetBottom = 0f;
    }

    private static StyleBoxFlat Flat(Color bg, Color border, int width = 2, int radius = 12) => new()
    {
        BgColor = bg, BorderColor = border, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        BorderWidthLeft = width, BorderWidthTop = width, BorderWidthRight = width, BorderWidthBottom = width,
        ShadowColor = new Color(0f, 0f, 0f, 0.35f), ShadowSize = 6, ShadowOffset = new Vector2(0, 3),
    };

    private static Label VnLabel(string text, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label { Text = text, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static void VnBox(Node3D parent, Vector3 at, Vector3 size, Color color)
    {
        parent.AddChild(new MeshInstance3D { Position = at, Mesh = new BoxMesh { Size = size, Material = Paint(color) } });
    }

    private static void VnProp(Node3D parent, string file, Vector3 at, float yaw = 0f, float scale = 1f)
    {
        var packed = GD.Load<PackedScene>("res://demo/chapter1/props/" + file);
        if (packed == null) return;
        var node = packed.Instantiate<Node3D>();
        node.Position = at; node.Rotation = new Vector3(0f, yaw, 0f); node.Scale = Vector3.One * scale;
        parent.AddChild(node);
    }

    // Tavern stage in its own 3D viewport: painted-warm set + bandit GLB standing left.
    public static VisualNovel Open(Node host, string name)
    {
        var layer = new VisualNovel { Name = name, Layer = 30 };
        host.AddChild(layer);
        var root = layer._root = new Control { Name = name + "Center" };
        Place(root, 0f, 0f, 1f, 1f);
        var view = new SubViewport
        {
            OwnWorld3D = true, Size = new Vector2I(1280, 720),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
        };
        var stage = new Node3D();
        view.AddChild(stage);
        stage.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.16f, 0.10f, 0.07f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(1f, 0.85f, 0.70f), AmbientLightEnergy = 0.85f,
            },
        });
        stage.AddChild(new Camera3D { Position = new Vector3(0, 1.55f, 6.2f), Fov = 48f, Current = true });
        stage.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35f, -25f, 0f), LightEnergy = 0.9f, LightColor = new Color(1f, 0.88f, 0.75f) });
        stage.AddChild(new OmniLight3D { Position = new Vector3(1.4f, 1.2f, -1.2f), LightColor = new Color(1f, 0.55f, 0.25f), OmniRange = 7f, LightEnergy = 1.6f });
        VnBox(stage, new(0, 2.2f, -2.4f), new(16, 7, 0.4f), new(0.36f, 0.23f, 0.16f));       // back wall
        VnBox(stage, new(0, -0.55f, 0.5f), new(16, 0.2f, 7f), new(0.25f, 0.16f, 0.10f));     // floor
        foreach (float x in new[] { -4.6f, -0.4f, 3.8f })
            VnBox(stage, new(x, 2.4f, -2.1f), new(0.45f, 7f, 0.3f), new(0.20f, 0.12f, 0.08f)); // beams
        VnBox(stage, new(1.4f, 0.35f, -2.0f), new(1.7f, 1.9f, 0.5f), new(0.30f, 0.20f, 0.16f)); // fireplace
        VnBox(stage, new(1.4f, 0.05f, -1.72f), new(1.1f, 1.1f, 0.1f), new(0.95f, 0.45f, 0.12f)); // fire glow
        VnBox(stage, new(1.4f, 1.42f, -1.9f), new(2.0f, 0.22f, 0.7f), new(0.22f, 0.13f, 0.09f)); // mantel
        VnBox(stage, new(-3.9f, 2.9f, -2.15f), new(1.1f, 1.7f, 0.08f), new(0.55f, 0.14f, 0.12f)); // red banner
        foreach (var (x, z) in new[] { (-4.1f, -1.2f), (3.1f, -1.4f), (0.1f, -1.7f) })
            stage.AddChild(new MeshInstance3D { Position = new Vector3(x, 0.05f, z), Mesh = new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 1.1f, Material = Paint(new Color(0.38f, 0.25f, 0.14f)) } });
        foreach (float x in new[] { -2.8f, 0.6f, 3.2f })
        {
            VnBox(stage, new(x, 3.85f, -1.4f), new(0.04f, 1.3f, 0.04f), new(0.15f, 0.10f, 0.07f));   // lamp cord
            stage.AddChild(new MeshInstance3D { Position = new Vector3(x, 3.15f, -1.4f), Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, Material = Paint(new Color(1f, 0.75f, 0.40f)) } });
        }
        for (int i = 0; i < 6; i++)   // wall planks
            VnBox(stage, new(0, -0.1f + i * 0.95f, -2.18f), new(16, 0.07f, 0.05f), new(0.27f, 0.17f, 0.11f));
        VnBox(stage, new(-0.1f, 2.75f, -2.15f), new(1.5f, 1.9f, 0.08f), new(0.20f, 0.12f, 0.08f));  // window frame
        VnBox(stage, new(-0.1f, 2.75f, -2.10f), new(1.3f, 1.7f, 0.06f), new(0.85f, 0.62f, 0.35f));  // window glow
        VnBox(stage, new(-0.1f, 2.75f, -2.06f), new(0.08f, 1.7f, 0.05f), new(0.20f, 0.12f, 0.08f));
        VnBox(stage, new(-0.1f, 2.75f, -2.06f), new(1.3f, 0.08f, 0.05f), new(0.20f, 0.12f, 0.08f));
        VnProp(stage, "floor2-bandit.glb", new Vector3(-2.2f, -0.62f, 0f), 0.25f, 1.4f);          // boss, left
        var container = new SubViewportContainer { Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(container, 0f, 0f, 1f, 1f);
        container.AddChild(view);
        root.AddChild(container);
        var dim = new ColorRect { Color = new Color(0.10f, 0.05f, 0.02f, 0.16f), MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(dim, 0f, 0f, 1f, 1f);
        root.AddChild(dim);
        // Animated WebM portrait (VP9 alpha; static PNG fallback if stream fails).
        var portrait = new VideoStreamPlayer { Name = "BanditPortrait", Loop = true, Expand = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(portrait, 0.02f, 0.04f, 0.42f, 0.80f);
        var stream = GD.Load<VideoStream>("res://demo/chapter1/portraits/bandit-smirk.webm");
        if (stream != null) { portrait.Stream = stream; root.AddChild(portrait); portrait.Play(); }
        else
        {
            // This Godot build has no WebM loader (verified 2026-12-26): animated
            // alpha-PNG idle frames (same breathing loop as the .webm) are the fallback.
            var anim = new AnimatedTexture { Frames = 8, SpeedScale = 0.45f };
            for (int i = 0; i < 8; i++) { anim.SetFrameTexture(i, GD.Load<Texture2D>($"res://demo/chapter1/portraits/bandit-idle-{i}.png")); anim.SetFrameDuration(i, 0.4f); }
            var still = new TextureRect { Name = "BanditPortrait", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore, Texture = anim };
            Place(still, 0.02f, 0.04f, 0.42f, 0.80f);
            root.AddChild(still);
        }
        layer.AddChild(root);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        return layer;
    }

    // Cream stitched dialogue box + green nameplate tab, bottom of screen.
    public void Say(string speaker, string text)
    {
        var back = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        back.AddThemeStyleboxOverride("panel", Flat(VnGreen, VnGreen, 0, 16));
        Place(back, 0.058f, 0.818f, 0.942f, 0.992f);
        _root.AddChild(back);
        var box = new DashedPanel { Name = "DialogueBox", MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", Flat(Cream, new Color(0.40f, 0.28f, 0.18f), 2, 14));
        Place(box, 0.065f, 0.792f, 0.935f, 0.985f);
        _root.AddChild(box);
        var plate = new Panel { Name = "Nameplate", MouseFilter = Control.MouseFilterEnum.Ignore };
        plate.AddThemeStyleboxOverride("panel", Flat(VnGreen, new Color(0.35f, 0.65f, 0.30f), 2, 12));
        Place(plate, 0.150f, 0.762f, 0.385f, 0.826f);
        _root.AddChild(plate);
        var plateLabel = VnLabel(speaker, 19, new Color(0.16f, 0.35f, 0.14f), HorizontalAlignment.Center);
        Place(plateLabel, 0f, 0f, 1f, 1f);
        plate.AddChild(plateLabel);
        var rich = new RichTextLabel
        {
            BbcodeEnabled = true, Text = text, ScrollActive = false, FitContent = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        rich.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
        rich.AddThemeFontSizeOverride("normal_font_size", (int)(18 * TextScale));
        rich.AddThemeFontSizeOverride("bold_font_size", 18);
        rich.AddThemeFontSizeOverride("italics_font_size", 18);
        rich.AddThemeColorOverride("default_color", Ink);
        Place(rich, 0.035f, 0.16f, 0.965f, 0.96f);
        box.AddChild(rich);
    }

    // One option: the props it is about in a small viewport over a warm backdrop, a word on the left, its label on the right.
    // The lit one stands out, a locked one can't be picked.
    public Button Card(string name, string label, string word, string[] props, float top, Action picked, bool lit = false, bool locked = false)
    {
        var card = new Button { Name = name, Disabled = locked, Text = "" };
        card.Pressed += () => { Close(); picked?.Invoke(); };
        Place(card, 0.535f, top, 0.865f, top + 0.190f);
        var border = lit ? new Color(0.85f, 0.60f, 0.10f) : new Color(0.40f, 0.28f, 0.18f);
        card.AddThemeStyleboxOverride("normal", Flat(Cream, border, lit ? 4 : 2, 10));
        card.AddThemeStyleboxOverride("hover", Flat(new Color(1f, 0.97f, 0.90f), border, 4, 10));
        card.AddThemeStyleboxOverride("pressed", Flat(new Color(0.94f, 0.88f, 0.76f), border, 4, 10));
        card.AddThemeStyleboxOverride("disabled", Flat(new Color(0.82f, 0.80f, 0.76f), new Color(0.45f, 0.42f, 0.38f), 2, 10));
        card.AddThemeStyleboxOverride("focus", Flat(new Color(0, 0, 0, 0), new Color(0.85f, 0.60f, 0.10f), 3, 10));
        var backdrop = new ColorRect { Color = new Color(0.42f, 0.28f, 0.18f), MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(backdrop, 0.015f, 0.05f, 0.985f, 0.68f);
        card.AddChild(backdrop);
        var view = new SubViewport { OwnWorld3D = true, TransparentBg = true, Size = new Vector2I(420, 150), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var stage = new Node3D();
        view.AddChild(stage);
        stage.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(1f, 0.9f, 0.8f), AmbientLightEnergy = 1.1f } });
        stage.AddChild(new Camera3D { Position = new Vector3(0, 0.95f, 2.7f), RotationDegrees = new Vector3(-12f, 0f, 0f), Fov = 40f, Current = true });
        stage.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30f, -30f, 0f), LightEnergy = 1.1f });
        float spread = props.Length == 1 ? 0f : props.Length == 2 ? 0.78f : 1.05f;
        for (int i = 0; i < props.Length; i++)
        {
            float x = props.Length == 1 ? 0f : -spread + i * (2f * spread / (props.Length - 1));
            string file = props[i];
            VnProp(stage, file, new Vector3(x, file.Contains("rope") ? -0.05f : file.Contains("torch") ? -0.58f : -0.38f, 0f), 0.4f, props.Length == 3 ? 1.55f : 1.8f);
        }
        var container = new SubViewportContainer { Stretch = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(container, 0.015f, 0.05f, 0.985f, 0.68f);
        container.AddChild(view);
        card.AddChild(container);
        var status = VnLabel(word, 14, locked ? new Color(0.45f, 0.42f, 0.38f) : lit ? new Color(0.20f, 0.50f, 0.18f) : new Color(0.45f, 0.35f, 0.25f));
        Place(status, 0.04f, 0.70f, 0.32f, 0.97f);
        card.AddChild(status);
        var text = VnLabel(label, 17, locked ? new Color(0.45f, 0.42f, 0.38f) : Ink, HorizontalAlignment.Right);
        Place(text, 0.37f, 0.68f, 0.96f, 0.98f);
        card.AddChild(text);
        if (locked) card.Modulate = new Color(0.78f, 0.78f, 0.78f);
        _root.AddChild(card);
        return card;
    }

    // Gone this frame, so two never stack
    public void Close()
    {
        GetParent().RemoveChild(this);
        QueueFree();
    }

    private static Material Paint(Color c) => BuildingModule.DeltaTextures.Paint(c);
}

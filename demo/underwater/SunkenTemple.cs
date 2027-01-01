using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;
using SceneTuning;
using Swimming;

// The sunken temple, a test area for swimming: a pool to learn in, a flooded tunnel with one pocket of air, a hall where mermaids live,
// a run with a current and a shark, and a shaft up and out. All of it placed by hand. Not part of the campaign.
// In its own space +Z leads on, the water stands at 0 and the player comes in at Start.
public partial class SunkenTemple : Node3D
{
    public static readonly Vector3 Site = new(-1200f, 0f, 0f);
    public static readonly Vector3 Start = new(0f, 0.6f, -10f), HallDoor = new(0f, -5.4f, 38f), RunDoor = new(0f, -10f, 64.5f), Out = new(0f, 0.6f, 119f);
    public const float PocketAt = -3.2f, RunFrom = 66f, RunTo = 106f, Current = 1.2f, Lift = 0.8f;
    private const float Tile = 2.3f, Course = 1.15f, Thick = 1f;

    public static SunkenTemple Now { get; private set; }

    public DemoPlayer Player { get; init; }
    public Mermaid Guide { get; private set; }
    public List<Mermaid> Others { get; } = new();
    public List<FishSchool> Fish { get; } = new();
    public Shark Shark { get; private set; }
    public bool Done { get; private set; }
    public string Line { get; private set; } = "";          // what the guide last called out

    // Where there is water. The pocket comes first: its air is under the tunnel's water
    private static readonly WaterBox[] Boxes =
    [
        new(Box(-2.5f, 2.5f, -8f, 0f, 20f, 26f), PocketAt),
        new(Box(-8f, 8f, -9f, 1f, -7f, 10f), 0f),
        new(Box(-3f, 3f, -9f, 0f, 10f, 37f), 0f),
        new(Box(-15f, 15f, -14f, 1f, 36f, 66f), 0f),
        new(Box(-5f, 11f, -14f, 0f, RunFrom, RunTo), 0f, new(0f, 0f, Current)),
        new(Box(-5f, 5f, -14f, 1f, RunTo, 115f), 0f, new(0f, Lift, 0f)),
    ];
    private static Aabb Box(float x0, float x1, float y0, float y1, float z0, float z1) => new(new(x0, y0, z0), new(x1 - x0, y1 - y0, z1 - z0));

    private Godot.Environment _air;
    private Camera3D _camera;
    private DirectionalLight3D _sun;
    private Label _text;
    private float _said;
    private int _reached;

    public static SunkenTemple Open(DemoPlayer player)
    {
        player.LeaveYard();
        player.Story = true;
        var temple = new SunkenTemple { Name = "SunkenTemple", Player = player, Position = Site };
        player.GetParent().AddChild(temple);
        return temple;
    }

    public override void _Ready()
    {
        Now = this;
        Waters.Add(Water);
        WaterWatch.Ensure(this);
        Entry();
        Tunnel();
        Hall();
        Run();
        Shaft();
        SceneTuner.Occlude(this);
        Life();
        Player.HumanOnly = true;
        Player.Dress();
        _sun = GetParent().GetNodeOrNull<DirectionalLight3D>("Sun");
        if (_sun != null) _sun.Visible = false;
        var layer = new CanvasLayer { Layer = 25 };
        AddChild(layer);
        layer.AddChild(_text = new Label { HorizontalAlignment = HorizontalAlignment.Center, AnchorLeft = 0.2f, AnchorRight = 0.8f, AnchorTop = 0.79f, AnchorBottom = 0.79f, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _text.AddThemeFontSizeOverride("font_size", 24);
        _text.AddThemeConstantOverride("outline_size", 8);
        _text.AddThemeColorOverride("font_outline_color", Colors.Black);
        Begin();
    }

    public const string Title = "Temple of Olivian Gouarhendt";     // what players read; the code and its tests go on calling it the sunken temple

    private void Begin()
    {
        (Done, _reached) = (false, 0);
        AddChild(new AreaSound.SoundArea { Name = "TempleSound", Position = new(0f, 0f, 50f), Size = new(80f, 40f, 180f), Below = 40f, Sounds = () => SoundPlaces.Flooded });
        Player.GoTo(Site + Start, Mathf.Pi, Player.Motor.Row.Rating);
        Player.Task = Title + ": talk to the mermaid in the pool, then follow her down. In deep water you swim where you look; {jump} goes up, {slide} down, {sprint} kicks hard, " + (Player.UsingPad ? "{roll}" : "{dash}") + " darts aside.";
        Guide.Begin();
    }

    private WaterSample? Water(Vector3 point)
    {
        point -= Site;
        foreach (var box in Boxes) if (box.Room.HasPoint(point)) return box.At(point);
        return null;
    }

    public override void _Process(double delta)
    {
        // The air of the place hangs on the camera, as the caves' does
        var camera = GetViewport().GetCamera3D();
        if (camera != _camera)
        {
            if (IsInstanceValid(_camera) && _camera.Environment == _air) _camera.Environment = null;
            _camera = camera;
            if (camera != null && camera.Environment == null) camera.Environment = _air ??= Air();
        }
        if (_said > 0f && (_said -= (float)delta) <= 0f) _text.Text = "";
    }

    public override void _PhysicsProcess(double delta)
    {
        Vector3 at = Player.GlobalPosition - Site;
        void Reach(int step, float z, Vector3 spot) { if (_reached < step && at.Z > z) { _reached = step; Player.Checkpoint(Site + spot, Mathf.Pi); } }
        Reach(1, 37f, HallDoor);
        Reach(2, RunFrom - 0.5f, RunDoor);
        if (!Done && at is { Z: > 114.5f, Y: > 0.3f } && Player.IsOnFloor())
        {
            Done = true;
            Player.Checkpoint(Site + Out, Mathf.Pi);
            Player.Task = "You are out of the " + Title + ". The stone by the wall takes you back to the start.";
            Say("Guide", "You swim well, for someone with legs. Come back when you miss the quiet.");
        }
    }

    public void Say(string who, string line)
    {
        Line = line;
        _text.Text = $"{who}: {line}";
        _said = 2f + line.Length * 0.055f;
    }

    public override void _ExitTree()
    {
        if (Now == this) Now = null;
        Waters.Remove(Water);
        if (IsInstanceValid(Player) && Player.IsInsideTree()) { Player.HumanOnly = false; Player.Dress(); }
        if (IsInstanceValid(Player) && Player.Task.StartsWith(Title)) Player.Task = "";
        if (IsInstanceValid(_camera) && _camera.Environment == _air) _camera.Environment = null;
        if (IsInstanceValid(_sun)) _sun.Visible = true;
    }

    private static Godot.Environment Air() => new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new(0.01f, 0.03f, 0.035f),
        AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new(0.46f, 0.68f, 0.72f), AmbientLightEnergy = 0.8f,
        ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
        TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapExposure = 1.2f, TonemapWhite = 6f,
        GlowEnabled = true, GlowIntensity = 0.5f, GlowBloom = 0.04f,
        SsaoEnabled = true, SsaoRadius = 1.6f, SsaoIntensity = 2f,
        VolumetricFogEnabled = true, VolumetricFogDensity = 0.012f, VolumetricFogAlbedo = new(0.4f, 0.66f, 0.66f), VolumetricFogAnisotropy = 0.4f, VolumetricFogLength = 60f, VolumetricFogAmbientInject = 0.08f,
    };

    // ---------- walls ----------
    private CaveKit Part(string name, ulong seed)
    {
        var node = new Node3D { Name = name };
        AddChild(node);
        return new CaveKit(node, 0f, seed);
    }

    private enum Side { Left, Right, Floor, Roof, Near, Far }

    // The six sides of a room, inside measure. A hole leaves out a rectangle of one side: across from-to, then up from-to (floor and roof: along Z)
    private static void Room(CaveKit kit, Vector3 low, Vector3 high, params (Side Side, float A0, float A1, float B0, float B1)[] holes)
    {
        foreach (var side in Enum.GetValues<Side>())
        {
            var (a, b, n) = side switch { Side.Left or Side.Right => (2, 1, 0), Side.Near or Side.Far => (0, 1, 2), _ => (0, 2, 1) };
            bool upper = side is Side.Right or Side.Roof or Side.Far;
            var parts = new List<Rect2> { new(low[a], low[b], high[a] - low[a], high[b] - low[b]) };
            foreach (var hole in holes)
            {
                if (hole.Side != side) continue;
                var left = new List<Rect2>();
                foreach (var p in parts)
                {
                    float x0 = Mathf.Clamp(hole.A0, p.Position.X, p.End.X), x1 = Mathf.Clamp(hole.A1, p.Position.X, p.End.X), y0 = Mathf.Clamp(hole.B0, p.Position.Y, p.End.Y), y1 = Mathf.Clamp(hole.B1, p.Position.Y, p.End.Y);
                    if (x1 <= x0 || y1 <= y0) { left.Add(p); continue; }
                    left.Add(new(p.Position, new(x0 - p.Position.X, p.Size.Y)));
                    left.Add(new(x1, p.Position.Y, p.End.X - x1, p.Size.Y));
                    left.Add(new(x0, p.Position.Y, x1 - x0, y0 - p.Position.Y));
                    left.Add(new(x0, y1, x1 - x0, p.End.Y - y1));
                }
                parts = left;
            }
            foreach (var p in parts)
            {
                if (p.Size.X < 0.05f || p.Size.Y < 0.05f) continue;
                float plane = upper ? high[n] + Thick * 0.5f : low[n] - Thick * 0.5f;
                Vector3 Put(float x, float y, float z) { var v = new Vector3(); (v[a], v[b], v[n]) = (x, y, z); return v; }
                kit.Solid(Put(p.GetCenter().X, p.GetCenter().Y, plane), Put(p.Size.X, p.Size.Y, Thick));
                // Stone behind the joints, and round the corners of the room
                float x0 = p.Position.X - (p.Position.X <= low[a] ? 0.6f : 0f), x1 = p.End.X + (p.End.X >= high[a] ? 0.6f : 0f), y0 = p.Position.Y - (p.Position.Y <= low[b] ? 0.6f : 0f), y1 = p.End.Y + (p.End.Y >= high[b] ? 0.6f : 0f);
                kit.Block(Put((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, plane + (upper ? 0.16f : -0.16f)), Put(x1 - x0, y1 - y0, Thick), moss: 0.9f, wear: 0f, shade: 0.45f);
                bool flat = side is Side.Floor or Side.Roof;
                int across = Mathf.Max(1, Mathf.RoundToInt(p.Size.X / Tile)), rows = Mathf.Max(1, Mathf.RoundToInt(p.Size.Y / (flat ? Tile : Course)));
                float w = p.Size.X / across, h = p.Size.Y / rows;
                for (int k = 0; k < rows; k++)
                {
                    // Courses are laid half a stone over
                    bool half = k % 2 == 1 && across > 1 && !flat;
                    for (int i = 0; i < across + (half ? 1 : 0); i++)
                    {
                        float from = half ? Mathf.Max((i - 0.5f) * w, 0f) : i * w, to = half ? Mathf.Min((i + 0.5f) * w, p.Size.X) : (i + 1) * w;
                        float back = kit.Rand(0f, side == Side.Floor ? 0.04f : 0.12f) * (upper ? 1f : -1f);
                        kit.Block(Put(p.Position.X + (from + to) * 0.5f, p.Position.Y + (k + 0.5f) * h, plane + back), Put((to - from) * 0.985f, h * 0.975f, Thick), moss: flat ? 0.55f : 0.7f, wear: 0.03f);
                    }
                }
            }
        }
    }

    // A frame of bigger stones round a doorway in a wall across the way, standing out on both sides
    private static void Frame(CaveKit kit, float x, float y0, float y1, float z, float half)
    {
        foreach (int s in new[] { -1, 1 })
            for (float y = y0; y < y1 - 0.1f; y += 0.9f) kit.Block(new(x + s * (half + 0.3f), y + 0.45f, z), new(0.7f, 0.88f, Thick + 0.5f), moss: 0.8f, wear: 0.05f);
        kit.Block(new(x, y1 + 0.35f, z), new(half * 2f + 1.9f, 0.75f, Thick + 0.7f), moss: 0.9f, wear: 0.06f);
    }

    // Weed, in clumps
    private void Kelp(CaveKit kit, int seed, float high, params Vector3[] clumps)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.TriangleStrip);
        for (int i = 0; i <= 8; i++)
        {
            float t = i / 8f, w = 0.05f * Mathf.Sin(Mathf.Pi * Mathf.Min(t * 0.85f + 0.15f, 1f));
            foreach (int s in new[] { -1, 1 }) { st.SetNormal(Vector3.Back); st.SetUV(new(s * 0.5f + 0.5f, t)); st.AddVertex(new(s * w, t, 0f)); }
        }
        const int each = 14;
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = st.Commit(), InstanceCount = clumps.Length * each };
        for (int i = 0; i < multi.InstanceCount; i++)
        {
            float tall = high * kit.Rand(0.5f, 1.1f);
            var basis = new Basis(Vector3.Up, kit.Rand(0f, Mathf.Tau)).Scaled(new(2.6f, tall, 2.6f));
            multi.SetInstanceTransform(i, new(basis, clumps[i / each] + new Vector3(kit.Rand(-0.7f, 0.7f), 0f, kit.Rand(-0.7f, 0.7f))));
        }
        kit.Add(new MultiMeshInstance3D
        {
            Name = "Kelp" + seed, Multimesh = multi, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 1f,
            MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://demo/underwater/kelp.gdshader") },
        });
    }

    // Growths that light the dark parts
    private static void Lumen(CaveKit kit, Vector3 at, float energy = 1.6f, float range = 7f)
    {
        var glow = new Color(0.45f, 0.95f, 0.92f);
        for (int i = 0; i < 5; i++) kit.Lit(at + new Vector3(kit.Rand(-0.25f, 0.25f), kit.Rand(-0.2f, 0.2f), kit.Rand(-0.25f, 0.25f)), Vector3.One * kit.Rand(0.05f, 0.14f), glow, 2.2f, new(kit.Rand(0f, 3f), kit.Rand(0f, 3f), 0f));
        kit.Glow(at, glow, energy * 0.6f, range, 0.5f);
    }

    private void Bubbling(CaveKit kit, Vector3 at, int count = 16)
    {
        var bubbles = UnderwaterView.Bubbles(count, 4f, 0.045f, 0.15f);
        (bubbles.Position, bubbles.Emitting) = (at, true);
        kit.Add(bubbles);
    }

    private void Stand(CaveKit kit, Vector3 at, string prompt, Action act)
    {
        kit.Block(at + Vector3.Up * 0.5f, new(0.7f, 1f, 0.5f), moss: 0.5f, solid: true);
        kit.Add(new Interactable { Position = at, Prompt = () => prompt, Act = act, AnchorHeight = 1.4f });
    }

    // ---------- 1: the pool ----------
    private void Entry()
    {
        var kit = Part("Entry", 11);
        Room(kit, new(-7f, 0.5f, -15f), new(7f, 7f, -6f), (Side.Far, -7f, 7f, 0.5f, 7f), (Side.Near, -1.4f, 1.4f, 0.5f, 3.6f));
        Room(kit, new(-7f, -7.5f, -6f), new(7f, 7f, 10f), (Side.Near, -7f, 7f, 0.5f, 7f), (Side.Far, -1.75f, 1.75f, -6.5f, -3.4f), (Side.Roof, -2f, 2f, 0f, 4f));
        // The way one came in, fallen shut
        for (int i = 0; i < 7; i++) kit.Boulder(new(kit.Rand(-1.2f, 1.2f), kit.Rand(0.7f, 3f), kit.Rand(-16.2f, -15.4f)), kit.Rand(1.2f, 2f));
        kit.Solid(new(0f, 2f, -15.8f), new(3f, 3.4f, 0.6f));
        Frame(kit, 0f, -6.5f, -3.4f, 10f, 1.75f);
        // Steps down into the water, and out of it
        for (int i = 0; i < 5; i++) kit.Block(new(-5.2f, 0.1f - i * 0.4f - 0.5f, -5.6f + i * 0.7f), new(3.4f, 1.2f, 0.9f), moss: 0.7f, solid: true);
        kit.Pillar(new(5f, -7.5f, 1f), 1f, 14.5f);
        kit.Pillar(new(-5f, -7.5f, 6f), 1f, 14.5f);
        kit.Pillar(new(5f, -7.5f, 6f), 1f, 4.6f);
        kit.Block(new(2.4f, -7f, 4.4f), new(1f, 1f, 4.4f), moss: 0.8f, turn: new(0.04f, 0.9f, 0f), solid: true);
        for (int i = 0; i < 6; i++) kit.Boulder(new(kit.Rand(-6f, 6f), -7.4f, kit.Rand(-4f, 3f)), kit.Rand(0.5f, 1.1f));
        kit.Pool(new(0f, 0f, 2f), new(14f, 16f));
        kit.Lit(new(0f, 13f, 2f), new(8f, 0.1f, 8f), new(0.75f, 0.95f, 1f), 1.6f);
        kit.Shaft(new(1.6f, 12.5f, 1f), new(-0.8f, -7.5f, 3.4f), 17f, new(0.8f, 0.96f, 0.95f), 10f, 2.4f);
        kit.Glow(new(-3f, 3.4f, -10f), new(1f, 0.72f, 0.42f), 2.2f, 10f, 0.4f);
        kit.Lit(new(-3f, 3.4f, -14.8f), new(0.3f, 0.5f, 0.2f), new(1f, 0.7f, 0.35f), 3f);
        Lumen(kit, new(-2.6f, -4.2f, 9.6f));
        Lumen(kit, new(2.7f, -5.6f, 9.6f));
        Kelp(kit, 1, 3.2f, new(-5.8f, -7.5f, 2f), new(5.8f, -7.5f, 4f), new(-3.5f, -7.5f, 8.8f), new(3.8f, -7.5f, 8.6f), new(-6f, -7.5f, 8f));
        Bubbling(kit, new(3.6f, -7.4f, 2.4f));
        kit.Add(Caustics.Over(Box(-7f, 7f, -8f, 0f, -6f, 10f), 0f, 0.9f));
        kit.Drift(new(0f, -3.5f, 2f), new(6f, 3f, 7f), 60, 9f, 0.035f, new(0.7f, 0.95f, 0.9f, 0.35f), 0.08f);
        kit.Finish();
    }

    // ---------- 2: the tunnel ----------
    private void Tunnel()
    {
        var kit = Part("Tunnel", 22);
        Room(kit, new(-1.75f, -6.5f, 11f), new(1.75f, -3.4f, 20f), (Side.Near, -9f, 9f, -9f, 9f), (Side.Far, -9f, 9f, -9f, 9f));
        Room(kit, new(-1.75f, -6.5f, 20f), new(1.75f, -0.8f, 26f), (Side.Near, -9f, 9f, -9f, -3.4f), (Side.Far, -9f, 9f, -9f, -3.4f));
        Room(kit, new(-1.75f, -6.5f, 26f), new(1.75f, -3.4f, 35f), (Side.Near, -9f, 9f, -9f, 9f), (Side.Far, -9f, 9f, -9f, 9f));
        kit.Block(new(-0.9f, -6.1f, 15.5f), new(1.3f, 0.8f, 0.9f), moss: 0.8f, turn: new(0.2f, 0.5f, 0.1f), solid: true);
        kit.Boulder(new(1.3f, -6.3f, 30f), 1f);
        kit.Pool(new(0f, PocketAt, 23f), new(3.5f, 6f));
        Lumen(kit, new(-1.6f, -4.4f, 14f), 1.1f, 6f);
        Lumen(kit, new(1.5f, -1.8f, 22f), 1.8f, 6f);
        Lumen(kit, new(-1.6f, -5.6f, 29f), 1.1f, 6f);
        Lumen(kit, new(1.6f, -4.2f, 33.6f), 1.1f, 6f);
        kit.Hang(new(0.6f, -0.9f, 21.4f), 1.6f, 0.05f, kit.Wood);
        kit.Hang(new(-0.8f, -0.9f, 24f), 2f, 0.06f, kit.Wood);
        Bubbling(kit, new(0f, -6.4f, 21f), 10);
        Bubbling(kit, new(-0.4f, -6.4f, 25f), 10);
        kit.Drift(new(0f, -5f, 23f), new(1.6f, 1.4f, 11f), 40, 9f, 0.03f, new(0.6f, 0.95f, 0.85f, 0.35f), 0.05f);
        kit.Finish();
    }

    // ---------- 3: the hall ----------
    private void Hall()
    {
        var kit = Part("Hall", 33);
        Room(kit, new(-14f, -12f, 36f), new(14f, 5f, 65f), (Side.Near, -1.75f, 1.75f, -6.5f, -3.4f), (Side.Far, -3f, 3f, -11.5f, -7.3f), (Side.Roof, -3.5f, 3.5f, 45f, 52f));
        Frame(kit, 0f, -6.5f, -3.4f, 35.5f, 1.75f);
        Frame(kit, 0f, -11.5f, -7.3f, 65.5f, 3f);
        foreach (int s in new[] { -1, 1 })
            for (int i = 0; i < 4; i++)
            {
                bool broken = (s, i) is (1, 1) or (-1, 3);
                kit.Pillar(new(s * 8f, -12f, 40.5f + i * 6.5f), 1.5f, broken ? 5.5f + i : 17f);
            }
        // What fell off them
        kit.Block(new(5f, -11.2f, 45f), new(1.4f, 1.4f, 5f), moss: 0.8f, turn: new(0.05f, 0.7f, 0.2f), solid: true);
        kit.Block(new(10.6f, -11.3f, 50f), new(1.3f, 1.3f, 3f), moss: 0.8f, turn: new(0f, -0.4f, 0.3f), solid: true);
        kit.Block(new(-4.6f, -11.3f, 60.5f), new(1.4f, 1.4f, 4f), moss: 0.9f, turn: new(0f, 1.1f, 0.1f), solid: true);
        // The shrine, under the light
        kit.Block(new(0f, -11.7f, 49f), new(8f, 0.6f, 8f), moss: 0.35f, solid: true);
        kit.Block(new(0f, -11.2f, 49f), new(5.4f, 0.5f, 5.4f), moss: 0.3f, solid: true);
        kit.Block(new(0f, -10.1f, 49f), new(1.6f, 1.8f, 1.6f), moss: 0.25f, solid: true);
        kit.Carving("marble_bust_01.glb", new(0f, -9.2f, 49f), new(0f, Mathf.Pi, 0f), 4.6f, solid: true);
        foreach (int s in new[] { -1, 1 }) kit.Carving("lion_head.glb", new(s * 5.4f, -5.4f, 64.7f), new(0f, Mathf.Pi, 0f), 6f);
        for (int i = 0; i < 10; i++) kit.Boulder(new(kit.Rand(9.5f, 13f) * (i % 2 == 0 ? 1f : -1f), -11.8f, kit.Rand(38f, 63f)), kit.Rand(0.7f, 1.9f));
        kit.Pool(new(0f, 0f, 50.5f), new(28f, 29f));
        kit.Lit(new(0f, 13f, 48.5f), new(12f, 0.1f, 12f), new(0.75f, 0.95f, 1f), 1.6f);
        kit.Shaft(new(0.8f, 12f, 46.8f), new(0f, -11f, 49.4f), 17f, new(0.82f, 0.98f, 0.95f), 15f, 2.4f);
        kit.Shaft(new(-1.5f, 4.6f, 51f), new(-9f, -12f, 56f), 13f, new(0.55f, 0.9f, 0.9f), 10f, 2.4f, false);
        kit.Shaft(new(2f, 4.6f, 47f), new(10f, -12f, 42f), 13f, new(0.55f, 0.9f, 0.9f), 10f, 2.4f, false);
        foreach (int s in new[] { -1, 1 }) { Lumen(kit, new(s * 13.6f, -8f, 43f), 1.6f, 9f); Lumen(kit, new(s * 13.6f, -6f, 58f), 1.6f, 9f); Lumen(kit, new(s * 3.9f, -9.4f, 64.6f), 1.2f, 6f); }
        Kelp(kit, 3, 5.5f, new(-12.5f, -12f, 40f), new(-12f, -12f, 46f), new(12.4f, -12f, 39f), new(12.5f, -12f, 55f), new(-12.6f, -12f, 62f), new(11f, -12f, 62.5f), new(-9.6f, -12f, 52f), new(6.4f, -12f, 57f), new(-6f, -12f, 38f));
        for (int i = 0; i < 26; i++) kit.Fern(new(kit.Rand(-13f, 13f), -12f, kit.Rand(37f, 64f)), 1.8f);
        Bubbling(kit, new(-5.4f, -11.9f, 44f));
        Bubbling(kit, new(7f, -11.9f, 61f));
        kit.Add(Caustics.Over(Box(-14f, 14f, -12.4f, 0f, 36f, 65f), 0f, 1.1f));
        kit.Drift(new(0f, -6f, 50f), new(13f, 5.5f, 14f), 160, 10f, 0.04f, new(0.7f, 0.95f, 0.9f, 0.35f), 0.08f);
        kit.Finish();
    }

    // ---------- 4: the run ----------
    private void Run()
    {
        var kit = Part("Run", 44);
        Room(kit, new(-4f, -12f, 66f), new(4f, -6.8f, 106f), (Side.Near, -4f, 4f, -12f, -6.8f), (Side.Far, -4f, 4f, -12f, -6.8f), (Side.Right, 70f, 76f, -12f, -8f));
        Room(kit, new(5f, -12f, 69f), new(10f, -8f, 77f), (Side.Left, 69f, 77f, -12f, -8f));          // where the shark sleeps
        foreach (var (x, z) in new[] { (-2f, 80f), (2f, 86.5f), (-1.6f, 93f), (2.2f, 99.5f) }) kit.Pillar(new(x, -12f, z), 1.1f, 5.2f);
        kit.Block(new(1.6f, -11.5f, 82f), new(1f, 1f, 3f), moss: 0.7f, turn: new(0f, 0.5f, 0.1f), solid: true);
        kit.Block(new(-2.2f, -11.4f, 97f), new(1.2f, 1.2f, 2.6f), moss: 0.7f, turn: new(0.1f, -0.4f, 0f), solid: true);
        for (int i = 0; i < 8; i++) Lumen(kit, new((i % 2 == 0 ? -1f : 1f) * 3.8f, kit.Rand(-10.5f, -7.8f), 68f + i * 5f), 1.5f, 8f);
        for (int i = 0; i < 5; i++) kit.Lit(new(kit.Rand(6f, 9f), -11.9f, kit.Rand(70f, 76f)), new(0.5f, 0.07f, 0.09f), new(0.8f, 0.78f, 0.68f), 0.1f, new(0f, kit.Rand(0f, 3f), 0f));      // bones
        Kelp(kit, 4, 2.2f, new(-3.4f, -12f, 73f), new(3.3f, -12f, 90f), new(-3.4f, -12f, 88f), new(3.4f, -12f, 103f));
        // Specks that show which way the water goes, and how fast
        var specks = new GpuParticles3D
        {
            Position = new(0f, -9.4f, 66f), Amount = 180, Lifetime = 36f, Preprocess = 36f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityAabb = Box(-5f, 5f, -4f, 4f, -2f, 52f),
            DrawPass1 = new BoxMesh { Size = new(0.008f, 0.008f, 0.16f), Material = new StandardMaterial3D { AlbedoColor = new(0.55f, 0.85f, 0.8f, 0.3f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } },
            ProcessMaterial = new ParticleProcessMaterial { EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new(3.8f, 2.4f, 0.5f), Direction = Vector3.Back, Spread = 1.5f, InitialVelocityMin = Current * 0.9f, InitialVelocityMax = Current * 1.3f, Gravity = Vector3.Zero },
        };
        kit.Add(specks);
        kit.Finish();
    }

    // ---------- 5: the shaft ----------
    private void Shaft()
    {
        var kit = Part("Shaft", 55);
        Room(kit, new(-4f, -12f, 107f), new(4f, 8f, 114f), (Side.Near, -4f, 4f, -12f, -6.8f), (Side.Far, -4f, 4f, 0.5f, 8f), (Side.Roof, -1.6f, 1.6f, 109f, 112f));
        Room(kit, new(-4f, 0.5f, 114f), new(4f, 8f, 123f), (Side.Near, -4f, 4f, 0.5f, 8f), (Side.Far, -1.5f, 1.5f, 0.5f, 4f));
        kit.Solid(new(0f, 2.4f, 124.4f), new(3.4f, 4f, 0.4f));
        kit.Lit(new(0f, 2.4f, 124.2f), new(3f, 3.8f, 0.1f), new(0.9f, 0.97f, 1f), 2.2f);
        Frame(kit, 0f, 0.5f, 4f, 123.5f, 1.5f);
        kit.Pool(new(0f, 0f, 110.5f), new(8f, 7f));
        kit.Lit(new(0f, 13f, 110.5f), new(6f, 0.1f, 6f), new(0.8f, 0.96f, 1f), 1.6f);
        kit.Shaft(new(0.4f, 12f, 109.8f), new(0f, -12f, 111f), 13f, new(0.85f, 0.98f, 0.96f), 13f, 2.2f);
        kit.Glow(new(0f, 4f, 119f), new(0.95f, 0.95f, 0.85f), 2.2f, 10f, 0.4f);
        Lumen(kit, new(-3.8f, -9f, 111f), 1.4f, 7f);
        Lumen(kit, new(3.8f, -5f, 109f), 1.4f, 7f);
        for (int i = 0; i < 4; i++) kit.Boulder(new(kit.Rand(-3.4f, 3.4f), -11.8f, kit.Rand(108f, 113f)), kit.Rand(0.6f, 1.2f));
        Kelp(kit, 5, 6f, new(-3.2f, -12f, 113f), new(3.2f, -12f, 113f));
        Bubbling(kit, new(-1.6f, -11.8f, 109f), 24);
        Bubbling(kit, new(1.8f, -11.8f, 111.6f), 24);
        kit.Add(Caustics.Over(Box(-4f, 4f, -12.4f, 0f, 107f, 114f), 0f, 1f));
        Stand(kit, new(-3f, 0.5f, 121.5f), "Swim it again", Begin);
        kit.Finish();
    }

    // ---------- who lives there ----------
    private void Life()
    {
        Vector3 Me() => Player.GlobalPosition + Vector3.Up;
        Curve3D Round(Vector3 middle, float wide, float deep, float bob)
        {
            var curve = new Curve3D { BakeInterval = 0.4f };
            for (int i = 0; i <= 12; i++) { float a = i * Mathf.Tau / 12f; curve.AddPoint(middle + new Vector3(Mathf.Cos(a) * wide, Mathf.Sin(a * 2f) * bob, Mathf.Sin(a) * deep)); }
            return curve;
        }
        void School(FishSchool school) { school.Scare = Me; AddChild(school); Fish.Add(school); }
        School(new() { Name = "PoolFish", Count = 16, Path = Round(new(0f, -4.6f, 3f), 4f, 3f, 0.6f), Paint = new(0.95f, 0.75f, 0.3f), Spread = new(0.9f, 0.5f, 0.9f), Long = 0.22f });
        School(new() { Name = "HallFish", Count = 44, Path = Round(new(0f, -5.5f, 49.5f), 5.6f, 7.5f, 1.2f), Paint = new(0.98f, 0.5f, 0.16f) });
        School(new() { Name = "HighFish", Count = 34, Path = Round(new(0f, -2.8f, 51f), 10.8f, 11f, 0.5f), Paint = new(0.45f, 0.75f, 0.95f), Pace = 1.8f, Long = 0.24f, Spread = new(1.4f, 0.6f, 1.4f) });
        School(new() { Name = "LowFish", Count = 20, Path = Round(new(-10.6f, -9.4f, 55f), 1.4f, 5f, 0.5f), Paint = new(0.7f, 0.9f, 0.45f), Pace = 0.8f, Long = 0.34f, Spread = new(0.9f, 0.7f, 1.2f) });

        AddChild(Guide = new Mermaid
        {
            Name = "Guide", Temple = this, Position = new(1.2f, -0.52f, -4.2f), Look = new(new(0.05f, 0.5f, 0.48f), new(0.42f, 0.09f, 0.05f), new(0.86f, 0.62f, 0.3f)),
            Leads =
            [
                new(new(1.2f, -0.52f, -4.2f), null),
                new(new(0f, -4.6f, 6.5f), "Breathe in, then look down and swim. The way on is under the arch."),
                new(new(0f, -4.9f, 17f), null),
                new(new(0.6f, -3.55f, 23.6f), "There is air up here, trapped under the roof. Fill your lungs."),
                new(new(0f, -5f, 31f), null),
                new(new(-2.2f, -5.4f, 40.5f), "This is our hall. The others are shy, so go gently. Light means the surface is open above."),
                new(new(2.6f, -7.4f, 54f), null),
                new(new(0f, -9.4f, 62.5f), "Past this door a shark hunts. The current will carry you. Kick hard, and don't stop to look at it."),
                new(new(0f, -9.2f, 78f), null, Runs: true),
                new(new(0f, -9.2f, 90f), null, Runs: true),
                new(new(0.4f, -9f, 104f), null, Runs: true),
                new(new(-1.6f, -7f, 110f), "Up! Follow the light and climb out over the edge."),
                new(new(-2.2f, -0.52f, 111.4f), null),
            ],
        });
        void Other(string name, Mermaid.Colours look, params Vector3[] haunts)
        {
            var one = new Mermaid { Name = name, Temple = this, Position = haunts[0], Look = look, Haunts = haunts };
            AddChild(one);
            Others.Add(one);
        }
        Other("Violet", new(new(0.36f, 0.16f, 0.5f), new(0.1f, 0.08f, 0.12f), new(0.85f, 0.75f, 0.9f)), new(-6f, -6.5f, 46f), new(-4f, -4f, 57f), new(-11f, -5f, 50f), new(-5f, -8.5f, 53f));
        Other("Coral", new(new(0.72f, 0.24f, 0.2f), new(0.75f, 0.56f, 0.3f), new(0.95f, 0.85f, 0.75f)), new(5.5f, -5f, 43f), new(3.5f, -7.6f, 58f), new(11f, -6f, 47f), new(5f, -3f, 52f));
        Other("Pearl", new(new(0.62f, 0.68f, 0.74f), new(0.82f, 0.84f, 0.86f), new(0.3f, 0.5f, 0.62f)), new(0f, -8f, 45f), new(4.5f, -9f, 49.5f), new(0f, -7.6f, 53.5f), new(-4.5f, -9f, 49f));

        AddChild(Shark = new Shark { Name = "Shark", Temple = this, Position = new(7.6f, -10f, 73f) });
    }
}
